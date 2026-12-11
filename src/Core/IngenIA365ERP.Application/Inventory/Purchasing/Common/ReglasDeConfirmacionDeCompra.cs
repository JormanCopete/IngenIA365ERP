using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Inventory;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Purchasing.Common;

/// <summary>
/// 2026-12-10 (pedido del dueño): la recepción y la factura del proveedor que se confirman desde su borrador piden lo mismo que la compra
/// directa. Las dos reglas sólo se miran si la pantalla las manda, así que las demás rutas y la confirmación por aprobación no cambian:
/// <list type="bullet">
/// <item><b>El proveedor no responsable de IVA</b> (<c>acknowledgeWithoutVat = false</c>): si el cálculo deja el IVA por fuera por el
/// proveedor, no se confirma sin que quien compra lo acepte (<c>Inventory.Purchase.SupplierNotVatResponsible</c>). Nulo = no se mira.</item>
/// <item><b>El XML del proveedor</b> en la factura (<c>xml</c>): lo que no cuadra —descuento o cargo de la cabecera, el IVA o el total fuera
/// de <c>Compras.ToleranciaFrenteAlXml</c>, un producto sin la unidad del proveedor— exige la nota aclaratoria
/// (<c>Inventory.Purchase.XmlClarificationRequired</c>); la nota la guarda la pantalla en las notas del borrador. Confirmada, se recuerdan
/// las equivalencias marcadas y se avisa al supervisor por las unidades, como en la compra directa (<see cref="ControlDelXmlDeCompra"/>).</item>
/// </list>
/// (nuevo)
/// </summary>
public sealed class ReglasDeConfirmacionDeCompra(
    IApplicationDbContext db,
    VistaDeDocumentos vista,
    CalculoTributarioDeCompra calculo,
    ILectorDeParametros? parametros = null,
    IAlertas? alertas = null)
{
    /// <summary>Lo que impide confirmar el borrador (nulo = adelante). Lo que no es un borrador de recepción o de factura lo decide el flujo común.</summary>
    public async Task<Error?> AntesAsync(Guid documentoPublicId, bool? aceptaSinIva, DirectPurchaseXmlRequest? xml, CancellationToken ct)
    {
        if (aceptaSinIva is not false && xml is null) return null;
        var documento = await vista.BuscarAsync(documentoPublicId, DocumentClassGroup.Purchases, seguir: false, ct);
        if (documento is null || documento.Status != DocumentStatus.Draft
            || documento.Class is not (DocumentClass.PurchaseReceipt or DocumentClass.SupplierInvoice))
            return null;

        // 2026-12-11 (decisión del dueño): la recepción no pregunta por el IVA; el almacén cuenta y valida lo que llegó.
        if (aceptaSinIva == false && documento.Class == DocumentClass.SupplierInvoice && documento.CounterpartyPersonId is int personaId
            && documento.DocumentType is { } tipo)
        {
            var previa = await calculo.CalcularAsync(documento, tipo, ct);
            if (previa.IsSuccess && previa.Value.LineasSinIvaPorElProveedor is { Count: > 0 } sinIva
                && await db.People.AsNoTracking().IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == personaId, ct) is { } proveedor)
                return ErroresDeCompras.SupplierNotVatResponsible(Pos.BorradorDelPos.Nombre(proveedor), proveedor.PublicId, sinIva);
        }

        if (xml is not null && documento.Class == DocumentClass.SupplierInvoice && string.IsNullOrWhiteSpace(xml.ClarificationNote))
            return await ControlDelXmlDeCompra.RevisarAsync(parametros, xml, documento.TaxTotal, documento.Total, documento.OperationDate, ct);
        return null;
    }

    /// <summary>
    /// Confirmada la factura —o la recepción que leyó el XML del proveedor (2026-12-11)—, las equivalencias marcadas y el aviso por las
    /// unidades, en la misma transacción.
    /// </summary>
    public async Task DespuesAsync(Guid documentoPublicId, DirectPurchaseXmlRequest? xml, CancellationToken ct)
    {
        if (xml?.Lines is not { Count: > 0 } lineas) return;
        var documento = await db.InventoryDocuments.AsNoTracking().Where(d => d.PublicId == documentoPublicId)
            .Select(d => new { d.Id, d.Class, d.CounterpartyPersonId }).FirstOrDefaultAsync(ct);
        if (documento is not { Class: DocumentClass.SupplierInvoice or DocumentClass.PurchaseReceipt, CounterpartyPersonId: int proveedor }) return;
        var detalle = await db.SupplierInvoiceDetails.AsNoTracking().FirstOrDefaultAsync(d => d.DocumentId == documento.Id, ct);
        var delProveedor = detalle is null ? null : new SupplierDocumentRequest(detalle.SupplierPrefix, detalle.SupplierNumber, detalle.Cufe, detalle.IssueDate);
        await ControlDelXmlDeCompra.DespuesAsync(db, alertas, proveedor, lineas, xml.ClarificationNote?.Trim(), delProveedor, ct);
    }
}
