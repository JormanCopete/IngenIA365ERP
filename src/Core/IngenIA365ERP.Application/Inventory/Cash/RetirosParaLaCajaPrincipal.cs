using IngenIA365ERP.Application.Common.Interfaces;
using System.Text.Json;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Cash;

// 2026-12-01 (pedido del dueño), Caja.PuntoDeVentaEntregaALaCajaPrincipal: en una oficina con caja principal, el efectivo que una caja del punto de venta
// retira a la caja fuerte (al cerrar o a mano) lo recibe y lo cuenta la caja principal de Recaudo. Esta consulta le dice a Recaudo qué retiros hay; no
// tiene ruta y sólo la usa Recaudo del lado del servidor. Las cajas de la caja única no cuentan: lo suyo entra a Recaudo con su arqueo. (nuevo)

/// <summary>
/// Un retiro de efectivo a la caja fuerte de una caja del punto de venta. <see cref="ToVault"/> (2026-12-03): el cajero lo mandó a la caja fuerte de la
/// oficina; si no, a la caja principal. <see cref="Denominations"/> (2026-12-07): los billetes que contó el punto de venta, para que la caja principal
/// los vea ya puestos al recibir; vacía si lo contó con un solo valor. (nuevo)
/// </summary>
public sealed record RetiroDelPuntoDeVentaDto(Guid DocumentPublicId, string Number, DateOnly OperationDate, decimal Amount, int PaymentMeansId,
    string CashRegisterCode, string PointOfSaleName, int CashierUserId, string CashierName, bool ClosingWithdrawal, DateTime ConfirmedAt, bool ToVault = false,
    IReadOnlyList<BilleteDelRetiroDto>? Denominations = null);

/// <summary>2026-12-07: una denominación contada en un retiro del punto de venta. (nuevo)</summary>
public sealed record BilleteDelRetiroDto(Guid DenominationPublicId, int Quantity, decimal Amount);

/// <summary>
/// Los retiros confirmados a la caja fuerte de las cajas del punto de venta de una oficina entre dos fechas de operación, sin los de la caja única. Entran
/// también (2026-12-17) los hechos después de <see cref="Hasta"/> por una caja de ese día o de antes: la que cierra al día siguiente fecha su retiro ese día,
/// pero el efectivo es del día de la caja. Con
/// <see cref="DocumentPublicId"/>, sólo ese. (nuevo)
/// </summary>
public sealed record ListPosWithdrawalsToSafeQuery(int BranchId, DateOnly Desde, DateOnly Hasta, Guid? DocumentPublicId = null)
    : IRequest<Result<IReadOnlyList<RetiroDelPuntoDeVentaDto>>>;

public sealed class ListPosWithdrawalsToSafeQueryHandler(IApplicationDbContext db)
    : IRequestHandler<ListPosWithdrawalsToSafeQuery, Result<IReadOnlyList<RetiroDelPuntoDeVentaDto>>>
{
    public async Task<Result<IReadOnlyList<RetiroDelPuntoDeVentaDto>>> Handle(ListPosWithdrawalsToSafeQuery request, CancellationToken ct)
    {
        // 2026-12-07: sólo efectivo. Un retiro en tarjeta o transferencia no es dinero que la caja principal pueda contar ni meter en su efectivo.
        var consulta = from m in db.CashMovementDetails.AsNoTracking()
                       join d in db.InventoryDocuments.AsNoTracking() on m.DocumentId equals d.Id
                       join s in db.CashSessions.AsNoTracking() on m.CashSessionId equals s.Id
                       join c in db.CashRegisters.AsNoTracking() on s.CashRegisterId equals c.Id
                       join p in db.PointsOfSale.AsNoTracking() on s.PointOfSaleId equals p.Id
                       join medio in db.PaymentMeans.AsNoTracking().IgnoreQueryFilters() on m.SourcePaymentMeansId equals medio.Id
                       where !m.IsDeleted && m.Kind == CashMovementKind.WithdrawalToSafe && d.Status == DocumentStatus.Confirmed
                             && medio.Class == PaymentMeansClass.Cash
                             && s.LinkedSessionPublicId == null && p.BranchId == request.BranchId
                             && d.OperationDate >= request.Desde && (d.OperationDate <= request.Hasta || s.OperatingDate <= request.Hasta)
                       select new { m, d, s, c, p };
        if (request.DocumentPublicId is { } uno) consulta = consulta.Where(x => x.d.PublicId == uno);
        var filas = await consulta.OrderBy(x => x.d.ConfirmedAt).ToListAsync(ct);
        return Result.Success<IReadOnlyList<RetiroDelPuntoDeVentaDto>>(filas.Select(x => new RetiroDelPuntoDeVentaDto(
            x.d.PublicId, $"{x.d.Prefix}{x.d.Number}", x.d.OperationDate, x.m.Amount, x.m.SourcePaymentMeansId, x.c.Code, x.p.Name, x.s.CashierUserId,
            x.s.CashierName, x.d.Reason is RetiroDeCierre or RetiroDeCierreALaBoveda, x.d.ConfirmedAt ?? DateTime.MinValue,
            // 2026-12-07: la marca de la caja fuerte es la columna; lo anterior a ella, por el motivo del retiro de cierre.
            x.m.ToVault || x.d.Reason == RetiroDeCierreALaBoveda, Billetes(x.m.DenominationsJson))).ToList());
    }

    /// <summary>2026-12-07: los billetes guardados con el movimiento (<c>[{ denominationPublicId, quantity, amount }]</c>), sin los que vienen en cero.</summary>
    public static IReadOnlyList<BilleteDelRetiroDto> Billetes(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        using var documento = JsonDocument.Parse(json);
        return documento.RootElement.EnumerateArray()
            .Select(d => new BilleteDelRetiroDto(d.GetProperty("denominationPublicId").GetGuid(), d.GetProperty("quantity").GetInt32(), d.GetProperty("amount").GetDecimal()))
            .Where(b => b.Quantity > 0).ToList();
    }

    /// <summary>El motivo con que el cierre de la sesión registra su retiro (<c>CloseCashSessionCommand</c>).</summary>
    public const string RetiroDeCierre = "Retiro de cierre de la sesión";

    /// <summary>2026-12-03: el motivo del retiro de cierre que el cajero mandó a la caja fuerte de la oficina (la caja principal lo recibe y lo lleva allá).</summary>
    public const string RetiroDeCierreALaBoveda = "Retiro de cierre de la sesión, para la caja fuerte";
}
