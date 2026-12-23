using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Enums.Payroll;
using IngenIA365ERP.Domain.Payroll.ElectronicPayroll;

namespace IngenIA365ERP.Application.Payroll.ElectronicPayroll;

/// <summary>Los tipos de documento del anexo DSPNE (tabla 5.5.7).</summary>
public static class ElectronicPayrollDocumentTypes
{
    public const short Individual = 102;
    public const short Adjustment = 103;
}

public static class ElectronicPayrollErrors
{
    public static readonly Error DocumentNotFound = new("Payroll.ElectronicPayroll.Document.NotFound", "No existe el documento de nómina electrónica indicado.");
    public static readonly Error NothingPaid = new("Payroll.ElectronicPayroll.NothingPaid", "En ese mes no hay corridas aprobadas y pagadas: marque los pagos antes de generar.");
    public static readonly Error NotEnabled = new("Payroll.ElectronicPayroll.NotEnabled", "La nómina electrónica está apagada: enciéndala en Habilitación antes de transmitir.");
    public static Error SettingsIncomplete(IReadOnlyList<string> missing) =>
        new ErrorConDatos("Payroll.ElectronicPayroll.SettingsIncomplete", $"Falta en la habilitación: {string.Join(", ", missing)}.", new { missing });
    public static readonly Error NotAccepted = new("Payroll.ElectronicPayroll.NotAccepted", "Sólo se ajusta un documento aceptado por la DIAN.");
    public static readonly Error NoChange = new("Payroll.ElectronicPayroll.NoChange", "Lo pagado en el mes no ha cambiado desde que la DIAN aceptó el documento: no hay nada que ajustar.");
    public static readonly Error AdjustmentPending = new("Payroll.ElectronicPayroll.AdjustmentPending", "El documento ya tiene una nota de ajuste en curso.");
    public static Error Blocked(IReadOnlyList<ElectronicPayrollIssue> issues) =>
        new ErrorConDatos("Payroll.ElectronicPayroll.Blocked",
            string.Join(" ", issues.Where(i => i.Severity == ElectronicPayrollIssueSeverity.Blocking).Select(i => i.Message)),
            new { issues = issues.Select(ElectronicPayrollIssueDto.From).ToList() });
    public static readonly Error NotRetryable = new("Payroll.ElectronicPayroll.NotRetryable", "El documento no está esperando un reintento.");
    public static Error EndpointUnknown(string key) =>
        new("Payroll.ElectronicPayroll.EndpointUnknown", $"El servicio «{key}» no está disponible en esta instalación para el ambiente elegido: revise la Habilitación.");
    public static readonly Error FileNotReady = new("Payroll.ElectronicPayroll.FileNotReady", "Ese archivo todavía no está guardado.");
    public static readonly Error Changed = new("Payroll.ElectronicPayroll.ChangedMeanwhile", "Otra persona o proceso cambió el documento a la vez: actualice la pantalla y repita.");
}

public sealed record ElectronicPayrollIssueDto(string Severity, string Code, string Message)
{
    public static ElectronicPayrollIssueDto From(ElectronicPayrollIssue i) => new(i.Severity.ToString(), i.Code, i.Message);
}

/// <summary>Qué puede hacerse con el empleado en el mes. La pantalla ofrece la acción que corresponde.</summary>
public enum ElectronicPayrollRowState
{
    /// <summary>Tiene algo que corregir antes de generar.</summary>
    Blocked = 0,
    /// <summary>Listo para generar.</summary>
    Pending = 1,
    /// <summary>Generado; espera que la responsable lo transmita.</summary>
    Generated = 2,
    /// <summary>La nómina cambió después de generarlo: hay que generarlo de nuevo.</summary>
    Outdated = 3,
    /// <summary>En la cola o esperando a la DIAN.</summary>
    InProcess = 4,
    Accepted = 5,
    Rejected = 6,
    /// <summary>Aceptado y lo pagado cambió: necesita nota de ajuste.</summary>
    NeedsAdjustment = 7,
    /// <summary>Agotó los reintentos y espera a una persona.</summary>
    Stuck = 8,
}

public sealed record ElectronicPayrollRowDto(
    Guid EmployeePublicId, string EmployeeName, string Document, ElectronicPayrollRowState State,
    decimal TotalAccrued, decimal TotalDeductions, decimal TotalNet, decimal RoundingDifference,
    IReadOnlyList<DateOnly> PaymentDates, IReadOnlyList<ElectronicPayrollSourceRunDto> Sources, IReadOnlyList<ElectronicPayrollIssueDto> Issues,
    Guid? DocumentPublicId, short? DocumentType, AdjustmentNoteType? NoteType, string? Number, string? Cune);

public sealed record ElectronicPayrollMonthDto(
    short Year, byte Month, string Environment, bool Enabled, IReadOnlyList<string> MissingSettings, DateOnly? Deadline, bool MonthFinished,
    IReadOnlyList<ElectronicPayrollRowDto> Rows, IReadOnlyList<ElectronicPayrollUnpaidDto> Unpaid);

public sealed record ElectronicPayrollUnpaidDto(Guid EmployeePublicId, string EmployeeName, string Label);

/// <summary>Resultado de generar un mes.</summary>
/// <param name="Unchanged">Aceptados o ya generados sin cambios.</param>
/// <param name="InProcess">En la cola o esperando a la DIAN: no se tocan.</param>
/// <param name="NeedAdjustment">Aceptados cuya fuente cambió: se ajustan con una nota.</param>
public sealed record ElectronicPayrollGeneratedDto(
    int Created, int Refreshed, int Unchanged, int InProcess, int NeedAdjustment, int Discarded, IReadOnlyList<ElectronicPayrollBlockedDto> Blocked);

public sealed record ElectronicPayrollBlockedDto(Guid EmployeePublicId, string EmployeeName, IReadOnlyList<ElectronicPayrollIssueDto> Issues);
