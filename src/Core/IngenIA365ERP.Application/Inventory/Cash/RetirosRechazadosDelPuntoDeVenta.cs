using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Domain.Entities.Inventory.Pos;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Inventory.Documents;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Cash;

// 2026-12-19 (pedido del dueño), Caja.RechazoDeEntregasDelPuntoDeVenta, salida «quedó en la caja del cajero»: la caja principal de Recaudo rechaza un retiro
// a la caja fuerte de una caja del punto de venta porque el dinero nunca salió del cajón. Recaudo no toca las tablas INV_: marca el retiro por este comando
// (sin ruta, sólo lo manda Recaudo del lado del servidor) y la siguiente sesión que se abra en la misma caja lo recibe como un ingreso (BaseIncome con
// destino caja fuerte), el espejo contable exacto del retiro. Vuelve por la caja y no por el cajero porque el dinero está en el cajón de esa caja; y sólo al
// abrir (decisión 2 del dueño), con un aviso para que el cajero cuente la base sin ese valor. (nuevo)

/// <summary>Marca un retiro confirmado a la caja fuerte de una caja del punto de venta (fuera de la caja única) para que vuelva a su caja. (nuevo)</summary>
public sealed record MarkPosWithdrawalForReturnCommand(Guid DocumentPublicId) : IRequest<Result>;

public sealed class MarkPosWithdrawalForReturnCommandHandler(IApplicationDbContext db, IDateTimeService reloj)
    : IRequestHandler<MarkPosWithdrawalForReturnCommand, Result>
{
    public async Task<Result> Handle(MarkPosWithdrawalForReturnCommand request, CancellationToken ct)
    {
        // Sin AsNoTracking en las uniones: en EF Core vuelve sin seguimiento toda la consulta y la marca no se guardaría.
        var fila = await (from m in db.CashMovementDetails
                          join d in db.InventoryDocuments on m.DocumentId equals d.Id
                          join s in db.CashSessions on m.CashSessionId equals s.Id
                          where d.PublicId == request.DocumentPublicId && !m.IsDeleted
                          select new { m, d.Status, s.LinkedSessionPublicId }).FirstOrDefaultAsync(ct);
        if (fila is null || fila.m.Kind != CashMovementKind.WithdrawalToSafe || fila.Status != DocumentStatus.Confirmed)
            return Result.Failure(ErroresDeCaja.MovementInvalid("documentPublicId", "El retiro del punto de venta no existe o no está confirmado."));
        if (fila.LinkedSessionPublicId is not null)
            return Result.Failure(ErroresDeCaja.MovementInvalid("documentPublicId", "El retiro es de la caja única: su efectivo entra a Recaudo con su arqueo."));
        if (fila.m.ReturnRequestedAt is not null)
            return Result.Failure(ErroresDeCaja.MovementInvalid("documentPublicId", "Ese retiro ya está marcado para volver a su caja."));
        fila.m.ReturnRequestedAt = reloj.UtcNow;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>Los retiros rechazados que vuelven a su caja del punto de venta: los pendientes y su ingreso al abrir. (nuevo)</summary>
public static class RetirosRechazadosDelPuntoDeVenta
{
    /// <summary>El código del aviso de la apertura que recibió retiros rechazados.</summary>
    public const string AvisoIngresoCode = "Inventory.CashSession.RejectedDeliveryReturned";

    /// <summary>Lo que vuelve a cada caja (por <c>INV_CashRegisters.Id</c>): los retiros marcados y todavía sin su ingreso.</summary>
    public static async Task<IReadOnlyDictionary<int, decimal>> PorCajaAsync(IApplicationDbContext db, IReadOnlyCollection<int> cajas, CancellationToken ct)
    {
        if (cajas.Count == 0) return new Dictionary<int, decimal>();
        var filas = await (from m in db.CashMovementDetails.AsNoTracking()
                           join s in db.CashSessions.AsNoTracking() on m.CashSessionId equals s.Id
                           where !m.IsDeleted && m.ReturnRequestedAt != null && m.ReturnDocumentId == null && cajas.Contains(s.CashRegisterId)
                           select new { s.CashRegisterId, m.Amount }).ToListAsync(ct);
        return filas.GroupBy(f => f.CashRegisterId).ToDictionary(g => g.Key, g => g.Sum(f => f.Amount));
    }

    /// <summary>
    /// Registra y confirma, en la sesión que se acaba de abrir, un ingreso por cada retiro rechazado de su caja, y devuelve el aviso. Lo llama la apertura
    /// dentro de su transacción; no aplica a la sesión de la caja única.
    /// </summary>
    internal static async Task<Result<AvisoDto?>> IngresarAsync(IApplicationDbContext db, ConfirmacionDeDocumento confirmacion, CashSession sesion,
        int sucursal, int usuario, DateOnly fecha, CancellationToken ct)
    {
        // Con seguimiento (sin AsNoTracking en las uniones): el retiro guarda el ingreso que lo devolvió.
        var pendientes = await (from m in db.CashMovementDetails
                                join s in db.CashSessions on m.CashSessionId equals s.Id
                                join d in db.InventoryDocuments on m.DocumentId equals d.Id
                                where !m.IsDeleted && m.ReturnRequestedAt != null && m.ReturnDocumentId == null
                                      && s.CashRegisterId == sesion.CashRegisterId && s.Id != sesion.Id
                                orderby m.Id
                                select new { m, d.Prefix, d.Number }).ToListAsync(ct);
        if (pendientes.Count == 0) return Result.Success<AvisoDto?>(null);
        var tipo = await TiposDeCaja.PorDefectoAsync(db, DocumentClass.CashMovement, ct);
        if (tipo is null) return Result.Failure<AvisoDto?>(InventoryErrors.DocumentClassNotAvailable(DocumentClass.CashMovement));
        foreach (var p in pendientes)
        {
            var documento = await MovimientosDelSistema.CrearAsync(db, tipo, sesion, sucursal, usuario, fecha, CashMovementKind.BaseIncome,
                p.m.SourcePaymentMeansId, CashMovementDestination.Safe, p.m.Amount, p.m.DenominationsJson,
                $"{MovimientosDelSistema.MotivoEntregaRechazada} (n.º {p.Prefix}{p.Number})", ct);
            var confirmada = await confirmacion.ConfirmarAsync(new PedidoDeConfirmacion(documento.PublicId, DocumentClassGroup.Cash), ct);
            if (confirmada.IsFailure) return Result.Failure<AvisoDto?>(confirmada.Error);
            p.m.ReturnDocumentId = documento.Id;
        }
        await db.SaveChangesAsync(ct);
        var total = pendientes.Sum(p => p.m.Amount);
        return Result.Success<AvisoDto?>(new AvisoDto(AvisoIngresoCode,
            $"Entraron a esta caja {total:N0} de {pendientes.Count} entrega(s) a la caja principal que se rechazaron porque el dinero quedó en el cajón "
            + $"({string.Join(", ", pendientes.Select(p => $"{p.Prefix}{p.Number}"))}). La base que contó no los incluye: ya están en lo esperado de la caja.",
            new { amount = total, documents = pendientes.Select(p => $"{p.Prefix}{p.Number}").ToList() }));
    }
}
