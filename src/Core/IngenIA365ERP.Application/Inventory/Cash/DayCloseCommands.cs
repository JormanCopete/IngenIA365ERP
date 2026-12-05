using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Integration.Treasury;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Pos;
using IngenIA365ERP.Domain.Entities.Inventory.Pos;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Cash;

/// <summary>
/// Cierra el día de un punto (<c>POST /api/inventory/day-closes</c>, <c>Inventory.DayClose.Execute</c>; feature 012, I3, T620; contracts/api.md
/// §21.4; FR-099, T50, F12). (nuevo)
/// </summary>
public sealed record ExecuteDayCloseCommand(Guid PointOfSalePublicId, DateOnly OperatingDate) : IRequest<Result<DayCloseDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }

    /// <summary>
    /// Feature 015, T1 (fase 33, T0412; E-03, FR-166): la remesa del efectivo del día al banco por Tesorería, opcional. Si viene, el cierre la registra por
    /// <c>IRemesasDeTesoreria</c> en su misma transacción, con la clave de la operación. (nuevo)
    /// </summary>
    public RemesaDelCierreDelDia? Remittance { get; init; }

    /// <summary>
    /// 2026-12-04 (pedido del dueño, fase 2 de las cajas, <c>Caja.CierreDelDiaUnico</c>): lo cierra Recaudo con el cierre del día de la oficina. Sin el
    /// alcance de inventario de quien pide (es de Recaudo), sin remesa (el efectivo ya está en Recaudo) y con el cierre de Recaudo anotado. No viaja en
    /// el cuerpo. (nuevo)
    /// </summary>
    [JsonIgnore]
    public bool DesdeRecaudo { get; init; }

    /// <summary>El cierre del día de Recaudo que cerró éste (con <see cref="DesdeRecaudo"/>). (nuevo)</summary>
    [JsonIgnore]
    public Guid? ReceiptsDayClosePublicId { get; init; }
}

/// <summary>La remesa del efectivo del punto de venta que se pide al cerrar el día (E-03): la cuenta propia de destino, el valor, el sello y el acta. (nuevo)</summary>
public sealed record RemesaDelCierreDelDia(Guid OwnBankAccountPublicId, decimal Amount, string? BagSeal = null, Guid? MinutesAttachmentPublicId = null);

public sealed class ExecuteDayCloseCommandValidator : AbstractValidator<ExecuteDayCloseCommand>
{
    public ExecuteDayCloseCommandValidator()
    {
        RuleFor(x => x.PointOfSalePublicId).NotEmpty();
        // T1 (T0412): la remesa del día, si viene, con su cuenta y un valor positivo.
        When(x => x.Remittance is not null, () =>
        {
            RuleFor(x => x.Remittance!.OwnBankAccountPublicId).NotEmpty().WithMessage("Indique la cuenta propia a la que va la remesa.");
            RuleFor(x => x.Remittance!.Amount).GreaterThan(0m).WithMessage("El valor de la remesa tiene que ser positivo.");
            RuleFor(x => x.Remittance!.BagSeal).MaximumLength(40);
        });
    }
}

/// <summary>
/// En una transacción: el punto en el alcance (si no, 404); el <b>candado de la fila del punto</b> (el mismo de abrir sesión); el día no
/// está cerrado (<c>Inventory.DayClose.AlreadyClosed</c>; una carrera que llega al índice filtrado se traduce igual) y todas las sesiones del
/// punto con esa fecha operativa están cerradas (<c>Inventory.DayClose.SessionsOpen</c>). Consolida los arqueos de las sesiones en
/// <c>INV_DayCloseLines</c>: una línea por medio (lo esperado, lo contado y la diferencia de sus arqueos) y, en los medios con datáfono, una
/// por adquirente y datáfono con los pagos del día y sus lotes, con su <c>DetailKey</c>. Después de un cierre reabierto la versión es la
/// siguiente. <b>No emite mensajes</b>: lo contable ya salió con cada documento. Deja el evento <c>Inventory.DayClose.Executed</c>. (nuevo)
/// </summary>
public sealed class ExecuteDayCloseCommandHandler(
    IApplicationDbContext db,
    IActorActual actorActual,
    IDateTimeService reloj,
    IAlcanceDeInventario alcanceDeLaPeticion,
    ICerrojoPorClave cerrojo,
    IAuditoriaDelPuntoDeVenta auditoria,
    IRemesasDeTesoreria? remesas = null,
    IngenIA365ERP.Application.Common.Integration.EmisorDeMensajes? emisor = null,
    IngenIA365ERP.Application.Common.Parameters.ILectorDeParametros? parametros = null,
    IngenIA365ERP.Application.Common.Integration.Accounting.IContabilidadParaInventario? contabilidad = null,
    IngenIA365ERP.Application.Receipts.Common.ParametrosDeCaja? parametrosDeCaja = null)
    : IRequestHandler<ExecuteDayCloseCommand, Result<DayCloseDto>>
{
    public Task<Result<DayCloseDto>> Handle(ExecuteDayCloseCommand request, CancellationToken ct) =>
        TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var r = await CerrarAsync(request, ct);
            if (r.IsFailure) db.DescartarCambios();
            return r;
        }, ct);

    private async Task<Result<DayCloseDto>> CerrarAsync(ExecuteDayCloseCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Falla(ErroresDelDocumento.SinUsuario());
        // 2026-12-04 (fase 2 de las cajas): desde Recaudo el punto se busca sin el alcance de inventario; lo que vale allá es la oficina.
        var punto = request.DesdeRecaudo
            ? await db.PointsOfSale.FirstOrDefaultAsync(p => p.PublicId == request.PointOfSalePublicId && !p.IsDeleted, ct)
            : await PuntosDelAlcance.BuscarAsync(db, alcanceDeLaPeticion, request.PointOfSalePublicId, ct);
        if (punto is null) return Falla(ErroresDePuntoDeVenta.PointOfSaleNotFound());
        await cerrojo.BloquearAsync(ClavesDeCerrojo.PuntoDeVenta(punto.Id), ct);

        var fecha = request.OperatingDate;
        // 2026-12-04 (fase 2 de las cajas, Caja.CierreDelDiaUnico): con el cierre único, el día de los puntos de la oficina lo cierra Recaudo.
        if (!request.DesdeRecaudo && await IngenIA365ERP.Application.Receipts.Common.CierreDelDiaUnico.LoCierraRecaudoAsync(db, parametrosDeCaja, punto.BranchId, fecha, ct))
            return Falla(ErroresDeCaja.DayCloseClosesWithReceipts());
        if (await ColisionesDeVenta.DiaCerradoAsync(db, punto.Id, fecha, ct) is { } cerrado) return Falla(cerrado);
        var sesiones = await db.CashSessions.AsNoTracking().Where(s => s.PointOfSaleId == punto.Id && s.OperatingDate == fecha).OrderBy(s => s.Id).ToListAsync(ct);
        var abiertas = sesiones.Where(s => s.EstaAbierta).ToList();
        if (abiertas.Count > 0)
        {
            var cajas = await db.CashRegisters.AsNoTracking().IgnoreQueryFilters().Where(c => abiertas.Select(s => s.CashRegisterId).Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.Code, ct);
            return Falla(ErroresDeCaja.DayCloseSessionsOpen(abiertas
                .Select(s => new SesionAbiertaDto(s.PublicId, cajas.GetValueOrDefault(s.CashRegisterId) ?? string.Empty, s.CashierName)).ToList()));
        }

        // 2026-11-26: como en Recaudo, el día no cierra con diferencias de arqueo esperando aprobación.
        var idsDelDia = sesiones.Select(s => s.Id).ToList();
        var porAprobar = await db.InventoryDocuments.AsNoTracking()
            .Where(d => d.Class == DocumentClass.CashCountDifference && d.Status == DocumentStatus.PendingApproval
                        && d.CashSessionId != null && idsDelDia.Contains(d.CashSessionId.Value))
            .OrderBy(d => d.Id).Select(d => new { d.Prefix, d.Number }).ToListAsync(ct);
        if (porAprobar.Count > 0)
            return Falla(ErroresDeCaja.DayCloseDifferencesPending(porAprobar.Select(d => VistaDeDocumentos.NumeroVisible(d.Prefix, d.Number) ?? "sin número").ToList()));

        var version = await db.DayCloses.AsNoTracking().Where(d => d.PointOfSaleId == punto.Id && d.OperatingDate == fecha)
            .Select(d => (short?)d.Version).MaxAsync(ct);
        var cierre = new DayClose
        {
            PointOfSaleId = punto.Id,
            OperatingDate = fecha,
            Version = (short)((version ?? 0) + 1),
            ClosedAt = reloj.UtcNow,
            ClosedByUserId = usuario,
            SessionCount = (short)sesiones.Count,
            ReceiptsDayClosePublicId = request.DesdeRecaudo ? request.ReceiptsDayClosePublicId : null,
        };
        // 2026-11-26: las sesiones de la caja única pasaron a Recaudo por el puente y se cuentan en su cierre del día; aquí sólo se listan (con
        // «LinkedToCollection»). Antes sumaban en los dos cierres y el total del día salía doble.
        var propias = sesiones.Where(s => s.LinkedSessionPublicId is null).Select(s => s.Id).ToList();
        foreach (var linea in await ConsolidarAsync(propias, ct)) cierre.Lines.Add(linea);
        var porMedio = cierre.Lines.Where(l => l.CardAcquirerId is null && l.CardTerminalId is null).ToList();
        cierre.TotalExpected = porMedio.Sum(l => l.ExpectedAmount);
        cierre.TotalCounted = porMedio.Sum(l => l.CountedAmount);
        cierre.TotalDifference = porMedio.Sum(l => l.DifferenceAmount);
        db.DayCloses.Add(cierre);

        // T1 (T0412; E-03): la remesa del efectivo del día por Tesorería, en esta misma transacción. No pasa de lo contado en efectivo.
        if (request.Remittance is { } remesa && !request.DesdeRecaudo)
        {
            if (remesas is null) return Falla(ErroresDeCaja.DayCloseRemittanceUnavailable());
            // 2026-11-25: el efectivo de las sesiones de la caja única ya pasó a Recaudo por el puente: no se remesa desde aquí (las líneas ya son sólo
            // de las propias).
            var efectivo = await EfectivoContadoAsync(cierre.Lines, ct);
            if (remesa.Amount > efectivo) return Falla(ErroresDeCaja.DayCloseRemittanceOverCash(remesa.Amount, efectivo));
            var oficina = await db.Branches.AsNoTracking().IgnoreQueryFilters().Where(b => b.Id == punto.BranchId).Select(b => b.PublicId).FirstAsync(ct);
            try
            {
                var registrada = await remesas.RegistrarAsync(new SolicitudDeRemesa(request.OperationKey, remesa.OwnBankAccountPublicId, oficina, remesa.Amount, fecha,
                    string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{punto.Code}-{fecha:yyyyMMdd}-{cierre.Version}"), cierre.PublicId, punto.PublicId,
                    remesa.BagSeal, remesa.MinutesAttachmentPublicId), ct);
                cierre.RemittancePublicId = registrada.RemittancePublicId;
                // Feature 015, segunda ronda del 2026-10-27 (D-l; FR-236): Comercial emite la salida del efectivo del punto hacia el tránsito de la remesa, en esta misma
                // transacción; Tesorería la cancela contra el banco al confirmarla.
                if (emisor is not null && parametros is not null)
                    await EmitirRemesaAsync(punto.Code, cierre, fecha, oficina, remesa, registrada, ct);
            }
            catch (InvalidOperationException ex)
            {
                return Falla(ErroresDeCaja.DayCloseRemittanceRejected(ex.Message));
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ColisionesDeVenta.Es(ex))
        {
            var error = await ColisionesDeVenta.TraducirAsync(db, ex, new DatosDeLaColision(PointOfSaleId: punto.Id, OperatingDate: fecha), ct);
            return Falla(error ?? throw ex);
        }

        await auditoria.AnotarAsync(AuditEventTypes.InventoryDayCloseExecuted, request, cierre.PublicId,
            new
            {
                pointOfSale = punto.Code, cierre.OperatingDate, cierre.Version, cierre.SessionCount, cierre.TotalExpected, cierre.TotalCounted, cierre.TotalDifference,
                fromReceipts = request.DesdeRecaudo, cierre.ReceiptsDayClosePublicId,
            },
            ct, entidad: AuditoriaDelPuntoDeVenta.EntidadCierreDelDia);
        await db.SaveChangesAsync(ct);
        return Result.Success((await VistaDeCierresDelDia.DtosAsync(db, [cierre], ct))[0]);
    }

    /// <summary>
    /// Las líneas del cierre: por medio, la suma de los arqueos de las sesiones; por (medio, adquirente, datáfono), los pagos confirmados
    /// del día con datáfono (recibido − reintegrado), lo contado en sus lotes y los números de lote.
    /// </summary>
    private async Task<IReadOnlyList<DayCloseLine>> ConsolidarAsync(IReadOnlyList<int> sesiones, CancellationToken ct)
    {
        var lineas = new List<DayCloseLine>();
        var arqueos = await (from l in db.CashCountLines.AsNoTracking()
                             join c in db.CashCounts.AsNoTracking() on l.CashCountId equals c.Id
                             where sesiones.Contains(c.CashSessionId) && !c.IsDeleted && !l.IsDeleted
                             select new { l.Id, l.PaymentMeansId, l.ExpectedAmount, l.CountedAmount, l.DifferenceAmount, l.PaymentCount }).ToListAsync(ct);
        foreach (var g in arqueos.GroupBy(a => a.PaymentMeansId).OrderBy(g => g.Key))
        {
            lineas.Add(new DayCloseLine
            {
                PaymentMeansId = g.Key,
                DetailKey = DayCloseLine.Clave(g.Key, null, null),
                ExpectedAmount = g.Sum(a => a.ExpectedAmount),
                CountedAmount = g.Sum(a => a.CountedAmount),
                DifferenceAmount = g.Sum(a => a.DifferenceAmount),
                PaymentCount = g.Sum(a => a.PaymentCount),
            });
        }

        var pagos = await (from p in db.DocumentPayments.AsNoTracking()
                           join d in db.InventoryDocuments.AsNoTracking() on p.DocumentId equals d.Id
                           join m in db.PaymentMeans.AsNoTracking().IgnoreQueryFilters() on p.PaymentMeansId equals m.Id
                           where p.CashSessionId != null && sesiones.Contains(p.CashSessionId.Value) && !p.IsDeleted && d.Status == DocumentStatus.Confirmed
                                 && p.CardTerminalId != null
                           select new { p.PaymentMeansId, m.CardAcquirerId, Terminal = p.CardTerminalId!.Value, p.Direction, p.Amount }).ToListAsync(ct);
        var lineaIds = arqueos.Select(a => a.Id).ToList();
        var lotes = await (from b in db.CashCountTerminalBatches.AsNoTracking()
                           join l in db.CashCountLines.AsNoTracking() on b.CashCountLineId equals l.Id
                           where lineaIds.Contains(b.CashCountLineId) && !b.IsDeleted
                           select new { l.PaymentMeansId, b.CardTerminalId, b.BatchNumber, b.BatchTotal }).ToListAsync(ct);
        var adquirentes = await db.CardTerminals.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(t => t.Id, t => t.CardAcquirerId, ct);

        var claves = pagos.Select(p => (Medio: p.PaymentMeansId, Terminal: p.Terminal))
            .Concat(lotes.Select(b => (Medio: b.PaymentMeansId, Terminal: b.CardTerminalId))).Distinct().OrderBy(k => k.Medio).ThenBy(k => k.Terminal);
        foreach (var (medio, terminal) in claves)
        {
            var suyos = pagos.Where(p => p.PaymentMeansId == medio && p.Terminal == terminal).ToList();
            var susLotes = lotes.Where(b => b.PaymentMeansId == medio && b.CardTerminalId == terminal).ToList();
            var adquirente = suyos.FirstOrDefault()?.CardAcquirerId ?? adquirentes.GetValueOrDefault(terminal);
            var esperado = suyos.Sum(p => p.Direction == PaymentDirection.Received ? p.Amount : -p.Amount);
            var contado = susLotes.Sum(b => b.BatchTotal);
            lineas.Add(new DayCloseLine
            {
                PaymentMeansId = medio,
                CardAcquirerId = adquirente,
                CardTerminalId = terminal,
                DetailKey = DayCloseLine.Clave(medio, adquirente, terminal),
                ExpectedAmount = esperado,
                CountedAmount = contado,
                DifferenceAmount = contado - esperado,
                PaymentCount = suyos.Count,
                BatchNumbersJson = susLotes.Count == 0 ? null : JsonSerializer.Serialize(susLotes.Select(b => b.BatchNumber).Distinct().ToList()),
            });
        }
        return lineas;
    }

    private static Result<DayCloseDto> Falla(Error error) => Result.Failure<DayCloseDto>(error);

    /// <summary>Lo contado en los medios de efectivo del cierre (lo que puede salir en la remesa).</summary>
    /// <summary>Feature 015, segunda ronda del 2026-10-27 (D-l; FR-236): <c>RemesaDelPuntoDeVentaDespachada</c>, con el modo de paso general a la fecha.</summary>
    private async Task EmitirRemesaAsync(string punto, DayClose cierre, DateOnly fecha, Guid oficina, RemesaDelCierreDelDia remesa, RemesaRegistradaDto registrada,
        CancellationToken ct)
    {
        var medios = cierre.Lines.Where(l => l.CardAcquirerId is null && l.CardTerminalId is null).Select(l => l.PaymentMeansId).Distinct().ToList();
        var efectivo = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(m => medios.Contains(m.Id) && m.Class == PaymentMeansClass.Cash)
            .OrderBy(m => m.Id).Select(m => m.Code).FirstOrDefaultAsync(ct) ?? string.Empty;
        var contenido = new IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.RemesaDelPuntoDeVentaDespachadaV1
        {
            PointOfSaleCode = punto, DayClosePublicId = cierre.PublicId, OperatingDate = fecha, PaymentMeansCode = efectivo, Amount = remesa.Amount,
            RemittancePublicId = registrada.RemittancePublicId, RemittanceNumber = registrada.Number, BagSeal = remesa.BagSeal,
        };
        var modo = await OperacionesDeInventario.ModoGeneralAsync(parametros!, contabilidad,
            IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.RemesaDelPuntoDeVentaDespachadaV1.Type, fecha, ct);
        await emisor!.EmitirAsync(new IngenIA365ERP.Application.Common.Integration.SolicitudDeEmision(
            new IngenIA365ERP.Application.Common.Integration.OrigenDeEmision(IngenIA365ERP.Domain.Enums.Integration.MessageOriginKind.Operation, cierre.PublicId, null, null,
                registrada.Number, fecha, oficina),
            IngenIA365ERP.Application.Common.Integration.ClavesDeEvento.Confirmacion, [contenido], modo), ct);
    }

    private async Task<decimal> EfectivoContadoAsync(IEnumerable<DayCloseLine> lineas, CancellationToken ct)
    {
        var porMedio = lineas.Where(l => l.CardAcquirerId is null && l.CardTerminalId is null).ToList();
        var medios = porMedio.Select(l => l.PaymentMeansId).Distinct().ToList();
        var deEfectivo = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters()
            .Where(m => medios.Contains(m.Id) && m.Class == PaymentMeansClass.Cash).Select(m => m.Id).ToListAsync(ct);
        return porMedio.Where(l => deEfectivo.Contains(l.PaymentMeansId)).Sum(l => l.CountedAmount);
    }
}

/// <summary>Reabre un cierre del día con su motivo (<c>POST /api/inventory/day-closes/{id}/reopen</c>, <c>Inventory.DayClose.Reopen</c>; §21.4, F12). (nuevo)</summary>
public sealed record ReopenDayCloseCommand(Guid DayClosePublicId, string Reason) : IRequest<Result<DayCloseDto>>, IConMotivo, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }

    /// <summary>
    /// 2026-12-04 (fase 2 de las cajas): lo reabre Recaudo al reabrir el día de la oficina. Un cierre que hizo Recaudo sólo se reabre así; sin el alcance
    /// de inventario de quien pide. No viaja en el cuerpo. (nuevo)
    /// </summary>
    [JsonIgnore]
    public bool DesdeRecaudo { get; init; }
}

public sealed class ReopenDayCloseCommandValidator : ValidadorConMotivo<ReopenDayCloseCommand>
{
    public ReopenDayCloseCommandValidator() => RuleFor(x => x.DayClosePublicId).NotEmpty();
}

/// <summary>
/// El cierre queda <c>Reopened</c> con sus líneas como evidencia; se vuelven a abrir sesiones con esa fecha y el siguiente cierre es otra fila
/// con <c>Version + 1</c>. Sólo el vigente (<c>Inventory.DayClose.NotClosed</c>). Queda auditado con el motivo. (nuevo)
/// </summary>
public sealed class ReopenDayCloseCommandHandler(
    IApplicationDbContext db,
    IActorActual actorActual,
    IDateTimeService reloj,
    IAlcanceDeInventario alcanceDeLaPeticion,
    IAuditoriaDelPuntoDeVenta auditoria)
    : IRequestHandler<ReopenDayCloseCommand, Result<DayCloseDto>>
{
    public async Task<Result<DayCloseDto>> Handle(ReopenDayCloseCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<DayCloseDto>(ErroresDelDocumento.SinUsuario());
        var cierre = request.DesdeRecaudo
            ? await db.DayCloses.FirstOrDefaultAsync(d => d.PublicId == request.DayClosePublicId, ct)
            : await VistaDeCierresDelDia.VisibleAsync(db, alcanceDeLaPeticion, request.DayClosePublicId, seguir: true, ct);
        if (cierre is null) return Result.Failure<DayCloseDto>(ErroresDeCaja.DayCloseNotFound());
        if (cierre.Status != DayCloseStatus.Closed) return Result.Failure<DayCloseDto>(ErroresDeCaja.DayCloseNotClosed());
        // 2026-12-04 (fase 2 de las cajas): lo que cerró Recaudo con el día de la oficina se reabre desde Recaudo, todo junto.
        if (cierre.ReceiptsDayClosePublicId is not null && !request.DesdeRecaudo)
            return Result.Failure<DayCloseDto>(ErroresDeCaja.DayCloseReopensWithReceipts());

        cierre.Reabrir(usuario, reloj.UtcNow, request.Reason);
        await auditoria.AnotarAsync(AuditEventTypes.InventoryDayCloseReopened, request, cierre.PublicId,
            new { cierre.OperatingDate, cierre.Version, reason = cierre.ReopenReason, fromReceipts = request.DesdeRecaudo }, ct,
            entidad: AuditoriaDelPuntoDeVenta.EntidadCierreDelDia);
        await db.SaveChangesAsync(ct);
        return Result.Success((await VistaDeCierresDelDia.DtosAsync(db, [cierre], ct))[0]);
    }
}

/// <summary><c>GET /api/inventory/day-closes</c> (§21.4): los cierres de los puntos del alcance, del más reciente al más antiguo. (nuevo)</summary>
public sealed record ListDayClosesQuery(Guid? PointOfSalePublicId = null, DateOnly? From = null, DateOnly? To = null) : IRequest<Result<IReadOnlyList<DayCloseDto>>>;

public sealed class ListDayClosesQueryHandler(IApplicationDbContext db, IAlcanceDeInventario alcanceDeLaPeticion)
    : IRequestHandler<ListDayClosesQuery, Result<IReadOnlyList<DayCloseDto>>>
{
    public async Task<Result<IReadOnlyList<DayCloseDto>>> Handle(ListDayClosesQuery request, CancellationToken ct)
    {
        var alcance = await alcanceDeLaPeticion.ObtenerAsync(ct);
        var q = db.DayCloses.AsNoTracking().PorPunto(alcance, d => d.PointOfSaleId);
        if (request.PointOfSalePublicId is { } p)
        {
            var id = await db.PointsOfSale.AsNoTracking().Where(x => x.PublicId == p).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct) ?? -1;
            q = q.Where(d => d.PointOfSaleId == id);
        }
        if (request.From is { } desde) q = q.Where(d => d.OperatingDate >= desde);
        if (request.To is { } hasta) q = q.Where(d => d.OperatingDate <= hasta);
        var filas = await q.OrderByDescending(d => d.OperatingDate).ThenByDescending(d => d.Version).Take(500).ToListAsync(ct);
        return Result.Success(await VistaDeCierresDelDia.DtosAsync(db, filas, ct));
    }
}

/// <summary><c>GET /api/inventory/day-closes/{id}</c> (§21.4): el cierre con sus líneas por medio, sus tarjetas por adquirente y datáfono y sus sesiones. (nuevo)</summary>
public sealed record GetDayCloseQuery(Guid DayClosePublicId) : IRequest<Result<DayCloseDetailDto>>;

public sealed class GetDayCloseQueryHandler(IApplicationDbContext db, IAlcanceDeInventario alcanceDeLaPeticion)
    : IRequestHandler<GetDayCloseQuery, Result<DayCloseDetailDto>>
{
    public async Task<Result<DayCloseDetailDto>> Handle(GetDayCloseQuery request, CancellationToken ct)
    {
        var cierre = await VistaDeCierresDelDia.VisibleAsync(db, alcanceDeLaPeticion, request.DayClosePublicId, seguir: false, ct);
        if (cierre is null) return Result.Failure<DayCloseDetailDto>(ErroresDeCaja.DayCloseNotFound());

        var lineas = await db.DayCloseLines.AsNoTracking().Where(l => l.DayCloseId == cierre.Id && !l.IsDeleted).OrderBy(l => l.Id).ToListAsync(ct);
        var medioIds = lineas.Select(l => l.PaymentMeansId).Distinct().ToList();
        var datosDeMedios = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(m => medioIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Code, m.Name }).ToListAsync(ct);
        var medios = datosDeMedios.ToDictionary(m => m.Id, m => m.Code);
        // 2026-11-30 (pedido del dueño): la pantalla y el impreso muestran el nombre del medio, no su código.
        var nombres = datosDeMedios.ToDictionary(m => m.Id, m => m.Name);
        var adquirenteIds = lineas.Select(l => l.CardAcquirerId).OfType<int>().Distinct().ToList();
        var adquirentes = await db.CardAcquirers.AsNoTracking().IgnoreQueryFilters().Where(a => adquirenteIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Code, ct);
        var terminalIds = lineas.Select(l => l.CardTerminalId).OfType<int>().Distinct().ToList();
        var terminales = await db.CardTerminals.AsNoTracking().IgnoreQueryFilters().Where(t => terminalIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Code, ct);
        var sesiones = await SesionesConSuArqueoAsync(cierre, ct);

        return Result.Success(new DayCloseDetailDto(
            (await VistaDeCierresDelDia.DtosAsync(db, [cierre], ct))[0],
            lineas.Where(l => l.CardAcquirerId is null && l.CardTerminalId is null)
                .Select(l => new DayCloseLineDto(medios.GetValueOrDefault(l.PaymentMeansId) ?? string.Empty, l.ExpectedAmount, l.CountedAmount, l.DifferenceAmount, l.PaymentCount,
                    nombres.GetValueOrDefault(l.PaymentMeansId)))
                .ToList(),
            lineas.Where(l => l.CardTerminalId is not null)
                .Select(l => new DayCloseCardDto(medios.GetValueOrDefault(l.PaymentMeansId) ?? string.Empty,
                    l.CardAcquirerId is int a ? adquirentes.GetValueOrDefault(a) : null, terminales.GetValueOrDefault(l.CardTerminalId!.Value),
                    l.BatchNumbersJson is null ? [] : JsonSerializer.Deserialize<List<string>>(l.BatchNumbersJson) ?? [],
                    l.ExpectedAmount, l.CountedAmount, l.PaymentCount, nombres.GetValueOrDefault(l.PaymentMeansId)))
                .ToList(),
            sesiones));
    }

    /// <summary>
    /// 2026-11-25 (pedido del dueño): las sesiones del día con lo que dio su arqueo —base, esperado, contado, diferencia, quién arqueó— y los medios
    /// que difieren con su motivo y tratamiento. Una sesión tiene a lo sumo un arqueo vivo (el reconteo lo reemplaza); la unida a Recaudo no tiene. (nuevo)
    /// </summary>
    private async Task<IReadOnlyList<DayCloseSessionDto>> SesionesConSuArqueoAsync(DayClose cierre, CancellationToken ct)
    {
        var sesiones = await (from s in db.CashSessions.AsNoTracking()
                              join c in db.CashRegisters.AsNoTracking().IgnoreQueryFilters() on s.CashRegisterId equals c.Id
                              where s.PointOfSaleId == cierre.PointOfSaleId && s.OperatingDate == cierre.OperatingDate
                              orderby s.Id
                              select new { s.Id, s.PublicId, Caja = c.Code, s.CashierName, s.OpenedAt, s.ClosedAt, s.OpeningBase, Unida = s.LinkedSessionPublicId != null })
            .ToListAsync(ct);
        var ids = sesiones.Select(s => s.Id).ToList();
        var arqueos = (await db.CashCounts.AsNoTracking().Where(c => ids.Contains(c.CashSessionId) && !c.IsDeleted)
                .Select(c => new { c.Id, c.CashSessionId, c.TotalExpected, c.TotalCounted, c.TotalDifference, c.CountedByUserId }).ToListAsync(ct))
            .GroupBy(c => c.CashSessionId).ToDictionary(g => g.Key, g => g.MaxBy(c => c.Id)!);
        var arqueoIds = arqueos.Values.Select(a => a.Id).ToList();
        var diferencias = (await db.CashCountLines.AsNoTracking()
                .Where(l => arqueoIds.Contains(l.CashCountId) && !l.IsDeleted && l.DifferenceAmount != 0m)
                .OrderBy(l => l.Id)
                .Select(l => new { l.CashCountId, l.PaymentMeansId, l.ExpectedAmount, l.CountedAmount, l.DifferenceAmount, l.Reason, l.Treatment }).ToListAsync(ct))
            .ToLookup(l => l.CashCountId);
        var medioIds = diferencias.SelectMany(g => g).Select(l => l.PaymentMeansId).Distinct().ToList();
        var medios = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(m => medioIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Code, m.Name }).ToDictionaryAsync(m => m.Id, ct);
        var usuarioIds = arqueos.Values.Select(a => a.CountedByUserId).Distinct().ToList();
        var usuarios = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => usuarioIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);

        return sesiones.Select(s =>
        {
            var a = arqueos.GetValueOrDefault(s.Id);
            return new DayCloseSessionDto(s.PublicId, s.Caja, s.CashierName, s.OpenedAt, s.ClosedAt, s.OpeningBase,
                a?.TotalExpected, a?.TotalCounted, a?.TotalDifference, a is null ? null : usuarios.GetValueOrDefault(a.CountedByUserId), s.Unida,
                a is null ? [] : diferencias[a.Id]
                    .Select(l => new DayCloseSessionDifferenceDto(medios.GetValueOrDefault(l.PaymentMeansId)?.Code ?? string.Empty, l.ExpectedAmount, l.CountedAmount,
                        l.DifferenceAmount, l.Reason, l.Treatment, medios.GetValueOrDefault(l.PaymentMeansId)?.Name))
                    .ToList());
        }).ToList();
    }
}

/// <summary>Leer un cierre del día con su alcance y armar su <see cref="DayCloseDto"/>. (nuevo)</summary>
public static class VistaDeCierresDelDia
{
    /// <summary>El cierre si su punto está en el alcance; nulo si no (el mismo 404 que el inexistente).</summary>
    public static async Task<DayClose?> VisibleAsync(IApplicationDbContext db, IAlcanceDeInventario alcanceDeLaPeticion, Guid publicId, bool seguir, CancellationToken ct)
    {
        var consulta = seguir ? db.DayCloses : db.DayCloses.AsNoTracking();
        var cierre = await consulta.FirstOrDefaultAsync(d => d.PublicId == publicId, ct);
        if (cierre is null) return null;
        var alcance = await alcanceDeLaPeticion.ObtenerAsync(ct);
        return alcance.IncluyePunto(cierre.PointOfSaleId) ? cierre : null;
    }

    public static async Task<IReadOnlyList<DayCloseDto>> DtosAsync(IApplicationDbContext db, IReadOnlyList<DayClose> cierres, CancellationToken ct)
    {
        if (cierres.Count == 0) return [];
        var puntoIds = cierres.Select(c => c.PointOfSaleId).Distinct().ToList();
        var puntos = await db.PointsOfSale.AsNoTracking().IgnoreQueryFilters().Where(p => puntoIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => new ReferenciaDto(p.PublicId, p.Code, p.Name), ct);
        var usuarioIds = cierres.Select(c => c.ClosedByUserId).Distinct().ToList();
        var usuarios = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => usuarioIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
        return cierres.Select(c => new DayCloseDto(c.PublicId, puntos[c.PointOfSaleId], c.OperatingDate, c.Version, c.Status, c.ClosedAt,
            usuarios.GetValueOrDefault(c.ClosedByUserId) ?? c.CreatedBy, c.ReopenedAt, c.ReopenReason, c.TotalCounted, c.ReceiptsDayClosePublicId is not null))
            .ToList();
    }
}
