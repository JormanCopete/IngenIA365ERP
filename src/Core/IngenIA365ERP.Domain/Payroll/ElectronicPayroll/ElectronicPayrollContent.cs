namespace IngenIA365ERP.Domain.Payroll.ElectronicPayroll;

// El contenido del documento soporte de pago de nómina electrónica tal como lo recibe IngenIA Conecta (PayrollContent de
// POST /v1/payrolls). Los nombres son los de su contrato: al serializar en camelCase sale el cuerpo de la API. Los valores van
// en positivo y el signo lo da el grupo (anexo DSPNE v1.0, numeral 1.1.3.1). Los códigos son los de las tablas del mismo anexo.

/// <summary>Grupo <c>Periodo</c>; Conecta calcula <c>TiempoLaborado</c>.</summary>
public sealed record PayrollDocumentPeriod(DateOnly HireDate, DateOnly? RetirementDate, DateOnly SettlementStart, DateOnly SettlementEnd);

/// <summary>Grupo <c>Trabajador</c>.</summary>
public sealed record PayrollDocumentWorker(
    string WorkerType,
    string WorkerSubtype,
    bool HighRiskPension,
    string DocumentType,
    string DocumentNumber,
    string FirstSurname,
    string SecondSurname,
    string FirstName,
    string? OtherNames,
    string WorkplaceCountry,
    string WorkplaceDepartmentCode,
    string WorkplaceMunicipalityCode,
    string WorkplaceAddress,
    bool IntegralSalary,
    string ContractType,
    decimal Salary);

/// <summary>Grupo <c>Pago</c>.</summary>
public sealed record PayrollDocumentPayment(string Form, string Method, string? Bank = null, string? AccountType = null, string? AccountNumber = null);

public sealed record PayrollDocumentBasic(int DaysWorked, decimal Amount);
public sealed record PayrollDocumentTransport(decimal? Allowance = null, decimal? SalaryPerDiem = null, decimal? NonSalaryPerDiem = null);
public sealed record PayrollDocumentOvertime(string Kind, decimal Hours, decimal Amount);
public sealed record PayrollDocumentVacation(int Days, decimal Amount, DateOnly? Start = null, DateOnly? End = null, bool Compensated = false);
public sealed record PayrollDocumentBonus(int Days, decimal Amount);
public sealed record PayrollDocumentSeverance(decimal Amount, decimal InterestPercent, decimal InterestAmount);
public sealed record PayrollDocumentDisability(int Days, string Type, decimal Amount, DateOnly? Start = null, DateOnly? End = null);
public sealed record PayrollDocumentLeave(string Kind, int Days, decimal Amount, DateOnly? Start = null, DateOnly? End = null);
public sealed record PayrollDocumentSplit(decimal? Salary = null, decimal? NonSalary = null);
public sealed record PayrollDocumentOtherConcept(string Description, decimal? Salary = null, decimal? NonSalary = null);
public sealed record PayrollDocumentContribution(decimal Percent, decimal Amount);
public sealed record PayrollDocumentSolidarityFund(decimal? Percent, decimal? Amount);
public sealed record PayrollDocumentLoan(string Description, decimal Amount);

/// <summary>Grupo <c>Devengados</c>, con los conceptos que el ERP sabe liquidar.</summary>
public sealed record PayrollDocumentEarnings(PayrollDocumentBasic Basic)
{
    public IReadOnlyList<PayrollDocumentTransport> Transport { get; init; } = [];
    public IReadOnlyList<PayrollDocumentOvertime> Overtime { get; init; } = [];
    public IReadOnlyList<PayrollDocumentVacation> Vacations { get; init; } = [];
    public PayrollDocumentBonus? Bonus { get; init; }
    public PayrollDocumentSeverance? Severance { get; init; }
    public IReadOnlyList<PayrollDocumentDisability> Disabilities { get; init; } = [];
    public IReadOnlyList<PayrollDocumentLeave> Leaves { get; init; } = [];
    public IReadOnlyList<PayrollDocumentSplit> Bonuses { get; init; } = [];
    public IReadOnlyList<PayrollDocumentSplit> Aids { get; init; } = [];
    public IReadOnlyList<PayrollDocumentOtherConcept> OtherConcepts { get; init; } = [];
    public IReadOnlyList<decimal> Commissions { get; init; } = [];
    public decimal? RetirementBonus { get; init; }
    public decimal? Indemnity { get; init; }

    /// <summary><c>DevengadosTotal</c> como lo suma Conecta (NIE187).</summary>
    public decimal Total() =>
        Basic.Amount
        + Transport.Sum(t => (t.Allowance ?? 0m) + (t.SalaryPerDiem ?? 0m) + (t.NonSalaryPerDiem ?? 0m))
        + Overtime.Sum(o => o.Amount)
        + Vacations.Sum(v => v.Amount)
        + (Bonus?.Amount ?? 0m)
        + (Severance is { } s ? s.Amount + s.InterestAmount : 0m)
        + Disabilities.Sum(d => d.Amount)
        + Leaves.Sum(l => l.Amount)
        + Bonuses.Sum(b => (b.Salary ?? 0m) + (b.NonSalary ?? 0m))
        + Aids.Sum(a => (a.Salary ?? 0m) + (a.NonSalary ?? 0m))
        + OtherConcepts.Sum(o => (o.Salary ?? 0m) + (o.NonSalary ?? 0m))
        + Commissions.Sum()
        + (RetirementBonus ?? 0m)
        + (Indemnity ?? 0m);
}

/// <summary>Grupo <c>Deducciones</c>. Salud y pensión son obligatorias en el esquema aunque valgan cero.</summary>
public sealed record PayrollDocumentDeductions(PayrollDocumentContribution Health, PayrollDocumentContribution Pension)
{
    public PayrollDocumentSolidarityFund? SolidarityFund { get; init; }
    public IReadOnlyList<PayrollDocumentLoan> Loans { get; init; } = [];
    public IReadOnlyList<decimal> Others { get; init; } = [];
    public decimal? VoluntaryPension { get; init; }
    public decimal? WithholdingTax { get; init; }
    public decimal? Afc { get; init; }
    public decimal? Cooperative { get; init; }
    public decimal? TaxGarnishment { get; init; }
    public decimal? SupplementaryPlans { get; init; }
    public decimal? Education { get; init; }
    public decimal? Refund { get; init; }
    public decimal? Debt { get; init; }

    /// <summary><c>DeduccionesTotal</c> como lo suma Conecta (NIE188).</summary>
    public decimal Total() =>
        Health.Amount + Pension.Amount + (SolidarityFund?.Amount ?? 0m)
        + Loans.Sum(l => l.Amount) + Others.Sum()
        + (VoluntaryPension ?? 0m) + (WithholdingTax ?? 0m) + (Afc ?? 0m) + (Cooperative ?? 0m) + (TaxGarnishment ?? 0m)
        + (SupplementaryPlans ?? 0m) + (Education ?? 0m) + (Refund ?? 0m) + (Debt ?? 0m);
}

/// <summary>El contenido completo de un documento mensual (<c>PayrollContent</c>).</summary>
public sealed record PayrollDocumentContent(
    PayrollDocumentPeriod Period,
    string PayrollPeriodCode,
    PayrollDocumentWorker Worker,
    PayrollDocumentPayment Payment,
    IReadOnlyList<DateOnly> PaymentDates,
    PayrollDocumentEarnings Earnings,
    PayrollDocumentDeductions Deductions);
