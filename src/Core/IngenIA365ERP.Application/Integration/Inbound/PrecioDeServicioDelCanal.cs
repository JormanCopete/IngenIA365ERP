using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Inventory.Sales;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Integration.Inbound;

/// <summary>
/// El precio de un servicio de facturación para la app del asociado cuando el vehículo no lo tiene pactado (decisión del dueño del 2026-12-16:
/// el asociado no escribe el valor). Es lo que Comercial cobraría hoy por una unidad, con impuestos, con el tipo de documento y la bodega de la
/// política de facturación: la misma precificación de la venta. Un pago entra a la factura como precio pactado con impuestos incluidos, así que
/// por este valor la factura cuadra.
/// <para>
/// Sin precio: el producto no está en ninguna lista vigente, es de precio digitado sin precio sugerido o tiene un descuento de promoción (la
/// factura lo volvería a descontar y no sumaría lo pagado). La app entonces no deja pagarlo.
/// </para>
/// </summary>
public sealed class PrecioDeServicioDelCanal(IApplicationDbContext db, PrecificacionDeVenta precificacion)
{
    /// <summary>El precio con impuestos por <c>ProductPublicId</c>, en pesos enteros; los que no tienen precio no vienen.</summary>
    public async Task<IReadOnlyDictionary<Guid, decimal>> DeAsync(int personaId, IReadOnlyCollection<Guid> productos, DateOnly hoy, CancellationToken ct)
    {
        var precios = new Dictionary<Guid, decimal>();
        if (productos.Count == 0) return precios;

        var politica = await db.TransportBillingPolicies.AsNoTracking()
            .Where(x => x.ValidFrom <= hoy && (x.ValidTo == null || x.ValidTo >= hoy)).OrderByDescending(x => x.ValidFrom)
            .Select(x => new { x.SalesDocumentTypeCode, x.WarehouseCode }).FirstOrDefaultAsync(ct);
        // Sin política no se puede facturar: tampoco se cobra.
        if (politica is null) return precios;
        var canal = await db.InventoryDocumentTypes.AsNoTracking().Where(x => x.Code == politica.SalesDocumentTypeCode)
            .Select(x => x.SalesChannelId).FirstOrDefaultAsync(ct);
        var bodega = await db.Warehouses.AsNoTracking().Where(w => w.Code == politica.WarehouseCode)
            .Select(w => new { w.Id, w.BranchId }).FirstOrDefaultAsync(ct);
        if (bodega is null) return precios;
        var municipio = await db.Branches.AsNoTracking().Where(b => b.Id == bodega.BranchId).Select(b => b.MunicipalityDaneCode).FirstOrDefaultAsync(ct);

        var filas = await db.Products.AsNoTracking().Where(p => productos.Contains(p.PublicId) && !p.IsDeleted)
            .Select(p => new { p.Id, p.PublicId, p.BaseUnitId }).ToListAsync(ct);
        foreach (var p in filas)
        {
            // Uno por uno: si a un servicio le falta el precio, los demás se siguen ofreciendo.
            var r = await precificacion.PrecificarAsync(new PedidoDePrecificacion(hoy, personaId, canal, bodega.BranchId, bodega.Id, null,
                [new LineaAPrecificar(1, p.Id, p.BaseUnitId, 1m, 1m)], MunicipioDane: municipio), ct);
            if (r.IsFailure || r.Value.Lineas.Any(l => l.Descuentos.Count > 0)) continue;
            var total = Math.Round(r.Value.Totales.Total, 0, MidpointRounding.AwayFromZero);
            if (total > 0m) precios[p.PublicId] = total;
        }
        return precios;
    }
}
