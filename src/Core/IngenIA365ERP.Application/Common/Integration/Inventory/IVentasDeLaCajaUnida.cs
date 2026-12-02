namespace IngenIA365ERP.Application.Common.Integration.Inventory;

/// <summary>
/// Un pago de un documento confirmado del punto de venta en la sesión unida a una sesión de Recaudo (caja única): la sesión de Recaudo, la hora, el
/// documento, el cliente, el medio, si es un reintegro y el valor. Los medios de crédito no van: no son dinero de la caja. (nuevo)
/// </summary>
public sealed record PagoDeLaCajaUnidaDto(Guid ReceiptsSessionPublicId, DateTime At, string DocumentNumber, int? CounterpartyPersonId, string MeansCode,
    bool Refund, decimal Amount);

/// <summary>
/// 2026-12-02 (pedido del dueño): ofrece Comercial → usa Recaudo, para el detalle opcional del punto de venta en «Movimiento de caja». Lee los pagos de las
/// sesiones del punto de venta unidas (<c>LinkedSessionPublicId</c>) a las sesiones de Recaudo dadas, con la misma regla que su esperado: documentos
/// confirmados, pagos vivos. Síncrono, de sólo lectura. (nuevo)
/// </summary>
public interface IVentasDeLaCajaUnida
{
    Task<IReadOnlyList<PagoDeLaCajaUnidaDto>> PorSesionesDeRecaudoAsync(IReadOnlyCollection<Guid> sesionesDeRecaudo, CancellationToken ct);
}
