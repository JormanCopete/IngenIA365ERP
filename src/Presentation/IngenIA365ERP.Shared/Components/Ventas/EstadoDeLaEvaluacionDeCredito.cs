using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Pagos;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Components.Ventas;

/// <summary>
/// La lógica de la evaluación de un pago a crédito: cuándo se evalúa, lo que propone al pago y la evidencia que la mora pide. Feature 036 (T446): la usan la
/// versión de hoy (<c>EvaluacionDeCredito</c>) y la del kit (<c>EvaluacionDelCredito</c>), que sólo dibujan.
/// </summary>
public sealed class EstadoDeLaEvaluacionDeCredito(VentasClient ventas, INotificationService notification, Func<Task> alCambiar)
{
    public PagoMultiple Pago { get; private set; } = default!;
    private Guid? Cliente { get; set; }
    private Guid? PuntoDeVenta { get; set; }
    private Guid? TipoDeDocumento { get; set; }
    private DateOnly? Fecha { get; set; }

    // Los estados de Cartera (EstadosCrediticios) y el origen «sin respuesta» (CreditOrigin.LendingNoResponse) como llegan de la API.
    private const string EstadoBloqueado = "Blocked";
    public const string EstadoEnMora = "InArrears";
    public const int OrigenSinRespuesta = 2;

    private readonly EstadoDeCarga _evaluando = new(), _pidiendo = new();

    public bool Trabajando => _evaluando.Activa || _pidiendo.Activa;

    public bool Pidiendo => _pidiendo.Activa;

    private ClaveDeOperacion _clavePedido = new();
    public EvaluacionDeCreditoDto? Evaluacion { get; private set; }
    private (Guid? Cliente, decimal Monto, string? Linea, DateOnly? Fecha)? _evaluado;

    /// <summary>La solicitud de aprobación pedida y lo que cubre: si cambia el cliente, el valor, la línea o la fecha, ya no vale.</summary>
    public AprobacionDeMoraDto? Solicitud { get; private set; }
    private (Guid? Cliente, decimal Monto, string? Linea, DateOnly? Fecha)? _aprobadoPara;

    /// <summary>Lo que da la pantalla en cada dibujo; si cambió algo que la evaluación mira, se evalúa otra vez.</summary>
    public async Task TomarAsync(PagoMultiple pago, Guid? cliente, Guid? puntoDeVenta, Guid? tipoDeDocumento, DateOnly? fecha)
    {
        (Pago, Cliente, PuntoDeVenta, TipoDeDocumento, Fecha) = (pago, cliente, puntoDeVenta, tipoDeDocumento, fecha);
        // Otro cliente, otro valor, otra línea u otra fecha: otra evaluación; la anterior ya no dice nada.
        if (!Pago.Medio.EsCredito || _evaluado == Clave()) return;
        await EvaluarAsync();
    }

    private (Guid? Cliente, decimal Monto, string? Linea, DateOnly? Fecha) Clave() => (Cliente, Pago.Monto, Pago.Linea, Fecha);

    public async Task EvaluarAsync()
    {
        _evaluado = Clave();
        if (Cliente is not { } cliente || Pago.Monto <= 0m) { Evaluacion = null; return; }
        using var evaluando = _evaluando.Iniciar();
        var r = await ventas.EvaluarCreditoAsync(new EvaluacionDeCreditoRequest(cliente, Pago.Medio.PublicId, Pago.Monto, Fecha, PuntoDeVenta, TipoDeDocumento,
            string.IsNullOrWhiteSpace(Pago.Linea) ? null : Pago.Linea));
        if (!r.IsSuccess || r.Value is null) { Evaluacion = null; return; }
        var ev = r.Value;
        Evaluacion = ev;
        Pago.Cuotas ??= ev.CreditDefaults.DefaultInstallments ?? 1;
        Pago.PlazoDias ??= ev.CreditDefaults.TermDays;
        Pago.PeriodicidadDias ??= ev.CreditDefaults.PeriodicityDays;
        // 2026-11-13: la fecha del primer pago se pide; se propone a una periodicidad de la venta (con una cuota, al plazo propuesto del medio),
        // la misma propuesta del servidor, para que quien vende la vea y la cambie si quiere.
        if (Pago.PrimerVencimiento is null && (Pago.Cuotas == 1 ? Pago.PlazoDias ?? Pago.PeriodicidadDias : Pago.PeriodicidadDias) is > 0 and { } dias)
            Pago.PrimerVencimiento = (Fecha ?? DateOnly.FromDateTime(DateTime.Today)).AddDays(dias);
        Pago.Linea ??= ev.Lending?.EvaluatedLineCode ?? ev.CreditDefaults.SuggestedLineCode;
        // IC: con las líneas de Cartera, la del pago tiene que ser una de ellas.
        if (ev.Lending is { Lines.Count: > 0 } cartera && !cartera.Lines.Any(l => string.Equals(l.Code, Pago.Linea, StringComparison.OrdinalIgnoreCase)))
            Pago.Linea = cartera.Lines[0].Code;
        // Con mora, la tolerancia y la política son de la línea: si quedó otra línea que la evaluada, se evalúa con ella.
        if (ev.Lending is { DaysPastDue: > 0 } conMora && !string.Equals(Pago.Linea, conMora.EvaluatedLineCode, StringComparison.OrdinalIgnoreCase))
        {
            await EvaluarAsync();
            return;
        }
        AjustarEvidenciaDeMora(ev.Lending);
        _evaluado = Clave();
        await alCambiar();
    }

    /// <summary>
    /// Lo que la mora exige hoy manda sobre lo que el pago trae: sin mora (o bloqueada) no viaja evidencia; la confirmación de menos días de los que
    /// hay se pierde; y la aprobación sólo vale para el cliente, el valor, la línea y la fecha que se aprobaron.
    /// </summary>
    private void AjustarEvidenciaDeMora(EstadoEnCarteraDto? cartera)
    {
        var accion = cartera?.ArrearsAction ?? AccionesDeMora.Ninguna;
        if (accion != AccionesDeMora.Confirmar || cartera is null || Pago.MoraConfirmada is { } c && c < DiasDeMora(cartera)) Pago.MoraConfirmada = null;
        if (accion != AccionesDeMora.Aprobar || _aprobadoPara != Clave())
        {
            Pago.AprobacionDeMora = null;
            Solicitud = null;
            _aprobadoPara = null;
        }
    }

    public static int DiasDeMora(EstadoEnCarteraDto cartera) => cartera.DaysPastDue ?? 0;

    public bool MoraConfirmada(EstadoEnCarteraDto cartera) => Pago.MoraConfirmada is { } c && c >= DiasDeMora(cartera);

    /// <summary>Bloqueada de verdad: un tope duro, la política «Bloquear» o el bloqueo automático por días; no lo que falta confirmar o aprobar.</summary>
    public static bool Bloqueada(EstadoEnCarteraDto cartera) =>
        cartera.Status == EstadoBloqueado || cartera.ArrearsAction == AccionesDeMora.Bloqueada
        || !cartera.AllowsSale && cartera.ArrearsAction == AccionesDeMora.Ninguna;

    /// <summary>¿Ya está lo que la mora pide (nada, la confirmación o la aprobación)?</summary>
    public bool MoraResuelta(EstadoEnCarteraDto cartera) => cartera.ArrearsAction switch
    {
        AccionesDeMora.Confirmar => MoraConfirmada(cartera),
        AccionesDeMora.Aprobar => Pago.AprobacionDeMora is not null,
        _ => true,
    };

    public Task ConfirmarMoraAsync(EstadoEnCarteraDto cartera, bool confirmada)
    {
        Pago.MoraConfirmada = confirmada ? DiasDeMora(cartera) : null;
        return alCambiar();
    }

    public async Task PedirAprobacionAsync()
    {
        if (Cliente is not { } cliente) return;
        using var pidiendo = _pidiendo.Iniciar();
        var r = await ventas.PedirAprobacionDeMoraAsync(new AprobacionDeMoraRequest(cliente, Pago.Medio.PublicId, Pago.Monto, Fecha,
            string.IsNullOrWhiteSpace(Pago.Linea) ? null : Pago.Linea, PuntoDeVenta, TipoDeDocumento), _clavePedido);
        _clavePedido = new ClaveDeOperacion();
        if (!r.IsSuccess || r.Value is null)
        {
            await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo pedir la aprobación del supervisor.");
            await EvaluarAsync();
            return;
        }
        Solicitud = r.Value;
        _aprobadoPara = Clave();
        if (r.Value.Status == "Approved") await AprobadaAsync(r.Value.ApprovalRequestPublicId);
    }

    public Task AprobadaAsync(Guid solicitud)
    {
        Pago.AprobacionDeMora = solicitud;
        _aprobadoPara = Clave();
        return alCambiar();
    }

    public Task CanceladaAsync()
    {
        Solicitud = null;
        _aprobadoPara = null;
        Pago.AprobacionDeMora = null;
        return alCambiar();
    }

    public async Task CambiarLineaAsync(string? linea)
    {
        Pago.Linea = linea;
        await alCambiar();
        // La tolerancia y la política de la mora son por línea: otra línea, otra evaluación.
        await EvaluarAsync();
    }

    /// <summary>IC (US6-3, pago mixto): baja el crédito al cupo; la diferencia queda en «Falta» para otro medio.</summary>
    public async Task FinanciarSoloElCupoAsync(decimal cupo)
    {
        Pago.Monto = cupo;
        await alCambiar();
        await EvaluarAsync();
    }
}
