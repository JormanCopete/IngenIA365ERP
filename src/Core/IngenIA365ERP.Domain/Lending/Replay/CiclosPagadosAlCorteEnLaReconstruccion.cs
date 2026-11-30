using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Schedules;

namespace IngenIA365ERP.Domain.Lending.Replay;

/// <summary>
/// Lo que trae una operación <c>PrepaidCyclesAtCutoff</c> (2026-11-29, pedido del dueño): cuántos ciclos pagó el deudor por adelantado en el sistema
/// anterior. Va en <see cref="EntradaDeOperacion.Contenido"/>; lo arma <c>CargadorDeReconstruccion</c> desde la decisión que guarda la operación. (nuevo)
/// </summary>
public sealed record ContenidoDeCiclosPagadosAlCorte(int Ciclos);

/// <summary>
/// Cómo aplica la reconstrucción los ciclos pagados al corte (2026-11-29, pedido del dueño). El saldo cargado ya descuenta las cuotas que el deudor pagó
/// por adelantado, pero el plan migrado dejó la siguiente cuota pendiente en el mes del ciclo pagado: esta operación <b>corre el plan migrado</b>
/// <c>Ciclos</c> períodos —cada cuota conserva su número y su capital; su inicio y su vencimiento se mueven— y lo vuelve a armar con la misma regla de
/// la carga (<see cref="GeneradorDePlan.DesdeMigracion"/>); y como el interés hasta el nuevo inicio del período de la primera cuota pendiente ya se pagó con
/// el último ciclo, el crédito no causa corriente hasta ese día (<see cref="ContextoDeReconstruccion.PagarCorrienteHasta"/>). Sólo
/// sobre un plan mensual y antes de causar nada con el plan anterior (el comando lo exige). No escribe filas. (nuevo)
/// </summary>
public sealed class InterpreteDeCiclosPagadosAlCorte : IInterpreteDeOperacion
{
    public const string CodigoInvalido = "Lending.PrepaidCycles.Invalid";

    public void Aplicar(ContextoDeReconstruccion contexto, EntradaDeOperacion operacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(operacion);
        var c = operacion.Contenido as ContenidoDeCiclosPagadosAlCorte
            ?? throw new ReglaDeCarteraException(ProblemaDeCartera.Con(ReconstruccionDeCredito.CodigoOperacionNoSoportada,
                "Los ciclos pagados al corte no traen cuántos ciclos: la reconstrucción no los puede aplicar.", "operation", operacion.Id));
        var plan = contexto.Plan
            ?? throw new ReglaDeCarteraException(ProblemaDeCartera.Con(ReconstruccionDeCredito.CodigoOrigenInvalido,
                "Los ciclos pagados al corte son de un crédito migrado que ya existe.", "operation", operacion.Id));
        var condiciones = contexto.Condiciones;
        if (c.Ciclos <= 0 || condiciones.Periodicidad != RepaymentPeriodicity.Monthly)
            throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoInvalido,
                "Los ciclos pagados al corte corren un plan mensual al menos un ciclo.", "cycles", c.Ciclos));
        var corrido = Correr(plan, c.Ciclos, condiciones, contexto.Entrada.Plan?.Sistema ?? AmortizationSystem.LevelPayment, contexto.TasaCorrienteMensual);
        contexto.CambiarPlan(corrido);
        // El interés hasta el inicio del período de la primera cuota pendiente ya se pagó con el último ciclo: no se causa.
        if (corrido.Cuotas.FirstOrDefault(q => q.Vencimiento > corrido.Entrada.FechaDesembolso) is { } primera)
            contexto.PagarCorrienteHasta(primera.Desde);
    }

    /// <summary>El plan migrado con cada cuota <paramref name="ciclos"/> meses después: mismo número y capital, inicio y vencimiento corridos.</summary>
    public static PlanDePagos Correr(PlanDePagos plan, int ciclos, CondicionesDeCredito condiciones, AmortizationSystem sistema, decimal? tasaMensual)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(condiciones);
        var corte = plan.Entrada.FechaDesembolso;
        // El período de la primera cuota pendiente empieza donde vencía el último ciclo pagado (no en el inicio que traía corrido: en un crédito cargado
        // con el período completo ese inicio es el desembolso original); las siguientes empiezan donde vence la anterior.
        var primera = plan.Cuotas.FirstOrDefault(q => q.Vencimiento > corte)?.Numero;
        var cuotas = plan.Cuotas.Select(q => new CuotaMigrada(q.Numero, q.Vencimiento.AddMonths(ciclos), q.Capital)
        {
            Desde = primera is null || q.Numero < primera ? q.Desde.AddMonths(ciclos)
                : q.Numero == primera ? q.Vencimiento.AddMonths(ciclos - 1)
                : null,
        }).ToList();
        return GeneradorDePlan.DesdeMigracion(new EntradaDePlanMigrado(corte, cuotas.Sum(q => q.Capital), cuotas, condiciones.Periodicidad, sistema,
            condiciones.TasaEfectivaAnual, condiciones.Convencion, condiciones.Equivalencia, condiciones.Redondeo)
        {
            RulesVersion = plan.RulesVersion,
            TasaMensual = tasaMensual,
        });
    }
}
