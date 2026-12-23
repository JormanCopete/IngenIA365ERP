using IngenIA365ERP.Domain.Payroll.ElectronicPayroll;

namespace IngenIA365ERP.Application.Payroll.ElectronicPayroll;

/// <param name="Earning">Verdadero: devengo; falso: deducción.</param>
public sealed record ElectronicPayrollLineDto(bool Earning, string Name, decimal Amount);

/// <summary>El contenido del documento en renglones que la responsable puede revisar. La suma de cada grupo es el total del documento.</summary>
public static class ElectronicPayrollBreakdown
{
    public static IReadOnlyList<ElectronicPayrollLineDto> Of(PayrollDocumentContent c)
    {
        var lineas = new List<ElectronicPayrollLineDto>();
        var e = c.Earnings;
        lineas.Add(new(true, $"Salario ({e.Basic.DaysWorked} días)", e.Basic.Amount));
        foreach (var t in e.Transport)
        {
            Mas(true, "Auxilio de transporte", t.Allowance);
            Mas(true, "Viáticos salariales", t.SalaryPerDiem);
            Mas(true, "Viáticos no salariales", t.NonSalaryPerDiem);
        }
        foreach (var o in e.Overtime) Mas(true, $"Horas extra y recargos {o.Kind} ({o.Hours:0.##} h)", o.Amount);
        foreach (var v in e.Vacations) Mas(true, $"Vacaciones {(v.Compensated ? "compensadas" : "disfrutadas")} ({v.Days} días)", v.Amount);
        Mas(true, "Prima de servicios", e.Bonus?.Amount);
        Mas(true, "Cesantías", e.Severance?.Amount);
        Mas(true, "Intereses de cesantías", e.Severance?.InterestAmount);
        foreach (var d in e.Disabilities) Mas(true, $"Incapacidad ({d.Days} días)", d.Amount);
        foreach (var l in e.Leaves) Mas(true, $"Licencia ({l.Days} días)", l.Amount);
        foreach (var b in e.Bonuses) { Mas(true, "Bonificación salarial", b.Salary); Mas(true, "Bonificación no salarial", b.NonSalary); }
        foreach (var a in e.Aids) { Mas(true, "Auxilio salarial", a.Salary); Mas(true, "Auxilio no salarial", a.NonSalary); }
        foreach (var o in e.OtherConcepts) Mas(true, o.Description, (o.Salary ?? 0m) + (o.NonSalary ?? 0m));
        foreach (var x in e.Commissions) Mas(true, "Comisiones", x);
        Mas(true, "Bonificación por retiro", e.RetirementBonus);
        Mas(true, "Indemnización", e.Indemnity);

        var r = c.Deductions;
        lineas.Add(new(false, "Salud", r.Health.Amount));
        lineas.Add(new(false, "Pensión", r.Pension.Amount));
        Mas(false, "Fondo de solidaridad pensional", r.SolidarityFund?.Amount);
        foreach (var l in r.Loans) Mas(false, l.Description, l.Amount);
        Mas(false, "Otras deducciones", r.Others.Sum());
        Mas(false, "Pensión voluntaria", r.VoluntaryPension);
        Mas(false, "Retención en la fuente", r.WithholdingTax);
        Mas(false, "AFC", r.Afc);
        Mas(false, "Cooperativa", r.Cooperative);
        Mas(false, "Embargo fiscal", r.TaxGarnishment);
        Mas(false, "Planes complementarios", r.SupplementaryPlans);
        Mas(false, "Educación", r.Education);
        Mas(false, "Reintegro", r.Refund);
        Mas(false, "Deuda", r.Debt);
        return lineas;

        void Mas(bool devengo, string nombre, decimal? valor)
        {
            if (valor is { } v && v != 0m) lineas.Add(new(devengo, nombre, v));
        }
    }
}
