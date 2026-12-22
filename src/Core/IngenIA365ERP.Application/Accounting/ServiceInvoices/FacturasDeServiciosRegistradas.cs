using IngenIA365ERP.Application.Common.Integration.FacturasDeProveedor;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// La misma factura de un proveedor no se registra dos veces, ni aquí ni en Compras (feature 039, D1). Responde a Compras por su puerto y revisa las
/// propias; por el número junto (prefijo y número) y por el CUFE. Los dos índices únicos de <c>ACC_ServiceInvoices</c> cierran la carrera entre dos
/// personas. (nuevo)
/// </summary>
public sealed class FacturasDeServiciosRegistradas(IApplicationDbContext db) : IFacturasDeServiciosRegistradas
{
    public const string IndiceDelNumero = "UK_ACC_ServiceInvoices_Supplier_Kind_Number";
    public const string IndiceDelCufe = "UK_ACC_ServiceInvoices_Cufe";

    public Task<string?> DondeEstaAsync(FacturaDeProveedorBuscada factura, CancellationToken ct) => DondeEstaAsync(factura, null, ct);

    /// <summary><paramref name="propia"/>: la que se está guardando, que no choca consigo misma.</summary>
    public async Task<string?> DondeEstaAsync(FacturaDeProveedorBuscada factura, Guid? propia, CancellationToken ct)
    {
        var numero = ServiceInvoice.NormalizarNumero(factura.NumeroVisible);
        var cufe = ServiceInvoice.NormalizarCufe(factura.Cufe);
        var clase = factura.EsNota ? ServiceInvoiceKind.CreditNote : ServiceInvoiceKind.Invoice;
        int? proveedor = factura.SupplierPublicId is { } pp
            ? await db.People.AsNoTracking().Where(p => p.PublicId == pp).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct)
            : null;
        var otra = await db.ServiceInvoices.AsNoTracking()
            .Where(f => !f.IsReleased && f.PublicId != propia
                && ((proveedor != null && f.SupplierPersonId == proveedor && f.Kind == clase && f.Prefix + f.Number == numero) || (cufe != null && f.Cufe == cufe)))
            .Select(f => new { f.Prefix, f.Number, f.Status }).FirstOrDefaultAsync(ct);
        return otra is null ? null
            : $"Contabilidad > Facturas de servicios ({otra.Prefix}{otra.Number}{(otra.Status == ServiceInvoiceStatus.Draft ? ", en borrador" : string.Empty)})";
    }

    public static bool EsColision(DbUpdateException ex)
    {
        for (Exception? actual = ex; actual is not null; actual = actual.InnerException)
            if (actual.Message.Contains(IndiceDelNumero, StringComparison.OrdinalIgnoreCase) || actual.Message.Contains(IndiceDelCufe, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}

/// <summary>La comprobación completa antes de guardar o confirmar: aquí y en Compras. (nuevo)</summary>
public sealed class GuardaDeDuplicados(FacturasDeServiciosRegistradas propias, IFacturasDeCompraRegistradas compras)
{
    public async Task<Error?> RevisarAsync(ServiceInvoice f, Guid proveedor, CancellationToken ct)
    {
        if (!ConstructorDeFactura.NumeraElProveedor(f.Kind)) return null;
        var buscada = new FacturaDeProveedorBuscada(proveedor, f.NumeroVisible, f.Cufe, f.EsNota);
        var donde = await propias.DondeEstaAsync(buscada, f.PublicId, ct) ?? await compras.DondeEstaAsync(buscada, ct);
        return donde is null ? null : ErroresDeFacturaDeServicios.Duplicate(f.NumeroVisible, donde);
    }
}
