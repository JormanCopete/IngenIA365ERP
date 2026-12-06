using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Inventory.Cash;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Sessions;

// 2026-12-04 (pedido del dueño, fase 2 de las cajas, Caja.PuntoDeVentaEnRecaudo en «Ver» o «Concentrar»): en las Cajas del día de Recaudo, el efectivo que
// debería haber en cada caja —la de Recaudo más la del punto de venta que va con ella en la caja única— y las cajas sueltas del punto de venta de las
// oficinas al alcance, con su estado y su efectivo. Sólo lectura: no mueve dinero ni contabiliza. Con el cierre ciego, quien pregunta no ve la cifra de
// sus propias cajas abiertas (las ajenas sí, como en el punto de venta). (nuevo)

/// <summary>
/// El efectivo de una sesión de Recaudo: el suyo y, en la caja única, el de la caja del punto de venta que va con ella. Nulo donde el cierre ciego lo oculta
/// a quien pregunta. (nuevo)
/// </summary>
public sealed record EfectivoDeLaCajaDto(Guid SessionPublicId, decimal? CashInReceipts, Guid? PosSessionPublicId, string? PosCashRegisterCode,
    string? PosPointOfSaleName, bool PosOpen, decimal? CashInPointOfSale, int PosSalesCount, decimal PosSalesTotal)
{
    /// <summary>El efectivo de las dos cajas juntas; nulo si alguna parte está oculta.</summary>
    public decimal? Total => CashInReceipts is { } r && (PosSessionPublicId is null || CashInPointOfSale is not null) ? r + (CashInPointOfSale ?? 0m) : null;
}

/// <summary>Una caja suelta del punto de venta (no va en la caja única) vista desde Recaudo. (nuevo)</summary>
public sealed record CajaSueltaDelPuntoDeVentaDto(Guid SessionPublicId, DateOnly OperatingDate, string PointOfSaleCode, string PointOfSaleName,
    string CashRegisterCode, string CashierName, bool Open, DateTime OpenedAt, DateTime? ClosedAt, decimal OpeningBase, int SalesCount,
    decimal SalesTotal, decimal? CashInRegister, decimal CashWithdrawn);

/// <summary>
/// <c>GET /api/receipts/sessions/overview?day=</c> (<c>Receipts.Session.ViewExpected</c>): el modo vigente (<c>No</c>, <c>Ver</c>, <c>Concentrar</c>) y, si no
/// es «No», el efectivo de las cajas de Recaudo del día (y las abiertas) y las cajas sueltas del punto de venta. (nuevo)
/// </summary>
public sealed record PanoramaDeCajasDto(string Mode, IReadOnlyList<EfectivoDeLaCajaDto> Boxes, IReadOnlyList<CajaSueltaDelPuntoDeVentaDto> PointOfSale);

public sealed record GetCashBoxesOverviewQuery(DateOnly Day) : IRequest<Result<PanoramaDeCajasDto>>;

public sealed class GetCashBoxesOverviewQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, ISender sender, ParametrosDeCaja parametros,
    IActorActual actorActual, IDateTimeService reloj) : IRequestHandler<GetCashBoxesOverviewQuery, Result<PanoramaDeCajasDto>>
{
    private const int Maximo = 200;

    public async Task<Result<PanoramaDeCajasDto>> Handle(GetCashBoxesOverviewQuery request, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        var modo = await PuntoDeVentaEnRecaudo.ModoAsync(parametros, hoy, ct);
        if (modo == ModoDelPuntoDeVentaEnRecaudo.No) return Result.Success(new PanoramaDeCajasDto(modo.ToString(), [], []));

        var mio = await alcance.ObtenerAsync(ct);
        var yo = (await actorActual.ObtenerAsync(ct)).UserId;
        // El cierre ciego con lo sellado y sin sellar (con el arqueo estricto manda lo sellado en cada sesión).
        var ciegoSellado = await CierreCiego.AlcanceAsync(parametros, true, hoy, ct);
        var ciegoSinSellar = await CierreCiego.AlcanceAsync(parametros, false, hoy, ct);
        bool Oculta(bool abierta, int cajero, bool sellado) =>
            abierta && cajero == yo && CierreCiego.Oculta(sellado ? ciegoSellado : ciegoSinSellar, true);

        // Las sesiones de Recaudo del día y las que siguen abiertas, al alcance (la misma regla que la lista de sesiones).
        var filas = await (from s in db.ReceiptsCashSessions.AsNoTracking()
                           join c in db.CashBoxes.AsNoTracking() on s.CashBoxId equals c.Id
                           join p in db.CollectionPoints.AsNoTracking() on c.CollectionPointId equals p.Id
                           join d in db.CollectionPointDays.AsNoTracking() on s.CollectionPointDayId equals d.Id
                           where d.BusinessDate == request.Day || s.Status == CashSessionState.Open || s.Status == CashSessionState.ForgottenOpen
                           orderby s.Id descending
                           select new { s, CajaId = c.Id, PuntoId = p.Id, p.BranchId }).Take(Maximo * 2).ToListAsync(ct);
        var visibles = filas.Where(f => mio.IncluyeCaja(f.CajaId, f.PuntoId) || mio.IncluyeOficina(f.BranchId)).Take(Maximo).ToList();

        // Las oficinas cuyas cajas sueltas del punto de venta ve: las de su alcance de oficina y las de los puntos de recaudo que supervisa (un cajero, sólo
        // con su caja, no ve las del punto de venta).
        List<int>? oficinas = null;
        if (!mio.Total)
        {
            var puntos = mio.Puntos.ToList();
            var deSusPuntos = await db.CollectionPoints.AsNoTracking().Where(p => puntos.Contains(p.Id)).Select(p => p.BranchId).ToListAsync(ct);
            oficinas = mio.Oficinas.Concat(deSusPuntos).Distinct().ToList();
        }
        var unidas = visibles.Select(f => f.s.PublicId).ToList();
        var delPunto = await sender.Send(new ListPosSessionsForReceiptsQuery(oficinas, request.Day, unidas), ct);
        if (delPunto.IsFailure) return Result.Failure<PanoramaDeCajasDto>(delPunto.Error);
        var porSesionDeRecaudo = delPunto.Value.Where(c => c.LinkedSessionPublicId is not null)
            .GroupBy(c => c.LinkedSessionPublicId!.Value).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.OpenedAt).First());

        var cajas = new List<EfectivoDeLaCajaDto>(visibles.Count);
        foreach (var f in visibles)
        {
            var abierta = f.s.Status is CashSessionState.Open or CashSessionState.ForgottenOpen;
            var oculta = Oculta(abierta, f.s.CashierUserId, ValoresSelladosDeLaSesion.De(f.s).BlindCount);
            var efectivo = oculta ? (decimal?)null : await SesionesDeCaja.EfectivoAsync(db, f.s, ct);
            var pos = porSesionDeRecaudo.GetValueOrDefault(f.s.PublicId);
            cajas.Add(new EfectivoDeLaCajaDto(f.s.PublicId, efectivo, pos?.SessionPublicId, pos?.CashRegisterCode, pos?.PointOfSaleName, pos?.Open ?? false,
                pos is null ? null : oculta ? null : pos.CashInRegister, pos?.SalesCount ?? 0, pos?.SalesTotal ?? 0m));
        }

        var sueltas = delPunto.Value.Where(c => c.LinkedSessionPublicId is null && (oficinas is null || oficinas.Contains(c.BranchId)))
            .Select(c => new CajaSueltaDelPuntoDeVentaDto(c.SessionPublicId, c.OperatingDate, c.PointOfSaleCode, c.PointOfSaleName, c.CashRegisterCode,
                c.CashierName, c.Open, c.OpenedAt, c.ClosedAt, c.OpeningBase, c.SalesCount, c.SalesTotal,
                Oculta(c.Open, c.CashierUserId, c.IsBlindCount) ? null : c.CashInRegister, c.CashWithdrawn))
            .ToList();
        return Result.Success(new PanoramaDeCajasDto(modo.ToString(), cajas, sueltas));
    }
}
