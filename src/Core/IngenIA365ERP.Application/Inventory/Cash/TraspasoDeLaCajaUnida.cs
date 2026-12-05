using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Documents;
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
public sealed record TraspasoDelPuntoDeVentaDto(Guid DocumentPublicId, string Number, int PaymentMeansId, decimal Amount, string CashRegisterCode,
    string PointOfSaleName);

/// <summary>
/// Retira, con un movimiento del sistema confirmado, todo el efectivo esperado de la caja del punto de venta abierta y unida a la sesión de Recaudo
/// <see cref="ReceiptsSessionPublicId"/>. Nulo si no hay caja unida abierta o no tiene efectivo. (nuevo)
/// </summary>
public sealed record SweepLinkedCashSessionCommand(Guid ReceiptsSessionPublicId) : IRequest<Result<TraspasoDelPuntoDeVentaDto?>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class SweepLinkedCashSessionCommandHandler(
    IApplicationDbContext db,
    IActorActual actorActual,
    IDateTimeService reloj,
    SesionesDeCaja sesiones,
    ConfirmacionDeDocumento confirmacion)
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
        var sesion = await db.CashSessions.Where(s => s.LinkedSessionPublicId == request.ReceiptsSessionPublicId)
            .OrderByDescending(s => s.Id).FirstOrDefaultAsync(ct);
        if (sesion is null || !sesion.EstaAbierta) return Result.Success<TraspasoDelPuntoDeVentaDto?>(null);
        var efectivo = await sesiones.EfectivoAsync(ct);
        if (efectivo is null) return Result.Success<TraspasoDelPuntoDeVentaDto?>(null);
        var valor = (await sesiones.EsperadoAsync(sesion, [efectivo.Id], ct)).Lines
            .Where(l => l.Medio.PaymentMeansId == efectivo.Id).Sum(l => l.Expected);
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
            VistaDeDocumentos.NumeroVisible(documento.Prefix, documento.Number) ?? string.Empty, efectivo.Id, valor, caja, punto.Name));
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
                                 && d.Reason == TraspasosDeLaCajaUnida.Motivo
                           orderby d.Id
                           select new { d.PublicId, d.Prefix, d.Number, m.SourcePaymentMeansId, m.Amount, Caja = c.Code, Punto = p.Name })
            .ToListAsync(ct);
        return Result.Success<IReadOnlyList<TraspasoDelPuntoDeVentaDto>>(filas
            .Select(f => new TraspasoDelPuntoDeVentaDto(f.PublicId, VistaDeDocumentos.NumeroVisible(f.Prefix, f.Number) ?? string.Empty, f.SourcePaymentMeansId, f.Amount,
                f.Caja, f.Punto)).ToList());
    }
}

/// <summary>Lo común de los traspasos y de la caja unida que mueve su efectivo desde Recaudo. (nuevo)</summary>
public static class TraspasosDeLaCajaUnida
{
    /// <summary>El motivo del retiro del sistema que hace el traspaso; lo distingue de los demás movimientos de la sesión.</summary>
    public const string Motivo = "Traspaso del efectivo a Recaudo (caja única)";

    /// <summary>Los motivos de los movimientos que el sistema hace en una caja unida: el traspaso y el retiro de cierre de la caja única.</summary>
    public static bool EsDelSistema(string? motivo) =>
        motivo is Motivo or ListPosWithdrawalsToSafeQueryHandler.RetiroDeCierre or ListPosWithdrawalsToSafeQueryHandler.RetiroDeCierreALaBoveda;
}
