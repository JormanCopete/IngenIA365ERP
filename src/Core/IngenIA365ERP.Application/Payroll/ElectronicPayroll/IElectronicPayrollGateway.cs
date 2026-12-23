using IngenIA365ERP.Domain.Enums.Dian;

namespace IngenIA365ERP.Application.Payroll.ElectronicPayroll;

/// <summary>A quién se le habla: el ambiente, la clave del extremo en la lista blanca de la plataforma (nunca una URL) y la cooperativa allá.</summary>
public sealed record PayrollGatewayTarget(DianEnvironment Environment, string EndpointKey, Guid TenantId);

public enum PayrollGatewayOutcome
{
    Ok = 1,
    /// <summary>El servicio no lo aceptó y no creó nada: hay algo que corregir (400, 404, 409, 422, ambiente distinto).</summary>
    Correctable = 2,
    /// <summary>No hubo respuesta útil (red, 5xx, límite, credencial): se reintenta con la misma clave.</summary>
    Unavailable = 3,
    NotFound = 4,
}

/// <summary>Cómo va el documento ante la DIAN según el servicio.</summary>
public enum PayrollServiceStatus
{
    InProcess = 1,
    Accepted = 2,
    Rejected = 3,
}

/// <param name="Environment">El ambiente en que quedó; nulo si el servicio dijo uno que el ERP no conoce.</param>
/// <param name="IssueDate">Sólo la trae la consulta.</param>
public sealed record PayrollServiceDocument(
    Guid Id, string Number, string? Cune, string? QrUrl, PayrollServiceStatus Status, string RawStatus, DianEnvironment? Environment,
    DateOnly? IssueDate = null, string? DianStatusCode = null, string? DianStatusMessage = null, decimal? TotalAccrued = null, decimal? TotalDeductions = null);

/// <param name="MayHaveBeenReceived">
/// La petición pudo llegar aunque no haya respuesta: el documento puede existir en el servicio, así que su contenido y su clave no se tocan.
/// </param>
public sealed record PayrollGatewayResult(
    PayrollGatewayOutcome Outcome, int? HttpStatus = null, PayrollServiceDocument? Document = null, IReadOnlyList<string>? Messages = null,
    bool MayHaveBeenReceived = false)
{
    public string Message => string.Join(" ", Messages ?? []);
}

public enum PayrollServiceFile
{
    SignedXml = 1,
    DianResponse = 2,
    Pdf = 3,
}

/// <param name="Content">Nulo con <c>NotFound</c>: el servicio todavía no lo tiene.</param>
public sealed record PayrollFileResult(PayrollGatewayOutcome Outcome, byte[]? Content = null, string? ContentType = null);

/// <summary>Lo que el servicio dice de la cooperativa, para la pantalla de habilitación.</summary>
public sealed record PayrollGatewayCheck(bool Ok, string Summary, IReadOnlyList<string> Problems);

/// <summary>
/// El servicio que numera, firma y transmite la nómina electrónica (IngenIA Conecta). Application no sabe de HTTP: el adaptador vive en
/// <c>ElectronicInvoicing/Channels/Conecta</c>. Ningún método lanza por una falla del servicio.
/// </summary>
public interface IElectronicPayrollGateway
{
    /// <summary>Las claves de los extremos habilitados para ese ambiente en esta instalación.</summary>
    IReadOnlyList<string> Endpoints(DianEnvironment environment);

    /// <summary>Entrega el cuerpo tal cual con su clave. Repetirlo con la misma clave devuelve el mismo documento.</summary>
    Task<PayrollGatewayResult> IssueAsync(PayrollGatewayTarget target, bool adjustment, string bodyJson, string idempotencyKey, CancellationToken ct);

    Task<PayrollGatewayResult> GetAsync(PayrollGatewayTarget target, Guid documentId, CancellationToken ct);

    Task<PayrollFileResult> DownloadAsync(PayrollGatewayTarget target, Guid documentId, PayrollServiceFile file, CancellationToken ct);

    Task<PayrollGatewayCheck> CheckAsync(PayrollGatewayTarget target, CancellationToken ct);
}

/// <summary>El defecto de un proceso sin adaptador (DbMigrator, pruebas): no hay a quién mandar.</summary>
public sealed class NoElectronicPayrollGateway : IElectronicPayrollGateway
{
    private const string Texto = "Este proceso no tiene configurado el servicio de nómina electrónica.";

    public IReadOnlyList<string> Endpoints(DianEnvironment environment) => [];

    public Task<PayrollGatewayResult> IssueAsync(PayrollGatewayTarget target, bool adjustment, string bodyJson, string idempotencyKey, CancellationToken ct) =>
        Task.FromResult(new PayrollGatewayResult(PayrollGatewayOutcome.Unavailable, Messages: [Texto]));

    public Task<PayrollGatewayResult> GetAsync(PayrollGatewayTarget target, Guid documentId, CancellationToken ct) =>
        Task.FromResult(new PayrollGatewayResult(PayrollGatewayOutcome.Unavailable, Messages: [Texto]));

    public Task<PayrollFileResult> DownloadAsync(PayrollGatewayTarget target, Guid documentId, PayrollServiceFile file, CancellationToken ct) =>
        Task.FromResult(new PayrollFileResult(PayrollGatewayOutcome.Unavailable));

    public Task<PayrollGatewayCheck> CheckAsync(PayrollGatewayTarget target, CancellationToken ct) =>
        Task.FromResult(new PayrollGatewayCheck(false, Texto, [Texto]));
}
