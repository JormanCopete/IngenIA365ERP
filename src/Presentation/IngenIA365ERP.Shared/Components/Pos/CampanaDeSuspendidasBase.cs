using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Ventas;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Pos;

/// <summary>
/// Cuántas ventas suspendidas tiene la caja: las cuenta al entrar, cada minuto y cuando la pantalla avisa. Es la lógica de <see cref="CampanaDeSuspendidas"/> sin cambiarla, para que la versión con el kit la comparta (feature 036, T451).
/// </summary>
public abstract class CampanaDeSuspendidasBase : ComponentBase, IDisposable
{
    [Inject] protected VentasClient Ventas { get; set; } = default!;
    [Inject] protected INotificationService Notification { get; set; } = default!;

    /// <summary>La sesión de caja abierta (su <c>PublicId</c>): se cuentan sus ventas suspendidas.</summary>
    [Parameter, EditorRequired] public Guid Sesion { get; set; }

    /// <summary>El clic: la pantalla abre la lista (o explica por qué no puede).</summary>
    [Parameter] public EventCallback Abrir { get; set; }

    /// <summary>Cada cuánto se vuelve a contar; un minuto por defecto.</summary>
    [Parameter] public TimeSpan Intervalo { get; set; } = TimeSpan.FromSeconds(60);

    protected readonly CancellationTokenSource _vida = new();
    protected Guid _vigilada;
    protected int _cantidad;
    protected string? _error;
    protected bool _avisado;

    protected string Titulo => _error is not null
        ? $"No se pudieron contar las ventas suspendidas de esta caja ({_error}). Clic para ver las del punto (F9)."
        : _cantidad switch
        {
            0 => "No hay ventas suspendidas en esta caja (F9 muestra las del punto).",
            1 => "1 venta suspendida en esta caja (F9).",
            _ => $"{_cantidad} ventas suspendidas en esta caja (F9).",
        };

    protected override async Task OnParametersSetAsync()
    {
        if (Sesion == Guid.Empty || Sesion == _vigilada) return;
        var primera = _vigilada == Guid.Empty;
        _vigilada = Sesion;
        await ActualizarAsync();
        if (primera) _ = VigilarAsync(_vida.Token);
    }

    /// <summary>Vuelve a contar ya (tras suspender, recuperar o descartar).</summary>
    public async Task ActualizarAsync()
    {
        if (_vigilada == Guid.Empty || _vida.IsCancellationRequested) return;
        ResultadoDeInventario<IReadOnlyList<ResumenDeVentaPosDto>> r;
        try
        {
            r = await Ventas.VentasDelPosAsync(sesion: _vigilada, suspendidas: true, ct: _vida.Token);
        }
        catch (OperationCanceledException) when (_vida.IsCancellationRequested)
        {
            // La pantalla se cerró mientras se contaba: no queda insignia que pintar.
            return;
        }
        if (_vida.IsCancellationRequested) return;
        if (r.IsSuccess)
        {
            Fijar(r.Value?.Count ?? 0);
            return;
        }
        _error = r.ErrorMessage ?? "sin respuesta";
        if (!_avisado)
        {
            _avisado = true;
            await Notification.WarningAsync($"No se pudieron contar las ventas suspendidas de esta caja: {_error}");
        }
        StateHasChanged();
    }

    /// <summary>La pantalla ya sabe cuántas hay (acaba de traer la lista): no hace falta preguntar otra vez.</summary>
    public void Fijar(int cantidad)
    {
        _cantidad = Math.Max(0, cantidad);
        _error = null;
        _avisado = false;
        StateHasChanged();
    }

    protected async Task VigilarAsync(CancellationToken ct)
    {
        try
        {
            using var reloj = new PeriodicTimer(Intervalo);
            while (await reloj.WaitForNextTickAsync(ct))
                await InvokeAsync(ActualizarAsync);
        }
        catch (OperationCanceledException)
        {
            // La pantalla se cerró: deja de contar.
            return;
        }
    }

    public void Dispose() => _vida.Cancel();
}
