using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Cash;

// 2026-12-01 (pedido del dueño), Caja.PuntoDeVentaEntregaALaCajaPrincipal: en una oficina con caja principal, el efectivo que una caja del punto de venta
// retira a la caja fuerte (al cerrar o a mano) lo recibe y lo cuenta la caja principal de Recaudo. Esta consulta le dice a Recaudo qué retiros hay; no
// tiene ruta y sólo la usa Recaudo del lado del servidor. Las cajas de la caja única no cuentan: lo suyo entra a Recaudo con su arqueo. (nuevo)

/// <summary>
/// Un retiro de efectivo a la caja fuerte de una caja del punto de venta. <see cref="ToVault"/> (2026-12-03): el cajero lo mandó a la caja fuerte de la
/// oficina; si no, a la caja principal. (nuevo)
/// </summary>
public sealed record RetiroDelPuntoDeVentaDto(Guid DocumentPublicId, string Number, DateOnly OperationDate, decimal Amount, int PaymentMeansId,
    string CashRegisterCode, string PointOfSaleName, int CashierUserId, string CashierName, bool ClosingWithdrawal, DateTime ConfirmedAt, bool ToVault = false);

/// <summary>
/// Los retiros confirmados a la caja fuerte de las cajas del punto de venta de una oficina entre dos fechas de operación, sin los de la caja única. Con
/// <see cref="DocumentPublicId"/>, sólo ese. (nuevo)
/// </summary>
public sealed record ListPosWithdrawalsToSafeQuery(int BranchId, DateOnly Desde, DateOnly Hasta, Guid? DocumentPublicId = null)
    : IRequest<Result<IReadOnlyList<RetiroDelPuntoDeVentaDto>>>;

public sealed class ListPosWithdrawalsToSafeQueryHandler(IApplicationDbContext db)
    : IRequestHandler<ListPosWithdrawalsToSafeQuery, Result<IReadOnlyList<RetiroDelPuntoDeVentaDto>>>
{
    public async Task<Result<IReadOnlyList<RetiroDelPuntoDeVentaDto>>> Handle(ListPosWithdrawalsToSafeQuery request, CancellationToken ct)
    {
        var consulta = from m in db.CashMovementDetails.AsNoTracking()
                       join d in db.InventoryDocuments.AsNoTracking() on m.DocumentId equals d.Id
                       join s in db.CashSessions.AsNoTracking() on m.CashSessionId equals s.Id
                       join c in db.CashRegisters.AsNoTracking() on s.CashRegisterId equals c.Id
                       join p in db.PointsOfSale.AsNoTracking() on s.PointOfSaleId equals p.Id
                       where !m.IsDeleted && m.Kind == CashMovementKind.WithdrawalToSafe && d.Status == DocumentStatus.Confirmed
                             && s.LinkedSessionPublicId == null && p.BranchId == request.BranchId
                             && d.OperationDate >= request.Desde && d.OperationDate <= request.Hasta
                       select new { m, d, s, c, p };
        if (request.DocumentPublicId is { } uno) consulta = consulta.Where(x => x.d.PublicId == uno);
        var filas = await consulta.OrderBy(x => x.d.ConfirmedAt).ToListAsync(ct);
        return Result.Success<IReadOnlyList<RetiroDelPuntoDeVentaDto>>(filas.Select(x => new RetiroDelPuntoDeVentaDto(
            x.d.PublicId, $"{x.d.Prefix}{x.d.Number}", x.d.OperationDate, x.m.Amount, x.m.SourcePaymentMeansId, x.c.Code, x.p.Name, x.s.CashierUserId,
            x.s.CashierName, x.d.Reason is RetiroDeCierre or RetiroDeCierreALaBoveda, x.d.ConfirmedAt ?? DateTime.MinValue,
            x.d.Reason == RetiroDeCierreALaBoveda)).ToList());
    }

    /// <summary>El motivo con que el cierre de la sesión registra su retiro (<c>CloseCashSessionCommand</c>).</summary>
    public const string RetiroDeCierre = "Retiro de cierre de la sesión";

    /// <summary>2026-12-03: el motivo del retiro de cierre que el cajero mandó a la caja fuerte de la oficina (la caja principal lo recibe y lo lleva allá).</summary>
    public const string RetiroDeCierreALaBoveda = "Retiro de cierre de la sesión, para la caja fuerte";
}
