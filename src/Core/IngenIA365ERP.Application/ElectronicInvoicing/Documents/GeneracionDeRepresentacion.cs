using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing.Transactions;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.ElectronicInvoicing.Documents;

/// <summary>
/// Genera y guarda la representación gráfica de una versión (feature 012, I4, T719; contracts/dian.md §13.1): al validarse o al expedirse en
/// contingencia, con la plantilla única del ERP (<see cref="IRepresentacionGraficaRenderer"/>), el canónico verificado de la versión, el estado y
/// sus leyendas, y el QR <b>tal como lo devolvió el canal</b>. El PDF queda como artefacto de la versión (<c>GraphicPdfAttachmentPublicId</c>,
/// una sola vez) y las reimpresiones usan el guardado. Si la versión ya lo tiene, no genera otro. Mientras la API no registre el renderizador
/// (T750), no genera. (nuevo)
/// </summary>
public sealed class GeneracionDeRepresentacion(IApplicationDbContext db, GuardadoDeArtefactos artefactos, ILogger<GeneracionDeRepresentacion> logger,
    IRepresentacionGraficaRenderer? renderer = null)
{
    /// <summary>El PDF generado (para entregarlo sin volver a leerlo), o nulo si ya existía o no hay renderizador.</summary>
    public async Task<byte[]?> GenerarAsync(ElectronicDocument documento, ElectronicDocumentVersion version, CancellationToken ct)
    {
        if (version.GraphicPdfAttachmentPublicId is not null) return null;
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
            atencion));
    }
}
