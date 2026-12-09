using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Sessions;

// 2026-12-03 (pedido del dueño al probar la entrega de la caja auxiliar a la principal): el movimiento de efectivo de la caja de Recaudo se imprime —qué se
// movió, de qué caja salió y a dónde fue, por cuánto, con qué billetes si se contaron y las firmas de quien entrega y quien recibe—, y los cierres de la
// sesión y del día llevan, informativos, los movimientos de efectivo de cada caja. (nuevo)

/// <summary>Una denominación del movimiento impreso. (nuevo)</summary>
public sealed record DenominacionDelMovimientoDto(decimal Value, int Quantity, decimal Amount);

/// <summary>El comprobante de un movimiento de efectivo de la caja de Recaudo. (nuevo)</summary>
public sealed record MovimientoDeEfectivoModel(EmpresaDelDocumentoDto Company, string Number, string VerificationCode, string Title, DateTime MovedAt, string From, string To,
    decimal Amount, string Reason, string RegisteredBy, string? State, string DeliveredBy, string ReceivedBy, IReadOnlyList<DenominacionDelMovimientoDto> Denominations);

/// <summary>Los movimientos de efectivo de una caja en el cierre del día. (nuevo)</summary>
public sealed record MovimientosDeLaCajaDto(string CashBox, IReadOnlyList<MovimientoDeEfectivoDto> Movements);

/// <summary>
/// <c>GET /api/receipts/sessions/{id}/cash-moves/{moveId}/document</c>: el comprobante de un movimiento de efectivo de la sesión (lo registró ella o la tiene
/// de contraparte). (nuevo)
/// </summary>
public sealed record GetCashMoveDocumentQuery(Guid SessionPublicId, Guid MovementPublicId) : IRequest<Result<MovimientoDeEfectivoModel>>;

public sealed class GetCashMoveDocumentQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance,
    IngenIA365ERP.Application.Common.Impresos.UsuarioEnImpresos? usuarios = null) : IRequestHandler<GetCashMoveDocumentQuery, Result<MovimientoDeEfectivoModel>>
{
    public async Task<Result<MovimientoDeEfectivoModel>> Handle(GetCashMoveDocumentQuery request, CancellationToken ct)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure<MovimientoDeEfectivoModel>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var m = await db.CashMovements.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == request.MovementPublicId
            && (x.CashSessionId == sesion.Id || x.CounterpartSessionId == sesion.Id), ct);
        if (m is null || m.Kind is CashMovementKindR.MeansReclassification)
            return Result.Failure<MovimientoDeEfectivoModel>(ErroresDeRecaudo.NoEncontrado("El movimiento de efectivo"));
        return Result.Success(await DocumentoDeMovimientoDeEfectivo.ModeloAsync(db, usuarios, m, ct));
    }
}

/// <summary>Arma el comprobante y los movimientos que van en los cierres. (nuevo)</summary>
public static class DocumentoDeMovimientoDeEfectivo
{
    public const string CajaFuerte = "Caja fuerte de la oficina";

    public static async Task<MovimientoDeEfectivoModel> ModeloAsync(IApplicationDbContext db,
        IngenIA365ERP.Application.Common.Impresos.UsuarioEnImpresos? usuarios, CashMovement m, CancellationToken ct)
    {
        var propia = await CajaAsync(db, usuarios, m.CashSessionId, ct);
        (string Rotulo, string Cajero)? otra = m.CounterpartSessionId is { } o ? await CajaAsync(db, usuarios, o, ct) : null;
        var registro = await SesionesDeCaja.NombreImpresoAsync(db, usuarios, m.RegisteredByUserId, ct);
        var custodio = m.SecondCustodianUserId is { } segundo ? await SesionesDeCaja.NombreImpresoAsync(db, usuarios, segundo, ct) : null;

        // De dónde sale y a dónde va el efectivo, y quién firma cada lado.
        (string Titulo, string Desde, string Hacia, string Entrega, string Recibe) lados = m.Kind switch
        {
            CashMovementKindR.DeliveryToBox => ("Entrega de efectivo a otra caja", propia.Rotulo, otra?.Rotulo ?? "Otra caja", propia.Cajero, otra?.Cajero ?? string.Empty),
            CashMovementKindR.TransferBetweenBoxes => ("Traslado de efectivo entre cajas", propia.Rotulo, otra?.Rotulo ?? "Otra caja", propia.Cajero, otra?.Cajero ?? string.Empty),
            CashMovementKindR.DeliveryReceived when m.Amount == 0m => (EntregasEntreCajas.RotuloDeLaDevolucion(m.Reason), propia.Rotulo, otra?.Rotulo ?? "Otra caja", propia.Cajero, otra?.Cajero ?? string.Empty),
            CashMovementKindR.DeliveryReceived => ("Recepción de una entrega de efectivo", otra?.Rotulo ?? "Otra caja", propia.Rotulo, otra?.Cajero ?? string.Empty, propia.Cajero),
            CashMovementKindR.WithdrawToVault => ("Efectivo llevado a la caja fuerte", propia.Rotulo, CajaFuerte, propia.Cajero, custodio ?? propia.Cajero),
            CashMovementKindR.SupplyFromVault => ("Efectivo sacado de la caja fuerte", CajaFuerte, propia.Rotulo, custodio ?? propia.Cajero, propia.Cajero),
            CashMovementKindR.FromPointOfSaleDelivery => ("Recepción de efectivo del punto de venta", "Punto de venta", propia.Rotulo, string.Empty, propia.Cajero),
            CashMovementKindR.FromPointOfSale => ("Efectivo del punto de venta", "Punto de venta", propia.Rotulo, string.Empty, propia.Cajero),
            CashMovementKindR.ToPointOfSale => ("Efectivo pasado al punto de venta", propia.Rotulo, "Punto de venta", propia.Cajero, string.Empty),
            CashMovementKindR.Opening => ("Base de apertura", "Base", propia.Rotulo, propia.Cajero, propia.Cajero),
            CashMovementKindR.Custody => ("Efectivo recibido en custodia", "Custodia", propia.Rotulo, string.Empty, propia.Cajero),
            CashMovementKindR.CustodyRelease => ("Efectivo entregado de custodia", propia.Rotulo, "Custodia", propia.Cajero, string.Empty),
            _ => ("Movimiento de efectivo", propia.Rotulo, otra?.Rotulo ?? string.Empty, propia.Cajero, otra?.Cajero ?? string.Empty),
        };

        string? estado = null;
        if (m.Kind == CashMovementKindR.DeliveryToBox)
        {
            var recepcion = await db.CashMovements.AsNoTracking().Where(x => x.DeliveryMovementId == m.Id && x.Kind == CashMovementKindR.DeliveryReceived)
                .OrderByDescending(x => x.Id).Select(x => new { x.Amount, x.Number, x.MovedAt }).FirstOrDefaultAsync(ct);
            estado = recepcion is null
                ? "Por recibir: la caja que recibe todavía no la ha contado."
                : recepcion.Amount == 0m
                    ? $"Devuelta ({recepcion.Number})."
                    : recepcion.Amount == m.Amount
                        ? $"Recibida completa ({recepcion.Number})."
                        : $"Recibida por {recepcion.Amount:N0} ({recepcion.Number}): la diferencia volvió a la caja que entregó.";
        }
        else if (m.Kind == CashMovementKindR.DeliveryReceived && m.DeliveryMovementId is { } e)
        {
            var original = await db.CashMovements.AsNoTracking().Where(x => x.Id == e).Select(x => new { x.Number, x.Amount }).FirstOrDefaultAsync(ct);
            if (original is not null)
                estado = original.Amount == m.Amount ? $"De la entrega {original.Number}." : $"De la entrega {original.Number} por {original.Amount:N0}.";
        }

        var billetes = await (from d in db.CashMovementDenominations.AsNoTracking()
                              join c in db.CashDenominations.AsNoTracking().IgnoreQueryFilters() on d.CashDenominationId equals c.Id
                              where d.CashMovementId == m.Id
                              orderby c.Value descending
                              select new DenominacionDelMovimientoDto(c.Value, d.Quantity, d.Amount)).ToListAsync(ct);

        return new MovimientoDeEfectivoModel(await DocumentosDeCajaDeRecaudo.EmpresaAsync(db, ct), m.Number,
            m.PublicId.ToString("N")[..12].ToUpperInvariant(), lados.Titulo, m.MovedAt, lados.Desde, lados.Hacia, m.Amount,
            m.Reason, registro, estado, lados.Entrega, lados.Recibe, billetes);
    }

    /// <summary>Los movimientos de efectivo de cada caja del día (sin las bases de apertura), para el cierre del día del punto.</summary>
    public static async Task<IReadOnlyList<MovimientosDeLaCajaDto>> DelDiaAsync(IApplicationDbContext db, int diaId, CancellationToken ct)
    {
        var sesiones = await (from s in db.ReceiptsCashSessions.AsNoTracking()
                              join c in db.CashBoxes.AsNoTracking() on s.CashBoxId equals c.Id
                              join u in db.Users.AsNoTracking().IgnoreQueryFilters() on s.CashierUserId equals u.Id
                              where s.CollectionPointDayId == diaId
                              orderby c.Code, s.Id
                              select new { Sesion = s, Rotulo = c.Code + " · " + u.Username }).ToListAsync(ct);
        var lista = new List<MovimientosDeLaCajaDto>();
        foreach (var s in sesiones)
        {
            var movimientos = await DestinosDelEfectivo.MovimientosAsync(db, s.Sesion, ct);
            if (movimientos.Count > 0) lista.Add(new MovimientosDeLaCajaDto(s.Rotulo, movimientos));
        }
        return lista;
    }

    private static async Task<(string Rotulo, string Cajero)> CajaAsync(IApplicationDbContext db,
        IngenIA365ERP.Application.Common.Impresos.UsuarioEnImpresos? usuarios, int sesionId, CancellationToken ct)
    {
        var s = await (from x in db.ReceiptsCashSessions.AsNoTracking()
                       join c in db.CashBoxes.AsNoTracking() on x.CashBoxId equals c.Id
                       where x.Id == sesionId
                       select new { c.Code, c.Name, x.CashierUserId }).FirstAsync(ct);
        return ($"{s.Code} · {s.Name}", await SesionesDeCaja.NombreImpresoAsync(db, usuarios, s.CashierUserId, ct));
    }
}
