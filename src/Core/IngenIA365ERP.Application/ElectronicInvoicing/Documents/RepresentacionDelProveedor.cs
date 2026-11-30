using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.ElectronicInvoicing.Channels;
using IngenIA365ERP.Application.ElectronicInvoicing.Settings;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.ElectronicInvoicing.Documents;

/// <summary>Qué pasó al pedir el PDF del proveedor. (nuevo, 028)</summary>
public enum DesenlaceDeRepresentacionDelProveedor
{
    /// <summary>Lo entregó: <see cref="PdfDelProveedor.Bytes"/>.</summary>
    Entregado = 1,

    /// <summary>El proveedor no lo tiene (no es obligatorio): se usa el del ERP.</summary>
    NoLoTiene = 2,

    /// <summary>No se pudo preguntar (canal caído, credencial): se reintenta.</summary>
    Pendiente = 3,
}

/// <summary>El PDF del proveedor, o por qué no lo hay. (nuevo, 028)</summary>
public sealed record PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor Desenlace, byte[]? Bytes = null, string? Motivo = null);

/// <summary>
/// Pide al canal sellado del documento su propia representación gráfica (feature 028, pedido del dueño del 2026-11-30): sólo para un documento
/// con <c>GraphicRepresentationBy = Channel</c>. No guarda nada; lo guarda <see cref="GeneracionDeRepresentacion"/>. (nuevo)
/// </summary>
public sealed class RepresentacionDelProveedor(
    IApplicationDbContext db,
    ICanalesDeEmision canales,
    ICredencialesDeCanal credenciales,
    ICurrentTenantService tenant)
{
    public async Task<PdfDelProveedor> PedirAsync(ElectronicDocument documento, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(documento);
        if (!canales.Codigos.Contains(documento.ChannelCode, StringComparer.OrdinalIgnoreCase))
            return new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.NoLoTiene, Motivo: $"El canal {documento.ChannelCode} no está registrado.");
        var canal = canales.Resolver(documento.ChannelCode);
        if (!canal.Capacidades.DevuelvePdf)
            return new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.NoLoTiene, Motivo: $"El canal {documento.ChannelCode} no entrega PDF.");

        var cooperativa = ConfiguracionDeEmision.Cooperativa(tenant);
        if (cooperativa.IsFailure) return new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.Pendiente, Motivo: cooperativa.Error.Message);
        var credencial = await credenciales.ResolverAsync(documento.ChannelCode, ct);
        if (credencial.IsFailure) return new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.Pendiente, Motivo: credencial.Error.Message);

        var configuracion = documento.EmissionSetting ?? await db.ElectronicEmissionSettings.FirstAsync(s => s.Id == documento.EmissionSettingId, ct);
        var contexto = new ContextoDeCanal(cooperativa.Value, configuracion.IssuerTaxId, configuracion.IssuerCheckDigit, documento.Mode,
            documento.Environment, documento.SoftwareId, configuracion.TestSetId, null, null, credencial.Value, ContextoDeCanal.ParametrosDe(configuracion));
        var externa = await db.ElectronicDocumentTransmissions.AsNoTracking()
            .Where(t => t.ElectronicDocumentId == documento.Id && t.ExternalReference != null)
            .OrderByDescending(t => t.AttemptNumber)
            .Select(t => t.ExternalReference)
            .FirstOrDefaultAsync(ct);
        var referencia = new ReferenciaDeEnvio(documento.Prefix, documento.Consecutive, documento.Environment, documento.UniqueCode, externa);

        var resultado = await canal.DescargarArtefactoAsync(referencia, TipoDeArtefacto.RepresentacionGrafica, contexto, ct);
        var pdf = resultado.Artefactos.FirstOrDefault(a => a.Tipo == TipoDeArtefacto.RepresentacionGrafica && a.Bytes is { Length: > 0 });
        if (pdf is not null) return new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.Entregado, pdf.Bytes);
        return resultado.Outcome == ChannelOutcome.NotFound
            ? new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.NoLoTiene, Motivo: "El proveedor no entregó su representación gráfica.")
            : new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.Pendiente,
                Motivo: resultado.Mensajes.FirstOrDefault()?.Traduccion ?? resultado.Mensajes.FirstOrDefault()?.Texto ?? resultado.Outcome.ToString());
    }
}
