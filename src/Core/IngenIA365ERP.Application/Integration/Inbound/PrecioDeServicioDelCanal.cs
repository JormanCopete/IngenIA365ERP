using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Domain.Enums.Inventory;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Integration.Inbound;

/// <summary>Un servicio de facturación que la app ofrece para un vehículo: su código, su producto y su precio pactado, si lo tiene.</summary>
public sealed record ServicioPorPreciar(string Codigo, string Nombre, Guid Producto, decimal? Pactado);

/// <summary>
/// Los servicios juntos de una promoción «Precio de paquete» para un vehículo (decisión del dueño del 2026-12-16). Se paga en un solo renglón, con
/// <see cref="Codigo"/> = los códigos unidos por <see cref="CombosDeServicios.Separador"/>, y sale en una sola factura con el descuento.
/// </summary>
/// <param name="PrecioNormal">Lo que suman los servicios por separado.</param>
/// <param name="Precio">Lo que se paga por el combo, con impuestos.</param>
public sealed record ComboDelCanalDto(string Codigo, string Nombre, IReadOnlyList<string> Codigos, decimal PrecioNormal, decimal Precio);

/// <summary>El código de un combo: los de sus servicios, en orden alfabético («APP+RADIO»). El «+» no cabe en el código de una equivalencia.</summary>
public static class CombosDeServicios
{
    public const char Separador = '+';

    /// <summary>El largo máximo del servicio en un registro de entrada.</summary>
    public const int LargoMaximo = 40;

    public static string Armar(IEnumerable<string> codigos) => string.Join(Separador, codigos.Order(StringComparer.Ordinal));

    public static IReadOnlyList<string> Leer(string codigo) =>
        codigo.Split(Separador, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList();
}

/// <summary>
/// El precio de un servicio de facturación para la app del asociado cuando el vehículo no lo tiene pactado (decisión del dueño del 2026-12-16:
/// el asociado no escribe el valor). Es lo que Comercial cobraría hoy por una unidad, con impuestos, con el tipo de documento y la bodega de la
/// política de facturación: la misma precificación de la venta. Un pago entra a la factura como precio pactado con impuestos incluidos, así que
/// por este valor la factura cuadra.
/// <para>
/// Sin precio: el producto no está en ninguna lista vigente, es de precio digitado sin precio sugerido o tiene un descuento de promoción (la
/// factura lo volvería a descontar y no sumaría lo pagado). La app entonces no deja pagarlo.
/// </para>
/// <para>
/// Los combos salen de las promociones «Precio de paquete» vigentes cuyos productos son todos servicios que la app ofrece; su precio es el de la
/// misma venta con todas sus líneas, así que es igual en la app, en la caja y en la factura mensual.
/// </para>
/// </summary>
public sealed class PrecioDeServicioDelCanal(IApplicationDbContext db, PrecificacionDeVenta precificacion)
{
    private sealed record Contexto(int? CanalId, int BodegaId, int SucursalId, string? Municipio);

    /// <summary>El precio con impuestos por <c>ProductPublicId</c>, en pesos enteros; los que no tienen precio no vienen.</summary>
    public async Task<IReadOnlyDictionary<Guid, decimal>> DeAsync(int personaId, IReadOnlyCollection<Guid> productos, DateOnly hoy, CancellationToken ct)
    {
        var precios = new Dictionary<Guid, decimal>();
        if (productos.Count == 0 || await ContextoAsync(hoy, ct) is not { } contexto) return precios;

        var filas = await db.Products.AsNoTracking().Where(p => productos.Contains(p.PublicId) && !p.IsDeleted)
            .Select(p => new { p.Id, p.PublicId, p.BaseUnitId }).ToListAsync(ct);
        foreach (var p in filas)
        {
            // Uno por uno: si a un servicio le falta el precio, los demás se siguen ofreciendo.
            var r = await precificacion.PrecificarAsync(Pedido(contexto, personaId, hoy, [new LineaAPrecificar(1, p.Id, p.BaseUnitId, 1m, 1m)]), ct);
            if (r.IsFailure || r.Value.Lineas.Any(l => l.Descuentos.Count > 0)) continue;
            var total = EnPesos(r.Value.Totales.Total);
            if (total > 0m) precios[p.PublicId] = total;
        }
        return precios;
    }

    /// <summary>Los combos vigentes para un vehículo con esos servicios y precios, del que más ahorra al que menos.</summary>
    public async Task<IReadOnlyList<ComboDelCanalDto>> CombosAsync(int personaId, IReadOnlyList<ServicioPorPreciar> servicios,
        IReadOnlyDictionary<string, decimal> precios, DateOnly hoy, CancellationToken ct)
    {
        var conPrecio = servicios.Where(s => precios.ContainsKey(s.Codigo)).DistinctBy(s => s.Producto).ToList();
        if (conPrecio.Count < 2) return [];
        var paquetes = await db.Promotions.AsNoTracking()
            .Where(p => !p.IsDeleted && p.IsActive && p.Kind == PromotionKind.BundlePrice && p.ValidFrom <= hoy && p.ValidTo >= hoy)
            .OrderBy(p => p.Code)
            .Select(p => new
            {
                p.Name,
                Productos = p.Scopes.Where(s => !s.IsDeleted && s.ScopeKind == PromotionScopeKind.Product).Select(s => new { s.ProductId, s.RequiredQuantity }).ToList(),
            }).ToListAsync(ct);
        if (paquetes.Count == 0 || await ContextoAsync(hoy, ct) is not { } contexto) return [];

        var publicos = conPrecio.Select(s => s.Producto).ToList();
        var productos = await db.Products.AsNoTracking().Where(p => publicos.Contains(p.PublicId) && !p.IsDeleted)
            .Select(p => new { p.Id, p.PublicId, p.BaseUnitId }).ToListAsync(ct);
        var combos = new List<ComboDelCanalDto>();
        foreach (var paquete in paquetes.Where(p => p.Productos.Count >= 2 && p.Productos.All(x => x.RequiredQuantity == 1m)))
        {
            var partes = paquete.Productos.Select(x => productos.FirstOrDefault(p => p.Id == x.ProductId)).ToList();
            if (partes.Any(p => p is null)) continue;
            var suyos = partes.Select(p => (Producto: p!, Servicio: conPrecio.First(s => s.Producto == p!.PublicId)))
                .OrderBy(x => x.Servicio.Codigo, StringComparer.Ordinal).ToList();
            var codigo = CombosDeServicios.Armar(suyos.Select(x => x.Servicio.Codigo));
            if (codigo.Length > CombosDeServicios.LargoMaximo || combos.Any(c => c.Codigo == codigo)) continue;

            var lineas = suyos.Select((x, i) => new LineaAPrecificar(i + 1, x.Producto.Id, x.Producto.BaseUnitId, 1m, 1m,
                ListaFijada: x.Servicio.Pactado is { } pactado ? new PrecioFijado(null, pactado, IncludesTaxes: true) : null)).ToList();
            var r = await precificacion.PrecificarAsync(Pedido(contexto, personaId, hoy, lineas), ct);
            if (r.IsFailure) continue;
            var precio = EnPesos(r.Value.Totales.AmountDue);
            var normal = suyos.Sum(x => precios[x.Servicio.Codigo]);
            // La app cobra pesos enteros: un paquete que con impuestos no da pesos enteros no cuadraría con su factura.
            if (precio <= 0m || precio >= normal || Math.Abs(precio - r.Value.Totales.AmountDue) > PrecificacionDeVenta.CentavosDelRedondeo) continue;
            combos.Add(new ComboDelCanalDto(codigo, paquete.Name, suyos.Select(x => x.Servicio.Codigo).ToList(), normal, precio));
        }
        return combos.OrderByDescending(c => c.PrecioNormal - c.Precio).ToList();
    }

    private static decimal EnPesos(decimal valor) => Math.Round(valor, 0, MidpointRounding.AwayFromZero);

    private static PedidoDePrecificacion Pedido(Contexto c, int personaId, DateOnly hoy, IReadOnlyList<LineaAPrecificar> lineas) =>
        new(hoy, personaId, c.CanalId, c.SucursalId, c.BodegaId, null, lineas, MunicipioDane: c.Municipio);

    /// <summary>Con qué se facturaría: el canal del tipo de documento y la bodega de la política. Sin política no se factura, así que tampoco se cobra.</summary>
    private async Task<Contexto?> ContextoAsync(DateOnly hoy, CancellationToken ct)
    {
        var politica = await db.TransportBillingPolicies.AsNoTracking()
            .Where(x => x.ValidFrom <= hoy && (x.ValidTo == null || x.ValidTo >= hoy)).OrderByDescending(x => x.ValidFrom)
            .Select(x => new { x.SalesDocumentTypeCode, x.WarehouseCode }).FirstOrDefaultAsync(ct);
        if (politica is null) return null;
        var canal = await db.InventoryDocumentTypes.AsNoTracking().Where(x => x.Code == politica.SalesDocumentTypeCode)
            .Select(x => x.SalesChannelId).FirstOrDefaultAsync(ct);
        var bodega = await db.Warehouses.AsNoTracking().Where(w => w.Code == politica.WarehouseCode)
            .Select(w => new { w.Id, w.BranchId }).FirstOrDefaultAsync(ct);
        if (bodega is null) return null;
        var municipio = await db.Branches.AsNoTracking().Where(b => b.Id == bodega.BranchId).Select(b => b.MunicipalityDaneCode).FirstOrDefaultAsync(ct);
        return new Contexto(canal, bodega.Id, bodega.BranchId, municipio);
    }
}
