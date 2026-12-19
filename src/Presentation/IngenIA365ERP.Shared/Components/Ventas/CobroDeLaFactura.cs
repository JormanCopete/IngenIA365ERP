using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Pagos;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Components.Ventas;

/// <summary>Los medios de pago de la factura de oficina y su confirmación. Pieza de <see cref="EstadoDeLaFacturaDeVenta"/> (feature 036, T445).</summary>
public sealed class CobroDeLaFactura(EstadoDeLaFacturaDeVenta estado, VentasClient ventas, MediosDePagoClient medios, HttpClient http,
    INotificationService notification, System.Action redibujar)
{
    private sealed record BancoDeCheque(Guid PublicId, string Name);

    private readonly ClaveDeOperacion _claveConfirmar = new();

    /// <summary>
    /// 036: la última confirmación salió sin respuesta (la red se cayó): el servidor pudo haberla hecho. Si nada cambió, el reintento manda la
    /// misma confirmación con la misma clave, sin guardar antes el borrador: un borrador ya confirmado no se guarda, y el reintento se quedaba ahí.
    /// </summary>
    private bool _confirmacionSinRespuesta;

    public CobroMultiple Pagos { get; private set; } = new(0m);
    public IReadOnlyList<MedioDisponible> Medios { get; private set; } = [];
    public IReadOnlyList<decimal> Billetes { get; private set; } = [];
    public IReadOnlyList<OpcionDeMedio> Bancos { get; private set; } = [];

    /// <summary>La ventana de los medios de pago está abierta.</summary>
    public bool Visible { get; set; }

    /// <summary>Lo que Contabilidad rechazó en el último intento de confirmar (2026-11-13); nulo si no hubo rechazo contable.</summary>
    public IReadOnlyList<HallazgoDeValidacionPreviaDto>? RechazoContable { get; private set; }

    /// <summary>Lo que impide confirmar, o nulo.</summary>
    public string? Problema => Pagos.Problema(estado.Cliente is not null);

    // ---------------------------------------------------------------------------------------------- catálogos --

    /// <summary>Las tres lecturas del cobro, ya pedidas: salen a la vez con las demás de la ventana.</summary>
    public sealed record CatalogosPedidos(Task<ResultadoDeInventario<IReadOnlyList<MedioDePagoDto>>> Medios,
        Task<ResultadoDeInventario<IReadOnlyList<DatafonoDto>>> Datafonos, Task<ResultadoDeInventario<IReadOnlyList<DenominacionDto>>> Billetes)
    {
        public Task Todos => Task.WhenAll(Medios, Datafonos, Billetes);
    }

    public CatalogosPedidos PedirCatalogos() => new(medios.ListarAsync(activos: true), medios.DatafonosAsync(activos: true),
        medios.DenominacionesAsync(DateOnly.FromDateTime(DateTime.Today)));

    public async Task TomarCatalogosAsync(CatalogosPedidos pedidos)
    {
        var leidos = await pedidos.Medios;
        var datafonos = await pedidos.Datafonos;
        // Q16: las cuentas propias habilitadas para el punto de la sesión de caja del usuario.
        IReadOnlyList<CuentaPropiaDeLaSesionDto> cuentas = [];
        if (estado.Sesion is { } abierta)
        {
            var c = await ventas.CuentasPropiasDeLaSesionAsync(abierta.CashSessionPublicId);
            if (c.IsSuccess && c.Value is not null) cuentas = c.Value;
        }
        Medios = MediosDeOficina.Desde(leidos.IsSuccess ? leidos.Value ?? [] : [], datafonos.IsSuccess ? datafonos.Value ?? [] : [], DateOnly.FromDateTime(DateTime.Today))
            .Select(m => AdaptadoresDeCobro.DesdeVenta(m, cuentas)).ToList();
        if (Medios.Any(m => m.EsCheque))
            Bancos = (await http.TryGetListAsync<BancoDeCheque>("/api/core/banks?PageNumber=1&PageSize=500&SortBy=name")).Select(b => new OpcionDeMedio(b.PublicId, b.Name)).ToList();
        var billetes = await pedidos.Billetes;
        if (billetes.IsSuccess && billetes.Value is not null)
            Billetes = billetes.Value.Where(b => b.Kind == 1 && b.IsActive).Select(b => b.Value).Distinct().OrderBy(v => v).ToList();
    }

    // ------------------------------------------------------------------------------------------------ pagos --

    /// <summary>Los pagos guardados se conservan como estaban en el panel; si el total cambió, el panel dice cuánto falta o sobra.</summary>
    public void Tomar(DocumentoDeVentaDto d)
    {
        if (Pagos.Pagos.Count > 0) { Pagos.CambiarAPagar(d.Totals.AmountDue); return; }
        var cobro = new CobroMultiple(d.Totals.AmountDue);
        foreach (var p in d.Payments.Where(x => x.Direction == 1))
        {
            var medio = Medios.FirstOrDefault(m => m.Codigo == p.MeansCode);
            if (medio is null) continue;
            var pago = cobro.Agregar(medio);
            if (pago is null) break;
            pago.Monto = p.Amount;
            pago.Recibido = p.Tendered;
            pago.Referencia = p.Reference;
            pago.Aprobacion = p.AuthorizationCode;
            pago.Lote = p.BatchNumber;
            pago.Last4 = p.Last4;
        }
        Pagos = cobro;
    }

    public void Reiniciar()
    {
        Pagos = new CobroMultiple(0m);
        RechazoContable = null;
    }

    public async Task F10Async()
    {
        if (estado.Documento is null) { await estado.Guardado.GuardarAsync(); return; }
        // Cerrado, F10 abre los medios de pago; abierto, confirma (ConfirmarAsync avisa lo que falte).
        if (!Visible) { await AbrirAsync(); return; }
        await ConfirmarAsync();
    }

    public async Task AbrirAsync()
    {
        if (estado.Documento is null || estado.Guardado.Trabajando.Activa) return;
        // Antes de cobrar se guarda lo digitado, para que el total del popup sea el del borrador.
        if (!await estado.Guardado.GuardarAsync(avisar: false)) return;
        Visible = true;
    }

    public void Cerrar()
    {
        Visible = false;
        redibujar();
    }

    // -------------------------------------------------------------------------------------------- confirmar --

    public async Task ConfirmarAsync()
    {
        if (estado.Documento is null) return;
        var guardado = estado.Guardado;
        guardado.Detener();
        if (!(_confirmacionSinRespuesta && !guardado.HayCambiosSinGuardar))
        {
            if (!await guardado.GuardarAsync()) return;
            // Lo que cambió mientras se guardaba se guarda antes de confirmar: se confirma lo que se ve.
            if (guardado.HayCambiosSinGuardar && !await guardado.GuardarAsync()) return;
            guardado.Detener();
        }
        if (guardado.HayCambiosSinGuardar) { await notification.WarningAsync("La factura siguió cambiando mientras se guardaba: revísela y confirme de nuevo."); return; }
        if (Problema is { } problema) { await notification.WarningAsync(problema); return; }
        using var trabajando = guardado.Trabajando.Iniciar();
        RechazoContable = null;
        var documento = estado.Documento;
        var r = await ventas.ConfirmarAsync(VentasClient.Rutas.Facturas, documento.DocumentPublicId, documento.Totals.AmountDue, documento.RowVersion, _claveConfirmar);
        _confirmacionSinRespuesta = !r.IsSuccess && r.ErrorCode is RenovacionDeSesionHandler.CodigoSinConexion or "Network.Error";
        if (!r.IsSuccess || r.Value is null)
        {
            // 2026-11-13: el rechazo de Contabilidad trae su detalle (data.errors[]); se muestra en el cobro y en la factura.
            RechazoContable = HallazgosDeValidacionPrevia.DelRechazo(r.ErrorCode, r.Data);
            await notification.ErrorAsync(Mensaje(r.ErrorCode, r.ErrorMessage, "No se pudo confirmar la factura."));
            return;
        }
        var mensaje = r.Value.Status == 1
            ? Pagos.Pagos.Any(p => p.Medio.EsCredito)
                ? "El crédito quedó esperando la aprobación de alguien con monto suficiente: la venta se confirma con la última aprobación. Siga su estado en la pestaña «Crédito» del documento."
                : "Quedó en aprobación: la confirma la última aprobación."
            : $"Factura {r.Value.DisplayNumber} confirmada.";
        // En aprobación no hay documento electrónico todavía: la carta queda como antes (el servidor dice por qué no se entrega).
        estado.Terminar(new FacturaConfirmada(documento.DocumentPublicId, r.Value.DisplayNumber ?? documento.Numero, mensaje, EsperarValidacion: r.Value.Status != 1));
        Visible = false;
        await notification.SuccessAsync(mensaje);
        estado.PorEnfocar = "#factura-nueva";
    }

    /// <summary>Los errores del ciclo comercial en lenguaje de la pantalla; los demás, como los dice el servidor.</summary>
    public static string Mensaje(string? codigo, string? mensaje, string porDefecto) => codigo switch
    {
        "Inventory.PostingMode.ChainMismatch" => "Estas remisiones no se pueden facturar juntas: pasan a contabilidad de formas distintas. Facture cada grupo por separado.",
        "Inventory.Shipment.AlreadyInvoiced" => "Alguna de las remisiones ya se facturó (del todo o en parte): quedó menos pendiente de lo que pide la factura.",
        "Inventory.Shipment.CustomerMismatch" => "Las remisiones son de clientes distintos: sólo se facturan juntas las del mismo cliente.",
        "Inventory.Order.ExceedsPending" => "La factura pide más de lo pendiente del pedido.",
        _ => mensaje ?? porDefecto,
    };
}
