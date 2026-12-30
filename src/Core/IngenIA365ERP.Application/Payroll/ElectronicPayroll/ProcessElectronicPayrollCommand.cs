using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentValidation;
using IngenIA365ERP.Application.Attachments.UploadAttachment;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.ElectronicInvoicing.Documents;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Domain.Entities.Payroll.Transactions;
using IngenIA365ERP.Domain.Enums.Payroll;
using IngenIA365ERP.Domain.Payroll.ElectronicPayroll;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Payroll.ElectronicPayroll;

/// <summary>
/// Un intento con un documento que la responsable ya pidió transmitir: lo entrega si el servicio aún no lo tiene, o pregunta cómo va. Lo
/// manda sólo el procesador de fondo. Reglas que evitan el duplicado:
/// <list type="bullet">
/// <item>todo intento de entrega lleva el cuerpo y la clave congelados, y el servicio devuelve el mismo documento para la misma clave;</item>
/// <item>con el identificador del servicio ya guardado, se consulta y no se vuelve a entregar;</item>
/// <item>mientras una entrega haya podido llegar sin respuesta, el contenido no se libera para corregirlo salvo que el servicio pruebe que
/// no lo tiene (409 y 422 se responden después de buscar la clave; los demás, no necesariamente).</item>
/// </list>
/// </summary>
public sealed record ProcessElectronicPayrollCommand(Guid DocumentPublicId) : IRequest<Result<ElectronicPayrollAttemptDto>>;

public sealed class ProcessElectronicPayrollCommandValidator : AbstractValidator<ProcessElectronicPayrollCommand>
{
    public ProcessElectronicPayrollCommandValidator() => RuleFor(x => x.DocumentPublicId).NotEmpty();
}

/// <param name="Attempted">Falso: no le tocaba, o lo tenía otra réplica.</param>
public sealed record ElectronicPayrollAttemptDto(bool Attempted, ElectronicPayrollDocumentStatus Status, string? Message = null);

/// <summary>Qué documentos le tocan al procesador. Lee, no escribe.</summary>
public static class ElectronicPayrollQueue
{
    public static IQueryable<ElectronicPayrollDocument> Due(IQueryable<ElectronicPayrollDocument> documents, DateTime now) =>
        documents.Where(d => d.TransmitRequestedAt != null && d.NextAttemptAt != null && d.NextAttemptAt <= now && d.DeadAt == null
                             && (d.LeaseUntil == null || d.LeaseUntil < now)
                             && (d.Status == ElectronicPayrollDocumentStatus.Generated || d.Status == ElectronicPayrollDocumentStatus.InProcess
                                 || d.Status == ElectronicPayrollDocumentStatus.Accepted));

    /// <summary>Con la función apagada no sale nada nuevo; lo que el servicio ya tiene se sigue hasta saber cómo terminó.</summary>
    public static async Task<IReadOnlyList<Guid>> DueAsync(IApplicationDbContext db, DateTime now, int batch, CancellationToken ct)
    {
        var encendida = await db.ElectronicPayrollSettings.AsNoTracking().AnyAsync(s => s.IsEnabled, ct);
        return await Due(db.ElectronicPayrollDocuments.AsNoTracking(), now).Where(d => encendida || d.ServiceDocumentId != null)
            .OrderBy(d => d.NextAttemptAt).ThenBy(d => d.Id).Select(d => d.PublicId).Take(Math.Max(1, batch)).ToListAsync(ct);
    }
}

public sealed class ProcessElectronicPayrollCommandHandler(
    IApplicationDbContext db, IElectronicPayrollGateway gateway, EsperasDeReintento waits, IDateTimeService clock, ISender sender, PayrollAuditEmitter audit)
    : IRequestHandler<ProcessElectronicPayrollCommand, Result<ElectronicPayrollAttemptDto>>
{
    /// <summary>Con las esperas por defecto son unas 43 horas; después espera a una persona.</summary>
    public const int MaxAttempts = 48;

    /// <summary>Cuántas veces se vuelve a pedir el XML o el PDF que faltaba al aceptarse.</summary>
    public const int MaxFileAttempts = 10;

    public async Task<Result<ElectronicPayrollAttemptDto>> Handle(ProcessElectronicPayrollCommand request, CancellationToken ct)
    {
        var d = await db.ElectronicPayrollDocuments.Include(x => x.AdjustsDocument).FirstOrDefaultAsync(x => x.PublicId == request.DocumentPublicId, ct);
        if (d is null) return Result.Failure<ElectronicPayrollAttemptDto>(ElectronicPayrollErrors.DocumentNotFound);
        var inicio = clock.UtcNow;
        if (!ElectronicPayrollQueue.Due(new[] { d }.AsQueryable(), inicio).Any()) return Skipped(d);
        if (d.ServiceDocumentId is null && !await db.ElectronicPayrollSettings.AsNoTracking().AnyAsync(s => s.IsEnabled, ct)) return Skipped(d);

        // El arrendamiento de la fila: la versión de la fila decide si dos réplicas la toman a la vez.
        d.LeaseUntil = inicio + waits.Arrendamiento;
        d.LeaseOwner = $"{Environment.MachineName}:{Guid.NewGuid():N}"[..Math.Min(100, Environment.MachineName.Length + 33)];
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Skipped(d);
        }

        var (target, prefix) = ElectronicPayrollRequest.Read(d);
        var entrega = d.ServiceDocumentId is null;
        var r = entrega
            ? await gateway.IssueAsync(target, d.DocumentType == ElectronicPayrollDocumentTypes.Adjustment, d.RequestJson!, d.IdempotencyKey!, ct)
            : await gateway.GetAsync(target, d.ServiceDocumentId!.Value, ct);
        var doc = r.Outcome == PayrollGatewayOutcome.Ok ? r.Document : null;
        if (entrega && doc is not null && await gateway.GetAsync(target, doc.Id, ct) is { Outcome: PayrollGatewayOutcome.Ok, Document: { } detalle })
            doc = detalle with { TotalAccrued = doc.TotalAccrued, TotalDeductions = doc.TotalDeductions, QrUrl = detalle.QrUrl ?? doc.QrUrl, Cune = detalle.Cune ?? doc.Cune };

        // Los archivos se guardan antes de tocar el documento: guardar un adjunto confirma lo que haya pendiente en el contexto.
        IReadOnlyDictionary<PayrollServiceFile, Guid> archivos = doc is null || doc.Environment != d.Environment ? new Dictionary<PayrollServiceFile, Guid>() : await FilesAsync(d, target, doc, ct);

        var antes = (d.Status, Muerto: d.DeadAt is not null);
        var correlacion = CorrelationOf(d.IdempotencyKey!);
        var huboEntregaSinRespuesta = await db.ElectronicPayrollTransmissions.AsNoTracking()
            .AnyAsync(t => t.DocumentId == d.Id && t.ServiceCorrelationId == correlacion && t.Outcome == TransmissionOutcome.TransportError, ct);
        var desde = d.Status == ElectronicPayrollDocumentStatus.Accepted ? d.AcceptedAt!.Value : d.TransmitRequestedAt!.Value;
        var intentos = 1 + await db.ElectronicPayrollTransmissions.AsNoTracking().CountAsync(t => t.DocumentId == d.Id && t.RequestedAt >= desde, ct);

        var ahora = clock.UtcNow;
        d.AttemptCount++;
        d.LeaseUntil = null;
        d.LeaseOwner = null;
        d.UpdatedAt = ahora;
        d.UpdatedBy = d.TransmitRequestedBy;
        var intento = new ElectronicPayrollTransmission
        {
            DocumentId = d.Id, Attempt = d.AttemptCount, Operation = entrega ? TransmissionOperation.SendNominaSync : TransmissionOperation.GetStatus,
            RequestedAt = inicio, RequestedBy = Cut(d.TransmitRequestedBy, 100) ?? "SYSTEM", CompletedAt = ahora, DurationMs = (int)(ahora - inicio).TotalMilliseconds,
            Environment = d.Environment, ServiceCorrelationId = correlacion, ServiceHttpStatus = (short?)r.HttpStatus, CreatedAt = ahora, CreatedBy = "SYSTEM",
        };
        db.ElectronicPayrollTransmissions.Add(intento);

        string? mensaje;
        if (doc is not null)
        {
            mensaje = Apply(d, intento, doc, prefix, archivos, ahora);
        }
        else
        {
            mensaje = r.Message.Length > 0 ? r.Message : "El servicio no respondió.";
            intento.Outcome = r.MayHaveBeenReceived ? TransmissionOutcome.TransportError : TransmissionOutcome.ServiceError;
            var puedeCorregirse = entrega && r.Outcome == PayrollGatewayOutcome.Correctable && !r.MayHaveBeenReceived
                                  && (!huboEntregaSinRespuesta || r.HttpStatus is 409 or 422);
            if (puedeCorregirse) Release(d);
            d.TranslatedErrorsJson = Issues(puedeCorregirse ? ElectronicPayrollIssueSeverity.Blocking : ElectronicPayrollIssueSeverity.Warning, "Servicio",
                r.Messages is { Count: > 0 } m ? m : [mensaje]);
        }
        intento.StatusMessage = Cut(mensaje, 1000);
        intento.RawErrorsJson = r.Messages is { Count: > 0 } crudos ? JsonSerializer.Serialize(crudos, ElectronicPayrollMonthLoader.ContractJson) : null;
        intento.TranslatedErrorsJson = d.TranslatedErrorsJson;
        Schedule(d, intentos, ahora);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Se venció el arrendamiento y otra réplica lo resolvió: su resultado vale; la clave impide que haya dos documentos.
            return Skipped(d);
        }
        d.LastTransmissionId = intento.Id;
        await db.SaveChangesAsync(ct);

        if (antes != (d.Status, d.DeadAt is not null) || d.TransmitRequestedAt is null)
            await audit.EmitAsync(AuditEventTypes.PayrollElectronicPayrollStatusChanged, GenerateElectronicPayrollCommandHandler.OwnerEntityType, d.PublicId,
                new { status = antes.Status.ToString() },
                new { status = d.Status.ToString(), number = d.Number, cune = d.Cune, stuck = d.DeadAt is not null, toFix = d.TransmitRequestedAt is null, attempt = d.AttemptCount, message = Cut(mensaje, 300) }, ct);
        return Result.Success(new ElectronicPayrollAttemptDto(true, d.Status, mensaje));
    }

    /// <summary>Lo que el servicio dijo del documento. Aceptado exige el CUNE <b>y</b> la respuesta de la DIAN guardada.</summary>
    private static string? Apply(ElectronicPayrollDocument d, ElectronicPayrollTransmission intento, PayrollServiceDocument doc, string prefix,
        IReadOnlyDictionary<PayrollServiceFile, Guid> archivos, DateTime ahora)
    {
        d.ServiceDocumentId = doc.Id;
        d.Number = doc.Number;
        d.Prefix = prefix;
        d.Consecutive = doc.Number.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                        && long.TryParse(doc.Number.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
        d.Cune = Cut(doc.Cune, 96) ?? d.Cune;
        d.QrUrl = doc.QrUrl is { Length: <= 200 } qr ? qr : d.QrUrl;
        if (doc.IssueDate is { } fecha) d.GenerationDate = fecha;
        d.DianStatusCode = intento.DianStatusCode = Cut(doc.DianStatusCode, 40);
        d.DianStatusDescription = intento.StatusDescription = Cut(doc.DianStatusMessage, 300);
        d.TranslatedErrorsJson = null;
        if (archivos.TryGetValue(PayrollServiceFile.SignedXml, out var xml)) d.SignedXmlAttachmentPublicId = xml;
        if (archivos.TryGetValue(PayrollServiceFile.DianResponse, out var respuesta)) d.ApplicationResponseAttachmentPublicId = respuesta;
        if (archivos.TryGetValue(PayrollServiceFile.Pdf, out var pdf)) d.GraphicPdfAttachmentPublicId = pdf;

        if (doc.Environment != d.Environment)
        {
            const string otro = "Conecta registró el documento en un ambiente distinto al pedido: avise a soporte antes de seguir.";
            d.DeadAt = ahora;
            if (d.Status == ElectronicPayrollDocumentStatus.Generated) d.Status = ElectronicPayrollDocumentStatus.InProcess;
            intento.Outcome = TransmissionOutcome.ServiceError;
            d.TranslatedErrorsJson = Issues(ElectronicPayrollIssueSeverity.Blocking, "OtroAmbiente", [otro]);
            return otro;
        }

        if (doc.Status == PayrollServiceStatus.Rejected)
        {
            d.Status = ElectronicPayrollDocumentStatus.Rejected;
            intento.Outcome = TransmissionOutcome.Rejected;
            intento.IsValid = false;
            var motivo = string.IsNullOrWhiteSpace(doc.DianStatusMessage) ? "La DIAN rechazó el documento." : $"La DIAN rechazó el documento: {doc.DianStatusMessage}";
            d.TranslatedErrorsJson = Issues(ElectronicPayrollIssueSeverity.Blocking, "Rechazado", [motivo]);
            return motivo;
        }

        var avisos = new List<string>();
        if (doc.TotalAccrued is { } devengado && devengado != d.TotalAccrued || doc.TotalDeductions is { } deducido && deducido != d.TotalDeductions)
            avisos.Add("Los totales que calculó Conecta no son los de la nómina: revise el documento.");

        if (doc.Status == PayrollServiceStatus.Accepted && d.Cune is not null && d.ApplicationResponseAttachmentPublicId is not null)
        {
            if (d.Status != ElectronicPayrollDocumentStatus.Accepted)
            {
                d.Status = ElectronicPayrollDocumentStatus.Accepted;
                d.AcceptedAt = ahora;
                if (d.AdjustsDocument is { } original)
                {
                    original.Status = ElectronicPayrollDocumentStatus.Superseded;
                    original.ReplacedByDocumentId = d.Id;
                    original.NextAttemptAt = null;
                    original.UpdatedAt = ahora;
                }
            }
            intento.Outcome = TransmissionOutcome.Accepted;
            intento.IsValid = true;
            if (avisos.Count > 0) d.TranslatedErrorsJson = Issues(ElectronicPayrollIssueSeverity.Warning, "Totales", avisos);
            return doc.DianStatusMessage;
        }

        d.Status = ElectronicPayrollDocumentStatus.InProcess;
        intento.Outcome = TransmissionOutcome.InProcess;
        if (doc.Status == PayrollServiceStatus.Accepted) avisos.Add("La DIAN lo aceptó; falta descargar su respuesta.");
        if (avisos.Count > 0) d.TranslatedErrorsJson = Issues(ElectronicPayrollIssueSeverity.Warning, "EnProceso", avisos);
        return avisos.Count > 0 ? string.Join(" ", avisos) : $"En proceso ({doc.RawStatus}).";
    }

    /// <summary>El servicio no creó nada: el documento vuelve a manos de la responsable, y la próxima vez saldrá con otra clave.</summary>
    private static void Release(ElectronicPayrollDocument d)
    {
        d.Status = ElectronicPayrollDocumentStatus.Generated;
        d.TransmitRequestedAt = d.NextAttemptAt = null;
        d.RequestJson = d.IdempotencyKey = d.ServiceEndpointKey = null;
        d.Version++;
    }

    private void Schedule(ElectronicPayrollDocument d, int intentos, DateTime ahora)
    {
        if (d.TransmitRequestedAt is null) return;
        if (d.Status == ElectronicPayrollDocumentStatus.Rejected || d.DeadAt is not null) { d.NextAttemptAt = null; return; }
        if (d.Status == ElectronicPayrollDocumentStatus.Accepted)
        {
            var faltan = d.SignedXmlAttachmentPublicId is null || d.GraphicPdfAttachmentPublicId is null;
            d.NextAttemptAt = faltan && intentos < MaxFileAttempts ? ahora + waits.Tras(intentos) : null;
            return;
        }
        if (intentos >= MaxAttempts) { d.DeadAt = ahora; d.NextAttemptAt = null; return; }
        d.NextAttemptAt = ahora + waits.Tras(intentos);
    }

    private async Task<IReadOnlyDictionary<PayrollServiceFile, Guid>> FilesAsync(ElectronicPayrollDocument d, PayrollGatewayTarget target, PayrollServiceDocument doc, CancellationToken ct)
    {
        var guardados = new Dictionary<PayrollServiceFile, Guid>();
        if (doc.Status == PayrollServiceStatus.InProcess) return guardados;
        (PayrollServiceFile Cual, bool Falta, string Nombre, string Tipo)[] pedidos =
        [
            (PayrollServiceFile.DianResponse, d.ApplicationResponseAttachmentPublicId is null, $"{doc.Number}-respuesta-dian", "application/xml"),
            (PayrollServiceFile.SignedXml, d.SignedXmlAttachmentPublicId is null, doc.Number, "application/xml"),
            (PayrollServiceFile.Pdf, d.GraphicPdfAttachmentPublicId is null && doc.Status == PayrollServiceStatus.Accepted, doc.Number, "application/pdf"),
        ];
        foreach (var (cual, _, nombre, tipo) in pedidos.Where(p => p.Falta))
        {
            var archivo = await gateway.DownloadAsync(target, doc.Id, cual, ct);
            if (archivo is not { Outcome: PayrollGatewayOutcome.Ok, Content: { Length: > 0 } bytes }) continue;
            var mime = archivo.ContentType?.Contains("zip", StringComparison.OrdinalIgnoreCase) == true ? "application/zip" : tipo;
            var extension = mime switch { "application/pdf" => "pdf", "application/zip" => "zip", _ => "xml" };
            var subida = await sender.Send(new UploadAttachmentCommand(GenerateElectronicPayrollCommandHandler.OwnerEntityType, d.PublicId, $"{nombre}.{extension}", mime, bytes), ct);
            if (subida.IsSuccess) guardados[cual] = subida.Value;
        }
        return guardados;
    }

    private static Result<ElectronicPayrollAttemptDto> Skipped(ElectronicPayrollDocument d) => Result.Success(new ElectronicPayrollAttemptDto(false, d.Status));

    /// <summary>La correlación de los intentos de una misma clave.</summary>
    private static Guid CorrelationOf(string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0, 16));

    private static string Issues(ElectronicPayrollIssueSeverity severity, string code, IEnumerable<string> messages) =>
        JsonSerializer.Serialize(messages.Select(m => new ElectronicPayrollIssueDto(severity.ToString(), code, m)), ElectronicPayrollMonthLoader.ContractJson);

    private static string? Cut(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Length <= max ? s : s[..max];
}
