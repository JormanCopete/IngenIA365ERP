using IngenIA365ERP.Application.Common.Integration.Treasury;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Enums.Treasury;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Treasury.Payables;

/// <summary>
/// 2026-12-07 (SOAT financiado): la respuesta de Tesorería a Cartera antes de anular un giro a tercero que quedó como cuenta por pagar contable. La toma
/// una orden de pago de origen <see cref="PaymentOrderOrigin.AccountingPayable"/> del beneficiario con ese documento cruce que sigue en la bandeja o ya se giró
/// (también la agrupada y el cheque no cobrado); las anuladas, rechazadas y reversadas no la toman. Sólo lee. (nuevo)
/// </summary>
public sealed class CuentasPorPagarEnTesoreria(IApplicationDbContext db) : ICuentasPorPagarEnTesoreria
{
    private static readonly PaymentOrderState[] NoLaToman =
    [
        PaymentOrderState.Voided, PaymentOrderState.Rejected, PaymentOrderState.RejectedOnArrival, PaymentOrderState.Reversed,
    ];

    public async Task<string?> OrdenQueLaPagaAsync(Guid beneficiarioPublicId, string documentoCruce, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentoCruce);
        var cruce = documentoCruce.Trim();
        var persona = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => p.PublicId == beneficiarioPublicId).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        if (persona is null) return null;
        return await db.PaymentOrders.AsNoTracking()
            .Where(o => o.Origin == PaymentOrderOrigin.AccountingPayable && o.BeneficiaryPersonId == persona && o.OriginOrderNumber == cruce
                        && !NoLaToman.Contains(o.Status))
            .OrderBy(o => o.Id).Select(o => o.Number).FirstOrDefaultAsync(ct);
    }
}
