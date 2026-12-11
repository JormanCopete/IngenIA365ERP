using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;

namespace IngenIA365ERP.Shared.Services.Compras;

/// <summary>
/// Facturas y notas del proveedor (feature 012, T352; contracts/api.md §14.4, §14.5, §14.8): listas con el documento del
/// proveedor y los eventos, el prellenado desde el XML (consulta: el archivo no se guarda) y los eventos RADIAN registrados por
/// fuera.
/// </summary>
public sealed partial class ComprasClient
{
    public Task<ResultadoDeInventario<PaginaDeInventarioDto<ResumenDeFacturaDeProveedorDto>>> ListarFacturasAsync(FiltroDeCompras filtro, CancellationToken ct = default) =>
        EnviarAsync<PaginaDeInventarioDto<ResumenDeFacturaDeProveedorDto>>(HttpMethod.Get, InventarioClient.ConQuery(Rutas.Facturas, Query(filtro)), null, null, ct);

    public Task<ResultadoDeInventario<PaginaDeInventarioDto<ResumenDeFacturaDeProveedorDto>>> ListarNotasAsync(FiltroDeCompras filtro, CancellationToken ct = default) =>
        EnviarAsync<PaginaDeInventarioDto<ResumenDeFacturaDeProveedorDto>>(HttpMethod.Get, InventarioClient.ConQuery(Rutas.Notas, Query(filtro)), null, null, ct);

    public Task<ResultadoDeInventario<DocumentoDeCompraDto>> ObtenerFacturaAsync(Guid id, CancellationToken ct = default) => ObtenerAsync(Rutas.Facturas, id, ct);

    /// <summary>
    /// 2026-12-11 (decisión del dueño): recibe en la bodega la mercancía que la factura trae sin recepción, la enlaza y confirma la factura, en una
    /// sola operación del servidor (lo ya recibido conserva su recepción). Responde la recepción y la factura, como la compra directa.
    /// </summary>
    public Task<ResultadoDeInventario<ResultadoDeCompraDirectaDto>> RecibirYConfirmarFacturaAsync(RecibirYConfirmarFacturaRequest request, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        EnviarAsync<ResultadoDeCompraDirectaDto>(HttpMethod.Post, Rutas.RecibirYConfirmar, request, clave, ct);

    /// <summary>Lee el XML (UBL 2.1, AttachedDocument o ZIP) en el servidor y devuelve lo que se puede prellenar. No se guarda.</summary>
    /// <remarks>2026-11-14: <paramref name="proveedor"/> es el proveedor ya elegido (manda sobre el NIT del XML para las equivalencias).</remarks>
    public Task<ResultadoDeInventario<PrellenadoDeFacturaDto>> PrellenarAsync(string nombre, byte[] contenido, CancellationToken ct = default, Guid? proveedor = null) =>
        LeerArchivoAsync<PrellenadoDeFacturaDto>(proveedor is { } p ? $"{Rutas.Facturas}/prefill?supplierPublicId={p}" : $"{Rutas.Facturas}/prefill", nombre, contenido, ct);

    public Task<ResultadoDeInventario<IReadOnlyList<EventoRadianDto>>> EventosRadianAsync(Guid factura, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<EventoRadianDto>>(HttpMethod.Get, $"{Rutas.Facturas}/{factura}/radian-events", null, null, ct);

    /// <summary>Registra (o corrige) que la cooperativa emitió el evento por fuera (<c>Inventory.Purchases.RegisterRadianEvent</c>).</summary>
    public Task<ResultadoDeInventario<IReadOnlyList<EventoRadianDto>>> RegistrarEventoRadianAsync(Guid factura, RegistrarEventoRadianRequest request,
        ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<EventoRadianDto>>(HttpMethod.Post, $"{Rutas.Facturas}/{factura}/radian-events", request, clave, ct);
}
