using IngenIA365ERP.Application.Common.Integration.FacturasDeProveedor;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Domain.Entities.Inventory.Purchasing;
using IngenIA365ERP.Domain.Enums.Inventory;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Purchasing;

/// <summary>
/// Lo que Compras responde a Contabilidad antes de registrar una factura de servicios (feature 039, frente D): el registro vivo con el mismo número
/// del mismo proveedor, o con el mismo CUFE. Sólo lee. (nuevo)
/// </summary>
public sealed class FacturasDeCompraRegistradas(IApplicationDbContext db) : IFacturasDeCompraRegistradas
{
    public async Task<string?> DondeEstaAsync(FacturaDeProveedorBuscada factura, CancellationToken ct)
    {
        var numero = SupplierInvoiceDetail.NormalizarNumero(factura.NumeroVisible);
        var cufe = SupplierInvoiceDetail.NormalizarCufe(factura.Cufe);
        var clase = factura.EsNota ? DocumentClass.SupplierNote : DocumentClass.SupplierInvoice;
        int? proveedor = factura.SupplierPublicId is { } pp
            ? await db.People.AsNoTracking().Where(p => p.PublicId == pp).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct)
            : null;
        var documento = await db.SupplierInvoiceDetails.AsNoTracking()
            .Where(d => !d.IsReleased
                && ((proveedor != null && d.SupplierPersonId == proveedor && d.DocumentClass == clase && d.SupplierPrefix + d.SupplierNumber == numero)
                    || (cufe != null && d.Cufe == cufe)))
            .Select(d => d.DocumentId).FirstOrDefaultAsync(ct);
        if (documento == 0)
            // Tampoco si es una factura anterior al ERP, registrada para devolver contra ella.
            return !factura.EsNota && await db.PriorSupplierInvoices.AsNoTracking().AnyAsync(f =>
                (proveedor != null && f.SupplierPersonId == proveedor && f.SupplierPrefix + f.SupplierNumber == numero) || (cufe != null && f.Cufe == cufe), ct)
                ? "Compras (como factura anterior)" : null;
        var d = await db.InventoryDocuments.AsNoTracking().IgnoreQueryFilters().Where(x => x.Id == documento).Select(x => new { x.Prefix, x.Number }).FirstAsync(ct);
        return VistaDeDocumentos.NumeroVisible(d.Prefix, d.Number) is { Length: > 0 } visible ? $"Compras ({visible})" : "Compras (un borrador)";
    }
}
