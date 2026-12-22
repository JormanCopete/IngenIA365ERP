using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Components.Cartera;

/// <summary>Lo que se mira del producto elegido en el estado de cuenta.</summary>
public enum VistaDelDetalle { Ninguno, Pendientes, Anticipadas, Extras, Plan, Movimientos }

/// <summary>Una fila del auxiliar de un crédito: el movimiento, su lado y el saldo corrido.</summary>
public sealed record MovimientoDelAuxiliar(FilaDelLibroDto Fila, decimal Debito, decimal Credito, decimal Saldo);

/// <summary>
/// El detalle del producto elegido en el estado de cuenta: cuotas pendientes, anticipadas o pagadas, extras, plan de pagos y movimientos
/// (feature 036, etapa 4: salió de la pantalla sin cambiar nada). Es una pieza de <see cref="EstadoDeLaVentanaEstadoDeCuenta"/>.
/// </summary>
public sealed class DetalleDelProductoElegido(
    EstadoDeLaVentanaEstadoDeCuenta ventana,
    CreditosClient creditos,
    CaptacionesClient captaciones,
    InformesDeCarteraClient informes,
    IntegracionContableDeCarteraClient contabilidad,
    PermisosDelUsuario permisos,
    DescargaDeArchivos descargas,
    IImpresionDeDocumentos impresion,
    INotificationService notification)
{
    private List<FilaDelLibroDto> _movimientosDeCredito = [];
    private List<LineaDeExtractoEnPantallaDto> _movimientosDeCuenta = [];
    private List<FilaDelLibroDto> _anticiposDelCredito = [];
    private List<CuotaDeCuentaDto> _cuotasDeCuenta = [];

    public EstadoDeCarga Carga { get; } = new();

    /// <summary>Feature 039: el comprobante contable de cada movimiento y su ventana.</summary>
    public ComprobantesDeLosMovimientos Comprobantes { get; } = new(ventana, contabilidad, permisos, notification);

    /// <summary>Lo que se está mirando; con «Ninguno» no hay detalle abierto.</summary>
    public VistaDelDetalle Ver { get; private set; } = VistaDelDetalle.Ninguno;

    public EstadoDeCuentaDto? CuotasDelCredito { get; private set; }
    public PlanDelCreditoDto? Plan { get; private set; }

    /// <summary>2026-12-03: el día en que empieza lo que se ve de la cuenta y su saldo a ese día (lo de antes).</summary>
    public (DateOnly Desde, decimal Saldo)? SaldoInicialDeCuenta { get; private set; }

    public DateOnly? Desde { get; set; }
    public DateOnly? Hasta { get; set; }
    public string? Rubro { get; set; }
    public string? Sentido { get; set; }
    public bool MovimientosTruncados { get; private set; }
    public bool CuotasDeCuentaTruncadas { get; private set; }

    /// <summary>Cuántos movimientos del crédito se leyeron, antes de filtrar.</summary>
    public int MovimientosLeidos => _movimientosDeCredito.Count;

    /// <summary>Las clases de movimiento de la cuenta que se pueden filtrar: las que trajo.</summary>
    public IEnumerable<string> ClasesDeLaCuenta => _movimientosDeCuenta.Select(m => m.Kind).Distinct().OrderBy(k => k);

    public string Titulo => Ver switch
    {
        VistaDelDetalle.Pendientes => "Cuotas pendientes",
        VistaDelDetalle.Anticipadas => ventana.Elegido is { EsCredito: false } ? "Cuotas pagadas" : "Cuotas anticipadas",
        VistaDelDetalle.Extras => "Cuotas extras",
        VistaDelDetalle.Plan => "Plan de pagos",
        VistaDelDetalle.Movimientos => "Movimientos",
        _ => "",
    };

    /// <summary>El popup se ajusta a lo que muestra: el auxiliar y el plan tienen más columnas que las cuotas pendientes.</summary>
    public string Ancho => Ver switch
    {
        VistaDelDetalle.Movimientos => "1080px",
        VistaDelDetalle.Plan or VistaDelDetalle.Extras => "1040px",
        _ => "860px",
    };

    public async Task AbrirAsync(VistaDelDetalle detalle)
    {
        if (ventana.Elegido is null) return;
        Ver = detalle;
        if (detalle == VistaDelDetalle.Movimientos) { Rubro = null; Sentido = null; }
        await CargarAsync();
    }

    public void Cerrar()
    {
        Ver = VistaDelDetalle.Ninguno;
        CuotasDelCredito = null;
        _cuotasDeCuenta = [];
        CuotasDeCuentaTruncadas = false;
        Plan = null;
        _movimientosDeCredito = [];
        _movimientosDeCuenta = [];
        SaldoInicialDeCuenta = null;
        _anticiposDelCredito = [];
        Comprobantes.Olvidar();
    }

    public async Task CargarAsync()
    {
        if (ventana.Elegido is not { } p) return;
        using var carga = Carga.Iniciar();
        switch (Ver)
        {
            case VistaDelDetalle.Pendientes or VistaDelDetalle.Anticipadas when p.EsCredito:
                var estado = await creditos.EstadoDeCuentaAsync(p.PublicId, ventana.Cuenta?.Fecha);
                if (!estado.IsSuccess) await notification.ErrorAsync(estado.ErrorMessage ?? "No se pudo leer el crédito.");
                CuotasDelCredito = estado.Value;
                if (Ver == VistaDelDetalle.Anticipadas) await CargarAnticiposAsync(p);
                break;
            case VistaDelDetalle.Pendientes or VistaDelDetalle.Anticipadas when EstadoDeLaVentanaEstadoDeCuenta.TieneCuotas(p):
                await CargarCuotasDeCuentaAsync(p);
                break;
            case VistaDelDetalle.Plan or VistaDelDetalle.Extras when p.EsCredito:
                var plan = await creditos.PlanAsync(p.PublicId);
                if (!plan.IsSuccess) await notification.ErrorAsync(plan.ErrorMessage ?? "No se pudo leer el plan.");
                Plan = plan.Value;
                break;
            case VistaDelDetalle.Movimientos:
                await CargarMovimientosSinIndicadorAsync(p);
                break;
        }
    }

    public async Task CargarMovimientosAsync()
    {
        if (ventana.Elegido is not { } p) return;
        using var carga = Carga.Iniciar();
        await CargarMovimientosSinIndicadorAsync(p);
    }

    // ------------------------------------------------------- 2026-11-26: cuándo y con qué recibo se anticipó cada cuota --

    /// <summary>Las filas del anticipo del crédito hasta la fecha del estado de cuenta: lo recibido, lo aplicado y lo liberado de cada cuota.</summary>
    private async Task CargarAnticiposAsync(ProductoDelEstadoDeCuentaDto p)
    {
        var filas = new List<FilaDelLibroDto>();
        for (var pagina = 1; filas.Count < MaximoDeMovimientos; pagina++)
        {
            var r = await creditos.LibroAsync(p.PublicId, hasta: ventana.Cuenta?.Fecha, concepto: "Advance", pagina: pagina, tamano: TamanoDePaginaDelLibro);
            if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron leer los anticipos del crédito."); break; }
            filas.AddRange(r.Value.Items);
            if (r.Value.Items.Count == 0 || filas.Count >= r.Value.TotalCount) break;
        }
        _anticiposDelCredito = filas;
    }

    /// <summary>
    /// Lo anticipado a la cuota (su anticipo propio, lo que queda), las fechas en que se recibió y sus recibos (sin los reversados). El anticipo general, sin
    /// cuota, no es de ninguna: va aparte, en «Anticipo o saldo a favor sin aplicar».
    /// </summary>
    public (decimal Saldo, string Fechas, string Recibos) AnticiposDeCuota(int numero)
    {
        var filas = _anticiposDelCredito.Where(f => f.Installment == numero).ToList();
        var recibidos = filas.Where(f => f.Kind == "AdvanceReceived" && f.Amount > 0m && f.ReversedBy is null).OrderBy(f => f.ValueDate).ToList();
        return (filas.Sum(f => f.Amount),
            string.Join(", ", recibidos.Select(f => TextosDeCreditos.Fecha(f.ValueDate)).Distinct()),
            string.Join(", ", recibidos.Select(f => f.ReceiptNumber).OfType<string>().Distinct()));
    }

    // ------------------------------------------------------------------ 2026-11-17: las cuotas de las cuentas --

    public const int MaximoDeCuotasDeCuenta = 1000;

    /// <summary>Las de la cuenta elegida: pendientes (sin pagar del todo) o pagadas, de la más antigua a la más nueva.</summary>
    public List<CuotaDeCuentaDto> CuotasDeCuentaVisibles =>
    [
        .. _cuotasDeCuenta.Where(q => q.AccountPublicId == ventana.Elegido?.PublicId)
            .Where(q => Ver == VistaDelDetalle.Anticipadas ? q.Status == "Paid" : q.Status is "Pending" or "PartiallyPaid" or "NotDeducted")
            .OrderBy(q => q.DueDate).ThenBy(q => q.Period, StringComparer.Ordinal),
    ];

    private async Task CargarCuotasDeCuentaAsync(ProductoDelEstadoDeCuentaDto p)
    {
        if (ventana.Persona is null) return;
        _cuotasDeCuenta = [];
        for (var pagina = 1; _cuotasDeCuenta.Count < MaximoDeCuotasDeCuenta; pagina++)
        {
            var r = await captaciones.CuotasDeCuentasAsync(ventana.Persona.PublicId, pagina: pagina, tamano: 200);
            if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron leer las cuotas de la cuenta."); return; }
            _cuotasDeCuenta.AddRange(r.Value.Items);
            if (r.Value.Items.Count < 200 || _cuotasDeCuenta.Count >= r.Value.TotalCount) return;
        }
        CuotasDeCuentaTruncadas = true;
    }

    public static string EstadoDeCuotaDeCuenta(string estado) => estado switch
    {
        "Pending" => "Pendiente",
        "PartiallyPaid" => "Pagada en parte",
        "Paid" => "Pagada",
        "NotDeducted" => "No descontada",
        "Cancelled" => "Anulada",
        _ => estado,
    };

    private const int TamanoDePaginaDelLibro = 100;
    private const int MaximoDeMovimientos = 3000;

    private async Task CargarMovimientosSinIndicadorAsync(ProductoDelEstadoDeCuentaDto p)
    {
        MovimientosTruncados = false;
        if (p.EsCredito)
        {
            var filas = new List<FilaDelLibroDto>();
            for (var pagina = 1; filas.Count < MaximoDeMovimientos; pagina++)
            {
                var r = await creditos.LibroAsync(p.PublicId, Desde, Hasta, string.IsNullOrEmpty(Rubro) ? null : Rubro, pagina, TamanoDePaginaDelLibro);
                if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron leer los movimientos."); break; }
                filas.AddRange(r.Value.Items);
                if (r.Value.Items.Count == 0 || filas.Count >= r.Value.TotalCount) break;
            }
            MovimientosTruncados = filas.Count >= MaximoDeMovimientos;
            _movimientosDeCredito = filas;
            await Comprobantes.CargarAsync(filas.Select(f => f.MessagePublicId).OfType<Guid>());
        }
        else
        {
            // 2026-12-03 (pedido del dueño): sin fechas, los últimos 12 meses hasta el corte (antes, desde la apertura: una cuenta de más de un año
            // superaba los 366 días del extracto en pantalla y el servidor lo rechazaba). El saldo inicial trae lo anterior.
            var hasta = Hasta ?? ventana.Cuenta?.Fecha ?? DateOnly.FromDateTime(DateTime.Today);
            var desde = Desde ?? MovimientosDeCuentaPorOmision.Desde(p.Fecha, hasta);
            if (hasta.DayNumber - desde.DayNumber > MovimientosDeCuentaPorOmision.DiasMaximos)
            {
                await notification.WarningAsync($"En pantalla se ven a lo sumo {MovimientosDeCuentaPorOmision.DiasMaximos} días de movimientos de una cuenta. Acorte las fechas o, para un período más largo, abra el producto (F9) y emita el extracto en «Documentos».");
                return;
            }
            SaldoInicialDeCuenta = null;
            var r = await captaciones.ExtractoEnPantallaAsync(p.PublicId, desde, hasta);
            if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron leer los movimientos de la cuenta."); _movimientosDeCuenta = []; return; }
            _movimientosDeCuenta = [.. r.Value.Lines];
            SaldoInicialDeCuenta = (r.Value.From, r.Value.OpeningBalance);
            await Comprobantes.CargarAsync(_movimientosDeCuenta.SelectMany(l => l.Messages ?? []));
        }
    }

    /// <summary>Los rubros (conceptos) del crédito que se pueden filtrar en el auxiliar.</summary>
    public static readonly string[] RubrosDeCredito =
        ["Principal", "CurrentInterest", "DefaultInterest", "CurrentInterestInSuspense", "DefaultInterestInSuspense", "Insurance", "Administration", "CollectionFee", "OtherCharge", "Advance", "CreditBalance"];

    /// <summary>
    /// El auxiliar del crédito: en los conceptos que debe la persona un valor positivo es débito (aumenta la deuda) y uno negativo crédito; en el
    /// anticipo y el saldo a favor el positivo es lo que Cartera le debe, así que va al revés. El saldo corre sobre lo filtrado, en orden de fecha.
    /// </summary>
    public List<MovimientoDelAuxiliar> MovimientosDeCredito
    {
        get
        {
            var saldo = 0m;
            var lista = new List<MovimientoDelAuxiliar>();
            foreach (var f in _movimientosDeCredito.OrderBy(f => f.ValueDate).ThenBy(f => f.RegisteredAt))
            {
                var aFavor = f.Concept is "Advance" or "CreditBalance";
                var efecto = aFavor ? -f.Amount : f.Amount;
                var debito = efecto > 0 ? efecto : 0m;
                var credito = efecto < 0 ? -efecto : 0m;
                if (Sentido == "D" && debito == 0m) continue;
                if (Sentido == "C" && credito == 0m) continue;
                saldo += efecto;
                lista.Add(new MovimientoDelAuxiliar(f, debito, credito, saldo));
            }
            return lista;
        }
    }

    public List<LineaDeExtractoEnPantallaDto> MovimientosDeCuenta => _movimientosDeCuenta
        .Where(l => string.IsNullOrEmpty(Rubro) || l.Kind == Rubro)
        .Where(l => Sentido switch { "D" => l.Amount < 0, "C" => l.Amount > 0, _ => true })
        .ToList();

    public static string ClaseDeMovimientoDeCuenta(string clase) => clase switch
    {
        "InterestAccrued" => "Interés causado del mes",
        "Deposit" => "Consignación",
        "Withdrawal" => "Retiro",
        "Transfer" => "Traslado",
        "Reversal" => "Reverso",
        "InterestSettlement" => "Liquidación de intereses",
        "Charge" => "Cargo",
        "Cancellation" => "Cancelación",
        "TermDepositConstitution" => "Constitución del CDAT",
        "TermDepositInterestPayment" => "Pago de intereses del CDAT",
        "TermDepositRedemption" => "Redención del CDAT",
        "GarnishmentConsignment" => "Consignación por embargo",
        _ => clase,
    };

    public async Task ExportarMovimientosAsync()
    {
        if (ventana.Elegido is not { EsCredito: true } p) return;
        using var carga = Carga.Iniciar();
        var partes = new List<string> { $"loan={p.PublicId}" };
        // Sin «from» el informe trae sólo el mes en curso: sin fechas en pantalla se pide desde el primer movimiento que se ve (feature 039).
        var fechas = _movimientosDeCredito.Select(m => m.ValueDate).ToList();
        if (Desde ?? (fechas.Count > 0 ? fechas.Min() : null) is { } d) partes.Add($"from={d:yyyy-MM-dd}");
        if (Hasta ?? (fechas.Count > 0 ? fechas.Max() : null) is { } h) partes.Add($"to={h:yyyy-MM-dd}");
        var r = await informes.DescargarAsync("transactions", string.Join('&', partes), "xlsx");
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron exportar los movimientos."); return; }
        await descargas.GuardarAsync(r.Value.Nombre, r.Value.TipoContenido, r.Value.Contenido);
    }

    public async Task ImprimirAsync()
    {
        if (ventana.Cuenta is not { } e || ventana.Elegido is not { } p) return;
        if (!await impresion.ImprimirAsync(ImpresosDelEstadoDeCuenta.Detalle(e, p, this, ventana.Decimales), $"{Titulo} {p.Numero}"))
            await notification.WarningAsync("No se pudo abrir la impresión en este equipo.");
    }
}
