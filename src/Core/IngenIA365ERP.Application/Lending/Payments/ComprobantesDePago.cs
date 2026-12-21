using IngenIA365ERP.Application.Common.Integration.Contracts.Lending;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Payments;
using IngenIA365ERP.Domain.Lending.Replay;
using IngenIA365ERP.Domain.Lending.Schedules;

namespace IngenIA365ERP.Application.Lending.Payments;

/// <summary>
/// Lo que el contrato, la simulación de pantalla y el reverso muestran de un pago (feature 013, US5, bloque 9B; interfaces §3.4–§3.9): saldos,
/// plan resumido, distribución y la simulación con su huella. Los enums del puerto valen lo mismo que los del motor (DT §2.7,
/// <c>LosEnumsDelContratoNumeranComoElDominio</c>), así que se traducen por su número. Puro. (nuevo)
/// </summary>
public static class ComprobantesDePago
{
    private static readonly LoanConcept[] Cobrables =
    [
        LoanConcept.Principal, LoanConcept.CurrentInterest, LoanConcept.DefaultInterest, LoanConcept.CurrentInterestInSuspense,
        LoanConcept.DefaultInterestInSuspense, LoanConcept.Insurance, LoanConcept.CollectionFee, LoanConcept.OtherCharge,
        LoanConcept.Administration,
    ];

    public static ModalidadDePago Modalidad(PaymentModality m) => (ModalidadDePago)(int)m;

    public static PaymentModality Modalidad(ModalidadDePago m) => (PaymentModality)(int)m;

    public static EleccionDeAbono? Eleccion(PrepaymentChoice? e) => e is null ? null : (EleccionDeAbono)(int)e.Value;

    public static PrepaymentChoice? Eleccion(EleccionDeAbono? e) => e is null ? null : (PrepaymentChoice)(int)e.Value;

    public static ConceptoDeObligacion Concepto(LoanConcept c) => (ConceptoDeObligacion)(int)c;

    public static LoanConcept Concepto(ConceptoDeObligacion c) => (LoanConcept)(int)c;

    public static EstadoDeObligacion Estado(LoanStatus s) => (EstadoDeObligacion)(int)s;

    /// <summary>
    /// Lo exigible a la fecha del estado: todo lo cobrable de las cuotas que vencen hasta ese día (y lo que no es de una cuota). 2026-11-24 (feature 025,
    /// fase 5, D3): con <paramref name="periodoCalendario"/>, también lo causado (todo menos el capital) de la cuota del tramo en curso, que un abono cubre
    /// primero (<see cref="AplicadorDePagos.CuotasDelTramoEnCurso"/>).
    /// </summary>
    public static decimal Exigible(EstadoDelCredito e, bool incluyeElDia = true, bool periodoCalendario = false)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Plan is null) return 0m;
        var vencidas = e.Plan.Cuotas.Where(c => incluyeElDia ? c.Vencimiento <= e.Fecha : c.Vencimiento < e.Fecha).Select(c => c.Numero).ToHashSet();
        var delTramo = periodoCalendario ? AplicadorDePagos.CuotasDelTramoEnCurso(e.Plan, e.Fecha) : new HashSet<int>();
        return e.Saldos.Where(s => Cobrables.Contains(s.Concepto) && s.Valor > 0m
                                   && (s.Cuota is null
                                       ? s.Concepto != LoanConcept.Principal
                                       : vencidas.Contains(s.Cuota.Value) || (s.Concepto != LoanConcept.Principal && delTramo.Contains(s.Cuota.Value))))
            .Sum(s => s.Valor);
    }

    /// <summary>
    /// La cuota del ciclo: lo exigible más la próxima cuota por vencer (capital pendiente, interés y seguro del plan y, desde el 2026-11-16, los otros cargos que
    /// el libro ya lleva en ella: lo mismo que cobra la modalidad, <see cref="AplicadorDePagos.ValorDeCuota"/>).
    /// </summary>
    /// <summary>
    /// 2026-11-16 (pedido del dueño; feature 024, fase 4): lo reconocido al inicio del ciclo y todavía no causado de la cuota del ciclo (la próxima que vence):
    /// lo que la caja suma a lo causado para mostrarla como la cuota del período, completa. Cero si no está reconocida. (nuevo)
    /// </summary>
    public static decimal ReconocidoDelCiclo(EstadoDelCredito e, bool periodoCalendario = false)
    {
        ArgumentNullException.ThrowIfNull(e);
        return CuotaDelPeriodo(e, periodoCalendario) is { } proxima ? e.ReconocidoPendiente(proxima.Numero) : 0m;
    }

    /// <remarks>
    /// 2026-11-24 (feature 025, fase 5, HU5): con <paramref name="periodoCalendario"/>, la cuota del período es la que vence en el tramo del calendario en curso
    /// (<see cref="CuotaDelPeriodo"/>), menos lo que de ella ya va en lo exigible (su causado); si ya venció o no la hay, la cuota del ciclo es lo exigible y
    /// pagar la siguiente es un anticipo.
    /// </remarks>
    public static decimal CuotaDelCiclo(EstadoDelCredito e, bool periodoCalendario = false)
    {
        ArgumentNullException.ThrowIfNull(e);
        var exigible = Exigible(e, periodoCalendario: periodoCalendario);
        var proxima = CuotaDelPeriodo(e, periodoCalendario);
        if (proxima is null) return exigible;
        var yaExigible = periodoCalendario
            ? e.Saldos.Where(s => s.Cuota == proxima.Numero && s.Concepto != LoanConcept.Principal && Cobrables.Contains(s.Concepto) && s.Valor > 0m).Sum(s => s.Valor)
            : 0m;
        return exigible + Math.Max(0m, AplicadorDePagos.ValorDeCuota(e, proxima) - yaExigible);
    }

    /// <summary>
    /// 2026-11-24 (feature 025, fase 5, HU5): la cuota del período por vencer a la fecha del estado: la próxima que vence (el ciclo de la cuota) o, por período
    /// calendario, la que vence en el tramo en curso (nula si ya venció o el tramo no tiene cuota). (nuevo)
    /// </summary>
    public static CuotaDelPlan? CuotaDelPeriodo(EstadoDelCredito e, bool periodoCalendario = false)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Plan is null) return null;
        if (!periodoCalendario) return e.Plan.Cuotas.FirstOrDefault(c => c.Vencimiento > e.Fecha);
        var delTramo = AplicadorDePagos.CuotasDelTramoEnCurso(e.Plan, e.Fecha);
        return e.Plan.Cuotas.FirstOrDefault(c => delTramo.Contains(c.Numero));
    }

    /// <summary>
    /// 2026-11-16 (pedido del dueño): las cuotas del plan a la fecha del estado para el detalle de la caja (<c>DetalleAsync</c>): capital, interés y seguro del
    /// plan, los otros cargos del libro, lo que todavía debe, lo anticipado y lo que cuesta anticiparla (<see cref="AplicadorDePagos.ValorParaAnticipar"/>, lo
    /// mismo que toma la cuota específica). Puro. (nuevo)
    /// </summary>
    /// <remarks>
    /// 2026-11-26 (pedido del dueño): con <paramref name="periodoCalendario"/>, cada cuota del tramo en curso dice cuánto de ella ya es exigible
    /// (<see cref="CuotaDeObligacionDto.DueInPeriod"/>: lo causado que no es capital, lo mismo que <see cref="Exigible"/> suma de ella).
    /// </remarks>
    /// <remarks>
    /// 2026-12-03 (COOFLOPAL, 65-10859): con <paramref name="abonoInmediato"/>, la cuota que lleva el último capital vale lo que el libro trae de ella
    /// (<see cref="AplicadorDePagos.ValorParaAnticipar(EstadoDelCredito, int, bool)"/>), lo mismo que cobra la cuota específica.
    /// </remarks>
    public static IReadOnlyList<CuotaDeObligacionDto> Cuotas(EstadoDelCredito e, bool periodoCalendario = false, bool abonoInmediato = false)
    {
        ArgumentNullException.ThrowIfNull(e);
        var delTramo = periodoCalendario && e.Plan is not null ? AplicadorDePagos.CuotasDelTramoEnCurso(e.Plan, e.Fecha) : new HashSet<int>();
        // 2026-11-26 (pedido del dueño): la cuota del período en curso (el ciclo de la cuota o el tramo del calendario); las demás por vencer no han empezado.
        var delPeriodo = CuotaDelPeriodo(e, periodoCalendario)?.Numero;
        var salida = new List<CuotaDeObligacionDto>();
        foreach (var c in e.Plan?.Cuotas ?? [])
        {
            var otros = AplicadorDePagos.OtrosDeCuota(e, c.Numero);
            var anticipado = Math.Max(0m, e.Saldo(LoanConcept.Advance, c.Numero));
            string estado;
            decimal debe, paraAnticipar = 0m;
            IReadOnlyDictionary<string, decimal>? porConcepto = null;
            if (c.Vencimiento <= e.Fecha)
            {
                var deLaCuota = e.Saldos.Where(s => s.Cuota == c.Numero && Cobrables.Contains(s.Concepto) && s.Valor > 0m).ToList();
                debe = deLaCuota.Sum(s => s.Valor);
                // 2026-12-20 (pedido del dueño): lo que debe por concepto, para ver todos sus rubros (mora incluida) en la nota de ajuste.
                porConcepto = deLaCuota.GroupBy(s => s.Concepto).ToDictionary(g => Concepto(g.Key).ToString(), g => g.Sum(s => s.Valor));
                estado = debe <= 0m ? "Paid" : c.Vencimiento == e.Fecha ? "DueToday" : "PastDue";
            }
            else
            {
                var valor = AplicadorDePagos.ValorDeCuota(e, c);
                paraAnticipar = AplicadorDePagos.ValorParaAnticipar(e, c.Numero, abonoInmediato);
                debe = paraAnticipar;
                estado = valor <= 0m ? "Paid" : paraAnticipar <= 0m ? "Covered" : "Upcoming";
                if (estado != "Upcoming") paraAnticipar = 0m;
            }
            // 2026-11-16 (feature 024, fase 2): la administración, aparte del seguro y dentro del total.
            // 2026-11-16 (feature 024, fase 4): lo reconocido al inicio del ciclo y todavía no causado de la cuota.
            salida.Add(new CuotaDeObligacionDto(c.Numero, c.Vencimiento, estado, c.Capital, c.Interes, c.Seguro, otros,
                c.Capital + c.Interes + c.Seguro + c.Administracion + otros, debe, anticipado, paraAnticipar)
            {
                Administration = c.Administracion, Recognized = e.ReconocidoPendiente(c.Numero),
                DueInPeriod = delTramo.Contains(c.Numero) ? ExigibleDelTramo(e, c.Numero) : 0m,
                InCurrentPeriod = c.Numero == delPeriodo,
                OwedByConcept = porConcepto,
            });
        }
        return salida;
    }

    /// <summary>
    /// 2026-11-26: lo exigible de la cuota <paramref name="numero"/> del tramo en curso por período calendario: lo cobrable que no es capital (lo mismo que
    /// <see cref="Exigible"/> suma de ella). (nuevo)
    /// </summary>
    private static decimal ExigibleDelTramo(EstadoDelCredito e, int numero) =>
        e.Saldos.Where(s => s.Cuota == numero && s.Concepto != LoanConcept.Principal && Cobrables.Contains(s.Concepto) && s.Valor > 0m).Sum(s => s.Valor);

    /// <summary>2026-11-16: los saldos por concepto distintos de cero, con su nombre en español, en el orden del enum. (nuevo)</summary>
    public static IReadOnlyList<SaldoPorConceptoDto> SaldosPorConcepto(EstadoDelCredito e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return [.. e.SaldosPorConcepto.Select(kv => new SaldoPorConceptoDto(Concepto(kv.Key).ToString(), Reports.TextosDeInformesDeCartera.Concepto(kv.Key), kv.Value))];
    }

    /// <summary>Los saldos de la obligación a la fecha del estado.</summary>
    public static SaldosDeObligacionDto Saldos(EstadoDelCredito e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new SaldosDeObligacionDto(
            e.Saldo(LoanConcept.Principal), e.Saldo(LoanConcept.CurrentInterest), e.Saldo(LoanConcept.DefaultInterest),
            e.Saldo(LoanConcept.CurrentInterestInSuspense) + e.Saldo(LoanConcept.DefaultInterestInSuspense),
            e.Saldo(LoanConcept.Insurance), e.Saldo(LoanConcept.CollectionFee) + e.Saldo(LoanConcept.OtherCharge),
            e.Anticipo, e.SaldoAFavor, Exigible(e, incluyeElDia: false), Exigible(e), Math.Max(0m, e.ValorParaCancelar), e.AlturaDeMora.Dias)
        {
            // 2026-11-16 (feature 024, fase 2): la administración, aparte del seguro y de los cargos.
            Administration = e.Saldo(LoanConcept.Administration),
        };
    }

    /// <summary>El plan resumido; nulo si no hay plan.</summary>
    public static PlanResumidoDto? Plan(PlanDePagos? plan, DateOnly? desde = null)
    {
        if (plan is null) return null;
        // 2026-11-16 (feature 024, fase 2): la administración va en «otros» (el plan no tiene otros cargos), dentro del total.
        var cuotas = plan.Cuotas.Select(c => new CuotaDelPlanDto(c.Numero, c.Vencimiento, c.Capital, c.Interes, c.Seguro, c.Administracion, c.Total)).ToList();
        var proxima = plan.Cuotas.FirstOrDefault(c => desde is null || c.Vencimiento > desde.Value);
        return new PlanResumidoDto(plan.Cuotas.Count, plan.CuotaNivelada ?? proxima?.Total ?? 0m, proxima?.Vencimiento, plan.Cuotas.LastOrDefault()?.Vencimiento,
            cuotas);
    }

    /// <summary>El resumen del plan en un hecho (<c>LoanPlanSummaryV1</c>).</summary>
    public static LoanPlanSummaryV1? PlanDelHecho(PlanDePagos? plan, int version, string periodicidad)
    {
        if (plan is null || plan.Cuotas.Count == 0) return null;
        return new LoanPlanSummaryV1
        {
            ScheduleVersion = version,
            AmortizationSystem = plan.Entrada.Sistema.ToString(),
            Periodicity = periodicidad,
            InstallmentCount = plan.Cuotas.Count,
            InstallmentAmount = plan.CuotaNivelada ?? plan.Cuotas[0].Total,
            FirstDueDate = plan.Cuotas[0].Vencimiento,
            FinalDueDate = plan.Cuotas[^1].Vencimiento,
            AnnualEffectiveRate = plan.Entrada.TasaEfectivaAnual,
            DayCountConvention = plan.Entrada.Convencion.ToString(),
            RulesVersion = plan.RulesVersion,
        };
    }

    /// <summary>La distribución por cuota y concepto (lo cubierto y el anticipo del mismo crédito que usó una cancelación).</summary>
    public static IReadOnlyList<LineaDeDistribucionDto> Lineas(DistribucionDePago d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return [.. d.Lineas.Select(l => new LineaDeDistribucionDto(l.Cuota, Concepto(l.Concepto), l.Monto))];
    }

    /// <summary>La simulación de un pago (o una alternativa del abono) con su huella (T32).</summary>
    public static SimulacionDePagoDto Simulacion(Guid obligacion, DistribucionDePago d, string simulationId, EstadoDelCredito despues,
        IReadOnlyList<SimulacionDePagoDto> alternativas, IReadOnlyList<string> avisos) =>
        new(simulationId, obligacion, Modalidad(d.Modalidad), d.Valor, d.FechaValor, Eleccion(d.Eleccion), d.Aplicado, d.Anticipo, d.SaldoAFavor,
            d.Excedente, Lineas(d), Saldos(despues), Plan(d.PlanNuevo, d.FechaValor), alternativas, avisos);

    /// <summary>¿Dos distribuciones cubren lo mismo? (para saber qué pagos posteriores se redistribuyeron.)</summary>
    public static bool MismaDistribucion(DistribucionDePago a, DistribucionDePago b) =>
        Clave(a) == Clave(b);

    private static string Clave(DistribucionDePago d) =>
        string.Join("|", d.Lineas.OrderBy(l => l.Cuota ?? 0).ThenBy(l => (int)l.Concepto).Select(l => $"{l.Cuota}:{(int)l.Concepto}:{l.Monto}"))
        + $"|A{d.Anticipo}:{d.CuotaDelAnticipo}|S{d.SaldoAFavor}|E{d.Excedente}|U" + string.Join(",", d.AnticipoUsado.Select(u => $"{u.Cuota}:{u.Monto}"))
        // 2026-11-16: el interés de la cuota en curso que cobra una cancelación con la cuota completa (sólo si lo hay).
        + (d.InteresPorCausar.Count == 0 ? string.Empty
            : "|I" + string.Join(",", d.InteresPorCausar.OrderBy(l => l.Cuota ?? 0).ThenBy(l => (int)l.Concepto).Select(l => $"{l.Cuota}:{(int)l.Concepto}:{l.Monto}")))
        // 2026-11-27 (feature 028, R4): la cuota que dejó la cancelación salvo la cuota causada y el interés que se causó en ella (sólo si la hay).
        + (d.CuotaDejada is not { } dejada ? string.Empty
            : $"|D{dejada}:" + string.Join(",", d.InteresDeLaCuotaDejada.OrderBy(l => l.Cuota ?? 0).ThenBy(l => (int)l.Concepto).Select(l => $"{l.Cuota}:{(int)l.Concepto}:{l.Monto}")));

    /// <summary>Lo que cambió en la distribución de un pago (después − antes) por concepto y cuota, para <c>reallocations</c> (suma cero).</summary>
    public static IReadOnlyList<ConceptAmountV1> Reasignacion(DistribucionDePago antes, DistribucionDePago despues)
    {
        static IEnumerable<(int? Cuota, LoanConcept Concepto, decimal Monto)> Partes(DistribucionDePago d) =>
            d.Lineas.Select(l => (l.Cuota, l.Concepto, l.Monto))
                .Concat(d.Anticipo != 0m ? [(d.CuotaDelAnticipo, LoanConcept.Advance, d.Anticipo)] : [])
                .Concat(d.SaldoAFavor != 0m ? [((int?)null, LoanConcept.CreditBalance, d.SaldoAFavor)] : [])
                .Concat(d.AnticipoUsado.Select(u => (u.Cuota, LoanConcept.Advance, -u.Monto)));
        return Partes(despues).Concat(Partes(antes).Select(p => (p.Cuota, p.Concepto, Monto: -p.Monto)))
            .GroupBy(p => (p.Cuota, p.Concepto))
            .Select(g => new ConceptAmountV1 { Concept = g.Key.Concepto.ToString(), InstallmentNumber = g.Key.Cuota, Amount = g.Sum(p => p.Monto) })
            .Where(m => m.Amount != 0m)
            .OrderBy(m => m.InstallmentNumber ?? 0).ThenBy(m => m.Concept, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>La huella de simulación de la distribución (atajo de <see cref="MotorDeCartera.HuellaDeSimulacion"/>).</summary>
    public static string Huella(Guid credito, string rulesVersion, DistribucionDePago d) => MotorDeCartera.HuellaDeSimulacion(credito, rulesVersion, d);
}
