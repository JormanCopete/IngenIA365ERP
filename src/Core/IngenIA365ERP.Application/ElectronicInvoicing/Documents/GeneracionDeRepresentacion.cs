using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing.Transactions;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.ElectronicInvoicing.Documents;

/// <summary>
/// Genera y guarda la representación gráfica de una versión (feature 012, I4, T719; contracts/dian.md §13.1): al validarse o al expedirse en
/// contingencia, con la plantilla única del ERP (<see cref="IRepresentacionGraficaRenderer"/>), el canónico verificado de la versión, el estado y
/// sus leyendas, y el QR <b>tal como lo devolvió el canal</b>. El PDF queda como artefacto de la versión (<c>GraphicPdfAttachmentPublicId</c>,
/// una sola vez) y las reimpresiones usan el guardado. Si la versión ya lo tiene, no genera otro. Mientras la API no registre el renderizador
/// (T750), no genera. (nuevo)
/// <para>
/// Feature 028 (pedido del dueño del 2026-11-30): con <c>GraphicRepresentationBy = Channel</c> y el documento validado, guarda la del proveedor
/// (<see cref="RepresentacionDelProveedor"/>). Si el proveedor todavía no la tiene, espera <see cref="IntentosAntesDeLaPropia"/> seguimientos y
/// después usa la del ERP; si no se le pudo preguntar, queda pendiente y el seguimiento reintenta.
/// </para>
/// </summary>
public sealed class GeneracionDeRepresentacion(IApplicationDbContext db, GuardadoDeArtefactos artefactos, ILogger<GeneracionDeRepresentacion> logger,
    IRepresentacionGraficaRenderer? renderer = null, RepresentacionDelProveedor? proveedor = null,
    IngenIA365ERP.Application.Common.Impresos.MembreteDeImpresos? membrete = null)
{
    /// <summary>Cuántos seguimientos fallidos se espera el PDF del proveedor antes de usar el del ERP.</summary>
    public const int IntentosAntesDeLaPropia = 3;

    /// <summary>El PDF guardado (para entregarlo sin volver a leerlo), o nulo si ya existía o no hay renderizador.</summary>
    public async Task<byte[]?> GenerarAsync(ElectronicDocument documento, ElectronicDocumentVersion version, CancellationToken ct) =>
        (await IntentarAsync(documento, version, ct)).Pdf;

    /// <summary>
    /// Como <see cref="GenerarAsync"/>, y además el motivo si quedó pendiente de la representación del proveedor (el seguimiento lo reintenta).
    /// </summary>
    public async Task<(byte[]? Pdf, string? Pendiente)> IntentarAsync(ElectronicDocument documento, ElectronicDocumentVersion version, CancellationToken ct)
    {
        if (version.GraphicPdfAttachmentPublicId is not null) return (null, null);
        if (proveedor is not null && documento.GraphicRepresentationBy == GraphicRepresentationBy.Channel
            && documento.Status is ElectronicDocumentStatus.Validated or ElectronicDocumentStatus.ValidatedWithNotices)
        {
            var delProveedor = await proveedor.PedirAsync(documento, ct);
            switch (delProveedor.Desenlace)
            {
                case DesenlaceDeRepresentacionDelProveedor.Entregado:
                    if (await artefactos.GuardarAsync(documento, version.VersionNumber, ArtefactosElectronicos.GraphicRepresentation,
                            GuardadoDeArtefactos.TipoPdf, delProveedor.Bytes!, ct) is not { } id)
                        return (null, "Representación del proveedor: el almacén de adjuntos no la guardó.");
                    version.FijarArtefacto(ArtefactoDeVersion.RepresentacionGrafica, id);
                    await db.SaveChangesAsync(ct);
                    return (delProveedor.Bytes, null);
                default:
                    // Ni «no la tiene» ni «no respondió» frenan la entrega al comprador para siempre: tras unos seguimientos, la del ERP.
                    if (documento.FollowUpAttempts < IntentosAntesDeLaPropia)
                        return (null, delProveedor.Desenlace == DesenlaceDeRepresentacionDelProveedor.Pendiente
                            ? $"Representación del proveedor: {delProveedor.Motivo}"
                            : "Representación del proveedor: todavía no la entrega; se vuelve a pedir.");
                    logger.LogInformation("[FE.RepresentacionDelErp] {Numero}: {Motivo} Se usa la del ERP.", documento.Number, delProveedor.Motivo);
                    break;
            }
        }
        return (await GuardarLaDelErpAsync(documento, version, ct), null);
    }

    /// <summary>Renderiza la del ERP con <see cref="RenderizarAsync"/> y la guarda como la representación de la versión.</summary>
    private async Task<byte[]?> GuardarLaDelErpAsync(ElectronicDocument documento, ElectronicDocumentVersion version, CancellationToken ct)
    {
        if (renderer is null)
        {
            logger.LogDebug("[FE.SinRenderizador] {Numero}: la representación gráfica no está registrada en este proceso.", documento.Number);
            return null;
        }

        var pdf = await RenderizarAsync(documento, version, ct);
        if (pdf is null) return null;

        if (await artefactos.GuardarAsync(documento, version.VersionNumber, ArtefactosElectronicos.GraphicRepresentation, GuardadoDeArtefactos.TipoPdf,
                pdf, ct) is { } id)
        {
            version.FijarArtefacto(ArtefactoDeVersion.RepresentacionGrafica, id);
            await db.SaveChangesAsync(ct);
        }
        return pdf;
    }

    /// <summary>
    /// La representación de la versión con la plantilla de hoy, sin guardarla: la primera vez la guarda <see cref="GenerarAsync"/>; la carta
    /// la imprime siempre así (2026-11-30, pedido del dueño: las ya guardadas decían «Medio 10» en vez del nombre del medio de pago). Nulo sin
    /// renderizador o si el canónico no se pudo verificar. <paramref name="atencion"/>: los renglones de caja, cajero y vendedor que pone el
    /// módulo fuente.
    /// </summary>
    public async Task<byte[]?> RenderizarAsync(ElectronicDocument documento, ElectronicDocumentVersion version, CancellationToken ct,
        IReadOnlyList<string>? atencion = null)
    {
        if (renderer is null) return null;
        var construido = await artefactos.ConstruidoVerificadoAsync(documento, version, ct);
        if (construido.IsFailure) return null;
        // 2026-12-03: el membrete de hoy (logotipo, teléfono, software) con la condición tributaria sellada en el emisor del documento.
        var canonico = construido.Value.Documento;
        var fecha = DateOnly.FromDateTime(canonico.IssuedAt.Date);
        var datos = membrete is null
            ? null
            : await membrete.LeerAsync(fecha, ct, IngenIA365ERP.Application.Common.Impresos.MembreteDeImpresos.CondicionTributaria(canonico.Issuer, fecha));
        return renderer.Renderizar(new SolicitudDeRepresentacion(
            construido.Value.Documento,
            documento.Status,
            documento.ContingencyType,
            documento.UniqueCode,
            documento.QrContent,
            LeyendasDeRepresentacion.Para(documento.Kind, documento.Status, documento.ContingencyType, documento.Environment,
                !string.IsNullOrWhiteSpace(documento.UniqueCode)),
            LeyendasDeRepresentacion.FormatoDe(documento.Kind),
            construido.Value.NombresDeMedios,
            atencion,
            datos,
            documento.ValidatedAt));
    }
}
