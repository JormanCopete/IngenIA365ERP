using System.Text.Json;
using IngenIA365ERP.Domain.Entities.Payroll.Transactions;
using IngenIA365ERP.Domain.Enums.Dian;
using IngenIA365ERP.Domain.Enums.Payroll;
using IngenIA365ERP.Domain.Payroll.ElectronicPayroll;

namespace IngenIA365ERP.Application.Payroll.ElectronicPayroll;

/// <summary>Las reglas del ciclo del documento que comparten generar, listar, transmitir y ajustar. Puras.</summary>
public static class ElectronicPayrollLifecycle
{
    private static readonly JsonSerializerOptions Json = ElectronicPayrollMonthLoader.ContractJson;

    /// <summary>
    /// El documento que hoy representa al empleado en el mes: el último que no fue rechazado ni reemplazado. Una eliminación aceptada deja
    /// el mes sin documento. Una nota rechazada devuelve la palabra al aceptado que quería ajustar.
    /// </summary>
    public static ElectronicPayrollDocument? Current(IEnumerable<ElectronicPayrollDocument> documents)
    {
        var vigente = documents
            .Where(d => d.Status is not (ElectronicPayrollDocumentStatus.Rejected or ElectronicPayrollDocumentStatus.Superseded))
            .MaxBy(d => d.Id);
        return vigente is { NoteType: AdjustmentNoteType.Eliminate, Status: ElectronicPayrollDocumentStatus.Accepted } ? null : vigente;
    }

    /// <summary>Desde que la responsable pide transmitir, el contenido no se toca: la respuesta puede haberse perdido.</summary>
    public static bool InFlight(ElectronicPayrollDocument d) =>
        d.TransmitRequestedAt is not null && d.Status is ElectronicPayrollDocumentStatus.Generated or ElectronicPayrollDocumentStatus.Signed or ElectronicPayrollDocumentStatus.InProcess;

    /// <summary>¿El documento dice lo mismo que la nómina de hoy? Compara la fuente y también los datos del trabajador.</summary>
    public static bool UpToDate(ElectronicPayrollDocument d, ElectronicPayrollEmployeeMonth? month) =>
        d.NoteType == AdjustmentNoteType.Eliminate ? month is null
        : month is not null && d.SourceFingerprint == month.Fingerprint && d.ContentJson == month.ContentJson;

    /// <summary>Lo pagado cambió (no basta que cambie la dirección o el salario futuro del trabajador).</summary>
    public static bool SourceChanged(ElectronicPayrollDocument accepted, ElectronicPayrollEmployeeMonth? month) =>
        month is null || accepted.SourceFingerprint != month.Fingerprint;

    public static ElectronicPayrollRowState StateOf(ElectronicPayrollDocument? d, ElectronicPayrollDocument? lastRejected, ElectronicPayrollEmployeeMonth? month)
    {
        if (d is null)
            return month is null || month.Translation.HasBlocking ? ElectronicPayrollRowState.Blocked
                : lastRejected is not null ? ElectronicPayrollRowState.Rejected : ElectronicPayrollRowState.Pending;
        if (d.DeadAt is not null) return ElectronicPayrollRowState.Stuck;
        if (d.Status == ElectronicPayrollDocumentStatus.Accepted)
            return SourceChanged(d, month) ? ElectronicPayrollRowState.NeedsAdjustment : ElectronicPayrollRowState.Accepted;
        if (InFlight(d)) return ElectronicPayrollRowState.InProcess;
        return UpToDate(d, month) ? ElectronicPayrollRowState.Generated : ElectronicPayrollRowState.Outdated;
    }

    /// <summary>Pone en un documento sin transmitir lo que la nómina dice hoy, con versión nueva si ya tenía contenido.</summary>
    public static void Fill(ElectronicPayrollDocument d, ElectronicPayrollEmployeeMonth month, DateTime now, string? user, bool isNew)
    {
        var t = month.Translation;
        d.TotalAccrued = t.TotalAccrued;
        d.TotalDeductions = t.TotalDeductions;
        d.TotalNet = t.TotalNet;
        d.RoundingDifference = t.RoundingDifference;
        d.WorkedDays = month.WorkedDays;
        d.PaymentDatesJson = JsonSerializer.Serialize(month.PaymentDates, Json);
        d.SourceRunsJson = JsonSerializer.Serialize(month.Sources, Json);
        d.SourceFingerprint = month.Fingerprint;
        d.ContentJson = month.ContentJson;
        d.WarningsJson = t.Issues.Count == 0 ? null : JsonSerializer.Serialize(t.Issues.Select(ElectronicPayrollIssueDto.From), Json);
        Touch(d, now, user, isNew);
    }

    /// <summary>Convierte el documento en una nota de eliminación: el esquema no admite trabajador ni valores.</summary>
    public static void FillElimination(ElectronicPayrollDocument d, DateTime now, string? user, bool isNew)
    {
        d.NoteType = AdjustmentNoteType.Eliminate;
        d.TotalAccrued = d.TotalDeductions = d.TotalNet = d.RoundingDifference = 0m;
        d.WorkedDays = 0;
        d.PaymentDatesJson = d.SourceRunsJson = "[]";
        d.SourceFingerprint = string.Empty;
        d.ContentJson = d.WarningsJson = null;
        Touch(d, now, user, isNew);
    }

    private static void Touch(ElectronicPayrollDocument d, DateTime now, string? user, bool isNew)
    {
        d.Status = ElectronicPayrollDocumentStatus.Generated;
        d.GenerationDate = DateOnly.FromDateTime(now + Common.Interfaces.IDateTimeService.DesfaseColombia);
        d.GenerationTime = TimeOnly.FromDateTime(now + Common.Interfaces.IDateTimeService.DesfaseColombia);
        d.RequestJson = d.IdempotencyKey = d.ServiceEndpointKey = d.TranslatedErrorsJson = null;
        if (isNew)
        {
            d.CreatedAt = now;
            d.CreatedBy = user;
            return;
        }
        d.Version++;
        d.UpdatedAt = now;
        d.UpdatedBy = user;
    }

    public static ElectronicPayrollDocument New(int employeeId, short year, byte month, DianEnvironment environment, ElectronicPayrollDocument? adjusts = null) => new()
    {
        EmployeeId = employeeId, Year = year, Month = month, Environment = environment,
        DocumentType = adjusts is null ? ElectronicPayrollDocumentTypes.Individual : ElectronicPayrollDocumentTypes.Adjustment,
        NoteType = adjusts is null ? null : AdjustmentNoteType.Replace,
        AdjustsDocumentId = adjusts?.Id,
    };
}
