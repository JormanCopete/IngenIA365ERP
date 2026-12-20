using System.Security.Cryptography;
using System.Text;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.ElectronicInvoicing.Channels;
using IngenIA365ERP.Application.ElectronicInvoicing.Settings;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing.Transactions;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.ElectronicInvoicing.Documents;

/// <summary>Con qué canal, contexto y referencia se le pide algo más al canal sellado de un documento ya enviado. (nuevo, 2026-12-12)</summary>
public sealed record DescargaPreparada(ICanalDeEmisionElectronica Canal, ContextoDeCanal Contexto, ReferenciaDeEnvio Referencia);

/// <summary>
/// Prepara lo que hace falta para bajar un archivo del canal sellado de un documento (el PDF del proveedor, o los archivos de la DIAN que el
/// canal dejó para después): el canal registrado, el contexto con la credencial de la cooperativa y la referencia del último envío. No llama al
/// canal. (nuevo, 2026-12-12; sale de <see cref="RepresentacionDelProveedor"/>)
/// </summary>
public sealed class DescargaDelCanal(
    IApplicationDbContext db,
    ICanalesDeEmision canales,
    ICredencialesDeCanal credenciales,
    ICurrentTenantService tenant)
{
    /// <summary>¿El canal del documento está registrado en este proceso?</summary>
    public bool Registrado(ElectronicDocument documento) => canales.Codigos.Contains(documento.ChannelCode, StringComparer.OrdinalIgnoreCase);

    /// <summary>El canal, el contexto y la referencia; o el motivo por el que hoy no se puede preguntar (se reintenta).</summary>
    public async Task<(DescargaPreparada? Preparada, string? Motivo)> PrepararAsync(ElectronicDocument documento, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(documento);
        if (!Registrado(documento)) return (null, $"El canal {documento.ChannelCode} no está registrado.");
        var canal = canales.Resolver(documento.ChannelCode);

        var cooperativa = ConfiguracionDeEmision.Cooperativa(tenant);
        if (cooperativa.IsFailure) return (null, cooperativa.Error.Message);
        var credencial = await credenciales.ResolverAsync(documento.ChannelCode, ct);
        if (credencial.IsFailure) return (null, credencial.Error.Message);

        var configuracion = documento.EmissionSetting ?? await db.ElectronicEmissionSettings.FirstAsync(s => s.Id == documento.EmissionSettingId, ct);
        var contexto = new ContextoDeCanal(cooperativa.Value, configuracion.IssuerTaxId, configuracion.IssuerCheckDigit, documento.Mode,
            documento.Environment, documento.SoftwareId, configuracion.TestSetId, null, null, credencial.Value, ContextoDeCanal.ParametrosDe(configuracion));
        var externa = await db.ElectronicDocumentTransmissions.AsNoTracking()
            .Where(t => t.ElectronicDocumentId == documento.Id && t.ExternalReference != null)
            .OrderByDescending(t => t.AttemptNumber)
            .Select(t => t.ExternalReference)
            .FirstOrDefaultAsync(ct);
        var referencia = new ReferenciaDeEnvio(documento.Prefix, documento.Consecutive, documento.Environment, documento.UniqueCode, externa);
        return (new DescargaPreparada(canal, contexto, referencia), null);
    }
}

/// <summary>
/// Los archivos de la DIAN que el canal dejó para después (2026-12-12): un documento queda validado en cuanto la DIAN decide, con el código
/// único y el QR (<see cref="ResultadoDeCanal.RespuestaPorDescargar"/>), y el seguimiento baja aquí lo que falte —el XML firmado, el
/// <c>AttachedDocument</c> (sin él no sale el correo al comprador) y la respuesta de validación—, antes de la representación y la entrega.
/// <para>
/// Le faltan a un documento validado que no tiene ningún intento con respuesta de validación: hasta este cambio la máquina no dejaba validar
/// sin ella, así que los documentos anteriores nunca entran aquí. La respuesta que se baja queda en un intento <c>Download</c>, donde la buscan
/// la bandeja y el enlace de descarga. Si el proveedor todavía no los entrega (404), se vuelve a preguntar unas veces seguidas
/// (<see cref="Reintentos"/> cada <see cref="Pausa"/>) y, si siguen sin estar, queda pendiente con las esperas del seguimiento. Scoped.
/// </para>
/// </summary>
public sealed class ArtefactosPendientesDelCanal(
    IApplicationDbContext db,
    DescargaDelCanal descarga,
    GuardadoDeArtefactos artefactos,
    IActorActual actorActual,
    IDateTimeService reloj,
    ILogger<ArtefactosPendientesDelCanal> logger)
{
    /// <summary>Cuántas veces seguidas se pregunta por un archivo que el proveedor todavía no entrega.</summary>
    public int Reintentos { get; init; } = 5;

    /// <summary>La pausa entre esas preguntas.</summary>
    public TimeSpan Pausa { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>El reloj de las pausas (las pruebas ponen uno que no espera).</summary>
    public TimeProvider Tiempo { get; init; } = TimeProvider.System;

    /// <summary>¿Al documento le faltan los archivos que el canal dejó para después?</summary>
    public async Task<bool> FaltanAsync(ElectronicDocument documento, CancellationToken ct) =>
        documento.Status is ElectronicDocumentStatus.Validated or ElectronicDocumentStatus.ValidatedWithNotices
        && !await db.ElectronicDocumentTransmissions.AsNoTracking()
            .AnyAsync(t => t.ElectronicDocumentId == documento.Id && t.ApplicationResponseAttachmentPublicId != null, ct);

    /// <summary>Baja y guarda lo que falte. Nulo si quedó al día (o no le faltaba nada); si no, el motivo (el seguimiento lo reintenta).</summary>
    public async Task<string?> CompletarAsync(ElectronicDocument documento, ElectronicDocumentVersion version, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(documento);
        ArgumentNullException.ThrowIfNull(version);
        if (!await FaltanAsync(documento, ct)) return null;

        var (preparada, motivo) = await descarga.PrepararAsync(documento, ct);
        if (preparada is null) return $"Archivos de la DIAN: {motivo}";

        if (version.SignedXmlAttachmentPublicId is null)
        {
            var (xml, pendiente) = await BajarAsync(preparada, TipoDeArtefacto.XmlFirmado, ct);
            if (xml is null) return pendiente;
            if (await artefactos.GuardarAsync(documento, version.VersionNumber, ArtefactosElectronicos.SignedXml, TipoDe(xml.Artefacto),
                    xml.Artefacto.Bytes, ct) is not { } id)
                return "Archivos de la DIAN: el almacén de adjuntos no guardó el XML firmado.";
            version.FijarArtefacto(ArtefactoDeVersion.XmlFirmado, id);
            if (string.IsNullOrWhiteSpace(documento.QrContent) && !string.IsNullOrWhiteSpace(xml.Qr))
                documento.QrContent = xml.Qr.Length <= 1000 ? xml.Qr : xml.Qr[..1000];
            await db.SaveChangesAsync(ct);
        }

        if (version.AttachedDocumentAttachmentPublicId is null)
        {
            var (attached, pendiente) = await BajarAsync(preparada, TipoDeArtefacto.AttachedDocument, ct);
            if (attached is null) return pendiente;
            if (await artefactos.GuardarAsync(documento, version.VersionNumber, ArtefactosElectronicos.AttachedDocument, TipoDe(attached.Artefacto),
                    attached.Artefacto.Bytes, ct) is not { } id)
                return "Archivos de la DIAN: el almacén de adjuntos no guardó el AttachedDocument.";
            version.FijarArtefacto(ArtefactoDeVersion.AttachedDocument, id);
            await db.SaveChangesAsync(ct);
        }

        var pedidoEn = reloj.UtcNow;
        var (respuesta, sinRespuesta) = await BajarAsync(preparada, TipoDeArtefacto.ApplicationResponse, ct);
        if (respuesta is null) return sinRespuesta;
        if (await artefactos.GuardarAsync(documento, version.VersionNumber, ArtefactosElectronicos.ApplicationResponse, TipoDe(respuesta.Artefacto),
                respuesta.Artefacto.Bytes, ct) is not { } respuestaId)
            return "Archivos de la DIAN: el almacén de adjuntos no guardó la respuesta de validación.";

        var actor = await actorActual.ObtenerAsync(ct);
        var intento = await db.ElectronicDocumentTransmissions.Where(t => t.ElectronicDocumentId == documento.Id)
            .Select(t => (int?)t.AttemptNumber).MaxAsync(ct) ?? 0;
        var enviado = $"descarga|{preparada.Referencia.Numero}|{preparada.Referencia.UniqueCode}|{preparada.Referencia.ExternalReference}";
        db.ElectronicDocumentTransmissions.Add(new ElectronicDocumentTransmission
        {
            ElectronicDocumentId = documento.Id,
            VersionId = version.Id,
            AttemptNumber = intento + 1,
            Operation = TransmissionOperation.Download,
            ChannelCode = documento.ChannelCode,
            RequestedAt = pedidoEn,
            CompletedAt = pedidoEn.AddMilliseconds(respuesta.DuracionMs),
            DurationMs = (int)Math.Min(int.MaxValue, Math.Max(0, respuesta.DuracionMs)),
            RequestedByKind = actor.Kind,
            RequestedByUserId = actor.UserId,
            RequestedByName = actor.Clave.Length <= 150 ? actor.Clave : actor.Clave[..150],
            IdempotencyKey = $"descarga:{documento.PublicId:N}:{version.VersionNumber}",
            RequestSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(enviado))),
            Outcome = documento.Status == ElectronicDocumentStatus.ValidatedWithNotices ? ChannelOutcome.ValidatedWithNotices : ChannelOutcome.Validated,
            IsValid = true,
            ExternalReference = preparada.Referencia.ExternalReference is { Length: > 100 } larga ? larga[..100] : preparada.Referencia.ExternalReference,
            ApplicationResponseAttachmentPublicId = respuestaId,
        });
        await db.SaveChangesAsync(ct);
        logger.LogInformation("[FE.ArchivosDeLaDian] {Numero} ({DocumentoPublicId}): XML, AttachedDocument y respuesta de validación guardados.",
            documento.Number, documento.PublicId);
        return null;
    }

    private sealed record Bajado(ArtefactoDelCanal Artefacto, string? Qr, long DuracionMs);

    /// <summary>Baja un archivo; si el proveedor todavía no lo tiene, vuelve a preguntar unas veces seguidas.</summary>
    private async Task<(Bajado? Bajado, string? Pendiente)> BajarAsync(DescargaPreparada p, TipoDeArtefacto tipo, CancellationToken ct)
    {
        ResultadoDeCanal? ultimo = null;
        for (var vez = 0; vez <= Math.Max(0, Reintentos); vez++)
        {
            if (vez > 0) await Task.Delay(Pausa, Tiempo, ct);
            ultimo = await p.Canal.DescargarArtefactoAsync(p.Referencia, tipo, p.Contexto, ct);
            var artefacto = ultimo.Artefactos.FirstOrDefault(a => a.Tipo == tipo && a.Bytes is { Length: > 0 });
            if (artefacto is not null) return (new Bajado(artefacto, ultimo.QrContent, ultimo.DurationMs), null);
            if (ultimo.Outcome != ChannelOutcome.NotFound) break;
        }
        var detalle = ultimo is null ? null
            : ultimo.Outcome == ChannelOutcome.NotFound ? "el proveedor todavía no lo entrega"
            : ultimo.Mensajes.FirstOrDefault()?.Traduccion ?? ultimo.Mensajes.FirstOrDefault()?.Texto ?? ultimo.Outcome.ToString();
        return (null, $"Archivos de la DIAN: {Nombre(tipo)}: {detalle}.");
    }

    private static string Nombre(TipoDeArtefacto tipo) => tipo switch
    {
        TipoDeArtefacto.XmlFirmado => "XML firmado",
        TipoDeArtefacto.AttachedDocument => "AttachedDocument",
        TipoDeArtefacto.ApplicationResponse => "respuesta de validación",
        _ => tipo.ToString(),
    };

    private static string TipoDe(ArtefactoDelCanal a) =>
        !string.IsNullOrWhiteSpace(a.ContentType) ? a.ContentType.Split(';')[0].Trim().ToLowerInvariant()
        : a.NombreDeArchivo.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? GuardadoDeArtefactos.TipoZip : GuardadoDeArtefactos.TipoXml;
}
