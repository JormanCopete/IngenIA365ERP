using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Schedules;

namespace IngenIA365ERP.Domain.Lending.Replay;

/// <summary>
/// Lo que trae una operación <c>MigratedLoadCorrection</c> (2026-12-02, pedido del dueño): el primer vencimiento nuevo de las cuotas pendientes al corte
/// (nulo = no cambia) y si se quita el interés corriente que se cargó. Va en <see cref="EntradaDeOperacion.Contenido"/>; lo arma
/// <c>CargadorDeReconstruccion</c> desde la decisión que guarda la operación. (nuevo)
/// </summary>
public sealed record ContenidoDeCorreccionDeLaCarga(DateOnly? PrimerVencimiento, bool QuitarInteresCargado);

/// <summary>
/// Cómo aplica la reconstrucción la corrección de un crédito de la carga (2026-12-02, pedido del dueño, COOFLOPAL: el plano traía el primer descuento
/// corrido y una línea sin interés se cargó con tasa). En la fecha valor de la operación —el corte—:
/// <list type="bullet">
/// <item><b>interés cargado</b>: cada saldo de interés corriente (también en suspenso) que el crédito traía al corte sale con una fila
/// <c>OpeningBalance</c> negativa de la operación —un saldo inicial que no debió cargarse—;</item>
/// <item><b>primer vencimiento</b>: el plan migrado se vuelve a armar con la misma regla de la carga (<see cref="GeneradorDePlan.DesdeMigracion"/>) con la
/// primera cuota pendiente venciendo en la fecha nueva y cada una de las siguientes un período después; cada cuota conserva su número y su capital, y las
/// ya vencidas al corte no cambian.</item>
/// </list>
/// La tasa no va aquí: la corrección de la tasa es una versión de condiciones <c>CutoverCorrection</c>, que rige desde el corte en toda la reconstrucción.
/// No escribe más filas. (nuevo)
/// </summary>
public sealed class InterpreteDeCorreccionDeLaCarga : IInterpreteDeOperacion
{
    public const string CodigoInvalido = "Lending.MigratedCorrection.Invalid";

    /// <summary>El interés corriente que la corrección quita del saldo inicial.</summary>
    public static IReadOnlySet<LoanConcept> InteresCorriente { get; } = new HashSet<LoanConcept>
    {
        LoanConcept.CurrentInterest, LoanConcept.CurrentInterestInSuspense,
    };

    public void Aplicar(ContextoDeReconstruccion contexto, EntradaDeOperacion operacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(operacion);
        var c = operacion.Contenido as ContenidoDeCorreccionDeLaCarga
            ?? throw new ReglaDeCarteraException(ProblemaDeCartera.Con(ReconstruccionDeCredito.CodigoOperacionNoSoportada,
                "La corrección de la carga no trae qué corrige: la reconstrucción no la puede aplicar.", "operation", operacion.Id));
        var plan = contexto.Plan
            ?? throw new ReglaDeCarteraException(ProblemaDeCartera.Con(ReconstruccionDeCredito.CodigoOrigenInvalido,
                "La corrección de la carga es de un crédito migrado que ya existe.", "operation", operacion.Id));
        var v = operacion.FechaValor;
        if (c.QuitarInteresCargado)
        {
            var estado = contexto.Instantanea(v);
            foreach (var s in estado.Saldos.Where(s => InteresCorriente.Contains(s.Concepto) && s.Valor > 0m).ToList())
                contexto.Mover(v, LoanTransactionKind.OpeningBalance, s.Concepto, s.Cuota, -s.Valor, operacion.Id);
        }
        if (c.PrimerVencimiento is { } fecha)
            contexto.CambiarPlan(Correr(plan, fecha, contexto.Condiciones, contexto.Entrada.Plan?.Sistema ?? AmortizationSystem.LevelPayment,
                contexto.TasaCorrienteMensual));
    }

    /// <summary>
    /// El plan migrado con su primera cuota venciendo en <paramref name="primerVencimiento"/> y cada una de las siguientes un período después (mensual: el
    /// mismo día de los meses siguientes). Todas las cuotas del plan migrado estaban pendientes al corte —la carga sólo trae lo que se debe—, también la que
    /// se cargó con un vencimiento anterior al corte (2026-12-02, COOFLOPAL: ventas con el primer descuento corrido que quedaron vencidas sin estarlo): por eso
    /// se corren todas desde la primera. La primera conserva su inicio si es anterior al vencimiento nuevo. Lanza <see cref="CodigoInvalido"/> si la fecha no
    /// es posterior al corte, si el plan no tiene cuotas o si varias cuotas no son mensuales.
    /// </summary>
    public static PlanDePagos Correr(PlanDePagos plan, DateOnly primerVencimiento, CondicionesDeCredito condiciones, AmortizationSystem sistema,
        decimal? tasaMensual)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(condiciones);
        var corte = plan.Entrada.FechaDesembolso;
        if (primerVencimiento <= corte)
            throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoInvalido,
                $"El primer vencimiento corregido tiene que ser posterior al corte ({corte:yyyy-MM-dd}).", "firstDueDate", primerVencimiento));
        var pendientes = plan.Cuotas.Select(q => q.Numero).ToList();
        if (pendientes.Count == 0)
            throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoInvalido,
                "El crédito no tiene cuotas en su plan: no hay primer vencimiento que corregir.", "firstDueDate", primerVencimiento));
        if (pendientes.Count > 1 && condiciones.Periodicidad != RepaymentPeriodicity.Monthly)
            throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoInvalido,
                "El primer vencimiento sólo se corrige en un crédito mensual cuando tiene varias cuotas pendientes.", "firstDueDate", primerVencimiento));
        var primera = pendientes[0];
        var cuotas = plan.Cuotas.Select(q =>
        {
            if (q.Numero < primera) return new CuotaMigrada(q.Numero, q.Vencimiento, q.Capital) { Desde = q.Desde };
            var k = pendientes.IndexOf(q.Numero);
            var vence = primerVencimiento.AddMonths(k);
            return new CuotaMigrada(q.Numero, vence, q.Capital) { Desde = q.Numero == primera && q.Desde < primerVencimiento ? q.Desde : (DateOnly?)null };
        }).ToList();
        return GeneradorDePlan.DesdeMigracion(new EntradaDePlanMigrado(corte, cuotas.Sum(q => q.Capital), cuotas, condiciones.Periodicidad, sistema,
            condiciones.TasaEfectivaAnual, condiciones.Convencion, condiciones.Equivalencia, condiciones.Redondeo)
        {
            RulesVersion = plan.RulesVersion,
            TasaMensual = tasaMensual,
        });
    }
}
