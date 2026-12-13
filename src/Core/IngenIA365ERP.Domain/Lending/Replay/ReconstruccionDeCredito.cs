using System.Collections.Concurrent;
using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Common.Calendar;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Accrual;
using IngenIA365ERP.Domain.Lending.DayCount;
using IngenIA365ERP.Domain.Lending.Delinquency;
using IngenIA365ERP.Domain.Lending.Payments;
using IngenIA365ERP.Domain.Lending.Rates;
using IngenIA365ERP.Domain.Lending.Schedules;

namespace IngenIA365ERP.Domain.Lending.Replay;

/// <summary>
/// Cómo interpreta la reconstrucción una clase de operación (US4, T0488): el punto de extensión por <see cref="LoanOperationKind"/>.
/// US4 trae <c>Disbursement</c>, <c>OpeningBalance</c> y <c>RateReset</c> (<c>DisbursementReversal</c> se resuelve antes: la pareja
/// reversada no entra); US5 (T0535) suma <c>Payment</c>, <c>ProvisionalCollection</c> y <c>CreditBalanceResolution</c> con
/// <c>AplicadorDePagos</c> (<c>PaymentReversal</c> también se resuelve antes: el pago reversado no entra), y US6 (T0566) <c>CommercialAdjustment</c>
/// (<see cref="InterpreteDeAjusteComercial"/>).
/// </summary>
public interface IInterpreteDeOperacion
{
    /// <summary>Aplica la operación al crédito, que ya está al día hasta su fecha valor.</summary>
    void Aplicar(ContextoDeReconstruccion contexto, EntradaDeOperacion operacion);
}

/// <summary>
/// El crédito mientras se reconstruye, tal como lo ve un intérprete de operaciones: su plan, la corriente vigente, los saldos que no
/// salen de la causación (los iniciales y, desde US5, los pagos) y las filas de los hechos.
/// </summary>
public sealed class ContextoDeReconstruccion
{
    private readonly List<MovimientoDeLibro> _filas = [];
    private readonly Dictionary<(LoanConcept, int?), decimal> _saldos = [];

    internal ContextoDeReconstruccion(EntradaDeReconstruccion entrada, DateOnly origen)
    {
        Entrada = entrada;
        Origen = origen;
        TasaCorrienteEA = entrada.Condiciones.TasaEfectivaAnual;
        TasaCorrienteMensual = entrada.Condiciones.TasaMensual;
        Reestructuraciones = entrada.Condiciones.Reestructuraciones;
    }

    public EntradaDeReconstruccion Entrada { get; }

    public CondicionesDeCredito Condiciones => Entrada.Condiciones;

    /// <summary>La fecha valor del primer desembolso o el corte.</summary>
    public DateOnly Origen { get; }

    public PlanDePagos? Plan { get; private set; }

    /// <summary>La corriente pactada o reajustada (EA), antes de topar.</summary>
    public decimal TasaCorrienteEA { get; private set; }

    /// <summary>2026-11-24 (feature 025, HU2): la corriente en mensual vencida, si se pactó así (nula = en E.A.). (nuevo)</summary>
    public decimal? TasaCorrienteMensual { get; private set; }

    /// <summary>2026-11-24 (feature 025, HU2): la corriente con su base.</summary>
    public TasaPactada TasaCorriente => TasaPactada.De(TasaCorrienteEA, TasaCorrienteMensual);

    /// <summary>
    /// K3 (T0874): las reestructuraciones que rigen desde el día siguiente al último hecho aplicado. Parte de las de las condiciones (las del
    /// origen: lo migrado o lo heredado de la novación) y cada novedad aplicada la cambia desde su fecha valor (T30: más de una suspende).
    /// </summary>
    public int Reestructuraciones { get; private set; }

    /// <summary>Cambió algo que mueve los cortes o los saldos vencidos: la corrida recalcula lo suyo.</summary>
    internal int Version { get; private set; }

    internal IReadOnlyList<MovimientoDeLibro> Filas => _filas;

    internal IReadOnlyDictionary<(LoanConcept, int?), decimal> SaldosFueraDeCausacion => _saldos;

    /// <summary>
    /// 2026-11-29 (pedido del dueño): el último día cuyo interés corriente ya pagó el deudor en el sistema anterior (los ciclos pagados al corte): hasta
    /// ese día, inclusive, el crédito no causa corriente. Nulo, como siempre.
    /// </summary>
    public DateOnly? CorrientePagadaHasta { get; private set; }

    /// <summary>2026-11-29: el interés corriente ya está pagado hasta <paramref name="dia"/> (lo fija <c>InterpreteDeCiclosPagadosAlCorte</c>).</summary>
    public void PagarCorrienteHasta(DateOnly dia)
    {
        CorrientePagadaHasta = dia;
        Version++;
    }

    public void CambiarPlan(PlanDePagos plan)
    {
        Plan = plan ?? throw new ArgumentNullException(nameof(plan));
        Version++;
    }

    public void CambiarTasa(decimal efectivaAnual)
    {
        TasaCorrienteEA = efectivaAnual;
        TasaCorrienteMensual = null;
        Version++;
    }

    /// <summary>2026-11-24 (feature 025, HU2): la corriente nueva con su base (en MV, la E.A. guardada es la derivada a seis decimales). (nuevo)</summary>
    public void CambiarTasa(TasaPactada tasa)
    {
        TasaCorrienteEA = tasa.EsMensual ? EquivalenciaDeTasas.EfectivaInformativaDeMensual(tasa.Valor) : tasa.Valor;
        TasaCorrienteMensual = tasa.MensualPactada;
        Version++;
    }

    /// <summary>K3: el conteo de reestructuraciones que deja una novedad aplicada.</summary>
    public void CambiarReestructuraciones(int conteo)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(conteo);
        Reestructuraciones = conteo;
        Version++;
    }

    /// <summary>
    /// K3 (T0874): el día desde el cual el crédito ya no existe para la causación —el anterior de una novación o refinanciación, que trasladó todo
    /// al enlazado—. Desde el día siguiente no causa interés, mora ni seguro.
    /// </summary>
    public DateOnly? ExtinguidoDesde { get; private set; }

    /// <summary>K3: el crédito trasladó todo lo que debía a otro con fecha valor <paramref name="fecha"/>; deja de causar desde el día siguiente.</summary>
    public void Extinguir(DateOnly fecha)
    {
        ExtinguidoDesde = fecha;
        Version++;
    }

    private readonly Dictionary<int, DateOnly> _congeladas = [];

    /// <summary>
    /// 2026-11-27 (feature 028, R4, T060): las cuotas que dejó una cancelación salvo la cuota causada, con la fecha valor del pago: desde el día siguiente su
    /// capital no causa interés corriente mientras la cuota no esté vencida (ya lleva el del período completo, D13-A). Vencida e impaga, causa mora como
    /// cualquiera. (nuevo)
    /// </summary>
    public IReadOnlyDictionary<int, DateOnly> CuotasCongeladas => _congeladas;

    /// <summary>2026-11-27 (feature 028, R4, T060): congela la cuota <paramref name="cuota"/> desde el día siguiente a <paramref name="fecha"/>. (nuevo)</summary>
    public void Congelar(int cuota, DateOnly fecha)
    {
        _congeladas[cuota] = fecha;
        Version++;
    }

    /// <summary>2026-11-27 (feature 028, R4, T060): ¿la cuota está congelada el día <paramref name="dia"/>? (nuevo)</summary>
    public bool Congelada(int cuota, DateOnly dia) => _congeladas.TryGetValue(cuota, out var desde) && dia > desde;

    /// <summary>Un hecho del libro (desembolso, saldo inicial; desde US5, pagos y reversos).</summary>
    public void AgregarFila(MovimientoDeLibro fila) => _filas.Add(fila ?? throw new ArgumentNullException(nameof(fila)));

    /// <summary>
    /// Mueve un saldo que no sale de la causación: un saldo inicial por concepto o, desde US5, lo que aplica un pago. En
    /// <see cref="LoanConcept.Principal"/> por cuota mueve el capital pendiente de esa cuota.
    /// </summary>
    public void SumarSaldo(LoanConcept concepto, int? cuota, decimal monto)
    {
        _saldos[(concepto, cuota)] = _saldos.GetValueOrDefault((concepto, cuota)) + monto;
        Version++;
    }

    /// <summary>El saldo fuera de la causación de un concepto en una cuota.</summary>
    public decimal SaldoFueraDeCausacion(LoanConcept concepto, int? cuota) => _saldos.GetValueOrDefault((concepto, cuota));

    /// <summary>El capital pendiente de una cuota: el del plan más lo movido a mano (pagos de US5).</summary>
    public decimal CapitalPendiente(CuotaDelPlan cuota) => cuota.Capital + SaldoFueraDeCausacion(LoanConcept.Principal, cuota.Numero);

    // ------------------------------------------------------------------------------------------------ US5 (T0535)

    private readonly Dictionary<string, DistribucionDePago> _pagos = new(StringComparer.Ordinal);
    private readonly List<AplicacionDeAnticipo> _anticipos = [];

    internal Func<DateOnly, EstadoDelCredito>? Instantaneador { get; set; }

    internal IReadOnlyDictionary<string, DistribucionDePago> Pagos => _pagos;

    internal IReadOnlyList<AplicacionDeAnticipo> Anticipos => _anticipos;

    /// <summary>
    /// 2026-11-16 (pedido del dueño): el orden de rubros de la empresa sellado en el último pago o abono aplicado que lo trae (<see cref="SellarRubros"/>);
    /// nulo si ninguno lo trae todavía (pagos anteriores al parámetro o una línea con prelación propia). (nuevo)
    /// </summary>
    public OrdenDeRubros? RubrosSellados { get; private set; }

    /// <summary>2026-11-16: el pago o abono que se acaba de aplicar selló este orden de rubros. (nuevo)</summary>
    public void SellarRubros(OrdenDeRubros? rubros)
    {
        if (rubros is not null) RubrosSellados = rubros;
    }

    /// <summary>
    /// 2026-11-16 (pedido del dueño): la prelación con que se reparte un pago o un abono que selló <paramref name="rubros"/>: la de la línea con ese orden;
    /// sin él, la de la línea, la de siempre. (nuevo)
    /// </summary>
    public Prelacion PrelacionCon(OrdenDeRubros? rubros) => rubros is null ? Condiciones.Prelacion : Condiciones.Prelacion.ConRubros(rubros);

    /// <summary>
    /// 2026-11-16 (pedido del dueño): la prelación con que el anticipo cubre una cuota el día de su vencimiento: la de la línea con el último orden de
    /// rubros sellado por un pago ya aplicado (<see cref="RubrosSellados"/>). El anticipo no es una operación y no tiene decisión propia: toma el orden
    /// del último pago que lo sabía, así un anticipo que se consume antes de cualquier pago con el orden sellado se aplica como siempre y la
    /// reconstrucción da siempre lo mismo. (nuevo)
    /// </summary>
    public Prelacion PrelacionDelAnticipo => PrelacionCon(RubrosSellados);

    /// <summary>
    /// El estado del crédito a <paramref name="fecha"/> tal como va la reconstrucción (la fecha valor de la operación que se aplica): con lo
    /// causado hasta ese día y las operaciones anteriores; sin libro ni explicación. Es lo que recibe <see cref="AplicadorDePagos"/>, igual
    /// que al simular sobre una reconstrucción a la fecha valor (FR-072).
    /// </summary>
    public EstadoDelCredito Instantanea(DateOnly fecha) =>
        (Instantaneador ?? throw new InvalidOperationException("El contexto no está en una reconstrucción."))(fecha);

    /// <summary>
    /// Regenera el plan por un hecho con fecha valor (tramo, reajuste, abono), consolidando antes en el cambio de capital lo que los pagos
    /// movieron en las cuotas que vencen después (US5): el plan nuevo cuadra con el capital pendiente y esos ajustes quedan en cero.
    /// </summary>
    public void RegenerarPlan(EntradaDeRegeneracion regeneracion)
    {
        ArgumentNullException.ThrowIfNull(regeneracion);
        var plan = Plan ?? throw new InvalidOperationException("No hay plan que regenerar.");
        var ajustes = plan.Cuotas.Where(c => SaldoFueraDeCausacion(LoanConcept.Principal, c.Numero) != 0m)
            .ToDictionary(c => c.Numero, c => SaldoFueraDeCausacion(LoanConcept.Principal, c.Numero));
        var nuevo = GeneradorDePlan.Regenerar(plan, regeneracion, ajustes);
        ConsolidarCapitalDesde(plan, regeneracion.Fecha);
        CambiarPlan(nuevo);
    }

    /// <summary>
    /// Asienta la distribución de un pago (o de un saldo aplicado como abono) en el crédito: baja cada concepto que cubre (en un castigado,
    /// filas <c>Recovery</c>), usa el anticipo de una cancelación, recibe el anticipo y el saldo a favor, y cambia el plan si el abono lo
    /// regeneró. El excedente no entra (D5). 2026-11-16: una cancelación con la cuota completa causa primero, en la fecha valor, el interés de la cuota
    /// en curso que faltaba (<see cref="DistribucionDePago.InteresPorCausar"/>, filas <see cref="LoanTransactionKind.UnaccruedInstallmentInterest"/>):
    /// las líneas ya lo cubren y el crédito queda en cero.
    /// 2026-11-27 (feature 028, R4, T060): la cancelación salvo la cuota causada causa también en la fecha valor el interés del período que le faltaba a la
    /// cuota que deja (<see cref="DistribucionDePago.InteresDeLaCuotaDejada"/>, filas <see cref="LoanTransactionKind.UnaccruedInstallmentInterest"/>), que
    /// queda debiéndose; corta el plan después de ella sin tocarla y la congela (<see cref="Congelar"/>).
    /// </summary>
    public void AsentarPago(EntradaDeOperacion operacion, DistribucionDePago distribucion)
    {
        ArgumentNullException.ThrowIfNull(operacion);
        ArgumentNullException.ThrowIfNull(distribucion);
        var v = operacion.FechaValor;
        foreach (var i in distribucion.InteresPorCausar)
            Mover(v, LoanTransactionKind.UnaccruedInstallmentInterest, i.Concepto, i.Cuota, i.Monto, operacion.Id);
        foreach (var i in distribucion.InteresDeLaCuotaDejada)
            Mover(v, LoanTransactionKind.UnaccruedInstallmentInterest, i.Concepto, i.Cuota, i.Monto, operacion.Id);
        // 2026-11-24 (feature 025, fase 5, D3): por período calendario, la cancelación devuelve el interés causado de las cuotas cuyo tramo no ha empezado
        // (RecognitionRelease de la operación que canceló, el mecanismo de devolución de la 024): no se cobra y el crédito queda en cero.
        foreach (var i in distribucion.InteresNoCobrado)
            Mover(v, LoanTransactionKind.RecognitionRelease, i.Concepto, i.Cuota, -i.Monto, operacion.Id);
        var clase = Condiciones.CastigoDesde is { } castigo && castigo <= v ? LoanTransactionKind.Recovery : LoanTransactionKind.PaymentAllocation;
        foreach (var u in distribucion.AnticipoUsado) Mover(v, LoanTransactionKind.AdvanceApplied, LoanConcept.Advance, u.Cuota, -u.Monto, operacion.Id);
        foreach (var l in distribucion.Lineas)
        {
            if (l.Concepto == LoanConcept.Principal && l.Cuota is null)
                AgregarFila(new MovimientoDeLibro(v, clase, LoanConcept.Principal, null, -l.Monto) { OperacionId = operacion.Id });
            else
                Mover(v, clase, l.Concepto, l.Cuota, -l.Monto, operacion.Id);
        }
        if (distribucion.Anticipo > 0m)
            Mover(v, LoanTransactionKind.AdvanceReceived, LoanConcept.Advance, distribucion.CuotaDelAnticipo, distribucion.Anticipo, operacion.Id);
        if (distribucion.SaldoAFavor > 0m)
            Mover(v, LoanTransactionKind.CreditBalanceRecognized, LoanConcept.CreditBalance, null, distribucion.SaldoAFavor, operacion.Id);
        if (distribucion.CuotaDejada is { } dejada)
        {
            // 2026-11-27 (feature 028, R4): la cuota dejada conserva su capital pendiente (lo movido en ella por pagos anteriores sigue); sólo las cuotas que
            // salen del plan, ya pagadas a capital, quedan sin lo movido.
            if (distribucion.PlanNuevo is { } cortado)
            {
                RetirarDelPlan(Plan!, cortado);
                CambiarPlan(cortado);
            }
            Congelar(dejada, v);
        }
        else if (distribucion.PlanNuevo is { } plan)
        {
            ConsolidarCapitalDesde(Plan!, v);
            CambiarPlan(plan);
        }
        _pagos[operacion.Id] = distribucion;
    }

    /// <summary>2026-11-27 (feature 028, R4): deja en cero lo movido en el capital de las cuotas del plan anterior que el nuevo ya no tiene. (nuevo)</summary>
    private void RetirarDelPlan(PlanDePagos anterior, PlanDePagos nuevo)
    {
        var quedan = nuevo.Cuotas.Select(c => c.Numero).ToHashSet();
        foreach (var c in anterior.Cuotas.Where(c => !quedan.Contains(c.Numero)))
        {
            var ajuste = SaldoFueraDeCausacion(LoanConcept.Principal, c.Numero);
            if (ajuste != 0m) SumarSaldo(LoanConcept.Principal, c.Numero, -ajuste);
        }
    }

    /// <summary>Asienta el anticipo aplicado a una cuota en su vencimiento (FR-074, D6): filas <c>AdvanceApplied</c>, sin operación (M10).</summary>
    internal void AsentarAnticipo(AplicacionDeAnticipo aplicacion)
    {
        foreach (var u in aplicacion.Usado) Mover(aplicacion.Fecha, LoanTransactionKind.AdvanceApplied, LoanConcept.Advance, u.Cuota, -u.Monto, null);
        foreach (var l in aplicacion.Lineas) Mover(aplicacion.Fecha, LoanTransactionKind.AdvanceApplied, l.Concepto, l.Cuota, -l.Monto, null);
        if (aplicacion.Liberado > 0m)
        {
            Mover(aplicacion.Fecha, LoanTransactionKind.AdvanceApplied, LoanConcept.Advance, aplicacion.Cuota, -aplicacion.Liberado, null);
            Mover(aplicacion.Fecha, LoanTransactionKind.AdvanceReceived, LoanConcept.Advance, null, aplicacion.Liberado, null);
        }
        _anticipos.Add(aplicacion);
    }

    /// <summary>Mueve un saldo fuera de la causación y deja su fila en el libro.</summary>
    public void Mover(DateOnly dia, LoanTransactionKind clase, LoanConcept concepto, int? cuota, decimal monto, string? operacion)
    {
        if (monto == 0m) return;
        SumarSaldo(concepto, cuota, monto);
        AgregarFila(new MovimientoDeLibro(dia, clase, concepto, cuota, monto) { OperacionId = operacion });
    }

    /// <summary>Deja en cero lo que los pagos movieron en el capital de las cuotas que vencen después de la fecha (ya está en el plan nuevo).</summary>
    private void ConsolidarCapitalDesde(PlanDePagos plan, DateOnly fecha)
    {
        foreach (var c in plan.Cuotas.Where(c => c.Vencimiento > fecha))
        {
            var ajuste = SaldoFueraDeCausacion(LoanConcept.Principal, c.Numero);
            if (ajuste != 0m) SumarSaldo(LoanConcept.Principal, c.Numero, -ajuste);
        }
    }
}

/// <summary>
/// La <b>reconstrucción</b> de un crédito a la fecha D con la información hasta R (feature 013, US4, T0488; T24, T25, T30, R32, M3;
/// FR-007, FR-011, FR-062–FR-070): la única fuente de saldos, cuotas, mora y suspensión.
/// <list type="number">
/// <item>Entran las operaciones registradas hasta R, sin las reversadas por un reverso registrado hasta R (ni el reverso), con fecha
/// valor hasta D, en orden (fecha valor, <c>Sequence</c>); la usura se lee bitemporal a R (<see cref="VigenciaBitemporal"/>).</item>
/// <item>Parte del plan pactado (primer desembolso) o migrado (<c>OpeningBalance</c>); cada tramo y cada reajuste lo regeneran
/// (<see cref="GeneradorDePlan.Regenerar"/>).</item>
/// <item>Avanza <b>por segmentos entre eventos</b> —vencimientos, fechas exigibles, operaciones, cambios de usura, umbral y tolerancia,
/// cruces del umbral, fin de cada período de gracia, insolvencia, castigo— y en cada corte fija las ventanas de causación
/// (<see cref="RegistroDeVentanas"/>); el costo es por evento, no por día. Un hecho con fecha valor v rige desde el día v + 1.</item>
/// <item>Devuelve <see cref="EstadoDelCredito"/>: los saldos son el redondeo de los acumulados a D; el libro teórico, día a día desde
/// <c>libroDesde</c> (U(A(d)) − U(A(d−1))) más los hechos de las operaciones.</item>
/// </list>
/// Una D futura se proyecta sin pagos con la última usura conocida y dice hasta cuándo vale (D11). Las reglas son las de la
/// <c>RulesVersion</c> sellada (<see cref="VersionesDeReglas.Para"/>). Pura: sin IO ni reloj. (nuevo)
///
/// <para>
/// US5 (T0535; D4, D6, D8, FR-065, FR-074, FR-080, FR-081, T30): cada pago se <b>redistribuye</b> desde su decisión (modalidad, valor, fecha
/// valor, elección) con <see cref="AplicadorDePagos"/> sobre el estado a su fecha valor, en orden de fecha valor y registro: un pago fechado
/// atrás o un reverso (que saca al pago reversado, como si no hubiera existido) redistribuyen los posteriores. El anticipo y el saldo a favor
/// son pasivos del crédito; el día que vence cada cuota, antes de las operaciones de ese día, el anticipo la cubre con la prelación (parcial si
/// no alcanza, D6), así la altura de mora no cuenta las cubiertas. La causación se reanuda sola cuando la altura baja del umbral.
/// </para>
///
/// <para>
/// 2026-11-16 (pedido del dueño): una cancelación con la cuota completa sellada (<see cref="ContenidoDePago.CuotaCompleta"/>) cobra lo que la causación
/// todavía no había causado de la cuota en curso; cada estado sabe proyectarlo con las operaciones que ya conocía (<see cref="InteresPorCausar"/>), así
/// simular, aplicar y reconstruir —también tras un pago fechado atrás o un reverso— salen de la misma función, y el pago lo causa en su fecha valor
/// (<see cref="LoanTransactionKind.UnaccruedInstallmentInterest"/>) antes de sus líneas.
/// </para>
///
/// <para>
/// 2026-11-16 (pedido del dueño): un pago o un abono con el orden de rubros de la empresa sellado (<see cref="ContenidoDePago.Rubros"/>) se reparte con
/// él (<see cref="ContextoDeReconstruccion.PrelacionCon"/>); el anticipo que cubre una cuota al vencer usa el último sellado por un pago ya aplicado
/// (<see cref="ContextoDeReconstruccion.PrelacionDelAnticipo"/>). Lo que no lo trae se reparte con la prelación de la línea, como siempre: el parámetro
/// admite vigencias con fecha pasada, así que leerlo al reconstruir cambiaría pagos ya aplicados.
/// </para>
///
/// <para>
/// 2026-11-27 (feature 028, R4, T060): la cancelación salvo la cuota causada (<see cref="PaymentModality.PayoffExceptCurrentInstallment"/>) deja la cuota del
/// período tal como se envió: el pago le causa en su fecha valor el interés del período que le faltaba, corta el plan después de ella y la <b>congela</b>
/// (<see cref="ContextoDeReconstruccion.Congelar"/>): desde el día siguiente su capital no entra en la base de la corriente mientras no esté vencida; vencida
/// e impaga, causa mora como cualquiera. El reverso del pago lo saca de la reconstrucción y con él el corte y la congelación.
/// </para>
/// </summary>
public static class ReconstruccionDeCredito
{
    /// <summary>Una operación de una clase que la reconstrucción todavía no interpreta.</summary>
    public const string CodigoOperacionNoSoportada = "Lending.Replay.OperationKindNotSupported";

    /// <summary>El primer hecho del crédito no es un desembolso ni un saldo inicial, o un tramo no cuadra con el plan.</summary>
    public const string CodigoOrigenInvalido = "Lending.Replay.InvalidOrigin";

    /// <summary>Se pidió resolver más saldo a favor (o anticipo) del que hay (US5, §3.9).</summary>
    public const string CodigoSaldoInsuficiente = "Lending.CreditBalance.Insufficient";

    private static readonly IReadOnlyDictionary<LoanOperationKind, IInterpreteDeOperacion> Propios = new Dictionary<LoanOperationKind, IInterpreteDeOperacion>
    {
        [LoanOperationKind.Disbursement] = new InterpreteDeDesembolso(),
        [LoanOperationKind.OpeningBalance] = new InterpreteDeSaldoInicial(),
        [LoanOperationKind.RateReset] = new InterpreteDeReajuste(),
        [LoanOperationKind.Payment] = new InterpreteDePago(),
        [LoanOperationKind.ProvisionalCollection] = new InterpreteDePago(),
        [LoanOperationKind.CreditBalanceResolution] = new InterpreteDeResolucion(),
        // US6 (T0566): los ajustes de una venta a crédito de Comercial (FR-054).
        [LoanOperationKind.CommercialAdjustment] = new InterpreteDeAjusteComercial(),
        // K3 (T0874): la novedad —prórroga, cambio de fecha o de tasa; la novación o refinanciación en el anterior y en el enlazado— y la
        // condonación (T0884).
        [LoanOperationKind.TermsChange] = new InterpreteDeNovedad(),
        [LoanOperationKind.Waiver] = new InterpreteDeCondonacion(),
        // K4 (T0948): el gasto de cobranza ya informado al deudor.
        [LoanOperationKind.Charge] = new InterpreteDeCargo(),
        // 2026-11-29 (pedido del dueño): los ciclos pagados en el sistema anterior que el plan migrado no corrió.
        [LoanOperationKind.PrepaidCyclesAtCutoff] = new InterpreteDeCiclosPagadosAlCorte(),
        // 2026-12-02 (pedido del dueño): la corrección de un crédito de la carga (primer vencimiento e interés cargado).
        [LoanOperationKind.MigratedLoadCorrection] = new InterpreteDeCorreccionDeLaCarga(),
    };

    /// <summary>Las tasas del día ya calculadas: la raíz de cada EA es cara y los créditos comparten tasas y usuras (memo puro).</summary>
    private static readonly ConcurrentDictionary<EntradaDeTasaDelDia, ResultadoDeTasaDelDia> Tasas = new();

    private const int MaximoDeTasasEnMemoria = 20_000;

    /// <param name="entrada">El crédito y sus series.</param>
    /// <param name="fecha">D.</param>
    /// <param name="libroDesde">Desde qué día valor se arma la causación del libro teórico (nula: sólo los hechos de las operaciones).</param>
    /// <param name="interpretes">Los intérpretes que suman otras historias (US5, US6), además de los propios.</param>
    public static EstadoDelCredito Reconstruir(EntradaDeReconstruccion entrada, DateOnly fecha, DateOnly? libroDesde = null,
        IReadOnlyDictionary<LoanOperationKind, IInterpreteDeOperacion>? interpretes = null)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        // K6b (T1054): un crédito en UVR se reconstruye en UVR y se valora en pesos con la UVR del día.
        if (entrada.Uvr is not null) return Housing.ReconstruccionEnUvr.Reconstruir(entrada, fecha, libroDesde, interpretes);
        return EnSuUnidad(entrada, fecha, libroDesde, interpretes);
    }

    /// <summary>
    /// La reconstrucción en la unidad de la entrada, sin valorar (K6b: la que corre <see cref="Housing.ReconstruccionEnUvr"/> sobre la entrada ya
    /// convertida a UVR).
    /// </summary>
    internal static EstadoDelCredito EnSuUnidad(EntradaDeReconstruccion entrada, DateOnly fecha, DateOnly? libroDesde,
        IReadOnlyDictionary<LoanOperationKind, IInterpreteDeOperacion>? interpretes)
    {
        var reglas = VersionesDeReglas.Para(entrada.Condiciones.RulesVersion);
        ValidarTasasSelladas(entrada.Condiciones);
        return new Corrida(entrada, fecha, libroDesde, interpretes, reglas).Ejecutar();
    }

    /// <summary>El intérprete propio de una clase de operación (K6b: el de UVR envuelve los de pago y resolución); nulo si no hay.</summary>
    internal static IInterpreteDeOperacion? InterpretePropio(LoanOperationKind clase) => Propios.GetValueOrDefault(clase);

    /// <summary>
    /// Una tasa sellada (corriente, mora fija, factor, margen, piso, techo) lleva a lo sumo seis decimales de fracción: con más, la
    /// condición no se pudo haber sellado y se rechaza con <c>Lending.Rate.TooPrecise</c>; nunca se redondea (T35).
    /// </summary>
    private static void ValidarTasasSelladas(CondicionesDeCredito c)
    {
        foreach (var (campo, tasa) in new (string, decimal?)[]
                 {
                     ("annualRate", c.TasaEfectivaAnual), ("defaultRate", c.MoraFijaEA), ("defaultRateFactor", c.FactorDeMora),
                     ("margin", c.Margen), ("rateFloor", c.Piso), ("rateCeiling", c.Techo),
                 })
            if (tasa is { } t && !EquivalenciaDeTasas.EsTasaPactable(t))
                throw new ReglaDeCarteraException(ProblemaDeCartera.Con(EquivalenciaDeTasas.CodigoTasaDemasiadoPrecisa,
                    $"La tasa sellada «{campo}» tiene más de seis decimales de fracción.", "field", campo));
        // 2026-12-11: la tasa de cada corrección de la mora, igual que la sellada.
        foreach (var correccion in c.CorreccionesDeMora)
            if (!EquivalenciaDeTasas.EsTasaPactable(correccion.Valor))
                throw new ReglaDeCarteraException(ProblemaDeCartera.Con(EquivalenciaDeTasas.CodigoTasaDemasiadoPrecisa,
                    "La tasa sellada «defaultRate» de una corrección de la mora tiene más de seis decimales de fracción.", "field", "defaultRate"));
        // 2026-11-24 (feature 025, HU2): la mensual sellada admite ocho decimales y exige 30/360 lineal.
        if (c.TasaMensual is { } mv) EquivalenciaDeTasas.ValidarMensual(mv, c.Convencion, c.Equivalencia);
    }

    /// <summary>Las operaciones que cuentan a (D, R), en orden.</summary>
    public static IReadOnlyList<EntradaDeOperacion> OperacionesVigentes(EntradaDeReconstruccion entrada, DateOnly fecha)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        var r = entrada.InformacionHasta;
        var conocidas = entrada.Operaciones.Where(o => o.RegistradoEn <= r).ToList();
        var reversadas = conocidas.Where(o => o.Reversa is not null).Select(o => o.Reversa!).ToHashSet(StringComparer.Ordinal);
        return conocidas
            .Where(o => o.Reversa is null && !reversadas.Contains(o.Id) && o.FechaValor <= fecha)
            .OrderBy(o => o.FechaValor).ThenBy(o => o.Sequence).ThenBy(o => o.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 2026-11-16 (pedido del dueño; <c>Pagos.InteresesAlPagarAntesDelVencimiento</c> = «CuotaCompleta»): lo que la causación diaria todavía no ha causado
    /// del interés de la <b>cuota en curso</b> a la fecha de <paramref name="estado"/> —la primera cuota que vence después de esa fecha y cuyo período
    /// (desde, vencimiento] la contiene; el día del desembolso o del vencimiento anterior, ninguna—, por concepto: la corriente o su suspenso, en esa cuota.
    /// Es <b>la causación misma</b> proyectada: se reconstruye con las operaciones <paramref name="previas"/> (las que el estado ya tenía) hasta el
    /// vencimiento de la cuota, sin más pagos, y se suman las filas <c>Accrual</c> de esa cuota desde el día siguiente —base de capital no vencido,
    /// tasa del día topada por la usura, suspenso y redondeo de siempre—. La usura se <b>congela</b> en la vigente a la fecha (las que rigen después se
    /// dejan fuera), así simular, aplicar y reconstruir más tarde, con más usuras publicadas, dan lo mismo. Sin cuota en curso o sin capital por vencer,
    /// vacía. Pura. (nuevo)
    /// </summary>
    public static IReadOnlyList<LineaDeDistribucion> InteresPorCausar(EntradaDeReconstruccion entrada, IReadOnlyList<EntradaDeOperacion> previas,
        EstadoDelCredito estado, IReadOnlyDictionary<LoanOperationKind, IInterpreteDeOperacion>? interpretes = null)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        ArgumentNullException.ThrowIfNull(previas);
        ArgumentNullException.ThrowIfNull(estado);
        var fecha = estado.Fecha;
        var enCurso = estado.Plan?.Cuotas.FirstOrDefault(c => c.Vencimiento > fecha);
        if (enCurso is null || enCurso.Desde >= fecha || previas.Count == 0) return [];
        if (estado.Cuotas.Where(c => !c.Vencida).Sum(c => c.CapitalPendiente) <= 0m) return [];
        var proyeccion = entrada with
        {
            Operaciones = [.. previas, .. entrada.Operaciones.Where(o => o.Reversa is not null)],
            Usura = [.. entrada.Usura.Where(u => u.ValidFrom <= fecha)],
            TopeDeVivienda = [.. entrada.TopeDeVivienda.Where(u => u.ValidFrom <= fecha)],
            // 2026-11-16 (feature 024): la tasa general de mora también se congela en la vigente a la fecha (no toca la corriente; por simetría).
            MoraGeneral = [.. entrada.MoraGeneral.Where(t => t.ValidFrom <= fecha)],
            // 2026-11-16 (feature 024, fase 4): lo reconocido no cambia lo que se causa; la proyección no lo necesita.
            Reconocimientos = [],
        };
        var proyectado = EnSuUnidad(proyeccion, enCurso.Vencimiento, fecha.AddDays(1), interpretes);
        return proyectado.Libro.Movimientos
            .Where(m => m.Clase == LoanTransactionKind.Accrual && m.Cuota == enCurso.Numero && m.Dia > fecha && m.Dia <= enCurso.Vencimiento
                        && m.Concepto is LoanConcept.CurrentInterest or LoanConcept.CurrentInterestInSuspense)
            .GroupBy(m => m.Concepto)
            .OrderBy(g => (int)g.Key)
            .Select(g => new LineaDeDistribucion(enCurso.Numero, g.Key, g.Sum(m => m.Monto)))
            .Where(l => l.Monto > 0m)
            .ToList();
    }

    /// <summary>
    /// 2026-11-27 (feature 028, D13 ajustada por el dueño; Ley 1555 de 2012): el interés <b>proporcional</b> de la cuota en curso <paramref name="cuota"/> a la
    /// fecha de <paramref name="estado"/>: lo que la causación le causaría desde el día siguiente hasta su vencimiento si en la base de la corriente sólo quedara
    /// <b>su propio capital</b> —el de las cuotas siguientes es el que la cancelación salvo la cuota causada paga—, por concepto (la corriente o su suspenso).
    /// Es la misma proyección que <see cref="InteresPorCausar"/> —las operaciones <paramref name="previas"/>, la usura, el tope de vivienda y la mora general
    /// congelados a la fecha— con la base acotada desde el día siguiente (<see cref="EntradaDeReconstruccion.SoloSuCapital"/>); lo causado hasta la fecha, sobre
    /// todo el saldo, no cambia. Vacía si <paramref name="cuota"/> no es la cuota en curso o no tiene capital. Pura. (nuevo)
    /// </summary>
    public static IReadOnlyList<LineaDeDistribucion> InteresPorCausarSobreSuCapital(EntradaDeReconstruccion entrada, IReadOnlyList<EntradaDeOperacion> previas,
        EstadoDelCredito estado, int cuota, IReadOnlyDictionary<LoanOperationKind, IInterpreteDeOperacion>? interpretes = null)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        ArgumentNullException.ThrowIfNull(previas);
        ArgumentNullException.ThrowIfNull(estado);
        var fecha = estado.Fecha;
        var enCurso = estado.Plan?.Cuotas.FirstOrDefault(c => c.Vencimiento > fecha);
        if (enCurso is null || enCurso.Numero != cuota || enCurso.Desde >= fecha || previas.Count == 0) return [];
        if (estado.Cuotas.FirstOrDefault(c => c.Numero == cuota) is not { Vencida: false, CapitalPendiente: > 0m }) return [];
        var proyeccion = entrada with
        {
            Operaciones = [.. previas, .. entrada.Operaciones.Where(o => o.Reversa is not null)],
            Usura = [.. entrada.Usura.Where(u => u.ValidFrom <= fecha)],
            TopeDeVivienda = [.. entrada.TopeDeVivienda.Where(u => u.ValidFrom <= fecha)],
            MoraGeneral = [.. entrada.MoraGeneral.Where(t => t.ValidFrom <= fecha)],
            Reconocimientos = [],
            SoloSuCapital = (cuota, fecha),
        };
        var proyectado = EnSuUnidad(proyeccion, enCurso.Vencimiento, fecha.AddDays(1), interpretes);
        return proyectado.Libro.Movimientos
            .Where(m => m.Clase == LoanTransactionKind.Accrual && m.Cuota == cuota && m.Dia > fecha && m.Dia <= enCurso.Vencimiento
                        && m.Concepto is LoanConcept.CurrentInterest or LoanConcept.CurrentInterestInSuspense)
            .GroupBy(m => m.Concepto)
            .OrderBy(g => (int)g.Key)
            .Select(g => new LineaDeDistribucion(cuota, g.Key, g.Sum(m => m.Monto)))
            .Where(l => l.Monto > 0m)
            .ToList();
    }

    /// <summary>
    /// 2026-11-16 (pedido del dueño; feature 024, fase 4): lo que la cuota <paramref name="cuota"/> va a causar desde <paramref name="desde"/> (incluido) hasta su
    /// vencimiento, por rubro de <paramref name="rubros"/> (interés corriente, seguro, administración): el monto de su <b>reconocimiento al inicio del ciclo</b>.
    /// Es <b>la causación misma</b> proyectada, como el cobro de la cuota completa al cancelar (<see cref="InteresPorCausar"/>): se reconstruye con las
    /// operaciones con fecha valor hasta <paramref name="desde"/> (y los reversos conocidos) hasta el vencimiento, sin pagos después, con la usura, el tope de
    /// vivienda y la mora general congelados en los vigentes a <paramref name="desde"/>, y se suman las filas <c>Accrual</c> de esa cuota desde ese día —el
    /// suspenso no se reconoce—. Se calcula una vez, al registrar el reconocimiento, y queda sellado en el libro. Vacía si la cuota ya venció, si no existe o
    /// si el crédito es en UVR. Pura. (nuevo) 2026-12-13 (pedido del dueño): con <paramref name="hasta"/> anterior al vencimiento, sólo lo que la cuota causa
    /// hasta ese día (el reconocimiento hasta el fin del rango de la cuota que vence después de él).
    /// </summary>
    public static IReadOnlyList<(LoanConcept Rubro, decimal Monto)> CuotaPorReconocer(EntradaDeReconstruccion entrada, int cuota, DateOnly desde,
        IReadOnlyCollection<LoanConcept> rubros, IReadOnlyDictionary<LoanOperationKind, IInterpreteDeOperacion>? interpretes = null, DateOnly? hasta = null)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        ArgumentNullException.ThrowIfNull(rubros);
        if (entrada.Uvr is not null || rubros.Count == 0) return [];
        var proyeccion = entrada with
        {
            Operaciones = [.. entrada.Operaciones.Where(o => o.FechaValor <= desde || o.Reversa is not null)],
            Usura = [.. entrada.Usura.Where(u => u.ValidFrom <= desde)],
            TopeDeVivienda = [.. entrada.TopeDeVivienda.Where(u => u.ValidFrom <= desde)],
            MoraGeneral = [.. entrada.MoraGeneral.Where(m => m.ValidFrom <= desde)],
            Reconocimientos = [],
        };
        var hoy = EnSuUnidad(proyeccion, desde, null, interpretes);
        var laCuota = hoy.Plan?.Cuotas.FirstOrDefault(c => c.Numero == cuota);
        if (laCuota is null || laCuota.Vencimiento < desde) return [];
        var fin = hasta is { } h && h < laCuota.Vencimiento ? h : laCuota.Vencimiento;
        if (fin < desde) return [];
        var proyectado = EnSuUnidad(proyeccion, fin, desde, interpretes);
        return rubros.Distinct().Where(r => ConceptosReconocidos.Rubros.Contains(r)).OrderBy(r => (int)r)
            .Select(r => (Rubro: r, Monto: proyectado.Libro.Movimientos
                .Where(m => m.Clase == LoanTransactionKind.Accrual && m.Cuota == cuota && m.Concepto == r && m.Dia >= desde && m.Dia <= fin)
                .Sum(m => m.Monto)))
            .Where(x => x.Monto > 0m)
            .ToList();
    }

    /// <summary>La tasa del día (memo de <see cref="Rates.TasaDelDia.Calcular"/>).</summary>
    internal static ResultadoDeTasaDelDia TasaDelDia(EntradaDeTasaDelDia e)
    {
        if (Tasas.TryGetValue(e, out var r)) return r;
        if (Tasas.Count > MaximoDeTasasEnMemoria) Tasas.Clear();
        return Tasas.GetOrAdd(e, Rates.TasaDelDia.Calcular);
    }

    private sealed class Corrida(
        EntradaDeReconstruccion entrada, DateOnly fecha, DateOnly? libroDesde,
        IReadOnlyDictionary<LoanOperationKind, IInterpreteDeOperacion>? extras, ReglasDeCalculo reglas)
    {
        private readonly CondicionesDeCredito _c = entrada.Condiciones;
        private readonly CalendarioHabil _calendario = FechasDeVencimiento.CalendarioDelArticulo829(entrada.Festivos);
        private readonly List<ValorDeUsura> _usura = [.. entrada.Usura];

        // K6b (T1053): el tope de vivienda (TOPE_TASA_VIVIENDA) de un crédito con las reglas de vivienda; rige el menor entre él y la usura.
        private readonly List<ValorDeUsura> _topeDeVivienda = reglas.DeVivienda ? [.. entrada.TopeDeVivienda] : [];

        // 2026-11-16 (pedido del dueño; feature 024): la tasa general de mora de la empresa (Mora.TasaGeneral); rige en todos los créditos, también en
        // vivienda (sus reglas no fijan la tasa de mora: sólo la base, sin intereses, y el tope, el menor entre usura y tope de vivienda).
        private readonly List<TasaGeneralDeMora> _moraGeneral = [.. entrada.MoraGeneral];

        // K2 (T0826): lo descontado y pendiente de giro conocido en R, por número de cuota, con su ventana y su umbral sellados. Girado (T0839),
        // cubre hasta la víspera del pago que lo giró, salvo que la entrada traiga el reverso de ese pago conocido en R.
        private readonly Dictionary<int, GiroPendiente[]> _giros = entrada.PendientesDeGiro
            .Where(p => p.ConocidaEn <= entrada.InformacionHasta && p.Monto > 0m)
            .GroupBy(p => p.Cuota)
            .ToDictionary(g => g.Key, g => g.Select(p => new GiroPendiente(p.Monto, p.VencimientoDelGiro, p.UmbralDias)
            {
                GiradoDesde = p.GiradoPor is { } por && entrada.Operaciones.Any(o => o.Reversa == por && o.RegistradoEn <= entrada.InformacionHasta)
                    ? null
                    : p.GiradoDesde,
            }).ToArray());
        private ContextoDeReconstruccion _ctx = null!;
        private RegistroDeVentanas _ventanas = null!;
        private int _versionDelPlan = -1;
        private DateOnly[] _exigibles = [];
        private List<DateOnly> _cortesDePeriodo = [];
        private readonly Dictionary<int, decimal> _saldoVencido = [];
        private int _versionDeSaldos = -1;
        private DateOnly _anticiposHasta;

        // 2026-11-16: las operaciones ya aplicadas, en orden: con ellas un estado proyecta el interés de la cuota en curso (InteresPorCausar).
        private readonly List<EntradaDeOperacion> _aplicadas = [];

        // 2026-11-16 (feature 024, fase 4): las operaciones que dejaron el crédito sin capital por vencer (lo cancelaron) o lo extinguieron (novación), con
        // su fecha valor: cierran los reconocimientos de la cuota en curso ese día. Y los reconocimientos conocidos en R, en orden.
        private readonly List<(DateOnly Dia, string Operacion)> _cierres = [];

        // 2026-11-27 (feature 028, D13 ajustada): las cuotas que una cancelación salvo la cuota causada dejó con el interés proporcional, con su fecha valor y
        // la operación: ese día cierran lo reconocido del interés de esa cuota (lo de los días que faltan sobre el capital cancelado nunca se causará).
        private readonly List<(int Cuota, DateOnly Dia, string Operacion)> _cierresDeCuota = [];
        private readonly List<ReconocimientoDeCuota> _reconocimientos = entrada.Reconocimientos
            .Where(r => r.RegistradoEn <= entrada.InformacionHasta && r.Monto != 0m)
            .OrderBy(r => r.Fecha).ThenBy(r => r.Cuota).ThenBy(r => (int)r.Concepto)
            .ToList();

        // 2026-11-24 (feature 025, fase 3): los ajustes del corte conocidos en R hasta D, en orden; se aplican el día de su fecha, después de las operaciones.
        // 2026-12-02 (COOFLOPAL, corrección de la carga): los de un mismo día y cuota se netean y van con el R del primero. La reversa de un ajuste (fila
        // negativa, firmada después) lo anula desde su origen: si no, un pago del mismo día registrado entre los dos cubría el ajuste y, al reversarlo,
        // el interés quedaba negativo.
        private readonly Queue<AjusteDelCorte> _ajustes = new(entrada.AjustesDelCorte
            .Where(a => a.RegistradoEn <= entrada.InformacionHasta && a.Monto != 0m && a.Fecha <= fecha)
            .GroupBy(a => (a.Fecha, a.Cuota))
            .Select(g => new AjusteDelCorte(g.Key.Fecha, g.Key.Cuota, g.Sum(a => a.Monto), g.Min(a => a.RegistradoEn)))
            .Where(a => a.Monto != 0m)
            .OrderBy(a => a.Fecha).ThenBy(a => a.Cuota));

        public EstadoDelCredito Ejecutar()
        {
            var r = entrada.InformacionHasta;
            var operaciones = OperacionesVigentes(entrada, fecha);
            if (operaciones.Count == 0 || operaciones[0].FechaValor > fecha)
                return new EstadoDelCredito(fecha, r, reglas.Version, null, null, [], [], ResultadoDeAlturaDeMora.AlDia, null, null, null, [],
                    LibroTeorico.Vacio, () => new ExplicacionDeCartera().Linea($"Reglas {reglas.Version}: a {ExplicacionDeCartera.Fecha(fecha)} no hay crédito con la información hasta R."));

            var origen = operaciones[0].FechaValor;
            _ctx = new ContextoDeReconstruccion(entrada, origen) { Instantaneador = Instantanea };
            _ventanas = new RegistroDeVentanas(_c.Convencion, _c.Equivalencia);
            _anticiposHasta = origen;
            var pendientes = new Queue<EntradaDeOperacion>(operaciones);
            while (pendientes.Count > 0 && pendientes.Peek().FechaValor <= origen) Aplicar(pendientes.Dequeue());
            if (_ctx.Plan is null)
                throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoOrigenInvalido,
                    "El crédito empieza con un desembolso o con un saldo inicial migrado.", "operationKind", operaciones[0].Clase.ToString()));

            var transiciones = new List<TransicionDeEstado>();
            DateOnly? primerSinUsura = null;
            var previo = Evaluar(origen).Motivo is not null;
            var cortes = Cortes(pendientes);
            var c = origen;
            while (c < fecha)
            {
                var aplico = AplicarAnticipos(c);
                while (pendientes.Count > 0 && pendientes.Peek().FechaValor <= c)
                {
                    // 2026-12-02: el ajuste del corte firmado antes que la operación del mismo día va primero (como lo vio la caja al simular).
                    var operacion = pendientes.Dequeue();
                    AplicarAjustes(c, operacion.RegistradoEn);
                    Aplicar(operacion);
                    aplico = true;
                }
                if (AplicarAjustes(c)) aplico = true;
                if (aplico) cortes = Cortes(pendientes);
                var d = c.AddDays(1);
                var ev = Evaluar(d);
                var (deseadas, certificada) = Deseadas(d, ev);
                if (!certificada && primerSinUsura is null) primerSinUsura = d;
                _ventanas.Fijar(c, deseadas);
                var ahora = ev.Motivo is not null;
                if (ReglaDeSuspension.Transicion(previo, ahora) is { } t) transiciones.Add(new TransicionDeEstado(d, t, ev.Motivo));
                previo = ahora;
                var siguiente = cortes.GetViewBetween(d, fecha);
                c = siguiente.Count > 0 ? siguiente.Min : fecha;
            }
            AplicarAnticipos(fecha);
            while (pendientes.Count > 0)
            {
                var operacion = pendientes.Dequeue();
                AplicarAjustes(fecha, operacion.RegistradoEn);
                Aplicar(operacion);
            }
            AplicarAjustes(fecha);

            var plan = _ctx.Plan!;
            Preparar();
            var claves = Claves();

            // El libro teórico: los hechos y la causación día a día desde libroDesde.
            var filas = new List<MovimientoDeLibro>(_ctx.Filas.Where(f => libroDesde is null || f.Dia >= libroDesde));
            if (libroDesde is { } desde)
            {
                var red = _c.Redondeo;
                for (var d = desde > origen ? desde : origen.AddDays(1); d <= fecha; d = d.AddDays(1))
                {
                    var porClave = new Dictionary<(LoanConcept, int), decimal>();
                    foreach (var k in claves)
                    {
                        var delta = red.Concepto(Exacto(k, d)) - red.Concepto(Exacto(k, d.AddDays(-1)));
                        if (delta != 0m) porClave[(k.Concepto, k.Cuota)] = porClave.GetValueOrDefault((k.Concepto, k.Cuota)) + delta;
                    }
                    foreach (var ((concepto, cuota), monto) in porClave)
                        if (monto != 0m) filas.Add(new MovimientoDeLibro(d, LoanTransactionKind.Accrual, concepto, cuota, monto));
                }
            }

            // 2026-11-16 (feature 024, fase 4): lo reconocido al inicio del ciclo, su consumo por la causación y su cierre.
            var reconocidos = Reconocidos(fecha, claves, filas, libroDesde);

            // Los saldos a D.
            var listaDeSaldos = SaldosA(fecha, claves);
            var final = fecha > origen ? Evaluar(fecha) : new Evaluacion(new bool[plan.Cuotas.Count], ResultadoDeAlturaDeMora.AlDia, null);
            var cuotas = plan.Cuotas.Select((q, i) => new EstadoDeCuota(q.Numero, q.Vencimiento, _exigibles[i], _ctx.CapitalPendiente(q), final.Vencidas[i])).ToList();
            var tasa = TasaDelDia(EntradaDeTasa(Usura(fecha).Valor, fecha));
            var ventanas = _ventanas.Ventanas;
            var aplicadas = _aplicadas.ToList();
            return new EstadoDelCredito(fecha, r, reglas.Version, origen, plan, cuotas, listaDeSaldos, final.Altura, final.Motivo, tasa,
                primerSinUsura, transiciones, new LibroTeorico(filas), () => Explicar(plan, ventanas, primerSinUsura))
            {
                Pagos = new Dictionary<string, DistribucionDePago>(_ctx.Pagos, StringComparer.Ordinal),
                AnticiposAplicados = [.. _ctx.Anticipos],
                ProyeccionDeLaCuotaEnCurso = e => InteresPorCausar(entrada, aplicadas, e, extras),
                // 2026-11-27 (feature 028, D13 ajustada): el interés proporcional de la cuota que se deja.
                ProyeccionSobreSuCapital = (e, cuota) => InteresPorCausarSobreSuCapital(entrada, aplicadas, e, cuota, extras),
                Reconocidos = reconocidos,
                InteresFueraDelPlan = InteresFueraDelPlan(fecha),
            };
        }

        /// <summary>
        /// 2026-11-24 (feature 025, fase 3): aplica los ajustes del corte con fecha hasta <paramref name="dia"/>: cada uno suma al interés corriente de su
        /// cuota, fuera de la causación (fila <c>CutoverInterestAdjustment</c>). Devuelve si aplicó alguno.
        /// <para>2026-12-02: con <paramref name="registradosHasta"/>, sólo los registrados hasta ese instante: los que se firmaron antes que una operación
        /// del mismo día se aplican antes que ella. Hasta esa fecha el ajuste del día iba siempre después de las operaciones: el pago del día de la firma se
        /// repartía al simular con el interés del corte y al aplicar sin él, y lo que la caja cobró por ese interés no quedaba en el libro.</para>
        /// </summary>
        private bool AplicarAjustes(DateOnly dia, DateTime? registradosHasta = null)
        {
            var aplico = false;
            while (_ajustes.Count > 0 && _ajustes.Peek().Fecha <= dia && (registradosHasta is null || _ajustes.Peek().RegistradoEn <= registradosHasta))
            {
                var a = _ajustes.Dequeue();
                _ctx.Mover(a.Fecha, LoanTransactionKind.CutoverInterestAdjustment, LoanConcept.CurrentInterest, a.Cuota, a.Monto, null);
                aplico = true;
            }
            return aplico;
        }

        /// <summary>
        /// 2026-11-24 (feature 025, fase 3): por cuota, el interés corriente que lleva fuera del plan a <paramref name="dia"/>: el saldo inicial de la carga
        /// (corriente o su suspenso, con cuota) y los ajustes del corte ya aplicados.
        /// </summary>
        private Dictionary<int, decimal> InteresFueraDelPlan(DateOnly dia)
        {
            var salida = new Dictionary<int, decimal>();
            foreach (var f in _ctx.Filas)
            {
                if (f.Cuota is not { } cuota || f.Dia > dia) continue;
                if (f.Clase is not (LoanTransactionKind.OpeningBalance or LoanTransactionKind.CutoverInterestAdjustment)) continue;
                if (f.Concepto is not (LoanConcept.CurrentInterest or LoanConcept.CurrentInterestInSuspense)) continue;
                salida[cuota] = salida.GetValueOrDefault(cuota) + f.Monto;
            }
            return salida;
        }

        /// <summary>
        /// 2026-11-16 (pedido del dueño; feature 024, fase 4): lo reconocido al inicio del ciclo a <paramref name="dia"/> y, con <paramref name="filas"/>, sus
        /// filas del libro teórico. Cada reconocimiento (cuota k, rubro, día t, monto R) cubre la causación de la cuota desde t hasta su <b>cierre</b> z: su
        /// vencimiento o, si antes, el día que una operación la cancela o la extingue (el de t si fue antes de t). Con C(d) lo causado del rubro en la cuota
        /// de t a d (la suma de las filas <c>Accrual</c>: el redondeo del acumulado exacto, como el libro) y K(d) lo que un pago cobró completo de la cuota
        /// en curso (filas <c>UnaccruedInstallmentInterest</c>), lo consumido es min(R, C(d) + K(d)) y queda R − consumido hasta z; ese día se devuelve lo
        /// que falta. Las filas, en el concepto reconocido: <c>+R</c> el día t (<c>PeriodRecognition</c>; con el libro desde t o sin libro, como los hechos
        /// de las operaciones), el consumo de la causación de cada día (<c>Accrual</c>, negativo), el del cobro completo (<c>UnaccruedInstallmentInterest</c>,
        /// de la operación que cobró) y la devolución del día z (<c>RecognitionRelease</c>, de la operación que cerró, si la hubo). Lo causado por encima de
        /// R se causa normal. Puro y sin cambiar el cálculo: sólo lee lo que la reconstrucción ya causó.
        /// </summary>
        private List<SaldoReconocido> Reconocidos(DateOnly dia, IReadOnlyList<ClaveDeCausacion> claves, List<MovimientoDeLibro>? filas, DateOnly? libroDesde)
        {
            var saldos = new List<SaldoReconocido>();
            if (_reconocimientos.Count == 0) return saldos;
            var red = _c.Redondeo;
            foreach (var rc in _reconocimientos.Where(r => r.Fecha <= dia))
            {
                var rubro = ConceptosReconocidos.RubroDe(rc.Concepto);
                var t = rc.Fecha;
                var vispera = t.AddDays(-1);
                var delRubro = claves.Where(k => k.Concepto == rubro && k.Cuota == rc.Cuota).ToList();
                var cobros = _ctx.Filas.Where(f => f.Clase == LoanTransactionKind.UnaccruedInstallmentInterest && f.Concepto == rubro && f.Cuota == rc.Cuota && f.Dia >= t)
                    .ToList();
                decimal Causado(DateOnly d)
                {
                    var suma = 0m;
                    foreach (var k in delRubro) suma += red.Concepto(Exacto(k, d)) - red.Concepto(Exacto(k, vispera));
                    return suma;
                }
                // 2026-12-13 (pedido del dueño; reconocimiento hasta el fin del rango): si después hay otro reconocimiento de la misma cuota y rubro (el del
                // rango siguiente), éste consume hasta la víspera de ese día y el día del siguiente devuelve lo que no se causó. Sin otro, como siempre.
                var finDelConsumo = DateOnly.MaxValue;
                decimal Consumido(DateOnly d, DateOnly cobradoHasta)
                {
                    if (d > finDelConsumo) d = finDelConsumo;
                    if (cobradoHasta > finDelConsumo) cobradoHasta = finDelConsumo;
                    return d < t ? 0m : Math.Min(rc.Monto, Math.Max(0m, Causado(d) + cobros.Where(f => f.Dia <= cobradoHasta).Sum(f => f.Monto)));
                }

                // El cierre: el vencimiento de la cuota, o la operación que canceló o extinguió el crédito antes (la primera desde t; si fue antes de t, t).
                var cuota = _ctx.Plan!.Cuotas.FirstOrDefault(q => q.Numero == rc.Cuota);
                var cierre = cuota is null || cuota.Vencimiento < t ? t : cuota.Vencimiento;
                DateOnly? siguienteReconocimiento = null;
                foreach (var otro in _reconocimientos)
                    if (otro.Cuota == rc.Cuota && otro.Concepto == rc.Concepto && otro.Fecha > t && (siguienteReconocimiento is null || otro.Fecha < siguienteReconocimiento))
                        siguienteReconocimiento = otro.Fecha;
                if (siguienteReconocimiento is { } siguiente && siguiente <= cierre)
                {
                    cierre = siguiente;
                    finDelConsumo = siguiente.AddDays(-1);
                }
                string? cerradaPor = null;
                (DateOnly Dia, string Operacion)? evento = null;
                foreach (var e in _cierres)
                    if (e.Dia >= t && (evento is null || e.Dia < evento.Value.Dia)) evento = e;
                if (evento is null)
                    foreach (var e in _cierres)
                        if (evento is null || e.Dia > evento.Value.Dia) evento = e;
                if (evento is { } ev && ev.Dia < cierre)
                {
                    cierre = ev.Dia < t ? t : ev.Dia;
                    cerradaPor = ev.Operacion;
                }
                // 2026-11-27 (feature 028, D13 ajustada): el interés de la cuota que una cancelación salvo la cuota causada dejó con el proporcional se cierra
                // ese día: lo causado hasta él más el proporcional fijado es todo lo que esa cuota va a causar (queda congelada); el resto se devuelve.
                if (rubro == LoanConcept.CurrentInterest)
                    foreach (var (deCuota, diaDeCuota, operacionDeCuota) in _cierresDeCuota)
                        if (deCuota == rc.Cuota && diaDeCuota >= t && diaDeCuota < cierre)
                        {
                            cierre = diaDeCuota;
                            cerradaPor = operacionDeCuota;
                        }

                if (dia < cierre) saldos.Add(new SaldoReconocido(rc.Cuota, rc.Concepto, t, rc.Monto, rc.Monto - Consumido(dia, dia)));
                if (filas is null) continue;
                if (libroDesde is null || t >= libroDesde)
                    filas.Add(new MovimientoDeLibro(t, LoanTransactionKind.PeriodRecognition, rc.Concepto, rc.Cuota, rc.Monto));
                if (libroDesde is not { } desde) continue;
                for (var d = desde > t ? desde : t; d <= dia && d <= cierre; d = d.AddDays(1))
                {
                    var antes = Consumido(d.AddDays(-1), d.AddDays(-1));
                    var trasCausar = Consumido(d, d.AddDays(-1));
                    var trasCobrar = Consumido(d, d);
                    if (trasCausar != antes) filas.Add(new MovimientoDeLibro(d, LoanTransactionKind.Accrual, rc.Concepto, rc.Cuota, antes - trasCausar));
                    if (trasCobrar != trasCausar)
                        filas.Add(new MovimientoDeLibro(d, LoanTransactionKind.UnaccruedInstallmentInterest, rc.Concepto, rc.Cuota, trasCausar - trasCobrar)
                        {
                            OperacionId = cobros.FirstOrDefault(f => f.Dia == d)?.OperacionId,
                        });
                    if (d == cierre && rc.Monto != trasCobrar)
                        filas.Add(new MovimientoDeLibro(d, LoanTransactionKind.RecognitionRelease, rc.Concepto, rc.Cuota, trasCobrar - rc.Monto) { OperacionId = cerradaPor });
                }
            }
            return saldos;
        }

        /// <summary>
        /// Las claves con saldo causado: las de las ventanas y el seguro de cada cuota que lo lleva, en orden. 2026-11-16 (feature 024, fase 2): y la
        /// administración, en su concepto.
        /// </summary>
        private List<ClaveDeCausacion> Claves()
        {
            var claves = _ventanas.Claves.ToList();
            foreach (var cuota in _ctx.Plan!.Cuotas)
            {
                if (cuota.Seguro != 0m) claves.Add(new ClaveDeCausacion(LoanConcept.Insurance, cuota.Numero));
                if (cuota.Administracion != 0m) claves.Add(new ClaveDeCausacion(LoanConcept.Administration, cuota.Numero));
            }
            return claves.Distinct().OrderBy(k => (int)k.Concepto).ThenBy(k => k.Cuota).ThenBy(k => k.DeGracia).ToList();
        }

        /// <summary>Los saldos por cuota y concepto a un día: el capital pendiente, lo causado redondeado y lo de fuera de la causación.</summary>
        private List<SaldoDeCuota> SaldosA(DateOnly dia, IReadOnlyList<ClaveDeCausacion> claves)
        {
            var redondeo = _c.Redondeo;
            var saldos = new Dictionary<(int?, LoanConcept), decimal>();
            foreach (var cuota in _ctx.Plan!.Cuotas)
            {
                var capital = _ctx.CapitalPendiente(cuota);
                if (capital != 0m) saldos[(cuota.Numero, LoanConcept.Principal)] = capital;
            }
            foreach (var k in claves)
            {
                var v = redondeo.Concepto(Exacto(k, dia));
                if (v != 0m) saldos[(k.Cuota, k.Concepto)] = saldos.GetValueOrDefault((k.Cuota, k.Concepto)) + v;
            }
            foreach (var ((concepto, cuota), monto) in _ctx.SaldosFueraDeCausacion)
            {
                if (concepto == LoanConcept.Principal && cuota is not null) continue;
                saldos[(cuota, concepto)] = saldos.GetValueOrDefault((cuota, concepto)) + monto;
            }
            return saldos.Where(s => s.Value != 0m)
                .OrderBy(s => s.Key.Item1 ?? 0).ThenBy(s => (int)s.Key.Item2)
                .Select(s => new SaldoDeCuota(s.Key.Item1, s.Key.Item2, s.Value)).ToList();
        }

        /// <summary>El estado a un día mientras se reconstruye (US5): lo que recibe el aplicador de pagos.</summary>
        private EstadoDelCredito Instantanea(DateOnly dia)
        {
            Preparar();
            var plan = _ctx.Plan!;
            var ev = dia > _ctx.Origen ? Evaluar(dia) : new Evaluacion(new bool[plan.Cuotas.Count], ResultadoDeAlturaDeMora.AlDia, null);
            var cuotas = plan.Cuotas.Select((q, i) => new EstadoDeCuota(q.Numero, q.Vencimiento, _exigibles[i], _ctx.CapitalPendiente(q), ev.Vencidas[i])).ToList();
            // 2026-11-16: con las operaciones aplicadas hasta aquí (la lista sólo crece, así que sus primeras n son las de este momento).
            var previas = _aplicadas.Count;
            return new EstadoDelCredito(dia, entrada.InformacionHasta, reglas.Version, _ctx.Origen, plan, cuotas, SaldosA(dia, Claves()), ev.Altura,
                ev.Motivo, null, null, [], LibroTeorico.Vacio,
                () => new ExplicacionDeCartera().Linea($"Estado a {ExplicacionDeCartera.Fecha(dia)} durante la reconstrucción."))
            {
                ProyeccionDeLaCuotaEnCurso = e => InteresPorCausar(entrada, _aplicadas.Take(previas).ToList(), e, extras),
                ProyeccionSobreSuCapital = (e, cuota) => InteresPorCausarSobreSuCapital(entrada, _aplicadas.Take(previas).ToList(), e, cuota, extras),
                // 2026-11-16 (feature 024, fase 4): lo reconocido a ese día (el pago de la cuota reconocida no lleva el aviso del anticipo).
                Reconocidos = Reconocidos(dia, Claves(), null, null),
                InteresFueraDelPlan = InteresFueraDelPlan(dia),
            };
        }

        /// <summary>
        /// El paso (5) del ciclo diario dentro de la reconstrucción (FR-074, D6, D8): cada cuota que vence después de lo ya mirado y hasta
        /// <paramref name="hasta"/> recibe el anticipo el día de su vencimiento, antes de las operaciones de ese día. Devuelve si cambió algo.
        /// </summary>
        private bool AplicarAnticipos(DateOnly hasta)
        {
            if (hasta <= _anticiposHasta) return false;
            var desde = _anticiposHasta;
            _anticiposHasta = hasta;
            var aplico = false;
            foreach (var cuota in _ctx.Plan!.Cuotas.Where(q => q.Vencimiento > desde && q.Vencimiento <= hasta).ToList())
            {
                if (!_ctx.SaldosFueraDeCausacion.Any(s => s.Key.Item1 == LoanConcept.Advance && s.Value > 0m)) break;
                // 2026-11-16 (pedido del dueño): con el orden de rubros del último pago ya aplicado que lo selló.
                var aplicacion = AplicadorDePagos.AplicarAnticipo(Instantanea(cuota.Vencimiento), cuota.Numero, _ctx.PrelacionDelAnticipo);
                if (aplicacion is null) continue;
                _ctx.AsentarAnticipo(aplicacion);
                aplico = true;
            }
            return aplico;
        }

        private void Aplicar(EntradaDeOperacion op)
        {
            IInterpreteDeOperacion? interprete = null;
            if (extras is not null && extras.TryGetValue(op.Clase, out var extra)) interprete = extra;
            else if (Propios.TryGetValue(op.Clase, out var propio)) interprete = propio;
            if (interprete is null)
                throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoOperacionNoSoportada,
                    $"La reconstrucción todavía no interpreta operaciones {op.Clase}.", "operationKind", op.Clase.ToString()));
            // 2026-11-16 (feature 024, fase 4): si la operación cancela o extingue el crédito, cierra los reconocimientos de la cuota en curso.
            var conCapital = _reconocimientos.Count > 0 && _ctx.Plan is not null && CapitalPorPagar() > 0m;
            var extinguido = _ctx.ExtinguidoDesde;
            interprete.Aplicar(_ctx, op);
            _aplicadas.Add(op);
            if (_reconocimientos.Count == 0) return;
            if (_ctx.ExtinguidoDesde is { } e && e != extinguido) _cierres.Add((e, op.Id));
            else if (conCapital && CapitalPorPagar() <= 0m) _cierres.Add((op.FechaValor, op.Id));
            // 2026-11-27 (feature 028, D13 ajustada): la cuota dejada con el interés proporcional cierra hoy lo reconocido de su interés.
            if (_ctx.Pagos.TryGetValue(op.Id, out var pago) && pago is { CuotaDejada: { } dejada, CuotaDejadaProporcional: true })
                _cierresDeCuota.Add((dejada, op.FechaValor, op.Id));
        }

        /// <summary>2026-11-16 (feature 024, fase 4): el capital que falta por pagar en todas las cuotas del plan.</summary>
        private decimal CapitalPorPagar()
        {
            var total = 0m;
            foreach (var q in _ctx.Plan!.Cuotas) total += _ctx.CapitalPendiente(q);
            return total;
        }

        /// <summary>Recalcula lo que depende del plan y de los saldos fuera de la causación.</summary>
        private void Preparar()
        {
            if (_versionDelPlan == _ctx.Version) return;
            _versionDelPlan = _ctx.Version;
            var plan = _ctx.Plan!;
            _exigibles = plan.Cuotas.Select(q => FechasDeVencimiento.FechaExigible(q.Vencimiento, _calendario)).ToArray();
            var cortes = new SortedSet<DateOnly>(plan.PeriodosDeGracia.Select(p => p.Hasta));
            foreach (var q in plan.Cuotas) cortes.Add(q.Vencimiento);
            var ultimo = cortes.Max;
            if (ultimo < fecha)
            {
                var meses = (fecha.Year - ultimo.Year) * 12 + fecha.Month - ultimo.Month + 2;
                foreach (var f in FechasDeVencimiento.Generar(ultimo, RepaymentPeriodicity.Monthly, meses, ultimo.Day)) cortes.Add(f);
            }
            _cortesDePeriodo = [.. cortes];
        }

        private SortedSet<DateOnly> Cortes(IEnumerable<EntradaDeOperacion> pendientes)
        {
            Preparar();
            var plan = _ctx.Plan!;
            var origen = _ctx.Origen;
            var s = new SortedSet<DateOnly> { origen };
            void Poner(DateOnly d)
            {
                if (d >= origen && d < fecha) s.Add(d);
            }
            foreach (var op in pendientes) Poner(op.FechaValor);
            // 2026-11-24 (feature 025, fase 3): el día de cada ajuste del corte que falta por aplicar.
            foreach (var a in _ajustes) Poner(a.Fecha);
            foreach (var d in _cortesDePeriodo) Poner(d);
            foreach (var d in _exigibles) Poner(d);
            foreach (var u in _usura.Concat(_topeDeVivienda))
            {
                Poner(u.ValidFrom.AddDays(-1));
                if (u.ValidTo is { } h) Poner(h);
            }
            // 2026-11-16 (feature 024): cada vigencia de la tasa general de mora cambia la tasa de la mora desde su día, como la usura.
            foreach (var t in _moraGeneral) Poner(t.ValidFrom.AddDays(-1));
            // 2026-12-11: cada corrección de la tasa de mora del crédito también, desde su fecha valor.
            foreach (var m in _c.CorreccionesDeMora) Poner(m.Desde.AddDays(-1));
            foreach (var u in entrada.UmbralesDeSuspension)
            {
                Poner(u.Desde.AddDays(-1));
                foreach (var ex in _exigibles) Poner(ex.AddDays(u.Valor - 1));
            }
            foreach (var t in entrada.Tolerancias) Poner(t.Desde.AddDays(-1));
            // K2: el último día en que lo descontado no cuenta (la mora de la pagaduría llega a su umbral); al día siguiente cambia la altura.
            foreach (var g in _giros.Values.SelectMany(x => x))
                if (g.UmbralDias is { } umbralDeGiro) Poner(g.VencimientoDelGiro.AddDays(umbralDeGiro));
            if (_c.InsolvenciaDesde is { } i) Poner(i.AddDays(-1));
            if (_c.InsolvenciaHasta is { } fin) Poner(fin);
            if (_ctx.ExtinguidoDesde is { } extinguido) Poner(extinguido);
            // K3 (T0908): el castigo suspende desde el día siguiente a su fecha valor (como todo hecho con fecha valor v, rige desde v + 1).
            if (_c.CastigoDesde is { } k) Poner(k);
            if (_c.FallecimientoDesde is { } fallecido) Poner(fallecido.AddDays(-1));
            // 2026-11-27 (feature 028, D13 ajustada): en la proyección del interés proporcional, la base cambia desde el día siguiente a su fecha.
            if (entrada.SoloSuCapital is { } solo) Poner(solo.Desde);
            // 2026-11-29 (pedido del dueño): el último día ya pagado en el sistema anterior; la corriente vuelve a causar desde el siguiente.
            if (_ctx.CorrientePagadaHasta is { } pagada) Poner(pagada);
            return s;
        }

        /// <summary>
        /// Lo evaluado un día: las cuotas vencidas, la altura, el motivo de suspensión y, por cuota (K2), el interés corriente y el capital
        /// cubiertos por lo descontado y pendiente de giro dentro del umbral, que no causan mora.
        /// </summary>
        private sealed record Evaluacion(bool[] Vencidas, ResultadoDeAlturaDeMora Altura, MotivoDeSuspension? Motivo,
            decimal[]? InteresCubierto = null, decimal[]? CapitalCubierto = null);

        private Evaluacion Evaluar(DateOnly d)
        {
            Preparar();
            var plan = _ctx.Plan!;
            var vencidas = new bool[plan.Cuotas.Count];
            var paraMora = new List<CuotaParaMora>();
            decimal[]? interesCubierto = null, capitalCubierto = null;
            for (var i = 0; i < plan.Cuotas.Count; i++)
            {
                vencidas[i] = AlturaDeMora.EstaVencida(_exigibles[i], d);
                if (!vencidas[i]) continue;
                var numero = plan.Cuotas[i].Numero;
                var saldoVencido = SaldoVencido(i, d);
                if (_giros.TryGetValue(numero, out var giros))
                {
                    paraMora.Add(new CuotaParaMora(numero, _exigibles[i], saldoVencido) { Giros = giros });
                    // Lo descontado cubre la cuota en el orden de la prelación: seguro, corriente, capital (T31).
                    var cubierto = AlturaDeMora.CubiertoPorGiro(d, giros);
                    if (cubierto > 0m)
                    {
                        interesCubierto ??= new decimal[plan.Cuotas.Count];
                        capitalCubierto ??= new decimal[plan.Cuotas.Count];
                        var vispera = d.AddDays(-1);
                        // 2026-11-16 (feature 024, fase 2): la administración va con el seguro, antes de la corriente.
                        var tras = Math.Max(cubierto - Saldo(numero, LoanConcept.Insurance, vispera) - Saldo(numero, LoanConcept.Administration, vispera), 0m);
                        var interes = InteresCorriente(numero, vispera);
                        interesCubierto[i] = Math.Min(interes, tras);
                        capitalCubierto[i] = Math.Min(_ctx.CapitalPendiente(plan.Cuotas[i]), Math.Max(tras - interes, 0m));
                    }
                }
                else
                {
                    paraMora.Add(new CuotaParaMora(numero, _exigibles[i], saldoVencido));
                }
            }
            var tolerancia = Vigente(entrada.Tolerancias, d) ?? 0m;
            var umbral = Vigente(entrada.UmbralesDeSuspension, d);
            var altura = AlturaDeMora.Calcular(d, paraMora, tolerancia);
            var motivo = ReglaDeSuspension.Evaluar(new EntradaDeSuspension(altura.Dias, umbral, _ctx.Reestructuraciones,
                EnInsolvencia(d), _c.CastigoDesde is { } cas && cas < d, _c.FallecimientoDesde is { } fal && fal <= d));
            return new Evaluacion(vencidas, altura, motivo, interesCubierto, capitalCubierto);
        }

        /// <summary>
        /// En negociación de insolvencia ese día (T30, FR-098): desde su inicio y, si ya terminó (fracaso o acuerdo), hasta ese día incluido; desde
        /// el siguiente vuelve a causar normal.
        /// </summary>
        private bool EnInsolvencia(DateOnly d) =>
            _c.InsolvenciaDesde is { } ins && ins <= d && (_c.InsolvenciaHasta is not { } fin || d <= fin);

        /// <summary>
        /// El saldo vencido de la cuota i (capital pendiente, su corriente con su suspenso y su seguro, a la víspera del día): no cambia
        /// después de su exigible salvo por una operación, así que se guarda mientras no cambie el contexto.
        /// </summary>
        private decimal SaldoVencido(int i, DateOnly d)
        {
            if (_versionDeSaldos != _ctx.Version)
            {
                _saldoVencido.Clear();
                _versionDeSaldos = _ctx.Version;
            }
            if (_saldoVencido.TryGetValue(i, out var guardado)) return guardado;
            var cuota = _ctx.Plan!.Cuotas[i];
            var vispera = d.AddDays(-1);
            var saldo = _ctx.CapitalPendiente(cuota)
                + InteresCorriente(cuota.Numero, vispera)
                + Saldo(cuota.Numero, LoanConcept.Insurance, vispera)
                + Saldo(cuota.Numero, LoanConcept.Administration, vispera);
            _saldoVencido[i] = saldo;
            return saldo;
        }

        /// <summary>
        /// La corriente (con su suspenso) que se le cobra a una cuota a un día: con la gracia total repartida, el interés de la gracia que el
        /// libro lleva en la cuota 1 se atribuye a la cuota a la que el plan se lo carga (<see cref="PlanDePagos.AtribuirInteresDeLaPrimera"/>),
        /// así la mora de cada porción cuenta desde su propia cuota (US5).
        /// </summary>
        private decimal InteresCorriente(int numero, DateOnly dia)
        {
            var plan = _ctx.Plan!;
            var suspenso = Saldo(numero, LoanConcept.CurrentInterestInSuspense, dia);
            if (!plan.RepartaLaGracia) return Saldo(numero, LoanConcept.CurrentInterest, dia) + suspenso;
            var primera = plan.Cuotas[0].Numero;
            var partes = plan.AtribuirInteresDeLaPrimera(Saldo(primera, LoanConcept.CurrentInterest, dia));
            var propio = numero == primera ? 0m : Saldo(numero, LoanConcept.CurrentInterest, dia);
            return propio + partes.GetValueOrDefault(numero) + suspenso;
        }

        /// <summary>El saldo de un concepto en una cuota a un día: lo de fuera de la causación más el redondeo de cada acumulado.</summary>
        private decimal Saldo(int cuota, LoanConcept concepto, DateOnly dia)
        {
            var red = _c.Redondeo;
            var total = _ctx.SaldoFueraDeCausacion(concepto, cuota);
            foreach (var k in _ventanas.Claves)
                if (k.Concepto == concepto && k.Cuota == cuota) total += red.Concepto(_ventanas.Exacto(k, dia));
            if (concepto == LoanConcept.Insurance) total += red.Concepto(SeguroExacto(cuota, dia));
            if (concepto == LoanConcept.Administration) total += red.Concepto(AdministracionExacta(cuota, dia));
            return total;
        }

        private decimal Exacto(ClaveDeCausacion k, DateOnly dia) => k.Concepto switch
        {
            LoanConcept.Insurance => SeguroExacto(k.Cuota, dia),
            LoanConcept.Administration => AdministracionExacta(k.Cuota, dia),
            _ => _ventanas.Exacto(k, dia),
        };

        private decimal SeguroExacto(int numero, DateOnly dia)
        {
            // K3: el crédito extinguido por una novación no causa seguro después de la fecha valor (lo causado hasta ahí pasó al enlazado).
            if (_ctx.ExtinguidoDesde is { } extinguido && dia > extinguido) dia = extinguido;
            var cuota = _ctx.Plan!.Cuotas.FirstOrDefault(q => q.Numero == numero);
            return cuota is null ? 0m : Causacion.SeguroExacto(cuota, dia, _c.CausacionDeSeguros, _c.Convencion, _ctx.Origen);
        }

        /// <summary>2026-11-16 (feature 024, fase 2): la administración causada de una cuota a un día, con su propio momento. (nuevo)</summary>
        private decimal AdministracionExacta(int numero, DateOnly dia)
        {
            if (_ctx.ExtinguidoDesde is { } extinguido && dia > extinguido) dia = extinguido;
            var cuota = _ctx.Plan!.Cuotas.FirstOrDefault(q => q.Numero == numero);
            return cuota is null ? 0m : Causacion.AdministracionExacta(cuota, dia, _c.CausacionDeAdministracion, _c.Convencion, _ctx.Origen);
        }

        /// <summary>
        /// 2026-11-27 (feature 028, D13 ajustada): ¿el capital de <paramref name="cuota"/> queda fuera de la base de la corriente el día <paramref name="d"/>? Sólo
        /// en la proyección del interés proporcional (<see cref="EntradaDeReconstruccion.SoloSuCapital"/>): después de su fecha, todas menos la que se deja.
        /// </summary>
        private bool FueraDeLaBase(int cuota, DateOnly d) =>
            entrada.SoloSuCapital is { } solo && d > solo.Desde && cuota != solo.Cuota;

        private (Dictionary<ClaveDeCausacion, VentanaDeseada> Deseadas, bool Certificada) Deseadas(DateOnly d, Evaluacion ev)
        {
            var plan = _ctx.Plan!;
            // K3: extinguido por una novación o refinanciación, el crédito ya no causa nada desde el día siguiente a la fecha valor.
            if (_ctx.ExtinguidoDesde is { } extinguido && d > extinguido) return (new Dictionary<ClaveDeCausacion, VentanaDeseada>(), true);
            var (usura, certificada) = Usura(d);
            var tasa = TasaDelDia(EntradaDeTasa(usura, d));
            var periodo = _cortesDePeriodo.BinarySearch(d);
            if (periodo < 0) periodo = ~periodo;
            var suspendida = ev.Motivo is not null;
            var corriente = ReglaDeSuspension.ConceptoCorriente(suspendida);
            var mora = ReglaDeSuspension.ConceptoDeMora(suspendida);
            var salida = new Dictionary<ClaveDeCausacion, VentanaDeseada>();
            var cuotas = plan.Cuotas;

            // 2026-11-29 (pedido del dueño): los días cuyo interés ya se pagó en el sistema anterior (ciclos pagados al corte) no causan corriente.
            if (_ctx.CorrientePagadaHasta is { } pagada && d <= pagada)
            {
            }
            else if (plan.PeriodosDeGracia.Count > 0 && d <= cuotas[0].Desde)
            {
                var todo = 0m;
                foreach (var q in cuotas) todo += _ctx.CapitalPendiente(q);
                salida[new ClaveDeCausacion(corriente, cuotas[0].Numero, DeGracia: true)] = new VentanaDeseada(
                    new ParametrosDeVentana(todo, tasa.TasaDiariaCorriente, periodo), tasa.CorrienteEA, tasa.TopeDiarioCorriente, tasa.CorrienteTopada, suspendida);
            }
            else
            {
                var delPeriodo = cuotas[^1].Numero;
                foreach (var q in cuotas)
                    if (q.Vencimiento >= d) { delPeriodo = q.Numero; break; }
                var noVencido = 0m;
                // 2026-11-27 (feature 028, R4, T060): la cuota que dejó una cancelación salvo la cuota causada ya lleva el interés del período completo: su
                // capital no causa interés corriente mientras no esté vencida.
                // 2026-11-27 (feature 028, D13 ajustada): en la proyección del interés proporcional sólo entra el capital de la cuota que se deja.
                for (var i = 0; i < cuotas.Count; i++)
                    if (!ev.Vencidas[i] && !_ctx.Congelada(cuotas[i].Numero, d) && !FueraDeLaBase(cuotas[i].Numero, d))
                        noVencido += _ctx.CapitalPendiente(cuotas[i]);
                if (noVencido > 0m)
                    salida[new ClaveDeCausacion(corriente, delPeriodo)] = new VentanaDeseada(
                        new ParametrosDeVentana(noVencido, tasa.TasaDiariaCorriente, periodo), tasa.CorrienteEA, tasa.TopeDiarioCorriente, tasa.CorrienteTopada, suspendida);
            }
            for (var i = 0; i < cuotas.Count; i++)
            {
                if (!ev.Vencidas[i]) continue;
                var q = cuotas[i];
                // K2: lo descontado y pendiente de giro dentro del umbral no causa mora (FR-114: al deudor no se le imputa).
                var b = _ctx.CapitalPendiente(q) - (ev.CapitalCubierto?[i] ?? 0m);
                // K6b (T1053): con las reglas de vivienda nunca hay mora sobre intereses, aunque la condición sellada lo diga (Ley 546 de 1999).
                if (_c.MoraSobreIntereses && reglas.AdmiteMoraSobreIntereses)
                    b += InteresCorriente(q.Numero, d.AddDays(-1)) - (ev.InteresCubierto?[i] ?? 0m);
                if (b > 0m)
                    salida[new ClaveDeCausacion(mora, q.Numero)] = new VentanaDeseada(
                        new ParametrosDeVentana(b, tasa.TasaDiariaMora, periodo), tasa.MoraEA, tasa.TopeDiarioMora, tasa.MoraTopada, suspendida);
            }
            return (salida, certificada || !_c.UsuraRequerida);
        }

        /// <summary>
        /// La usura del día conocida en R y si está certificada; sin certificar, la última conocida que empezó antes (D11). K6b (T1053): con las
        /// reglas de vivienda, el tope del día es el menor entre la usura y el tope de vivienda que lleguen, y está certificado sólo si lo están
        /// todas las series que llegaron.
        /// </summary>
        private (decimal? Valor, bool Certificada) Usura(DateOnly d)
        {
            if (!reglas.DeVivienda) return DeLaSerie(_usura, d);
            var series = new[] { _usura, _topeDeVivienda }.Where(s => s.Count > 0).Select(s => DeLaSerie(s, d)).ToList();
            if (series.Count == 0) return (null, false);
            var valores = series.Where(s => s.Valor is not null).Select(s => s.Valor!.Value).ToList();
            return (valores.Count == 0 ? null : valores.Min(), series.All(s => s.Certificada));
        }

        private (decimal? Valor, bool Certificada) DeLaSerie(List<ValorDeUsura> serie, DateOnly d)
        {
            var r = entrada.InformacionHasta;
            var vigente = VigenciaBitemporal.Vigente(serie, d, r);
            if (vigente is not null) return (vigente.Ea, true);
            var conocidas = serie.Where(u => u.ConocidaEn <= r).ToList();
            var reemplazadas = conocidas.Where(u => u.SupersedesPublicId is not null).Select(u => u.SupersedesPublicId!.Value).ToHashSet();
            var ultima = conocidas.Where(u => !reemplazadas.Contains(u.PublicId) && u.ValidFrom <= d)
                .OrderByDescending(u => u.ValidFrom).ThenByDescending(u => u.Sequence).FirstOrDefault();
            return (ultima?.Ea, false);
        }

        private EntradaDeTasaDelDia EntradaDeTasa(decimal? usura, DateOnly d)
        {
            // 2026-12-11: la mora del día con las correcciones de la tasa de mora que rigen ese día (DefaultRateCorrection); sin ellas, la sellada.
            var (claseDeMora, moraFija) = _c.MoraDelDia(d);
            return new(_ctx.TasaCorrienteEA, claseDeMora, moraFija, _c.FactorDeMora, usura, _c.SobretasaDeCargos, _c.Convencion, _c.Equivalencia,
                _c.Periodicidad)
            {
                MoraGeneralEA = MoraGeneral(d),
                CorrienteMensual = _ctx.TasaCorrienteMensual,
            };
        }

        /// <summary>
        /// 2026-11-16 (pedido del dueño; feature 024): la tasa general de mora que rige el día <paramref name="d"/> con lo conocido en R (la versión propia
        /// de Cartera: la de <c>ValidFrom</c> más reciente que no pasa de d); nula si no hay o si la que rige está vacía (rige la sellada).
        /// </summary>
        private decimal? MoraGeneral(DateOnly d) =>
            _moraGeneral.Count == 0 ? null : VigenciaBitemporal.VigenteDeCartera(_moraGeneral, d, entrada.InformacionHasta)?.Ea;

        private static T? Vigente<T>(IReadOnlyList<ValorConVigencia<T>> serie, DateOnly d) where T : struct
        {
            ValorConVigencia<T>? mejor = null;
            foreach (var v in serie)
                if (v.Desde <= d && (mejor is null || v.Desde > mejor.Desde)) mejor = v;
            return mejor?.Valor;
        }

        private ExplicacionDeCartera Explicar(PlanDePagos plan, IReadOnlyList<VentanaDeCausacion> ventanas, DateOnly? primerSinUsura)
        {
            var e = new ExplicacionDeCartera()
                .Linea($"Reglas {reglas.Version}: {reglas.Descripcion}")
                .Linea($"Reconstrucción a {ExplicacionDeCartera.Fecha(fecha)} con la información hasta {entrada.InformacionHasta:yyyy-MM-dd'T'HH:mm:ss}; "
                    + $"plan de {plan.Cuotas.Count} cuotas (la regenerada desde la {plan.PrimeraCuotaRegenerada}).");
            if (primerSinUsura is { } f)
                e.Linea($"Sin usura certificada desde el {ExplicacionDeCartera.Fecha(f)}: se proyectó con la última conocida; la liquidación vale hasta el "
                    + $"{ExplicacionDeCartera.Fecha(f.AddDays(-1))}.");
            foreach (var v in ventanas)
            {
                if (v.Desde >= fecha) continue;
                var hasta = v.Hasta is { } h && h < fecha ? h : fecha;
                var dias = ContadorDeDias.Dias(_c.Convencion, v.Desde, hasta);
                e.Tramo(new TramoDeCartera(v.Desde, hasta, dias, v.Parametros.TasaDiaria, v.Parametros.Base,
                    Causacion.Acumulado(v.Parametros.Base, v.Parametros.TasaDiaria, dias, _c.Equivalencia), v.Clave.Concepto.ToString(), v.Clave.Cuota,
                    v.Deseada.TasaEA, v.Deseada.TopeDiario, v.Deseada.Topada, v.Deseada.Suspendida));
            }
            return e;
        }
    }

    private sealed class InterpreteDeDesembolso : IInterpreteDeOperacion
    {
        public void Aplicar(ContextoDeReconstruccion contexto, EntradaDeOperacion operacion)
        {
            var monto = operacion.Monto ?? throw new ArgumentException("Un desembolso lleva su monto.", nameof(operacion));
            if (contexto.Plan is null)
            {
                var plan = contexto.Entrada.Plan ?? throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoOrigenInvalido,
                    "El primer desembolso necesita el plan pactado.", "operation", operacion.Id));
                if (plan.Monto != monto || plan.FechaDesembolso != operacion.FechaValor)
                    throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoOrigenInvalido,
                        "El plan pactado es el del primer tramo: su monto y su fecha son los del desembolso.", "operation", operacion.Id));
                // K6b (T1053): el plan lleva la versión de reglas sellada en las condiciones (la de vivienda en un crédito de vivienda).
                var version = contexto.Condiciones.RulesVersion;
                // 2026-11-24 (feature 025, HU2): la base de la tasa es la de las condiciones selladas.
                if (contexto.TasaCorrienteMensual is { } mv) plan = plan with { TasaMensual = mv };
                contexto.CambiarPlan(GeneradorDePlan.Generar(VersionesDeReglas.EsConocida(version) ? plan with { RulesVersion = version } : plan));
            }
            else
            {
                contexto.RegenerarPlan(new EntradaDeRegeneracion(operacion.FechaValor) { CambioDeCapital = monto });
            }
            contexto.AgregarFila(new MovimientoDeLibro(operacion.FechaValor, LoanTransactionKind.Disbursement, LoanConcept.Principal, null, monto)
            {
                OperacionId = operacion.Id,
            });
        }
    }

    private sealed class InterpreteDeSaldoInicial : IInterpreteDeOperacion
    {
        public void Aplicar(ContextoDeReconstruccion contexto, EntradaDeOperacion operacion)
        {
            if (contexto.Plan is not null)
                throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoOrigenInvalido,
                    "El saldo inicial es el primer hecho de un crédito migrado.", "operation", operacion.Id));
            var c = contexto.Condiciones;
            var capital = operacion.Saldos.Where(s => s.Concepto == LoanConcept.Principal).Sum(s => s.Monto);
            contexto.CambiarPlan(GeneradorDePlan.DesdeMigracion(new EntradaDePlanMigrado(operacion.FechaValor, capital, operacion.CuotasMigradas,
                c.Periodicidad, contexto.Entrada.Plan?.Sistema ?? AmortizationSystem.LevelPayment, c.TasaEfectivaAnual, c.Convencion, c.Equivalencia, c.Redondeo)
            {
                RulesVersion = VersionesDeReglas.EsConocida(c.RulesVersion) ? c.RulesVersion : VersionesDeReglas.Vigente,
                TasaMensual = contexto.TasaCorrienteMensual,
            }));
            foreach (var s in operacion.Saldos)
            {
                contexto.AgregarFila(new MovimientoDeLibro(operacion.FechaValor, LoanTransactionKind.OpeningBalance, s.Concepto, s.Cuota, s.Monto)
                {
                    OperacionId = operacion.Id,
                });
                if (s.Concepto != LoanConcept.Principal) contexto.SumarSaldo(s.Concepto, s.Cuota, s.Monto);
            }
        }
    }

    private sealed class InterpreteDeReajuste : IInterpreteDeOperacion
    {
        public void Aplicar(ContextoDeReconstruccion contexto, EntradaDeOperacion operacion)
        {
            var c = contexto.Condiciones;
            var ea = operacion.TasaEfectivaAnual
                ?? Rates.TasaDelDia.TasaVariable(operacion.Indice ?? throw new ArgumentException("Un reajuste lleva el índice o la tasa.", nameof(operacion)),
                    c.Margen, c.Piso, c.Techo);
            contexto.CambiarTasa(ea);
            contexto.RegenerarPlan(new EntradaDeRegeneracion(operacion.FechaValor) { NuevaTasaEfectivaAnual = ea });
        }
    }

    /// <summary>
    /// Un pago o un cobro provisional (US5, T0535): la distribución se recalcula desde su decisión sobre el estado a su fecha valor con la
    /// prelación sellada, y se asienta. Un pago a una cuota específica que se aceptó y que un pago fechado atrás dejó «fuera de orden» se
    /// redistribuye igual, y si su cuota ya no existe (un abono fechado atrás redujo el plazo) como valor libre: lo que se validó al aplicar
    /// no se vuelve a juzgar al reconstruir.
    /// </summary>
    private sealed class InterpreteDePago : IInterpreteDeOperacion
    {
        public void Aplicar(ContextoDeReconstruccion contexto, EntradaDeOperacion operacion)
        {
            // Sin su decisión el pago no se puede redistribuir: el crédito falla como con una clase sin intérprete, a propósito.
            var pago = operacion.Contenido as ContenidoDePago
                ?? (operacion.Monto is { } monto ? new ContenidoDePago(PaymentModality.FreeAmount, monto) : null)
                ?? throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoOperacionNoSoportada,
                    "El pago no trae su decisión (modalidad y valor): la reconstrucción no lo puede redistribuir.", "operation", operacion.Id));
            // Un pago que volvió entero al recaudador como excedente (D5: la cuota ya estaba pagada por otro medio) deja la operación como
            // constancia y nada en el crédito. Fase 9: la reconstrucción lo distribuía por cero y la aprobación de la nómina terminaba en un 500.
            if (pago.Valor <= 0m) return;
            var estado = contexto.Instantanea(operacion.FechaValor);
            // 2026-11-16: con la cuota completa sellada en su decisión, la cancelación cobra el interés de la cuota en curso con la proyección de la
            // causación a la fecha valor (la misma función que al simular y al aplicar).
            // 2026-11-24 (feature 025, fase 5): con el período calendario sellado en su decisión.
            var solicitud = new SolicitudDeDistribucion(pago.Modalidad, pago.Valor, operacion.FechaValor)
            {
                Eleccion = pago.Eleccion, Cuota = pago.Cuota, CuotaCompleta = pago.CuotaCompleta, PeriodoCalendario = pago.PeriodoCalendario,
                // 2026-11-27 (feature 028, D13 ajustada): la cuota dejada con el interés proporcional, como lo selló su decisión.
                CuotaDejadaProporcional = pago.CuotaDejadaProporcional,
                // 2026-12-01 (pedido del dueño): el abono inmediato, como lo selló su decisión.
                AbonoInmediato = pago.AbonoInmediato,
            };
            // 2026-11-16 (pedido del dueño): con el orden de rubros sellado en su decisión; sin él, la prelación de la línea, la de siempre.
            var prelacion = contexto.PrelacionCon(pago.Rubros);
            switch (AplicadorDePagos.Problema(estado, solicitud, prelacion)?.Codigo)
            {
                case AplicadorDePagos.CodigoCuotaEspecificaBloqueada:
                    prelacion = prelacion.PermitiendoCuotaFueraDeOrden();
                    break;
                case AplicadorDePagos.CodigoModalidadNoAdmitida:
                    // La cuota ya no existe (un abono fechado atrás redujo el plazo): el valor se redistribuye como valor libre.
                    solicitud = solicitud with { Modalidad = PaymentModality.FreeAmount, Cuota = null };
                    break;
            }
            contexto.AsentarPago(operacion, AplicadorDePagos.Distribuir(estado, solicitud, prelacion, contexto.Condiciones.Redondeo));
            contexto.SellarRubros(pago.Rubros);
        }
    }

    /// <summary>
    /// La resolución de un saldo a favor o de un anticipo (US5, T0535; FR-076, FR-083): lo baja (<c>CreditBalanceSettled</c>) y, si se aplica
    /// como abono extraordinario, lo distribuye como tal con la elección del deudor; lo que de ese abono sobraría sigue como saldo a favor.
    /// Más de lo disponible: <see cref="CodigoSaldoInsuficiente"/>.
    /// </summary>
    private sealed class InterpreteDeResolucion : IInterpreteDeOperacion
    {
        public void Aplicar(ContextoDeReconstruccion contexto, EntradaDeOperacion operacion)
        {
            var r = operacion.Contenido as ContenidoDeResolucion
                ?? throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoOperacionNoSoportada,
                    "La resolución no trae el concepto y el monto: la reconstrucción no la puede aplicar.", "operation", operacion.Id));
            if (r.Concepto is not (LoanConcept.CreditBalance or LoanConcept.Advance))
                throw new ArgumentException("Se resuelve un saldo a favor o un anticipo.", nameof(operacion));
            if (r.Monto <= 0m) throw new ArgumentException("La resolución es por un monto mayor que cero.", nameof(operacion));
            var fuentes = contexto.SaldosFueraDeCausacion.Where(s => s.Key.Item1 == r.Concepto && s.Value > 0m)
                .OrderBy(s => s.Key.Item2 is null ? 0 : 1).ThenBy(s => s.Key.Item2).Select(s => (Cuota: s.Key.Item2, Monto: s.Value)).ToList();
            var disponible = fuentes.Sum(f => f.Monto);
            if (r.Monto > disponible)
                throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoSaldoInsuficiente,
                    $"Se pidió resolver {ExplicacionDeCartera.Numero(r.Monto)} y hay {ExplicacionDeCartera.Numero(disponible)}.", "available", disponible));
            var v = operacion.FechaValor;
            if (r.ComoAbonoACapital)
            {
                if (r.Concepto != LoanConcept.CreditBalance || r.Eleccion is null)
                    throw new ArgumentException("Sólo un saldo a favor se aplica como abono, y con la elección del deudor.", nameof(operacion));
                // 2026-11-16 (decisión del dueño): si el abono termina cancelando, con la cuota completa sellada cobra el interés de la cuota en curso
                // como cualquier cancelación, y reparte con el orden de rubros sellado.
                var d = AplicadorDePagos.Distribuir(contexto.Instantanea(v),
                    new SolicitudDeDistribucion(PaymentModality.ExtraordinaryPrincipal, r.Monto, v) { Eleccion = r.Eleccion, CuotaCompleta = r.CuotaCompleta },
                    contexto.PrelacionCon(r.Rubros), contexto.Condiciones.Redondeo);
                contexto.Mover(v, LoanTransactionKind.CreditBalanceSettled, LoanConcept.CreditBalance, null, -d.Aplicado, operacion.Id);
                contexto.AsentarPago(operacion, d);
                contexto.SellarRubros(r.Rubros);
                return;
            }
            var queda = r.Monto;
            foreach (var (cuota, monto) in fuentes)
            {
                var t = Math.Min(monto, queda);
                if (t <= 0m) break;
                contexto.Mover(v, LoanTransactionKind.CreditBalanceSettled, r.Concepto, cuota, -t, operacion.Id);
                queda -= t;
            }
        }
    }
}

