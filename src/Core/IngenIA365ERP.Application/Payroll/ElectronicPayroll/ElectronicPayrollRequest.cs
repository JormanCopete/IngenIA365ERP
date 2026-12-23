using System.Text.Json;
using IngenIA365ERP.Domain.Entities.Payroll.ElectronicPayroll;
using IngenIA365ERP.Domain.Entities.Payroll.Transactions;
using IngenIA365ERP.Domain.Enums.Payroll;
using IngenIA365ERP.Domain.Payroll.ElectronicPayroll;

namespace IngenIA365ERP.Application.Payroll.ElectronicPayroll;

/// <summary>El cuerpo que se congela al pedir la transmisión: <c>PayrollRequest</c> y <c>PayrollAdjustmentRequest</c> de Conecta.</summary>
public static class ElectronicPayrollRequest
{
    private sealed record Individual(Guid TenantId, string Prefix, DateOnly IssueDate, PayrollDocumentContent Content);
    private sealed record Predecessor(string Number, string Cune, DateOnly IssueDate);
    private sealed record Adjustment(Guid TenantId, string Prefix, DateOnly IssueDate, string NoteType, Predecessor Predecessor,
        PayrollDocumentContent? Replacement);
    private sealed record Head(Guid TenantId, string Prefix);

    /// <summary>La clave no lleva datos de nadie y cambia con la versión: otro contenido nunca se confunde con el anterior.</summary>
    public static string KeyOf(ElectronicPayrollDocument d) => $"nomina:{d.PublicId:N}:v{d.Version}";

    /// <summary>Congela el cuerpo, la clave y el servicio. Desde aquí todo intento manda exactamente esto.</summary>
    public static void Freeze(ElectronicPayrollDocument d, ElectronicPayrollSettings settings, ElectronicPayrollDocument? adjusts, DateOnly issueDate)
    {
        var json = ElectronicPayrollMonthLoader.ContractJson;
        var content = d.ContentJson is null ? null : JsonSerializer.Deserialize<PayrollDocumentContent>(d.ContentJson, json);
        d.RequestJson = adjusts is null
            ? JsonSerializer.Serialize(new Individual(settings.ConectaTenantId!.Value, settings.PayrollPrefix!, issueDate, content!), json)
            : JsonSerializer.Serialize(new Adjustment(settings.ConectaTenantId!.Value, settings.AdjustmentPrefix!, issueDate,
                d.NoteType == AdjustmentNoteType.Eliminate ? "2" : "1", new Predecessor(adjusts.Number, adjusts.Cune!, adjusts.GenerationDate), content), json);
        d.IdempotencyKey = KeyOf(d);
        d.ServiceEndpointKey = settings.ServiceEndpointKey;
        d.GenerationDate = issueDate;
    }

    public static (PayrollGatewayTarget Target, string Prefix) Read(ElectronicPayrollDocument d)
    {
        var head = JsonSerializer.Deserialize<Head>(d.RequestJson!, ElectronicPayrollMonthLoader.ContractJson)!;
        return (new PayrollGatewayTarget(d.Environment, d.ServiceEndpointKey!, head.TenantId), head.Prefix);
    }
}
