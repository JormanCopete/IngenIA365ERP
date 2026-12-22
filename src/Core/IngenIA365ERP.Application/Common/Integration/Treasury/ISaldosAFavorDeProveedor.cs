using IngenIA365ERP.Application.Common.Models;

namespace IngenIA365ERP.Application.Common.Integration.Treasury;

/// <summary>
/// Lo que Comercial le pregunta a Tesorería antes de anular una nota crédito del proveedor (feature 039): el saldo a favor que dejó, ¿ya se usó para
/// pagar otra factura? Comercial no conoce las tablas de Tesorería ni al revés. (nuevo)
/// </summary>
public interface ISaldosAFavorDeProveedor
{
    /// <summary>El motivo por el que la nota no se puede anular, o nulo. No cambia nada.</summary>
    Task<Error?> ImpedimentoParaAnularAsync(Guid notePublicId, CancellationToken ct);

    /// <summary>
    /// Lo mismo, dentro de la transacción de la anulación y con Tesorería bloqueada: si se puede, deja el saldo sin poder usarse desde ya (la anulación
    /// llega a Tesorería por su mensaje, después).
    /// </summary>
    Task<Error?> BloquearPorAnulacionAsync(Guid notePublicId, CancellationToken ct);

    /// <summary>El motivo por el que una factura del proveedor no se puede anular —se pagó en todo o en parte con saldo a favor—, o nulo.</summary>
    Task<Error?> ImpedimentoParaAnularFacturaAsync(Guid invoicePublicId, CancellationToken ct);
}
