using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// El comprobante de una factura de servicios no se edita, descarta ni reversa por separado desde Comprobantes (feature 039, D1): lo gobierna la
/// factura, y así las dos dicen siempre lo mismo. Contabilizar su borrador sí se hace allí. (nuevo)
/// </summary>
public static class ComprobanteDeFacturaDeServicios
{
    public static async Task<Error?> GuardaAsync(IApplicationDbContext db, AccountingDocument documento, CancellationToken ct)
    {
        if (documento.SourceType != ServiceInvoice.TipoDeOrigen) return null;
        var f = await db.ServiceInvoices.AsNoTracking().Where(x => x.PublicId == documento.SourcePublicId).Select(x => new { x.Prefix, x.Number, x.PublicId }).FirstOrDefaultAsync(ct);
        return f is null ? null : ErroresDeFacturaDeServicios.VoucherOwned($"{f.Prefix}{f.Number}", f.PublicId);
    }
}
