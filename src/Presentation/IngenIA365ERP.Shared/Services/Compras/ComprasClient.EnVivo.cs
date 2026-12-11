using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;

namespace IngenIA365ERP.Shared.Services.Compras;

/// <summary>
/// 2026-12-10 (pedido del dueño): la recepción, la factura del proveedor y la compra directa se digitan igual. Los impuestos y los totales se
/// calculan mientras se digita, sin guardar (<c>POST /purchases/calculate</c>, una consulta: sin clave), y la recepción y la factura se
/// confirman con lo mismo que la compra directa: la aceptación del proveedor sin IVA y el control del XML. (nuevo)
/// </summary>
public sealed partial class ComprasClient
{
    public const string RutaDeCalculo = Base + "/calculate";

    /// <summary>Lo que daría guardar <paramref name="pedido"/> (con <paramref name="documento"/>, sobre ese borrador), sin guardar nada.</summary>
    public Task<ResultadoDeInventario<CalculoDeCompraDto>> CalcularAsync(Guid? documento, BorradorDeCompraRequest pedido, CancellationToken ct = default) =>
        EnviarAsync<CalculoDeCompraDto>(HttpMethod.Post, RutaDeCalculo, new CalculoDeCompraRequest(documento, pedido), null, ct);

    /// <summary>
    /// Confirma una recepción o una factura del proveedor. <paramref name="aceptaSinIva"/>: <c>false</c> pide al servidor mirar si el proveedor
    /// no responsable de IVA lo deja por fuera (responde <c>Inventory.Purchase.SupplierNotVatResponsible</c>), <c>true</c> lo acepta.
    /// <paramref name="xml"/>: lo leído del XML del proveedor (sólo la factura).
    /// </summary>
    public Task<ResultadoDeInventario<ResultadoDeConfirmacionDto>> ConfirmarCompraAsync(string ruta, Guid id, byte[]? rowVersion, bool aceptaSinIva,
        XmlDeCompraRequest? xml, ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnviarAsync<ResultadoDeConfirmacionDto>(HttpMethod.Post, $"{ruta}/{id}/confirm", new ConfirmacionDeCompraRequest(rowVersion, aceptaSinIva, xml), clave, ct);
}
