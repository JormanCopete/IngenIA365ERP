using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Cash;

// 2026-12-07 (pedido del dueño: «que sea sencillo y seguro como se hace en Recaudo»): la ventana «Movimiento de efectivo» del punto de venta arma sus
// opciones con lo que la oficina tiene, como la de Recaudo (GET /api/receipts/sessions/{id}/cash-destinations). Hasta ese día mostraba siempre cinco clases
// fijas y la que llevaba el efectivo a la caja principal se llamaba «Retiro a caja fuerte»: un cajero eligió «Traslado a otra caja» y el dinero pasó a otra
// caja del punto de venta sin que nadie lo contara. (nuevo)

/// <summary>La caja principal de la oficina, vista desde el punto de venta: su código, quién la tiene abierta hoy y si lo está. (nuevo)</summary>
public sealed record CajaPrincipalParaElPuntoDeVentaDto(string CashBoxCode, string? CashierName, bool Open);

/// <summary>Otra caja del mismo punto de venta con su sesión abierta: a la que se puede pasar efectivo cuando la oficina no tiene caja principal. (nuevo)</summary>
public sealed record OtraCajaAbiertaDto(Guid CashRegisterPublicId, string Code, string Name, string CashierName);

/// <summary>
/// <c>GET /api/inventory/cash-sessions/{id}/cash-destinations</c>. <see cref="ToMainCashBox"/>: la oficina recibe el efectivo del punto de venta en la caja
/// principal (<c>Caja.PuntoDeVentaEntregaALaCajaPrincipal</c> o «Concentrar», con caja principal): las únicas salidas son entregarle a ella o llevar a la caja
/// fuerte por medio de ella. <see cref="MovesFromReceipts"/>: la caja está unida a Recaudo y su efectivo se mueve desde allá. <see cref="CashMeansPublicId"/>:
/// el medio efectivo, el único que se mueve. <see cref="Message"/>: un aviso para la ventana. (nuevo)
/// </summary>
public sealed record PosCashDestinationsDto(bool ToMainCashBox, CajaPrincipalParaElPuntoDeVentaDto? MainCashBox,
    IReadOnlyList<OtraCajaAbiertaDto> OtherOpenRegisters, bool MovesFromReceipts, Guid? CashMeansPublicId, string? Message);

public sealed record GetPosCashDestinationsQuery(Guid CashSessionPublicId) : IRequest<Result<PosCashDestinationsDto>>;

public sealed class GetPosCashDestinationsQueryHandler(IApplicationDbContext db, SesionesDeCaja sesiones, IDateTimeService reloj)
    : IRequestHandler<GetPosCashDestinationsQuery, Result<PosCashDestinationsDto>>
{
    public async Task<Result<PosCashDestinationsDto>> Handle(GetPosCashDestinationsQuery request, CancellationToken ct)
    {
        var sesion = await sesiones.VisibleAsync(request.CashSessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure<PosCashDestinationsDto>(ErroresDeCaja.SessionNotFound());
        var efectivo = await sesiones.EfectivoAsync(ct);

        if (await sesiones.MueveDesdeRecaudoAsync(sesion, ct))
            return Result.Success(new PosCashDestinationsDto(false, null, [], true, efectivo?.PublicId,
                "El efectivo de esta caja se mueve desde Recaudo → Mi caja: está unida a su caja de Recaudo (caja única)."));

        var oficina = await db.PointsOfSale.AsNoTracking().IgnoreQueryFilters().Where(p => p.Id == sesion.PointOfSaleId).Select(p => p.BranchId).FirstAsync(ct);
        if (sesion.LinkedSessionPublicId is null && await sesiones.EntregaALaCajaPrincipalAsync(oficina, ct))
        {
            var principal = await CajaPrincipalAsync(oficina, ct);
            var aviso = principal is { Open: false }
                ? $"La caja principal {principal.CashBoxCode} no ha abierto hoy: lo que entregue le queda por recibir y lo cuenta cuando abra."
                : null;
            return Result.Success(new PosCashDestinationsDto(true, principal, [], false, efectivo?.PublicId, aviso));
        }

        // Sin caja principal: las otras cajas del mismo punto de venta con su sesión abierta.
        var otras = await (from s in db.CashSessions.AsNoTracking()
                           join c in db.CashRegisters.AsNoTracking() on s.CashRegisterId equals c.Id
                           where s.PointOfSaleId == sesion.PointOfSaleId && s.Status == CashSessionStatus.Open && s.CashRegisterId != sesion.CashRegisterId
                           orderby c.Code
                           select new OtraCajaAbiertaDto(c.PublicId, c.Code, c.Name, s.CashierName)).ToListAsync(ct);
        return Result.Success(new PosCashDestinationsDto(false, null, otras.DistinctBy(o => o.CashRegisterPublicId).ToList(), false, efectivo?.PublicId, null));
    }

    /// <summary>La caja principal de la oficina y su sesión abierta hoy, si la tiene.</summary>
    private async Task<CajaPrincipalParaElPuntoDeVentaDto?> CajaPrincipalAsync(int oficina, CancellationToken ct)
    {
        var cajaId = await db.Vaults.AsNoTracking().Where(v => v.BranchId == oficina && v.Mode == VaultMode.MainCashBox && v.MainCashBoxId != null)
            .Select(v => v.MainCashBoxId).FirstOrDefaultAsync(ct);
        if (cajaId is not { } id) return null;
        var codigo = await db.CashBoxes.AsNoTracking().IgnoreQueryFilters().Where(c => c.Id == id).Select(c => c.Code).FirstOrDefaultAsync(ct);
        if (codigo is null) return null;
        var hoy = reloj.HoyLocal;
        var abierta = await (from s in db.ReceiptsCashSessions.AsNoTracking()
                             join d in db.CollectionPointDays.AsNoTracking() on s.CollectionPointDayId equals d.Id
                             where s.CashBoxId == id && s.Status == CashSessionState.Open && d.BusinessDate == hoy
                             orderby s.Id descending
                             select new { s.CashierUserId }).FirstOrDefaultAsync(ct);
        var cajero = abierta is null
            ? null
            : await IngenIA365ERP.Application.Receipts.Sessions.SesionesDeCaja.NombreAsync(db, abierta.CashierUserId, ct);
        return new CajaPrincipalParaElPuntoDeVentaDto(codigo, cajero, abierta is not null);
    }
}
