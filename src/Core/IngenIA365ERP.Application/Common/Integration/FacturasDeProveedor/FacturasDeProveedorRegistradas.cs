namespace IngenIA365ERP.Application.Common.Integration.FacturasDeProveedor;

/// <summary>
/// La factura (o nota) de un proveedor que se quiere registrar: quién la emitió, su número como lo imprimió (prefijo y número juntos, así «FE»+«12»
/// y «FE12» son la misma) y su CUFE. (nuevo)
/// </summary>
public sealed record FacturaDeProveedorBuscada(Guid? SupplierPublicId, string NumeroVisible, string? Cufe, bool EsNota);

/// <summary>
/// Ofrece Compras → usa Contabilidad (feature 039, frente D): ¿esa factura ya está registrada en Compras? Contabilidad no lee las tablas de
/// Inventario. Responde dónde está («la factura de proveedor FC-12»), o nulo. (nuevo)
/// </summary>
public interface IFacturasDeCompraRegistradas
{
    Task<string?> DondeEstaAsync(FacturaDeProveedorBuscada factura, CancellationToken ct);
}

/// <summary>Ofrece Contabilidad → usa Compras: ¿esa factura ya está registrada como factura de servicios? Responde dónde está, o nulo. (nuevo)</summary>
public interface IFacturasDeServiciosRegistradas
{
    Task<string?> DondeEstaAsync(FacturaDeProveedorBuscada factura, CancellationToken ct);
}
