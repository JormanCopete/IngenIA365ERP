using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Components.Shared;

namespace IngenIA365ERP.Shared.Services.Compras;

/// <summary>
/// 2026-12-10 (decisión del dueño): una factura del proveedor con mercancía que no tiene recepción no se registra en «Facturas de proveedor»
/// —la mercancía entra por una recepción—; se ofrece «Registrarla como compra directa», que la recibe y la factura de una vez. El XML ya
/// leído pasa a la compra directa por aquí (el archivo no se guarda en ninguna parte, y no se vuelve a pedir). Vive lo que vive la sesión de
/// la pantalla (scoped) y se toma una sola vez. (nuevo)
/// </summary>
public sealed class TraspasoACompraDirecta
{
    private (PrellenadoDeFacturaDto Xml, PersonSearchPicker.PersonSearchItem? Proveedor)? _pendiente;

    public void Dejar(PrellenadoDeFacturaDto xml, PersonSearchPicker.PersonSearchItem? proveedor) => _pendiente = (xml, proveedor);

    /// <summary>Lo que dejó la factura del proveedor, si lo hay; queda vacío.</summary>
    public (PrellenadoDeFacturaDto Xml, PersonSearchPicker.PersonSearchItem? Proveedor)? Tomar()
    {
        var pendiente = _pendiente;
        _pendiente = null;
        return pendiente;
    }
}
