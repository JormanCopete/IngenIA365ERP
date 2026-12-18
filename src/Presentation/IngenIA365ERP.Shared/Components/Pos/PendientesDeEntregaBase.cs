using IngenIA365ERP.Shared.Services.Pagos;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.FacturacionElectronica;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Pagos;
using IngenIA365ERP.Shared.Services.Ventas;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Pos;

/// <summary>
/// Las ventas de la sesión que esperan la validación de la DIAN: las sigue, avisa y las entrega. Es la lógica de <see cref="PendientesDeEntrega"/> sin cambiarla, para que la versión con el kit la comparta (feature 036, T451).
/// </summary>
public abstract class PendientesDeEntregaBase : ComponentBase, IDisposable
{
    [Inject] protected VentasClient Ventas { get; set; } = default!;
    [Inject] protected IImpresionDeDocumentos Impresion { get; set; } = default!;
    [Inject] protected INotificationService Notification { get; set; } = default!;
    [Inject] protected IJSRuntime JS { get; set; } = default!;

    /// <summary>La sesión de caja abierta (su <c>PublicId</c>).</summary>
    [Parameter] public Guid Sesion { get; set; }

    /// <summary>El formato de tirilla de la caja (58 u 80).</summary>
    [Parameter] public int Formato { get; set; } = 80;

    protected const int FormatoCarta = 216;

    protected readonly EstadoDeCarga _carga = new(), _entrega = new();
    protected List<ResumenDeVentaDto> _filas = [];
    protected Guid _cargada;

    /// <summary>2026-12-12: cada cuánto se vuelve a consultar sola mientras haya ventas sin validar, y hasta cuándo.</summary>
    protected static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(3), Vigilancia = TimeSpan.FromMinutes(2);
    protected CancellationTokenSource? _vigilancia;
    protected DateTime _vigilarHasta;
    protected HashSet<Guid> _sinValidar = [];
    protected readonly HashSet<Guid> _recienValidadas = [];

    /// <summary>2026-11-17: el panel plegado; se recuerda en el equipo (localStorage, con try/catch: puede no haber almacenamiento).</summary>
    protected bool _plegado;
    protected bool _plegadoLeido;
    protected const string ClaveDePlegado = "ingenia.pos.pendientes-plegado";

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || _plegadoLeido) return;
        _plegadoLeido = true;
        try
        {
            if (await JS.InvokeAsync<string?>("localStorage.getItem", ClaveDePlegado) == "1") { _plegado = true; StateHasChanged(); }
        }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin almacenamiento local el panel de pendientes empieza desplegado"); }
    }

    protected async Task AlternarAsync()
    {
        _plegado = !_plegado;
        try { await JS.InvokeVoidAsync("localStorage.setItem", ClaveDePlegado, _plegado ? "1" : "0"); }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin almacenamiento local el panel recuerda su estado sólo en esta pantalla"); }
    }

    protected override async Task OnParametersSetAsync()
    {
        if (Sesion != Guid.Empty && Sesion != _cargada) await ActualizarAsync();
    }

    /// <summary>Lo que se avisa cuando una tirilla sale sin validar.</summary>
    public const string AvisoDePendiente =
        "La DIAN aún no valida esta venta: la tirilla salió sin código único. Cuando valide, «Pendientes de entrega» lo avisa para imprimirla con CUFE.";

    /// <summary>Una tirilla salió «pendiente de validación DIAN»: se avisa y el panel la sigue sola hasta que valide.</summary>
    public async Task AvisarPendienteAsync()
    {
        await Notification.InfoAsync(AvisoDePendiente);
        await ActualizarAsync();
    }

    /// <summary>
    /// Vuelve a consultar la lista (la pantalla lo llama después de cada venta que quedó pendiente) y, si hay ventas sin validar, la sigue
    /// consultando sola por <see cref="Vigilancia"/>.
    /// </summary>
    public async Task ActualizarAsync()
    {
        if (Sesion == Guid.Empty) return;
        _cargada = Sesion;
        using (_carga.Iniciar())
        {
            var r = await Ventas.ListarDocumentosAsync(new FiltroDeVentas { CashSession = Sesion, PendingDelivery = true, PageSize = 50 });
            if (!r.IsSuccess || r.Value is null) { _filas = []; await Notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron consultar las ventas pendientes de entrega."); return; }
            await AdoptarAsync(r.Value.Items);
        }
        _vigilarHasta = DateTime.UtcNow + Vigilancia;
        Vigilar();
        StateHasChanged();
    }

    /// <summary>Toma la lista nueva y avisa de las que pasaron de «sin validar» a entregables.</summary>
    protected async Task AdoptarAsync(IReadOnlyList<ResumenDeVentaDto> filas)
    {
        _filas = [.. filas];
        var ahoraSinValidar = _filas.Where(d => !Entregable(d)).Select(d => d.DocumentPublicId).ToHashSet();
        var validadas = _filas.Where(d => Entregable(d) && _sinValidar.Contains(d.DocumentPublicId)).ToList();
        _sinValidar = ahoraSinValidar;
        _recienValidadas.IntersectWith(_filas.Select(d => d.DocumentPublicId));
        foreach (var d in validadas)
        {
            _recienValidadas.Add(d.DocumentPublicId);
            await Notification.InfoAsync($"La DIAN validó {d.Numero}: puede imprimirla con CUFE desde «Pendientes de entrega».");
        }
    }

    protected static bool Entregable(ResumenDeVentaDto d) =>
        TextosDeFacturacionElectronica.EstadoPorNombre(d.ElectronicStatus) is { } e && AccionesDelDocumentoElectronico.Entregable(e);

    /// <summary>Mientras haya ventas sin validar y no venza la vigilancia, vuelve a consultar cada <see cref="Intervalo"/>, sin indicador ni aviso de error.</summary>
    protected void Vigilar()
    {
        if (_vigilancia is not null || _sinValidar.Count == 0) return;
        var cts = _vigilancia = new CancellationTokenSource();
        _ = InvokeAsync(async () =>
        {
            try
            {
                while (!cts.IsCancellationRequested && _sinValidar.Count > 0 && DateTime.UtcNow < _vigilarHasta && Sesion != Guid.Empty)
                {
                    await Task.Delay(Intervalo, cts.Token);
                    if (_entrega.Activa || _carga.Activa) continue;
                    var r = await Ventas.ListarDocumentosDeFondoAsync(new FiltroDeVentas { CashSession = Sesion, PendingDelivery = true, PageSize = 50 }, cts.Token);
                    if (!r.IsSuccess || r.Value is null) continue; // un fallo de fondo no interrumpe la caja: se intenta en la siguiente vuelta
                    await AdoptarAsync(r.Value.Items);
                    StateHasChanged();
                }
            }
            catch (OperationCanceledException) { return; }
            finally
            {
                if (ReferenceEquals(_vigilancia, cts)) _vigilancia = null;
                cts.Dispose();
            }
        });
    }

    public void Dispose() => _vigilancia?.Cancel();

    protected async Task ImprimirAsync(ResumenDeVentaDto d)
    {
        using var entrega = _entrega.Iniciar();
        var r = await Ventas.EntregarAsync(d.DocumentPublicId, new EntregaRequest(TextosDeVentas.NombreDeFormato(Formato)), new ClaveDeOperacion());
        if (!r.IsSuccess || r.Value is null) { await Notification.WarningAsync(r.ErrorMessage ?? "Todavía no se puede entregar."); return; }
        if (r.Value.Ticket is { } tirilla) await Impresion.ImprimirAsync(HtmlDeTirilla.Documento(tirilla), d.Numero);
        _recienValidadas.Remove(d.DocumentPublicId);
        await ActualizarAsync();
    }

    protected async Task EnviarAsync(ResumenDeVentaDto d)
    {
        using var entrega = _entrega.Iniciar();
        var r = await Ventas.EntregarAsync(d.DocumentPublicId, new EntregaRequest(TextosDeVentas.NombreDeFormato(FormatoCarta), SendEmail: true), new ClaveDeOperacion());
        if (!r.IsSuccess || r.Value is null) { await Notification.WarningAsync(r.ErrorMessage ?? "Todavía no se puede entregar."); return; }
        if (r.Value.EmailSent) await Notification.SuccessAsync($"{d.Numero} enviada por correo.");
        await ActualizarAsync();
    }
}
