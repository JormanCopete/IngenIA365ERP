using IngenIA365ERP.Domain.Enums.Payroll;

namespace IngenIA365ERP.Domain.Payroll.ElectronicPayroll;

/// <summary>Una línea de una corrida aprobada y pagada en el mes, con la ruta DIAN de la versión de su concepto.</summary>
/// <param name="Start">Primer día de la novedad dentro del período de la corrida, si la línea nació de una con fechas.</param>
/// <param name="RunDaysWorked">Días de la corrida: sólo se usan si la línea de salario no trae cantidad.</param>
public sealed record PayrollMonthLine(
    string ConceptCode,
    string ConceptName,
    ConceptNature Nature,
    string? DianElement,
    decimal Amount,
    decimal? Quantity = null,
    decimal? Factor = null,
    DateOnly? Start = null,
    DateOnly? End = null,
    int RunDaysWorked = 0);

/// <summary>Los datos del trabajador como están en la ficha: lo que falte llega nulo y el traductor lo nombra.</summary>
public sealed record PayrollWorkerData
{
    public string? WorkerType { get; init; }
    public string? WorkerSubtype { get; init; }
    public bool HighRiskPension { get; init; }
    public string? DocumentTypeCode { get; init; }
    public string? DocumentNumber { get; init; }
    public string? FirstSurname { get; init; }
    public string? SecondSurname { get; init; }
    public string? FirstName { get; init; }
    public string? OtherNames { get; init; }
    public string? MunicipalityDaneCode { get; init; }
    public string? WorkAddress { get; init; }
    public bool IntegralSalary { get; init; }
    public DianContractType? ContractType { get; init; }
    public decimal Salary { get; init; }
    public DateOnly HireDate { get; init; }

    /// <summary>Sólo si el retiro cae en el mes del documento.</summary>
    public DateOnly? RetirementDate { get; init; }

    public string? PaymentMethodCode { get; init; }
    public string? Bank { get; init; }
    public string? AccountType { get; init; }
    public string? AccountNumber { get; init; }
}

/// <summary>Todo lo que el traductor necesita de un empleado y un mes.</summary>
/// <param name="Periodicities">Las periodicidades de las corridas ordinarias del mes o, si no hay, la del plan del empleado.</param>
/// <param name="WorkDisabilityTypeCode">
/// Código de la tabla 5.5.6 para la incapacidad de origen laboral (2 profesional, 3 laboral). La nómina no distingue la enfermedad del
/// accidente: lo decide la cooperativa en la habilitación. Nulo: una incapacidad laboral bloquea el documento.
/// </param>
public sealed record PayrollMonthInput(
    PayrollWorkerData Worker,
    DateOnly SettlementStart,
    DateOnly SettlementEnd,
    IReadOnlyList<PayrollPeriodicity> Periodicities,
    IReadOnlyList<DateOnly> PaymentDates,
    IReadOnlyList<PayrollMonthLine> Lines,
    string? WorkDisabilityTypeCode = null);

public enum ElectronicPayrollIssueSeverity
{
    Blocking = 1,
    Warning = 2,
}

/// <summary>Lo que impide generar el documento, o lo que la responsable debe mirar antes de transmitirlo.</summary>
public sealed record ElectronicPayrollIssue(ElectronicPayrollIssueSeverity Severity, string Code, string Message);

/// <summary>
/// El resultado de traducir un mes. <see cref="Content"/> es nulo si hay algo bloqueante.
/// <c>TotalAccrued + RoundingDifference = Σ devengos de las corridas</c> y <c>TotalDeductions = Σ deducciones</c>.
/// </summary>
public sealed record PayrollMonthTranslation(
    PayrollDocumentContent? Content,
    decimal TotalAccrued,
    decimal TotalDeductions,
    decimal RoundingDifference,
    IReadOnlyList<ElectronicPayrollIssue> Issues)
{
    public decimal TotalNet => TotalAccrued - TotalDeductions;
    public bool HasBlocking => Issues.Any(i => i.Severity == ElectronicPayrollIssueSeverity.Blocking);
}
