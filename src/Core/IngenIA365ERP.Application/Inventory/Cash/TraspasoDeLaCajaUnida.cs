using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Pos;
using IngenIA365ERP.Domain.Entities.Core.Payments;
using IngenIA365ERP.Domain.Entities.Inventory.Pos;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Inventory.Documents;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Cash;

// 2026-12-04 (pedido del dueño, fase 2 de las cajas, Caja.PuntoDeVentaEnRecaudo en «Concentrar»): en la caja única, cuando el cajero entrega a la caja
// principal o lleva a la caja fuerte desde Recaudo, todo el efectivo de la caja del punto de venta unida pasa antes a Recaudo («traspaso»): aquí, un retiro
// del sistema a la caja fuerte (el mismo asiento que el retiro de cierre de la caja única: el puente contra la caja del punto de venta); en Recaudo, una
// entrada FromPointOfSale enlazada por el documento (Caja contra el puente). Así el tope de lo que se entrega ya cuenta lo del punto de venta y el dinero
// queda donde dicen los libros. Sin ruta: lo usa el coordinador de la caja única. (nuevo)

/// <summary>Un traspaso del efectivo de la caja del punto de venta unida a Recaudo. (nuevo)</summary>
/// <remarks>
/// 2026-12-05: <see cref="ToPointOfSale"/>, el traspaso inverso (de Recaudo a la caja unida, para una devolución en efectivo), y
/// <see cref="PosSessionPublicId"/>, la sesión del punto de venta que lo hizo (para deshacerlo si la salida que lo pidió falla).
/// </remarks>
public sealed record TraspasoDelPuntoDeVentaDto(Guid DocumentPublicId, string Number, int PaymentMeansId, decimal Amount, string CashRegisterCode,
    string PointOfSaleName, bool ToPointOfSale = false, Guid? PosSessionPublicId = null);

/// <summary>
/// Retira, con un movimiento del sistema confirmado, todo el efectivo esperado de la caja del punto de venta abierta y unida a la sesión de Recaudo
/// <see cref="ReceiptsSessionPublicId"/>. Nulo si no hay caja unida abierta o no tiene efectivo. (nuevo)
/// </summary>
/// <remarks>
/// 2026-12-05: con <see cref="Amount"/>, retira hasta ese valor (lo que el coordinador devuelve a Recaudo si la nota que lo trajo no se confirma). Lo que
/// retira lo dice <see cref="TraspasosDeLaCajaUnida.PorTraspasarAsync"/>, la misma cifra que muestra <see cref="GetLinkedCashToSweepQuery"/>.
/// </remarks>
public sealed record SweepLinkedCashSessionCommand(Guid ReceiptsSessionPublicId) : IRequest<Result<TraspasoDelPuntoDeVentaDto?>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }

    public decimal? Amount { get; init; }
}

public sealed class SweepLinkedCashSessionCommandHandler(
    IApplicationDbContext db,
    IActorActual actorActual,
    IDateTimeService reloj,
    SesionesDeCaja sesiones,
    ConfirmacionDeDocumento confirmacion,
    ICerrojoPorClave? cerrojo = null)
    : IRequestHandler<SweepLinkedCashSessionCommand, Result<TraspasoDelPuntoDeVentaDto?>>
{
    public Task<Result<TraspasoDelPuntoDeVentaDto?>> Handle(SweepLinkedCashSessionCommand request, CancellationToken ct) =>
        TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var r = await TraspasarAsync(request, ct);
            if (r.IsFailure) db.DescartarCambios();
            return r;
        }, ct);

    private async Task<Result<TraspasoDelPuntoDeVentaDto?>> TraspasarAsync(SweepLinkedCashSessionCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<TraspasoDelPuntoDeVentaDto?>(ErroresDelDocumento.SinUsuario());
        var sesion = await TraspasosDeLaCajaUnida.SesionUnidaAsync(db, request.ReceiptsSessionPublicId, seguir: true, ct);
        if (sesion is null || !sesion.EstaAbierta) return Result.Success<TraspasoDelPuntoDeVentaDto?>(null);
        if (cerrojo is not null) await cerrojo.BloquearAsync(ClavesDeCerrojo.SesionDeCaja(sesion.Id), ct);
        var (efectivo, valor) = await TraspasosDeLaCajaUnida.PorTraspasarAsync(db, sesiones, sesion, ct);
        if (efectivo is null) return Result.Success<TraspasoDelPuntoDeVentaDto?>(null);
        if (request.Amount is { } tope) valor = Math.Min(valor, tope);
        if (valor <= 0m) return Result.Success<TraspasoDelPuntoDeVentaDto?>(null);

        var tipo = await TiposDeCaja.PorDefectoAsync(db, DocumentClass.CashMovement, ct);
        if (tipo is null) return Result.Failure<TraspasoDelPuntoDeVentaDto?>(InventoryErrors.DocumentClassNotAvailable(DocumentClass.CashMovement));
        var punto = await db.PointsOfSale.AsNoTracking().IgnoreQueryFilters().Where(p => p.Id == sesion.PointOfSaleId)
            .Select(p => new { p.BranchId, p.Name }).FirstAsync(ct);
        var caja = await db.CashRegisters.AsNoTracking().IgnoreQueryFilters().Where(c => c.Id == sesion.CashRegisterId).Select(c => c.Code)
            .FirstOrDefaultAsync(ct) ?? string.Empty;
        var documento = await MovimientosDelSistema.CrearAsync(db, tipo, sesion, punto.BranchId, usuario, reloj.HoyLocal, CashMovementKind.WithdrawalToSafe,
            efectivo.Id, CashMovementDestination.Safe, valor, null, TraspasosDeLaCajaUnida.Motivo, ct);
        var confirmada = await confirmacion.ConfirmarAsync(new PedidoDeConfirmacion(documento.PublicId, DocumentClassGroup.Cash), ct);
        if (confirmada.IsFailure) return Result.Failure<TraspasoDelPuntoDeVentaDto?>(confirmada.Error);
        // Un traspaso que espera aprobación no sacó el dinero: no entra a Recaudo y la entrega no sigue.
        if (confirmada.Value.Approval is not null || documento.Status != DocumentStatus.Confirmed)
            return Result.Failure<TraspasoDelPuntoDeVentaDto?>(ErroresDeCaja.SweepNeedsApproval());
        return Result.Success<TraspasoDelPuntoDeVentaDto?>(new TraspasoDelPuntoDeVentaDto(documento.PublicId,
            VistaDeDocumentos.NumeroVisible(documento.Prefix, documento.Number) ?? string.Empty, efectivo.Id, valor, caja, punto.Name,
            PosSessionPublicId: sesion.PublicId));
    }
}

/// <summary>Lo que el traspaso se llevaría de la caja del punto de venta unida: el medio y el valor. (nuevo)</summary>
public sealed record EfectivoPorTraspasarDto(int PaymentMeansId, decimal Amount);

/// <summary>
/// 2026-12-05 (revisión de la fase 2 de las cajas): lo que <see cref="SweepLinkedCashSessionCommand"/> se llevaría ahora de la caja del punto de venta
/// abierta y unida a la sesión de Recaudo <see cref="ReceiptsSessionPublicId"/>, con el mismo criterio (lo esperado del medio efectivo principal). Nulo si
/// no hay caja unida abierta o no hay medio efectivo. Antes la cifra que se mostraba sumaba todos los medios de la clase efectivo y el traspaso movía sólo
/// el principal: con dos medios de efectivo, se mostraba más de lo que pasaba. Sin ruta: lo pregunta el coordinador de la caja única. (nuevo)
/// </summary>
public sealed record GetLinkedCashToSweepQuery(Guid ReceiptsSessionPublicId) : IRequest<Result<EfectivoPorTraspasarDto?>>;

public sealed class GetLinkedCashToSweepQueryHandler(IApplicationDbContext db, SesionesDeCaja sesiones)
    : IRequestHandler<GetLinkedCashToSweepQuery, Result<EfectivoPorTraspasarDto?>>
{
    public async Task<Result<EfectivoPorTraspasarDto?>> Handle(GetLinkedCashToSweepQuery request, CancellationToken ct)
    {
        var sesion = await TraspasosDeLaCajaUnida.SesionUnidaAsync(db, request.ReceiptsSessionPublicId, seguir: false, ct);
        if (sesion is null || !sesion.EstaAbierta) return Result.Success<EfectivoPorTraspasarDto?>(null);
        var (efectivo, valor) = await TraspasosDeLaCajaUnida.PorTraspasarAsync(db, sesiones, sesion, ct);
        return Result.Success(efectivo is null ? null : new EfectivoPorTraspasarDto(efectivo.Id, Math.Max(0m, valor)));
    }
}

/// <summary>Los traspasos confirmados de las cajas del punto de venta unidas a la sesión de Recaudo <see cref="ReceiptsSessionPublicId"/>. (nuevo)</summary>
public sealed record ListLinkedSweepsQuery(Guid ReceiptsSessionPublicId) : IRequest<Result<IReadOnlyList<TraspasoDelPuntoDeVentaDto>>>;

public sealed class ListLinkedSweepsQueryHandler(IApplicationDbContext db)
    : IRequestHandler<ListLinkedSweepsQuery, Result<IReadOnlyList<TraspasoDelPuntoDeVentaDto>>>
{
    public async Task<Result<IReadOnlyList<TraspasoDelPuntoDeVentaDto>>> Handle(ListLinkedSweepsQuery request, CancellationToken ct)
    {
        var filas = await (from d in db.InventoryDocuments.AsNoTracking()
                           join m in db.CashMovementDetails.AsNoTracking() on d.Id equals m.DocumentId
                           join s in db.CashSessions.AsNoTracking() on m.CashSessionId equals s.Id
                           join c in db.CashRegisters.AsNoTracking().IgnoreQueryFilters() on s.CashRegisterId equals c.Id
                           join p in db.PointsOfSale.AsNoTracking().IgnoreQueryFilters() on s.PointOfSaleId equals p.Id
                           where s.LinkedSessionPublicId == request.ReceiptsSessionPublicId && !m.IsDeleted
                                 && d.Class == DocumentClass.CashMovement && d.Status == DocumentStatus.Confirmed
                                 && (d.Reason == TraspasosDeLaCajaUnida.Motivo || d.Reason == TraspasosDeLaCajaUnida.MotivoInverso)
                           orderby d.Id
                           select new { d.PublicId, d.Prefix, d.Number, m.SourcePaymentMeansId, m.Amount, Caja = c.Code, Punto = p.Name, d.Reason, Sesion = s.PublicId })
            .ToListAsync(ct);
        return Result.Success<IReadOnlyList<TraspasoDelPuntoDeVentaDto>>(filas
            .Select(f => new TraspasoDelPuntoDeVentaDto(f.PublicId, VistaDeDocumentos.NumeroVisible(f.Prefix, f.Number) ?? string.Empty, f.SourcePaymentMeansId, f.Amount,
                f.Caja, f.Punto, f.Reason == TraspasosDeLaCajaUnida.MotivoInverso, f.Sesion)).ToList());
    }
}

/// <summary>Lo común de los traspasos y de la caja unida que mueve su efectivo desde Recaudo. (nuevo)</summary>
public static class TraspasosDeLaCajaUnida
{
    /// <summary>El motivo del retiro del sistema que hace el traspaso; lo distingue de los demás movimientos de la sesión.</summary>
    public const string Motivo = "Traspaso del efectivo a Recaudo (caja única)";

    /// <summary>2026-12-05: el motivo del ingreso del sistema que trae efectivo de Recaudo para una devolución (el traspaso inverso).</summary>
    public const string MotivoInverso = "Efectivo de Recaudo para una devolución (caja única)";

    /// <summary>
    /// 2026-12-05: el efectivo que devuelven desde la sesión <paramref name="sesionId"/> las notas que esperan aprobación. El traspaso a Recaudo lo deja
    /// en la caja: la nota lo trajo antes de pedir la aprobación y lo devolverá al confirmarse. (nuevo)
    /// </summary>
    public static async Task<decimal> ReservadoParaNotasAsync(IApplicationDbContext db, int sesionId, int medioDeEfectivo, CancellationToken ct) =>
        await (from p in db.DocumentPayments.AsNoTracking()
               join d in db.InventoryDocuments.AsNoTracking() on p.DocumentId equals d.Id
               where p.CashSessionId == sesionId && !p.IsDeleted && p.Direction == PaymentDirection.Refunded && p.PaymentMeansId == medioDeEfectivo
                     && d.Status == DocumentStatus.PendingApproval
               select (decimal?)p.Amount).SumAsync(ct) ?? 0m;

    /// <summary>Los motivos de los movimientos que el sistema hace en una caja unida: el traspaso y el retiro de cierre de la caja única.</summary>
    public static bool EsDelSistema(string? motivo) =>
        motivo is Motivo or MotivoInverso or ListPosWithdrawalsToSafeQueryHandler.RetiroDeCierre or ListPosWithdrawalsToSafeQueryHandler.RetiroDeCierreALaBoveda;

    /// <summary>2026-12-05: la caja del punto de venta unida a la sesión de Recaudo (la última que abrió con ella), o nula.</summary>
    public static Task<CashSession?> SesionUnidaAsync(IApplicationDbContext db, Guid sesionDeRecaudo, bool seguir, CancellationToken ct) =>
        (seguir ? db.CashSessions : db.CashSessions.AsNoTracking()).Where(s => s.LinkedSessionPublicId == sesionDeRecaudo)
            .OrderByDescending(s => s.Id).FirstOrDefaultAsync(ct);

    /// <summary>
    /// 2026-12-05: lo que el traspaso se lleva de la caja: lo esperado del medio efectivo principal. Un solo criterio para mostrar la cifra
    /// (<see cref="GetLinkedCashToSweepQuery"/>) y para moverla (<see cref="SweepLinkedCashSessionCommand"/>). Sin medio efectivo, nada.
    /// </summary>
    public static async Task<(PaymentMeans? Efectivo, decimal Valor)> PorTraspasarAsync(IApplicationDbContext db, SesionesDeCaja sesiones, CashSession sesion,
        CancellationToken ct)
    {
        var efectivo = await sesiones.EfectivoAsync(ct);
        if (efectivo is null) return (null, 0m);
        // Lo que devuelven en efectivo las notas de esta caja que esperan aprobación se queda en la caja (ya se trajo para ellas).
        var valor = (await sesiones.EsperadoAsync(sesion, [efectivo.Id], ct)).Lines
            .Where(l => l.Medio.PaymentMeansId == efectivo.Id).Sum(l => l.Expected)
            - await ReservadoParaNotasAsync(db, sesion.Id, efectivo.Id, ct);
        return (efectivo, valor);
    }
}

/// <summary>
/// 2026-12-05 (pedido del dueño, opción B): el traspaso inverso. Trae a la caja del punto de venta <see cref="PosSessionPublicId"/> —abierta y unida a
/// Recaudo— <see cref="Amount"/> de efectivo con un ingreso del sistema confirmado (de la caja fuerte, el puente: el espejo del traspaso), para que una nota
/// crédito devuelva efectivo que ya había pasado a Recaudo. La salida de Recaudo la registra después el coordinador
/// (<c>RegisterPointOfSaleSweepCommand</c> con <see cref="TraspasoDelPuntoDeVentaDto.ToPointOfSale"/>). Sin ruta. (nuevo)
/// </summary>
public sealed record CoverLinkedCashSessionCommand(Guid PosSessionPublicId, decimal Amount) : IRequest<Result<TraspasoDelPuntoDeVentaDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class CoverLinkedCashSessionCommandHandler(
    IApplicationDbContext db,
    IActorActual actorActual,
    IDateTimeService reloj,
    SesionesDeCaja sesiones,
    ConfirmacionDeDocumento confirmacion,
    ICerrojoPorClave? cerrojo = null,
    IngenIA365ERP.Application.Receipts.Common.ICerrojoDeRecaudo? cerrojoDeRecaudo = null)
    : IRequestHandler<CoverLinkedCashSessionCommand, Result<TraspasoDelPuntoDeVentaDto>>
{
    public Task<Result<TraspasoDelPuntoDeVentaDto>> Handle(CoverLinkedCashSessionCommand request, CancellationToken ct) =>
        TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var r = await TraerAsync(request, ct);
            if (r.IsFailure) db.DescartarCambios();
            return r;
        }, ct);

    private async Task<Result<TraspasoDelPuntoDeVentaDto>> TraerAsync(CoverLinkedCashSessionCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<TraspasoDelPuntoDeVentaDto>(ErroresDelDocumento.SinUsuario());
        if (request.Amount <= 0m) return Result.Failure<TraspasoDelPuntoDeVentaDto>(ErroresDeCaja.MovementInvalid("amount", "El valor tiene que ser mayor que cero."));
        var sesion = await db.CashSessions.FirstOrDefaultAsync(s => s.PublicId == request.PosSessionPublicId, ct);
        if (sesion is null || !sesion.EstaAbierta || sesion.LinkedSessionPublicId is null) return Result.Failure<TraspasoDelPuntoDeVentaDto>(ErroresDelPos.CashSessionNotOpen());
        var efectivo = await sesiones.EfectivoAsync(ct);
        if (efectivo is null) return Result.Failure<TraspasoDelPuntoDeVentaDto>(ErroresDeCaja.MovementInvalid("paymentMeans", "No hay un medio de efectivo activo."));

        // 2026-12-05: Recaudo se revisa con su sesión bloqueada, contando lo ya traído que todavía no salió de ella: dos devoluciones a la vez no traen
        // dos veces el mismo dinero ni dejan Recaudo en negativo. El cerrojo de Recaudo va antes que los de inventario (los de la confirmación).
        var recaudo = await db.ReceiptsCashSessions.AsNoTracking().Where(r => r.PublicId == sesion.LinkedSessionPublicId)
            .Select(r => new { r.Id, r.CollectionPointDayId }).FirstOrDefaultAsync(ct);
        if (recaudo is null) return Result.Failure<TraspasoDelPuntoDeVentaDto>(ErroresDelPos.CashSessionNotOpen());
        if (cerrojoDeRecaudo is not null)
        {
            await cerrojoDeRecaudo.TomarSetupAsync(ct: ct);
            await cerrojoDeRecaudo.BloquearAsync(IngenIA365ERP.Application.Receipts.Common.NivelDeRecaudo.DiaDelPunto,
                IngenIA365ERP.Application.Receipts.Common.TablasDeRecaudo.DiasDelPunto, [recaudo.CollectionPointDayId], exclusivo: false, ct);
            await cerrojoDeRecaudo.BloquearAsync(IngenIA365ERP.Application.Receipts.Common.NivelDeRecaudo.Sesion,
                IngenIA365ERP.Application.Receipts.Common.TablasDeRecaudo.Sesiones, [recaudo.Id], ct: ct);
        }
        if (cerrojo is not null) await cerrojo.BloquearAsync(ClavesDeCerrojo.SesionDeCaja(sesion.Id), ct);
        var disponible = await Sales.EfectivoParaReintegros.DisponibleEnRecaudoAsync(db, sesion.LinkedSessionPublicId.Value, ct);
        if (disponible < request.Amount)
        {
            var codigo = await db.CashRegisters.AsNoTracking().IgnoreQueryFilters().Where(c => c.Id == sesion.CashRegisterId).Select(c => c.Code)
                .FirstOrDefaultAsync(ct) ?? string.Empty;
            return Result.Failure<TraspasoDelPuntoDeVentaDto>(Sales.ErroresDeVentas.RefundExceedsCash(codigo, efectivo.Code, disponible, request.Amount, includesReceipts: true));
        }

        var tipo = await TiposDeCaja.PorDefectoAsync(db, DocumentClass.CashMovement, ct);
        if (tipo is null) return Result.Failure<TraspasoDelPuntoDeVentaDto>(InventoryErrors.DocumentClassNotAvailable(DocumentClass.CashMovement));
        var punto = await db.PointsOfSale.AsNoTracking().IgnoreQueryFilters().Where(p => p.Id == sesion.PointOfSaleId)
            .Select(p => new { p.BranchId, p.Name }).FirstAsync(ct);
        var caja = await db.CashRegisters.AsNoTracking().IgnoreQueryFilters().Where(c => c.Id == sesion.CashRegisterId).Select(c => c.Code)
            .FirstOrDefaultAsync(ct) ?? string.Empty;
        var documento = await MovimientosDelSistema.CrearAsync(db, tipo, sesion, punto.BranchId, usuario, reloj.HoyLocal, CashMovementKind.BaseIncome,
            efectivo.Id, CashMovementDestination.Safe, request.Amount, null, TraspasosDeLaCajaUnida.MotivoInverso, ct);
        var confirmada = await confirmacion.ConfirmarAsync(new PedidoDeConfirmacion(documento.PublicId, DocumentClassGroup.Cash), ct);
        if (confirmada.IsFailure) return Result.Failure<TraspasoDelPuntoDeVentaDto>(confirmada.Error);
        if (confirmada.Value.Approval is not null || documento.Status != DocumentStatus.Confirmed)
            return Result.Failure<TraspasoDelPuntoDeVentaDto>(ErroresDeCaja.SweepNeedsApproval());
        return Result.Success(new TraspasoDelPuntoDeVentaDto(documento.PublicId, VistaDeDocumentos.NumeroVisible(documento.Prefix, documento.Number) ?? string.Empty,
            efectivo.Id, request.Amount, caja, punto.Name, ToPointOfSale: true, PosSessionPublicId: sesion.PublicId));
    }
}
