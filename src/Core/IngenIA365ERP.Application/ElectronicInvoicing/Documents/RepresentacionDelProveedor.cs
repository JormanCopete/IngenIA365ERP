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
public sealed class RepresentacionDelProveedor(ICanalesDeEmision canales, DescargaDelCanal descarga)
{
    public async Task<PdfDelProveedor> PedirAsync(ElectronicDocument documento, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(documento);
        if (!descarga.Registrado(documento))
            return new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.NoLoTiene, Motivo: $"El canal {documento.ChannelCode} no está registrado.");
        if (!canales.Resolver(documento.ChannelCode).Capacidades.DevuelvePdf)
            return new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.NoLoTiene, Motivo: $"El canal {documento.ChannelCode} no entrega PDF.");

        var (preparada, motivo) = await descarga.PrepararAsync(documento, ct);
        if (preparada is null) return new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.Pendiente, Motivo: motivo);

        var resultado = await preparada.Canal.DescargarArtefactoAsync(preparada.Referencia, TipoDeArtefacto.RepresentacionGrafica, preparada.Contexto, ct);
        var pdf = resultado.Artefactos.FirstOrDefault(a => a.Tipo == TipoDeArtefacto.RepresentacionGrafica && a.Bytes is { Length: > 0 });
        if (pdf is not null) return new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.Entregado, pdf.Bytes);
        return resultado.Outcome == ChannelOutcome.NotFound
            ? new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.NoLoTiene, Motivo: "El proveedor no entregó su representación gráfica.")
            : new PdfDelProveedor(DesenlaceDeRepresentacionDelProveedor.Pendiente,
                Motivo: resultado.Mensajes.FirstOrDefault()?.Traduccion ?? resultado.Mensajes.FirstOrDefault()?.Texto ?? resultado.Outcome.ToString());
    }
}
