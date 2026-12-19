using IngenIA365ERP.Shared.Components.Pagos;
using IngenIA365ERP.Shared.Components.Ventas;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Pagos;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Components.Pos;

/// <summary>Cobrar la venta y entregar la tirilla. Pieza de <see cref="EstadoDelPuntoDeVenta"/> (feature 036, T450).</summary>
public sealed class CobroDelPuntoDeVenta(EstadoDelPuntoDeVenta estado, VentasClient ventas, HttpClient http, IImpresionDeDocumentos impresion, INotificationService notification, System.Action redibujar)
{
    private sealed record BancoDeCheque(Guid PublicId, string Name);
    private readonly ClaveDeOperacion _claveCobro = new(), _claveEntrega = new();

    /// <summary>De qué venta son los pagos de <see cref="Pagos"/>: volver a la venta los conserva para la misma venta.</summary>
    private Guid? _cobroDe;

    public CobroMultiple Pagos { get; private set; } = new(0m);
    public IReadOnlyList<MedioDisponible> Medios { get; private set; } = [];
    public IReadOnlyList<decimal> Billetes { get; set; } = [];
    public IReadOnlyList<OpcionDeMedio> Bancos { get; private set; } = [];

    /// <summary>Lo que Contabilidad rechazó en el último cobro (2026-11-13); se muestra en el popup de cobro hasta el siguiente intento.</summary>
    public IReadOnlyList<HallazgoDeValidacionPreviaDto>? RechazoContable { get; private set; }

    /// <summary>El panel de medios; lo pone la pantalla al dibujarlo.</summary>
    public PanelDeMediosDePago? Panel { get; set; }

    /// <summary>Las ventas pendientes de entrega; lo pone la pantalla al dibujarlo.</summary>
    public PendientesDeEntregaBase? Pendientes { get; set; }

    /// <summary>Sin pagos: la venta siguiente empieza de cero.</summary>
    public void Vaciar() => (Pagos, _cobroDe) = (new CobroMultiple(0m), null);

    public Task CobrarOEmpezarAsync() => estado.Modo == ModoDelPuntoDeVenta.Cobrando ? CobrarAsync() : EmpezarAsync();

    // ------------------------------------------------------------------------------------ cobrar --

    private async Task EmpezarAsync()
    {
        if (estado.Venta is not { Lines.Count: > 0 } venta) return;
        RechazoContable = null;
        if (venta.PendingApprovals.Any(p => p.Status == "Pending")) { await notification.WarningAsync("Hay descuentos esperando aprobación."); return; }
        estado.Lectura.CerrarLaLista();
        Medios = venta.AvailablePaymentMeans.Select(AdaptadoresDeCobro.DesdeVenta).ToList();
        // Volver a la venta y seguir cobrando conserva los pagos ya registrados si son de la misma venta y sus medios siguen ofrecidos;
        // si cambió el total, el panel dice cuánto falta o sobra.
        if (_cobroDe == venta.DraftPublicId && Pagos.Pagos.All(p => Medios.Any(m => m.Codigo == p.Medio.Codigo)))
            Pagos.CambiarAPagar(venta.Totals.AmountDue);
        else
            Pagos = new CobroMultiple(venta.Totals.AmountDue);
        _cobroDe = venta.DraftPublicId;
        if (Bancos.Count == 0 && Medios.Any(m => m.EsCheque))
            Bancos = (await http.TryGetListAsync<BancoDeCheque>("/api/core/banks?PageNumber=1&PageSize=500&SortBy=name")).Select(b => new OpcionDeMedio(b.PublicId, b.Name)).ToList();
        estado.Modo = ModoDelPuntoDeVenta.Cobrando;
    }

    public async Task EnfocarPanelAsync()
    {
        if (Panel is not null) await Panel.EnfocarAsync();
    }

    public void VolverAVender()
    {
        estado.Modo = ModoDelPuntoDeVenta.Vendiendo;
        // 036: el campo de lectura sigue deshabilitado hasta que se repinte la venta; pedirle el cursor antes lo dejaba en ninguna parte.
        estado.Equipo.EnfocarLecturaAlPintar();
    }

    public async Task CobrarAsync()
    {
        if (estado.Venta is null || estado.Modo != ModoDelPuntoDeVenta.Cobrando) return;
        if (Pagos.Problema(!estado.Venta.Customer.IsFinalConsumer) is { } problema) { await notification.WarningAsync(problema); return; }
        using var trabajo = estado.Trabajo.Iniciar();
        RechazoContable = null;
        var r = await ventas.CobrarAsync(estado.Venta.DraftPublicId, new CobroRequest(AdaptadoresDeCobro.ParaVenta(Pagos, estado.SesionId), estado.Venta.Totals.AmountDue, null), _claveCobro);
        if (!r.IsSuccess || r.Value is null)
        {
            // 2026-11-13: el rechazo de Contabilidad trae su detalle (data.errors[]); el popup de cobro lo muestra.
            RechazoContable = HallazgosDeValidacionPrevia.DelRechazo(r.ErrorCode, r.Data);
            switch (r.ErrorCode)
            {
                case "Inventory.Document.TotalChanged":
                    await notification.WarningAsync("El total cambió: revise la venta y cobre de nuevo.");
                    await estado.CargarVentaAsync(estado.Venta.DraftPublicId);
                    VolverAVender();
                    break;
                case "Inventory.Discount.ApprovalPending":
                    await notification.WarningAsync(r.ErrorMessage ?? "Hay descuentos esperando aprobación.");
                    await estado.CargarVentaAsync(estado.Venta.DraftPublicId);
                    VolverAVender();
                    break;
                default:
                    await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo cobrar.");
                    break;
            }
            return;
        }
        estado.Resultado = r.Value;
        estado.UltimoDocumento = r.Value.DocumentPublicId;
        foreach (var aviso in r.Value.Warnings) await notification.InfoAsync(aviso.Message);
        if (r.Value.Status == 1)
        {
            estado.Modo = ModoDelPuntoDeVenta.Esperando;
            return;
        }
        await EntregarAsync(r.Value.Ticket);
    }

    public async Task AprobadoAsync(VentaDelPosDto venta)
    {
        if (venta.Status == 2)
        {
            using var trabajo = estado.Trabajo.Iniciar();
            var entrega = await ventas.EntregarAsync(venta.DraftPublicId, new EntregaRequest(TextosDeVentas.NombreDeFormato(estado.FormatoDeTirilla)), _claveEntrega);
            if (!entrega.IsSuccess) await notification.WarningAsync(entrega.ErrorMessage ?? "La venta quedó confirmada; la tirilla se entrega desde las ventas pendientes de entrega.");
            await EntregarAsync(entrega.Value?.Ticket);
        }
        else
        {
            estado.Mostrar(venta);
            estado.Modo = ModoDelPuntoDeVenta.Vendiendo;
            await notification.WarningAsync("La aprobación se rechazó: la venta volvió a borrador para corregirla.");
        }
        redibujar();
    }

    private async Task EntregarAsync(TirillaDto? tirilla)
    {
        // Feature 023 (D7): la tirilla salió sin validar; la emisión sigue detrás y se avisa sin detener la caja. 2026-12-12: «Pendientes de
        // entrega» la sigue sola hasta que valide (no imprime solo) y avisa para imprimirla con CUFE.
        if (tirilla?.Electronic is { } electronica && string.IsNullOrEmpty(electronica.UniqueCode)
            && electronica.Legend?.Contains("pendiente de validación DIAN", StringComparison.OrdinalIgnoreCase) == true)
            await (Pendientes?.AvisarPendienteAsync() ?? notification.InfoAsync(PendientesDeEntrega.AvisoDePendiente));

        // Feature 023 (D5): con «Imprimir directo» la tirilla no se muestra: salen las copias de la caja y la pantalla queda lista para la
        // venta siguiente. Si la impresión falla, se muestra como siempre para reimprimir (Ctrl+Alt+R).
        if (tirilla is not null && estado.Caja is { DirectPrint: true } caja)
        {
            estado.Tirilla = tirilla;
            var impresas = 0;
            for (var i = 0; i < Math.Max(1, (int)caja.PrintCopies); i++)
            {
                if (!await impresion.ImprimirAsync(HtmlDeTirilla.Documento(tirilla), $"{tirilla.Document.ClassLabel} {tirilla.Document.Prefix}{tirilla.Document.Number}")) break;
                impresas++;
            }
            if (impresas > 0)
            {
                estado.NuevaVenta();
                return;
            }
            await notification.WarningAsync("No se pudo imprimir directo en este equipo: la tirilla queda en pantalla para reimprimirla.");
        }

        estado.Tirilla = tirilla;
        estado.Modo = ModoDelPuntoDeVenta.Entregada;
        estado.Venta = null;
        // 2026-11-12: lo que quedó escrito en el campo era de la venta cerrada, no de la siguiente.
        estado.Lectura.Limpiar();
        // La tirilla y «Nueva venta» se pintan antes de abrir la impresión: al volver de ella, el foco va al botón.
        redibujar();
        if (tirilla is not null && estado.Caja is not { DirectPrint: true }) await ImprimirAsync();
        else
        {
            // I4 (T758): sin tirilla la venta quedó pendiente de entrega (la validación no llegó en la espera del POS).
            if (Pendientes is not null) await Pendientes.ActualizarAsync();
            await estado.Equipo.EnfocarSegunElModoAsync();
        }
    }

    public async Task ImprimirAsync()
    {
        if (estado.Tirilla is null) return;
        if (!await impresion.ImprimirAsync(HtmlDeTirilla.Documento(estado.Tirilla), $"{estado.Tirilla.Document.ClassLabel} {estado.Tirilla.Document.Prefix}{estado.Tirilla.Document.Number}"))
            await notification.WarningAsync("No se pudo abrir la impresión en este equipo: la tirilla está en pantalla.");
        // 2026-11-12: la impresión se queda con el foco; vuelve a «Nueva venta» (tirilla en pantalla) o al campo de lectura.
        if (!estado.Dialogos.Visible) await estado.Equipo.EnfocarSegunElModoAsync();
    }
}
