using IngenIA365ERP.Domain.Entities.Payroll;
using IngenIA365ERP.Domain.Enums.Payroll;

namespace IngenIA365ERP.Domain.Payroll.Calculation.Rules;

/// <summary>
/// El piso del día de incapacidad general: el auxilio no baja del salario mínimo diario
/// (sentencia C-543 de 2007). Se compara el valor del día ya con su porcentaje contra
/// SMMLV / 30, con el SMMLV vigente en el cálculo. A quien gana menos del mínimo el piso le
/// llega hasta su propio salario diario: incapacitado no recibe más que trabajando. Lo
/// decide cada cooperativa con la política <c>IncapacidadPisoSalarioMinimo</c>.
/// </summary>
public static class SickLeaveFloor
{
    /// <param name="Daily">Lo que se paga por día.</param>
    /// <param name="MinimumDaily">El salario mínimo diario.</param>
    /// <param name="CappedBySalary">El piso quedó en el salario diario del empleado, que es menor que el mínimo.</param>
    /// <param name="Parameter">El SMMLV usado, con su vigencia.</param>
    public sealed record Floor(decimal Daily, decimal MinimumDaily, bool CappedBySalary, ExplanationParameter Parameter);

    /// <summary>La incapacidad general de la semilla, o un concepto propio de la cooperativa que use el mismo porcentaje legal.</summary>
    public static bool AppliesTo(PayrollConceptDefinition concept) =>
        concept.Code.Equals(WellKnownConceptCodes.GeneralSickLeave, StringComparison.OrdinalIgnoreCase)
        || string.Equals(concept.PercentParameterCode, LegalParameterCodes.SickLeaveEmployerPct, StringComparison.OrdinalIgnoreCase);

    public static bool AnyUses(IReadOnlyList<NoveltyInput> novelties, IEnumerable<PayrollConceptDefinition> concepts)
    {
        if (novelties.Count == 0) return false;
        var codes = concepts.Where(AppliesTo).Select(c => c.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return novelties.Any(n => codes.Contains(n.ConceptCode));
    }

    /// <summary>El piso que reemplaza el valor del día; nulo si no aplica o si el día ya lo alcanza.</summary>
    public static Floor? Resolve(PayrollConceptDefinition concept, UnitKind unitKind, decimal dailySalary, decimal dailyValue, RuleContext ctx)
    {
        if (!ctx.Input.Policies.SickLeaveMinimumWageFloor || unitKind != UnitKind.Day || !AppliesTo(concept)) return null;
        var minimo = ctx.Parameters.Value(LegalParameterCodes.Smmlv) / CalendarConventions.DaysPerMonth;
        var piso = Math.Min(minimo, dailySalary);
        return dailyValue >= piso ? null : new Floor(piso, minimo, dailySalary < minimo, ctx.Parameters.Describe(LegalParameterCodes.Smmlv));
    }
}
