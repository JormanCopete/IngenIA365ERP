using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Recaudo;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Recaudo;

/// <summary>
/// La lógica de Recaudo › Mi caja: abrir la caja, lo que se espera en ella, lo que tiene por recibir y sus comprobantes. La pantalla
/// (<c>Pages/Recaudo/Sesiones.razor</c>) sólo dibuja (feature 036, etapa 4: «partir sin cambiar nada»). Cada ventana es una pieza:
/// <see cref="Movimiento"/>, <see cref="Entrega"/> y <see cref="Reclasificacion"/>.
/// </summary>
public sealed class EstadoDeMiCaja
{
    private readonly SesionesClient _cliente;
    private readonly ConfiguracionDeRecaudoClient _configuracion;
    private readonly INotificationService _notification;
    private readonly DescargaDeArchivos _descargas;
    private readonly IJSRuntime _js;

    public EstadoDeMiCaja(SesionesClient cliente, ConfiguracionDeRecaudoClient configuracion, INotificationService notification,
        DescargaDeArchivos descargas, IJSRuntime js)
    {
        (_cliente, _configuracion, _notification, _descargas, _js) = (cliente, configuracion, notification, descargas, js);
        Movimiento = new(this, cliente, configuracion, notification);
        Entrega = new(this, cliente, notification);
        Reclasificacion = new(this, cliente, notification);
    }

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Guardado { get; } = new();

    /// <summary>La clave de la próxima escritura: una sola para toda la pantalla, que se renueva cuando una escritura sale bien.</summary>
    public ClaveDeOperacion Clave { get; private set; } = new();

    /// <summary>«Movimiento de efectivo».</summary>
    public MovimientoDeMiCaja Movimiento { get; }

    /// <summary>Recibir, devolver o retirar una entrega de otra caja.</summary>
    public RecepcionDeEntrega Entrega { get; }

    /// <summary>«Reclasificar un medio».</summary>
    public ReclasificacionDeMedio Reclasificacion { get; }

    public SesionDeCajaDto? Actual { get; private set; }
    public EsperadoDeSesionDto? Esperado { get; private set; }
    public IReadOnlyList<(string Medio, decimal Esperado)>? Esperados { get; private set; }
    public CajaUnicaDto? CajaUnica { get; private set; }

    /// <summary>2026-12-07: por qué no abrió la caja del punto de venta de la caja única, para decirlo junto al botón.</summary>
    public string? MotivoDelPuntoDeVenta { get; private set; }

    public PoliticaDeCaja Politica { get; private set; } = PoliticaDeCaja.PorDefecto;
    public IReadOnlyList<OpcionDeCaja> OpcionesDeCaja { get; private set; } = [];
    public IReadOnlyList<DenominacionDeConteo> Denominaciones { get; private set; } = [];
    public IReadOnlyList<EntregaPorRecibirDto> Entregas { get; private set; } = [];
    public IReadOnlyList<MovimientoDeEfectivoDto> MovimientosDeEfectivo { get; private set; } = [];

    /// <summary>El motivo que se escribe en «Movimiento de efectivo» y en «Reclasificar un medio»: es el mismo campo en las dos.</summary>
    public string? Motivo { get; set; }

    public static string UrlDelCierre(SesionDeCajaDto s) => $"/recaudo/sesiones/{s.PublicId}/cierre";

    public void RenovarClave() => Clave = new ClaveDeOperacion();

    public async Task IniciarAsync()
    {
        using (Carga.Iniciar())
        {
            Politica = await _cliente.PoliticaAsync();
            var d = await _cliente.DenominacionesAsync();
            Denominaciones = d.IsSuccess && d.Value is not null
                ? d.Value.Where(x => x.IsActive).Select(x => new DenominacionDeConteo(x.CashDenominationPublicId, x.Value, x.Kind != 1)).ToList()
                : [];
        }
        await CargarAsync();
    }

    /// <summary>Vuelve a leer las entregas por recibir; dice si cambió cuántas hay. Con la ventana de recibir abierta o guardando, no lee.</summary>
    public async Task<bool> VigilarEntregasAsync()
    {
        if (Actual is not { Status: 1 or SesionesClient.EstadoOlvidada } s || Entrega.Visible || Guardado.Activa) return false;
        var antes = Entregas.Count;
        await CargarEntregasAsync(s.PublicId);
        return Entregas.Count != antes;
    }

    private async Task CargarEntregasAsync(Guid sesion)
    {
        var r = await _cliente.EntregasPorRecibirAsync(sesion);
        Entregas = r.IsSuccess && r.Value is not null ? r.Value : [];
    }

    public async Task CargarAsync()
    {
        using var carga = Carga.Iniciar();
        var r = await _cliente.ActualAsync();
        Actual = r.IsSuccess ? r.Value : null;
        Esperado = null;
        Esperados = null;
        CajaUnica = null;
        Entregas = [];
        MovimientosDeEfectivo = [];
        if (Actual is { } s)
        {
            await CargarEntregasAsync(s.PublicId);
            var movimientos = await _cliente.MovimientosDeEfectivoAsync(s.PublicId);
            MovimientosDeEfectivo = movimientos.IsSuccess && movimientos.Value is not null ? movimientos.Value : [];
            var cu = await _cliente.CajaUnicaAsync(s.PublicId);
            CajaUnica = cu.IsSuccess ? cu.Value : null;
            // Lo esperado se ve con Receipts.Session.ViewExpected; sin el permiso, la consulta falla y no se muestra.
            var e = await _cliente.EsperadoAsync(s.PublicId);
            Esperado = e.IsSuccess ? e.Value : null;
            if (Esperado is { Hidden: false } esp)
            {
                // 2026-11-26, caja única: lo esperado suma lo del punto de venta (POS y facturas de oficina), igual que «Arquear y cerrar».
                IReadOnlyList<CajaUnicaMedioDto> delPunto = CajaUnica is { PosSessionOpen: true } caja ? caja.Means : [];
                var propios = esp.Means.Select(m => (s.Means.FirstOrDefault(x => x.PaymentMeansPublicId == m.PaymentMeansPublicId)?.Name ?? m.Code,
                    m.Expected + (delPunto.FirstOrDefault(x => x.PaymentMeansPublicId == m.PaymentMeansPublicId)?.Expected ?? 0m))).ToList();
                var soloDelPunto = delPunto.Where(x => x.Expected is > 0m && esp.Means.All(m => m.PaymentMeansPublicId != x.PaymentMeansPublicId))
                    .Select(x => ($"{x.Code} (punto de venta)", x.Expected ?? 0m));
                Esperados = [.. propios, .. soloDelPunto];
            }
            Reclasificacion.ElegirMedios(s);
        }
        else
        {
            var c = await _configuracion.CajasAsync();
            // 2026-11-25: las cajas de otros cajeros (Caja.SoloCajerosAsignados) se ven pero no se eligen, y las de quien abre van primero.
            OpcionesDeCaja = c.IsSuccess && c.Value is not null
                ? c.Value.OrderByDescending(x => x.OpenableByMe == true && x.CashierNames is { Count: > 0 })
                    .Select(x => new OpcionDeCaja(x.PublicId, $"{x.CollectionPointCode} · {x.Code} · {x.Name}", null,
                        OpcionDeCaja.Para(x.OpenableByMe, x.CashierNames))).ToList()
                : [];
        }
    }

    public async Task AbrirAsync(BaseDeApertura pedido)
    {
        using var g = Guardado.Iniciar();
        var r = pedido.Billetes is { } billetes
            ? await _cliente.AbrirAsync(new AbrirSesionRequest(pedido.Caja, Contados(billetes)), Clave)
            : await _cliente.AbrirAsync(new AbrirSesionRequest(pedido.Caja, [], pedido.Valor ?? 0m), Clave);
        if (!r.IsSuccess) { await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo abrir la caja."); return; }
        RenovarClave();
        MotivoDelPuntoDeVenta = r.Value?.PointOfSaleNotOpened;
        if (MotivoDelPuntoDeVenta is { } motivo) await _notification.WarningAsync($"Caja abierta. {motivo}");
        else await _notification.SuccessAsync("Caja abierta.");
        await CargarAsync();
    }

    /// <summary>Los billetes y monedas que se contaron, como los pide el servidor.</summary>
    public static IReadOnlyList<DenominacionContadaRequest> Contados(IReadOnlyDictionary<Guid, int> cantidades) =>
        cantidades.Where(c => c.Value > 0).Select(c => new DenominacionContadaRequest(c.Key, c.Value)).ToList();

    public async Task AbrirCajaDelPuntoDeVentaAsync()
    {
        if (Actual is null) return;
        using var g = Guardado.Iniciar();
        var r = await _cliente.AbrirCajaDelPuntoDeVentaAsync(Actual.PublicId, new ClaveDeOperacion());
        if (!r.IsSuccess)
        {
            MotivoDelPuntoDeVenta = r.ErrorMessage ?? "No se pudo abrir la caja del punto de venta.";
            await _notification.ErrorAsync(MotivoDelPuntoDeVenta);
            return;
        }
        MotivoDelPuntoDeVenta = null;
        await _notification.SuccessAsync("Caja del punto de venta abierta.");
        await CargarAsync();
    }

    /// <summary>
    /// 2026-12-03: imprime el comprobante del movimiento en el acto (descargas.imprimirPdf); si el navegador no deja, lo entrega como archivo. Un fallo al
    /// imprimir no deshace el movimiento: se avisa y se puede reimprimir desde la lista de movimientos de la caja.
    /// </summary>
    public async Task ImprimirMovimientoAsync(Guid movimiento, string numero)
    {
        if (Actual is null) return;
        var r = await _cliente.DocumentoDeMovimientoAsync(Actual.PublicId, movimiento);
        if (!r.IsSuccess || r.Value is null)
        {
            await _notification.WarningAsync(r.ErrorMessage ?? $"El movimiento {numero} quedó registrado, pero no se pudo traer su comprobante. Reimprímalo desde la lista.");
            return;
        }
        await ImprimirAsync($"movimiento-de-efectivo-{numero}.pdf", r.Value.TipoContenido, r.Value.Contenido);
    }

    /// <summary>2026-12-04: el documento de la consignación al banco (un egreso de caja).</summary>
    public async Task ImprimirEgresoAsync(Guid egreso, string numero)
    {
        var r = await _cliente.DocumentoDeEgresoAsync(egreso);
        if (!r.IsSuccess || r.Value is null) { await _notification.WarningAsync(r.ErrorMessage ?? $"No se pudo traer el documento de {numero}."); return; }
        await ImprimirAsync($"egreso-{numero}.pdf", r.Value.TipoContenido, r.Value.Contenido);
    }

    private async Task ImprimirAsync(string nombre, string tipo, byte[] contenido)
    {
        try
        {
            using var flujo = new MemoryStream(contenido);
            using var referencia = new DotNetStreamReference(flujo);
            await _js.InvokeVoidAsync("descargas.imprimirPdf", referencia);
        }
        catch (JSException)
        {
            await _descargas.GuardarAsync(nombre, tipo, contenido);
        }
    }
}
