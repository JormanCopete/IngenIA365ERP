using FluentValidation;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Vaults;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Sessions;

// 2026-12-04 (pedido del dueño), Caja.CorreccionDelCuadre: el cajero corrige el cuadre de su caja de Recaudo ya cerrada mientras el día del punto sigue
// abierto. Con «ElCajeroCorrige» vuelve a contar (otro arqueo, Correction): el anterior queda reemplazado (ReplacedAt) y en la contabilidad entra sólo la
// diferencia —un AjusteDeSesionRegistrado por medio con el espejo del efecto que regía y el efecto nuevo, neteados—. Con «ReaperturaConAprobacion» pide
// reabrir su caja; la aprueba o la rechaza el cajero de la caja principal abierta o un supervisor; aprobada, la caja vuelve a quedar abierta, el arqueo de
// cierre deja de regir con el reverso de su efecto y la entrega del cierre a la caja principal que no se había recibido vuelve a la caja. En los dos casos el
// faltante o el sobrante anterior se anula (Cancelled). No se corrige ni se reabre si la caja principal ya recibió el efectivo del cierre, si se llevó a la
// caja fuerte, si la diferencia ya se cobró o pasó a ingreso, si el supervisor ya ajustó la caja o si el arqueo de cierre lo hizo otra persona: queda el
// ajuste del supervisor. Con la caja única, lo que entró del punto de venta al cerrar se queda en la sesión y la caja del punto de venta sigue cerrada.
// (nuevo)

/// <summary>Lo que el cajero puede hacer con el cuadre de una caja cerrada y, si no puede, por qué. (nuevo)</summary>
public sealed record CorreccionDeLaCajaDto(
    Guid SessionPublicId,
    string CashBoxCode,
    string CollectionPointCode,
    DateOnly BusinessDate,
    CashSessionState Status,
    DateTime? ClosedAt,
    decimal TotalCounted,
    decimal TotalDifference,
    bool CanCorrect,
    bool CanRequestReopening,
    string? Blocker,
    decimal? PendingDeliveryToMainBox,
    ReopenRequestDto? LastRequest);

/// <summary>Una solicitud para reabrir una caja cerrada. <see cref="CanDecide"/>: quien consulta la puede aprobar o rechazar. (nuevo)</summary>
public sealed record ReopenRequestDto(
    Guid PublicId,
    Guid SessionPublicId,
    string CollectionPointCode,
    string CashBoxCode,
    string CashierName,
    DateOnly BusinessDate,
    string Reason,
    DateTime RequestedAt,
    CashSessionReopenRequestState Status,
    DateTime? DecidedAt,
    string? DecidedBy,
    string? DecisionReason,
    bool CanDecide,
    decimal? PendingDeliveryToMainBox);

/// <summary>Lo contado de un medio en el arqueo de cierre vigente, para abrir la corrección con lo que contó. (nuevo)</summary>
public sealed record MedioContadoDto(
    Guid PaymentMeansPublicId,
    decimal Expected,
    decimal Counted,
    decimal Difference,
    string? Reason,
    IReadOnlyList<DenominacionContadaDto> Denominations,
    IReadOnlyList<LoteContadoDto> TerminalBatches,
    IReadOnlyList<ReferenciaContadaDto> References);

/// <summary>La corrección del arqueo de una caja cerrada: la caja, si se puede y lo contado en el arqueo vigente. (nuevo)</summary>
public sealed record ArqueoACorregirDto(CashSessionDto Session, CorreccionDeLaCajaDto Correction, IReadOnlyList<MedioContadoDto> Means);

/// <summary>Las reglas comunes de la corrección y la reapertura. (nuevo)</summary>
internal static class CuadreDeLaSesion
{
    public const string MotivoDelArqueoSencillo = "Resuelta al corregir el arqueo: arqueo sencillo (Caja.ArqueoEstricto apagado).";

    /// <summary>El estado de una caja cerrada frente a la corrección y la reapertura.</summary>
    public sealed record Estado(
        CashCount? Vigente,
        CashMovement? EntregaPorRecibir,
        bool PermiteCorregir,
        bool PermiteReabrir,
        string? Bloqueo,
        string? BloqueoDeLaReapertura);

    /// <summary>El arqueo de cierre que rige: el último no sorpresivo sin reemplazar.</summary>
    public static Task<CashCount?> ArqueoVigenteAsync(IApplicationDbContext db, int sesionId, bool seguir, CancellationToken ct) =>
        (seguir ? db.ReceiptsCashCounts : db.ReceiptsCashCounts.AsNoTracking())
            .Where(c => c.CashSessionId == sesionId && c.Kind != CashCountKind.Surprise && c.ReplacedAt == null)
            .OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct);

    public static async Task<Estado> EvaluarAsync(IApplicationDbContext db, ParametrosDeCaja parametros, CashSession sesion, DateOnly hoy, bool seguir,
        CancellationToken ct)
    {
        var (corregir, reabrir) = await CorreccionDelCuadre.PermiteAsync(parametros, hoy, ct);
        var vigente = await ArqueoVigenteAsync(db, sesion.Id, seguir, ct);
        var (bloqueo, entrega) = await BloqueoAsync(db, sesion, vigente, ct);
        string? deLaReapertura = null;
        if (bloqueo is null)
        {
            var vivas = CashSession.Vivas;
            if (await db.ReceiptsCashSessions.AsNoTracking().AnyAsync(s => s.Id != sesion.Id && s.CashBoxId == sesion.CashBoxId && vivas.Contains(s.Status), ct))
                deLaReapertura = "La caja ya tiene otra sesión abierta: ciérrela antes de reabrir esta.";
            else if (await db.ReceiptsCashSessions.AsNoTracking()
                         .AnyAsync(s => s.Id != sesion.Id && s.CashierUserId == sesion.CashierUserId && vivas.Contains(s.Status), ct))
                deLaReapertura = "El cajero tiene otra caja abierta: ciérrela antes de reabrir esta.";
        }
        return new Estado(vigente, entrega, corregir, reabrir, bloqueo, deLaReapertura);
    }

    /// <summary>Lo que impide corregir o reabrir (nulo si nada) y la entrega del cierre a la caja principal que todavía no se recibe.</summary>
    private static async Task<(string? Bloqueo, CashMovement? Entrega)> BloqueoAsync(IApplicationDbContext db, CashSession sesion, CashCount? vigente,
        CancellationToken ct)
    {
        if (sesion.Status is not (CashSessionState.Closed or CashSessionState.ClosedWithDifferencePending))
            return ("La caja no está cerrada.", null);
        var dia = await db.CollectionPointDays.AsNoTracking().Where(d => d.Id == sesion.CollectionPointDayId).Select(d => d.Status).FirstAsync(ct);
        if (dia == CollectionPointDayStatus.Closed)
            return ("El día de esta caja ya se cerró: el supervisor lo reabre en «Cierre del día» o hace el ajuste en «Cajas del día».", null);
        if (vigente is null) return ("La caja no tiene arqueo de cierre.", null);
        if (vigente.CountedByUserId != sesion.CashierUserId)
            return ("El arqueo de cierre lo hizo otra persona (caja olvidada): la corrección es el ajuste del supervisor en «Cajas del día».", null);
        if (await db.CashSessionAdjustments.AsNoTracking().AnyAsync(a => a.CashSessionId == sesion.Id
                && (a.Kind == SessionAdjustmentKind.CountCorrection || a.Kind == SessionAdjustmentKind.MeansCorrection), ct))
            return ("El supervisor ya ajustó esta caja: otra corrección va con otro ajuste del supervisor.", null);

        CashMovement? entrega = null;
        if (sesion.ClosedAt is { } cerro)
        {
            var salidas = await db.CashMovements.AsNoTracking()
                .Where(m => m.CashSessionId == sesion.Id && m.MovedAt >= cerro
                            && (m.Kind == CashMovementKindR.DeliveryToBox || m.Kind == CashMovementKindR.WithdrawToVault))
                .OrderBy(m => m.Id).ToListAsync(ct);
            foreach (var salida in salidas)
            {
                if (salida.Kind == CashMovementKindR.WithdrawToVault)
                    return ("El efectivo del cierre se llevó a la caja fuerte: la corrección es el ajuste del supervisor en «Cajas del día».", null);
                var recibido = await db.CashMovements.AsNoTracking().Where(r => r.DeliveryMovementId == salida.Id).Select(r => (decimal?)r.Amount)
                    .FirstOrDefaultAsync(ct);
                if (recibido is null) entrega = salida;
                else if (recibido > 0m)
                    return ("La caja principal ya recibió el efectivo del cierre: la corrección es el ajuste del supervisor en «Cajas del día».", null);
            }
        }

        var lineas = LineasDeLaSesion(db, sesion.Id);
        if (await db.CashierReceivables.AsNoTracking().AnyAsync(r => lineas.Select(x => (int?)x).Contains(r.CashCountLineId) && r.Status != CashierReceivableState.Cancelled
                && (r.Status != CashierReceivableState.Open || r.Balance != r.Amount || r.PayrollDeductionAuthorizationAttachmentPublicId != null), ct))
            return ("El faltante de esta caja ya se cobró o tiene autorización de descuento: la corrección es el ajuste del supervisor.", null);
        if (await db.CashSurpluses.AsNoTracking().AnyAsync(s => lineas.Contains(s.CashCountLineId) && s.Status != CashSurplusState.Cancelled
                && (s.Status != CashSurplusState.Liability || s.ApprovalRequestPublicId != null), ct))
            return ("El sobrante de esta caja ya pasó a ingreso o se devolvió: la corrección es el ajuste del supervisor.", null);
        return (null, entrega);
    }

    /// <summary>Los Id de las líneas de los arqueos no sorpresivos de la sesión (también los reemplazados).</summary>
    public static IQueryable<int> LineasDeLaSesion(IApplicationDbContext db, int sesionId) =>
        from l in db.ReceiptsCashCountLines
        join c in db.ReceiptsCashCounts on l.CashCountId equals c.Id
        where c.CashSessionId == sesionId && c.Kind != CashCountKind.Surprise
        select l.Id;

    /// <summary>Anula el faltante y el sobrante vigentes de un medio (o de todos) de la sesión: ya no rigen. Sin guardar.</summary>
    public static async Task AnularFaltantesYSobrantesAsync(IApplicationDbContext db, int sesionId, int? medioId, CancellationToken ct)
    {
        var lineas = from l in db.ReceiptsCashCountLines
                     join c in db.ReceiptsCashCounts on l.CashCountId equals c.Id
                     where c.CashSessionId == sesionId && c.Kind != CashCountKind.Surprise && (medioId == null || l.PaymentMeansId == medioId)
                     select l.Id;
        foreach (var r in await db.CashierReceivables.Where(r => lineas.Select(x => (int?)x).Contains(r.CashCountLineId) && r.Status == CashierReceivableState.Open)
                     .ToListAsync(ct))
        {
            r.Status = CashierReceivableState.Cancelled;
            r.Balance = 0m;
        }
        foreach (var s in await db.CashSurpluses.Where(s => lineas.Contains(s.CashCountLineId) && s.Status == CashSurplusState.Liability).ToListAsync(ct))
            s.Status = CashSurplusState.Cancelled;
    }

    /// <summary>El <c>AjusteDeSesionRegistrado</c> con las líneas netas de un medio (la corrección o el reverso de la reapertura), si mueven algo. Sin guardar.</summary>
    public static async Task AjustarAsync(IApplicationDbContext db, NumeradorDeRecaudo numerador, EmisionDeRecaudo emision, IDateTimeService reloj,
        CashSession sesion, SessionAdjustmentKind clase, int medioId, decimal valor, string motivo, IReadOnlyList<FactLineV1> lineas, int usuario,
        CancellationToken ct)
    {
        if (lineas.Count == 0) return;
        var (_, punto) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var (tipo, prefijo) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.SessionAdjustment, punto, ct);
        var ajuste = new CashSessionAdjustment
        {
            CashSessionId = sesion.Id,
            Kind = clase,
            PaymentMeansId = medioId,
            Amount = valor,
            Reason = motivo.Length > 500 ? motivo[..500] : motivo,
            ApprovalRequestPublicId = Guid.Empty,
            ApprovedByUserId = usuario,
            AdjustedAt = reloj.UtcNow,
            RegisteredByUserId = usuario,
        };
        await numerador.NumerarAsync(ajuste, tipo.Code, prefijo, ct);
        db.CashSessionAdjustments.Add(ajuste);
        await emision.AjusteDeSesionConLineasAsync(ajuste, sesion, lineas, reloj.HoyLocal, tipo.Code, ct);
    }

    /// <summary>La sesión de la caja principal de la oficina abierta el día de esta caja, si la hay y no es esta misma.</summary>
    public static async Task<CashSession?> PrincipalAbiertaAsync(IApplicationDbContext db, CashSession sesion, CancellationToken ct)
    {
        var (oficina, _) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var boveda = await db.Vaults.AsNoTracking().FirstOrDefaultAsync(v => v.BranchId == oficina, ct);
        if (boveda is not { Mode: VaultMode.MainCashBox, MainCashBoxId: { } cajaPrincipal } || cajaPrincipal == sesion.CashBoxId) return null;
        return await DestinosDelEfectivo.SesionDeLaCajaPrincipalAsync(db, sesion, cajaPrincipal, ct);
    }

    /// <summary>El resumen de la caja cerrada para el cajero.</summary>
    public static async Task<CorreccionDeLaCajaDto> DtoAsync(IApplicationDbContext db, CashSession sesion, Estado estado, CancellationToken ct)
    {
        var caja = await (from c in db.CashBoxes.AsNoTracking()
                          join p in db.CollectionPoints.AsNoTracking() on c.CollectionPointId equals p.Id
                          join d in db.CollectionPointDays.AsNoTracking() on sesion.CollectionPointDayId equals d.Id
                          where c.Id == sesion.CashBoxId
                          select new { Caja = c.Code, Punto = p.Code, d.BusinessDate }).FirstAsync(ct);
        var totales = estado.Vigente is null
            ? null
            : await db.ReceiptsCashCountLines.AsNoTracking().Where(l => l.CashCountId == estado.Vigente.Id)
                .GroupBy(_ => 1).Select(g => new { Contado = g.Sum(l => l.Counted), Diferencia = g.Sum(l => l.Difference) }).FirstOrDefaultAsync(ct);
        var ultima = await db.CashSessionReopenRequests.AsNoTracking().Where(r => r.CashSessionId == sesion.Id).OrderByDescending(r => r.Id)
            .FirstOrDefaultAsync(ct);
        var pendiente = ultima?.Status == CashSessionReopenRequestState.Pending;
        return new CorreccionDeLaCajaDto(sesion.PublicId, caja.Caja, caja.Punto, caja.BusinessDate, sesion.Status, sesion.ClosedAt,
            totales?.Contado ?? 0m, totales?.Diferencia ?? 0m,
            estado.PermiteCorregir && estado.Bloqueo is null && !pendiente,
            estado.PermiteReabrir && estado.Bloqueo is null && estado.BloqueoDeLaReapertura is null && !pendiente,
            // Con «SoloSupervisor» no se dice por qué no: el cajero no corrige ni reabre en ningún caso.
            estado.PermiteCorregir || estado.PermiteReabrir ? estado.Bloqueo ?? (estado.PermiteReabrir ? estado.BloqueoDeLaReapertura : null) : null,
            estado.EntregaPorRecibir?.Amount,
            ultima is null ? null : await SolicitudDtoAsync(db, ultima, sesion, false, estado.EntregaPorRecibir?.Amount, ct));
    }

    public static async Task<ReopenRequestDto> SolicitudDtoAsync(IApplicationDbContext db, CashSessionReopenRequest r, CashSession sesion, bool puedeDecidir,
        decimal? entrega, CancellationToken ct)
    {
        var caja = await (from c in db.CashBoxes.AsNoTracking()
                          join p in db.CollectionPoints.AsNoTracking() on c.CollectionPointId equals p.Id
                          join d in db.CollectionPointDays.AsNoTracking() on sesion.CollectionPointDayId equals d.Id
                          where c.Id == sesion.CashBoxId
                          select new { Caja = c.Code, Punto = p.Code, d.BusinessDate }).FirstAsync(ct);
        return new ReopenRequestDto(r.PublicId, sesion.PublicId, caja.Punto, caja.Caja, await SesionesDeCaja.NombreAsync(db, sesion.CashierUserId, ct),
            caja.BusinessDate, r.Reason, r.RequestedAt, r.Status, r.DecidedAt,
            r.DecidedByUserId is { } quien ? await SesionesDeCaja.NombreAsync(db, quien, ct) : null, r.DecisionReason, puedeDecidir, entrega);
    }
}

/// <summary>
/// <c>GET /api/receipts/sessions/mine/closed</c> (<c>Receipts.Session.Close</c>): las cajas del cajero cerradas en días que siguen abiertos, con lo que puede
/// hacer con su cuadre (<c>Caja.CorreccionDelCuadre</c>). (nuevo)
/// </summary>
public sealed record ListMyClosedSessionsQuery : IRequest<Result<IReadOnlyList<CorreccionDeLaCajaDto>>>;

public sealed class ListMyClosedSessionsQueryHandler(IApplicationDbContext db, IActorActual actorActual, ParametrosDeCaja parametros, IDateTimeService reloj)
    : IRequestHandler<ListMyClosedSessionsQuery, Result<IReadOnlyList<CorreccionDeLaCajaDto>>>
{
    public async Task<Result<IReadOnlyList<CorreccionDeLaCajaDto>>> Handle(ListMyClosedSessionsQuery request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Success<IReadOnlyList<CorreccionDeLaCajaDto>>([]);
        var sesiones = await (from s in db.ReceiptsCashSessions.AsNoTracking()
                              join d in db.CollectionPointDays.AsNoTracking() on s.CollectionPointDayId equals d.Id
                              where s.CashierUserId == usuario && d.Status == CollectionPointDayStatus.Open
                                    && (s.Status == CashSessionState.Closed || s.Status == CashSessionState.ClosedWithDifferencePending)
                              orderby s.Id descending
                              select s).Take(10).ToListAsync(ct);
        var lista = new List<CorreccionDeLaCajaDto>();
        foreach (var s in sesiones)
            lista.Add(await CuadreDeLaSesion.DtoAsync(db, s, await CuadreDeLaSesion.EvaluarAsync(db, parametros, s, reloj.HoyLocal, seguir: false, ct), ct));
        return Result.Success<IReadOnlyList<CorreccionDeLaCajaDto>>(lista);
    }
}

/// <summary>
/// <c>GET /api/receipts/sessions/{id}/count-correction</c> (<c>Receipts.Session.Close</c>): la caja cerrada del cajero con lo contado en su arqueo vigente,
/// para abrir la corrección con lo que contó. (nuevo)
/// </summary>
public sealed record GetCountCorrectionQuery(Guid SessionPublicId) : IRequest<Result<ArqueoACorregirDto>>;

public sealed class GetCountCorrectionQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, IActorActual actorActual, ParametrosDeCaja parametros,
    SegregacionDeRecaudo segregacion, IDateTimeService reloj) : IRequestHandler<GetCountCorrectionQuery, Result<ArqueoACorregirDto>>
{
    public async Task<Result<ArqueoACorregirDto>> Handle(GetCountCorrectionQuery request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<ArqueoACorregirDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null || !await segregacion.MismaPersonaAsync(usuario, sesion.CashierUserId, ct))
            return Result.Failure<ArqueoACorregirDto>(ErroresDeRecaudo.NoEncontrado("Su caja"));
        var estado = await CuadreDeLaSesion.EvaluarAsync(db, parametros, sesion, reloj.HoyLocal, seguir: false, ct);
        var medios = new List<MedioContadoDto>();
        if (estado.Vigente is { } vigente)
        {
            var lineas = await (from l in db.ReceiptsCashCountLines.AsNoTracking()
                                join m in db.PaymentMeans.AsNoTracking().IgnoreQueryFilters() on l.PaymentMeansId equals m.Id
                                where l.CashCountId == vigente.Id
                                orderby l.Id
                                select new { l.Id, m.PublicId, l.Expected, l.Counted, l.Difference, l.Reason }).ToListAsync(ct);
            var ids = lineas.Select(l => l.Id).ToList();
            var billetes = await (from d in db.ReceiptsCashCountDenominations.AsNoTracking()
                                  join c in db.CashDenominations.AsNoTracking().IgnoreQueryFilters() on d.CashDenominationId equals c.Id
                                  where ids.Contains(d.CashCountLineId)
                                  select new { d.CashCountLineId, c.PublicId, d.Quantity }).ToListAsync(ct);
            var lotes = await (from b in db.ReceiptsCashCountTerminalBatches.AsNoTracking()
                               join t in db.CardTerminals.AsNoTracking().IgnoreQueryFilters() on b.CardTerminalId equals t.Id
                               where ids.Contains(b.CashCountLineId)
                               select new { b.CashCountLineId, t.PublicId, b.BatchNumber, b.Amount }).ToListAsync(ct);
            var referencias = await db.CashCountReferences.AsNoTracking().Where(r => ids.Contains(r.CashCountLineId)).ToListAsync(ct);
            medios.AddRange(lineas.Select(l => new MedioContadoDto(l.PublicId, l.Expected, l.Counted, l.Difference, l.Reason,
                billetes.Where(b => b.CashCountLineId == l.Id).Select(b => new DenominacionContadaDto(b.PublicId, b.Quantity)).ToList(),
                lotes.Where(b => b.CashCountLineId == l.Id).Select(b => new LoteContadoDto(b.PublicId, b.BatchNumber, b.Amount)).ToList(),
                referencias.Where(r => r.CashCountLineId == l.Id).Select(r => new ReferenciaContadaDto(r.Reference, r.Amount, r.Confirmed)).ToList())));
        }
        return Result.Success(new ArqueoACorregirDto(await SesionesDeCaja.DtoAsync(db, sesion, ct), await CuadreDeLaSesion.DtoAsync(db, sesion, estado, ct),
            medios));
    }
}

/// <summary>
/// <c>POST /api/receipts/sessions/{id}/count-correction</c> (<c>Receipts.Session.Close</c>, <c>Caja.CorreccionDelCuadre</c> = <c>ElCajeroCorrige</c> o
/// <c>Ambas</c>): el cajero vuelve a contar su caja cerrada con un motivo y sin aprobación. El arqueo anterior queda reemplazado; los medios que cambiaron
/// anulan su faltante o sobrante y dejan un <c>AjusteDeSesionRegistrado</c> con sólo la diferencia; los que no, conservan su aprobación. La diferencia nueva
/// se resuelve como al cerrar (arqueo sencillo o, con el estricto, por aprobar). Si el efectivo del cierre estaba por recibir en la caja principal, esa entrega
/// vuelve y sale otra con lo contado. (nuevo)
/// </summary>
public sealed record CorrectClosingCountCommand(Guid SessionPublicId, IReadOnlyList<ConteoDeMedioDto> Means, string Reason)
    : IRequest<Result<CashCountDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class CorrectClosingCountCommandValidator : AbstractValidator<CorrectClosingCountCommand>
{
    public CorrectClosingCountCommandValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.Means).NotNull();
        RuleForEach(x => x.Means).ChildRules(m => m.RuleFor(c => c.Reason).MaximumLength(500));
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Escriba por qué corrige el arqueo.").MaximumLength(500);
    }
}

public sealed class CorrectClosingCountCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    ArqueosDeSesion arqueos,
    IAlertas alertas,
    ParametrosDeCaja parametros,
    SegregacionDeRecaudo segregacion,
    NumeradorDeRecaudo numerador,
    EmisionDeRecaudo emision) : IRequestHandler<CorrectClosingCountCommand, Result<CashCountDto>>
{
    public async Task<Result<CashCountDto>> Handle(CorrectClosingCountCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<CashCountDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var hoy = reloj.HoyLocal;
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: true, ct);
        if (sesion is null) return Result.Failure<CashCountDto>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        if (!await segregacion.MismaPersonaAsync(usuario, sesion.CashierUserId, ct))
            return Falla("Sólo el cajero de la caja corrige su arqueo; el supervisor la corrige con el ajuste en «Cajas del día».");
        var estado = await CuadreDeLaSesion.EvaluarAsync(db, parametros, sesion, hoy, seguir: true, ct);
        if (!estado.PermiteCorregir)
            return Falla("La cooperativa no permite que el cajero corrija su arqueo (Caja.CorreccionDelCuadre): pídale el ajuste al supervisor.");
        if (estado.Bloqueo is { } bloqueo) return Falla(bloqueo);
        if (await db.CashSessionReopenRequests.AsNoTracking().AnyAsync(r => r.CashSessionId == sesion.Id && r.Status == CashSessionReopenRequestState.Pending, ct))
            return Falla("Pidió reabrir esta caja: retire la solicitud antes de corregir el arqueo.");
        var anterior = estado.Vigente!;

        // El efectivo del cierre que la caja principal todavía no recibe vuelve, y sale otra entrega con lo contado ahora.
        SalidaDelEfectivoAlCerrar.Plan? reentrega = null;
        if (estado.EntregaPorRecibir is not null)
        {
            var plan = await SalidaDelEfectivoAlCerrar.PrepararAsync(db, parametros, segregacion, sesion,
                new SalidaDelEfectivoDto(DestinoDelEfectivoAlCerrar.MainCashBox), request.Means, usuario, hoy, ct);
            if (plan.IsFailure) return Result.Failure<CashCountDto>(plan.Error);
            reentrega = plan.Value;
        }
        var principalId = estado.EntregaPorRecibir?.CounterpartSessionId;

        // Cerrojos: setup → día (compartido) → sesiones por Id.
        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId], exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones,
            new[] { sesion.Id, principalId ?? sesion.Id }.Distinct().OrderBy(i => i).Select(i => (long)i).ToList(), ct: ct);

        if (estado.EntregaPorRecibir is { } entrega)
        {
            var destino = await db.ReceiptsCashSessions.FirstAsync(s => s.Id == entrega.CounterpartSessionId, ct);
            var devuelta = await EntregasEntreCajas.RecibirAsync(db, cerrojo, numerador, emision, reloj, entrega, sesion, destino, [], 0m,
                "Entrega devuelta: el cajero corrigió el arqueo de cierre", usuario, ct);
            if (devuelta.IsFailure) return Result.Failure<CashCountDto>(devuelta.Error);
        }

        var lineasAnteriores = await db.ReceiptsCashCountLines.AsNoTracking().Where(l => l.CashCountId == anterior.Id).ToListAsync(ct);
        var registrado = await arqueos.RegistrarAsync(sesion, CashCountKind.Correction, request.Means, usuario, null, null, reloj.UtcNow, ct);
        if (registrado.IsFailure) return Result.Failure<CashCountDto>(registrado.Error);
        var cambiaron = registrado.Value.Lineas
            .Where(l => lineasAnteriores.FirstOrDefault(a => a.PaymentMeansId == l.PaymentMeansId) is not { } a || a.Counted != l.Counted)
            .ToList();
        if (cambiaron.Count == 0) return Result.Failure<CashCountDto>(ErroresDeRecaudo.ArqueoSinCambios());

        var motivo = "Corrección del arqueo por el cajero: " + request.Reason.Trim();
        foreach (var linea in registrado.Value.Lineas)
        {
            var previa = lineasAnteriores.FirstOrDefault(a => a.PaymentMeansId == linea.PaymentMeansId);
            if (!cambiaron.Contains(linea))
            {
                // Sin cambio: conserva la aprobación de la línea anterior; su faltante o sobrante sigue rigiendo.
                if (previa?.ApprovedAt is not null && linea.Difference != 0m && !linea.WithinTolerance)
                {
                    linea.ApprovedByUserId = previa.ApprovedByUserId;
                    linea.ApprovedAt = previa.ApprovedAt;
                    linea.ApprovalReason = previa.ApprovalReason;
                    linea.ApprovalRequestPublicId = previa.ApprovalRequestPublicId;
                }
                continue;
            }
            var efectoAnterior = await emision.EfectoDeLasDiferenciasAsync(sesion, linea.PaymentMeansId, ct);
            await CuadreDeLaSesion.AnularFaltantesYSobrantesAsync(db, sesion.Id, linea.PaymentMeansId, ct);
            IReadOnlyList<FactLineV1> efectoNuevo = [];
            if (linea.Difference != 0m && (linea.WithinTolerance || !registrado.Value.Estricto))
            {
                if (!linea.WithinTolerance)
                {
                    linea.ApprovedByUserId = usuario;
                    linea.ApprovedAt = reloj.UtcNow;
                    linea.ApprovalReason = CuadreDeLaSesion.MotivoDelArqueoSencillo;
                }
                efectoNuevo = await arqueos.EfectoSinEmitirAsync(linea, sesion, hoy, ct);
            }
            var lineas = EmisionDeRecaudo.Netear(EmisionDeRecaudo.Espejo(efectoAnterior).Concat(efectoNuevo));
            await CuadreDeLaSesion.AjustarAsync(db, numerador, emision, reloj, sesion, SessionAdjustmentKind.CashierCountCorrection, linea.PaymentMeansId,
                linea.Difference - (previa?.Difference ?? 0m), motivo, lineas, usuario, ct);
        }

        anterior.ReplacedAt = reloj.UtcNow;
        var pendiente = registrado.Value.Lineas.Any(l => l.PorAprobar);
        sesion.Status = pendiente ? CashSessionState.ClosedWithDifferencePending : CashSessionState.Closed;
        await db.SaveChangesAsync(ct);
        await SesionesDeCaja.ProyectarAsync(db, sesion, ct);
        await db.SaveChangesAsync(ct);
        if (pendiente)
            await CierreDeSesion.AlertarDiferenciaPorAprobarAsync(db, alertas, sesion,
                registrado.Value.Lineas.Where(l => l.PorAprobar).Sum(l => Math.Abs(l.Difference)), ct);
        else await alertas.AtenderPorProcesoAsync(CierreDeSesion.ClaveDeLaAlerta(sesion), "El cajero corrigió el arqueo.", ct);

        if (reentrega is not null)
        {
            var salio = await SalidaDelEfectivoAlCerrar.RegistrarAsync(db, numerador, emision, reloj, sesion, reentrega, usuario, ct);
            if (salio.IsFailure) return Result.Failure<CashCountDto>(salio.Error);
        }
        return Result.Success(await SesionesDeCaja.ArqueoDtoAsync(db, registrado.Value.Arqueo, sesion.Status, ct));
    }

    private static Result<CashCountDto> Falla(string motivo) => Result.Failure<CashCountDto>(ErroresDeRecaudo.CorreccionNoPermitida(motivo));
}

/// <summary>
/// <c>POST /api/receipts/sessions/{id}/reopen-requests</c> (<c>Receipts.Session.Close</c>, <c>Caja.CorreccionDelCuadre</c> = <c>ReaperturaConAprobacion</c>
/// o <c>Ambas</c>): el cajero pide reabrir su caja cerrada con un motivo. Una pendiente por sesión. (nuevo)
/// </summary>
public sealed record RequestSessionReopeningCommand(Guid SessionPublicId, string Reason)
    : IRequest<Result<ReopenRequestDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class RequestSessionReopeningCommandValidator : AbstractValidator<RequestSessionReopeningCommand>
{
    public RequestSessionReopeningCommandValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Escriba por qué necesita reabrir la caja.").MaximumLength(500);
    }
}

public sealed class RequestSessionReopeningCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ParametrosDeCaja parametros,
    SegregacionDeRecaudo segregacion) : IRequestHandler<RequestSessionReopeningCommand, Result<ReopenRequestDto>>
{
    public async Task<Result<ReopenRequestDto>> Handle(RequestSessionReopeningCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<ReopenRequestDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure<ReopenRequestDto>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        if (!await segregacion.MismaPersonaAsync(usuario, sesion.CashierUserId, ct))
            return Falla("Sólo el cajero de la caja pide reabrirla.");
        var estado = await CuadreDeLaSesion.EvaluarAsync(db, parametros, sesion, reloj.HoyLocal, seguir: false, ct);
        if (!estado.PermiteReabrir)
            return Falla("La cooperativa no permite reabrir cajas (Caja.CorreccionDelCuadre): pídale el ajuste al supervisor.");
        if ((estado.Bloqueo ?? estado.BloqueoDeLaReapertura) is { } bloqueo) return Falla(bloqueo);
        if (await db.CashSessionReopenRequests.AsNoTracking().AnyAsync(r => r.CashSessionId == sesion.Id && r.Status == CashSessionReopenRequestState.Pending, ct))
            return Result.Failure<ReopenRequestDto>(ErroresDeRecaudo.ReaperturaYaPedida());

        var solicitud = new CashSessionReopenRequest
        {
            CashSessionId = sesion.Id,
            Reason = request.Reason.Trim(),
            RequestedByUserId = usuario,
            RequestedAt = reloj.UtcNow,
        };
        db.CashSessionReopenRequests.Add(solicitud);
        await db.SaveChangesAsync(ct);
        return Result.Success(await CuadreDeLaSesion.SolicitudDtoAsync(db, solicitud, sesion, false, estado.EntregaPorRecibir?.Amount, ct));
    }

    private static Result<ReopenRequestDto> Falla(string motivo) => Result.Failure<ReopenRequestDto>(ErroresDeRecaudo.ReaperturaNoPermitida(motivo));
}

/// <summary><c>POST /api/receipts/sessions/reopen-requests/{id}/withdraw</c> (<c>Receipts.Session.Close</c>): quien pidió reabrir retira su solicitud. (nuevo)</summary>
public sealed record WithdrawReopenRequestCommand(Guid RequestPublicId) : IRequest<Result>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class WithdrawReopenRequestCommandHandler(IApplicationDbContext db, IActorActual actorActual, IDateTimeService reloj,
    SegregacionDeRecaudo segregacion) : IRequestHandler<WithdrawReopenRequestCommand, Result>
{
    public async Task<Result> Handle(WithdrawReopenRequestCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var solicitud = await db.CashSessionReopenRequests.FirstOrDefaultAsync(r => r.PublicId == request.RequestPublicId, ct);
        if (solicitud is null || !await segregacion.MismaPersonaAsync(usuario, solicitud.RequestedByUserId, ct))
            return Result.Failure(ErroresDeRecaudo.NoEncontrado("Su solicitud"));
        if (solicitud.Status != CashSessionReopenRequestState.Pending) return Result.Failure(ErroresDeRecaudo.ReaperturaNoPendiente());
        solicitud.Status = CashSessionReopenRequestState.Withdrawn;
        solicitud.DecidedByUserId = usuario;
        solicitud.DecidedAt = reloj.UtcNow;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>
/// <c>GET /api/receipts/sessions/reopen-requests</c>: las solicitudes pendientes que quien consulta puede decidir —el cajero de la caja principal abierta, las
/// de su oficina; un supervisor (<c>Receipts.Session.Adjust</c>), las de su alcance—. (nuevo)
/// </summary>
public sealed record ListReopenRequestsQuery : IRequest<Result<IReadOnlyList<ReopenRequestDto>>>;

public sealed class ListReopenRequestsQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, IActorActual actorActual, IPermissionChecker permisos,
    SegregacionDeRecaudo segregacion) : IRequestHandler<ListReopenRequestsQuery, Result<IReadOnlyList<ReopenRequestDto>>>
{
    public async Task<Result<IReadOnlyList<ReopenRequestDto>>> Handle(ListReopenRequestsQuery request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Success<IReadOnlyList<ReopenRequestDto>>([]);
        var pendientes = await (from r in db.CashSessionReopenRequests.AsNoTracking()
                                join s in db.ReceiptsCashSessions.AsNoTracking() on r.CashSessionId equals s.Id
                                where r.Status == CashSessionReopenRequestState.Pending
                                orderby r.Id
                                select new { r, s }).Take(100).ToListAsync(ct);
        var lista = new List<ReopenRequestDto>();
        foreach (var p in pendientes)
        {
            var decide = await QuienDecide.PuedeAsync(db, alcance, permisos, segregacion, p.s, p.r, usuario, ct);
            if (decide.IsFailure) continue;
            var entrega = await (from m in db.CashMovements.AsNoTracking()
                                 where m.CashSessionId == p.s.Id && m.Kind == CashMovementKindR.DeliveryToBox && p.s.ClosedAt != null && m.MovedAt >= p.s.ClosedAt
                                       && !db.CashMovements.Any(x => x.DeliveryMovementId == m.Id)
                                 select (decimal?)m.Amount).FirstOrDefaultAsync(ct);
            lista.Add(await CuadreDeLaSesion.SolicitudDtoAsync(db, p.r, p.s, true, entrega, ct));
        }
        return Result.Success<IReadOnlyList<ReopenRequestDto>>(lista);
    }
}

/// <summary>Quién decide una solicitud de reapertura. (nuevo)</summary>
internal static class QuienDecide
{
    /// <summary>El permiso del supervisor que la decide (el del ajuste de la sesión).</summary>
    public const string PermisoDelSupervisor = "Receipts.Session.Adjust";

    /// <summary>
    /// El cajero de la caja principal abierta de la oficina, o un supervisor que ve la caja; nunca quien la pidió ni el cajero de la caja (salvo
    /// <c>Caja.UnaPersonaHaceTodo</c>).
    /// </summary>
    public static async Task<Result> PuedeAsync(IApplicationDbContext db, IAlcanceDeRecaudo alcance, IPermissionChecker permisos,
        SegregacionDeRecaudo segregacion, CashSession sesion, CashSessionReopenRequest solicitud, int usuario, CancellationToken ct)
    {
        var principal = await CuadreDeLaSesion.PrincipalAbiertaAsync(db, sesion, ct);
        var esLaPrincipal = principal is not null && await segregacion.MismaPersonaAsync(usuario, principal.CashierUserId, ct);
        var esSupervisor = !esLaPrincipal && await permisos.HasPermissionAsync(PermisoDelSupervisor, ct)
                                          && await SesionesDeCaja.VisibleAsync(db, alcance, sesion.PublicId, seguir: false, ct) is not null;
        if (!esLaPrincipal && !esSupervisor)
            return Result.Failure(ErroresDeRecaudo.NoDecideLaReapertura(principal is null
                ? "La caja principal no está abierta: la solicitud la decide un supervisor en «Cajas del día»."
                : "La solicitud la decide el cajero de la caja principal o un supervisor."));
        if ((await segregacion.EvaluarAsync(usuario, [solicitud.RequestedByUserId, sesion.CashierUserId], ct)).Impide)
            return Result.Failure(ErroresDeRecaudo.NoDecideLaReapertura("Usted pidió reabrir esta caja: la decide otra persona."));
        return Result.Success();
    }
}

/// <summary>
/// <c>POST /api/receipts/sessions/reopen-requests/{id}/decide</c> (<c>Receipts.Session.Move</c> o <c>Receipts.Session.Adjust</c>): el cajero de la caja
/// principal abierta o un supervisor aprueba o rechaza, con motivo, la solicitud de reabrir una caja. Aprobada (si la caja todavía se puede reabrir): la
/// entrega del cierre por recibir vuelve, el efecto del arqueo de cierre se reversa medio por medio (<c>ReopeningReversal</c>) y el faltante o sobrante se
/// anula, el arqueo queda reemplazado y la sesión vuelve a <c>Open</c> sin hora de cierre. (nuevo)
/// </summary>
public sealed record DecideReopenRequestCommand(Guid RequestPublicId, bool Approve, string Reason)
    : IRequest<Result<ReopenRequestDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class DecideReopenRequestCommandValidator : AbstractValidator<DecideReopenRequestCommand>
{
    public DecideReopenRequestCommandValidator()
    {
        RuleFor(x => x.RequestPublicId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Escriba el motivo de su decisión.").MaximumLength(500);
    }
}

public sealed class DecideReopenRequestCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    IAlertas alertas,
    ParametrosDeCaja parametros,
    SegregacionDeRecaudo segregacion,
    IPermissionChecker permisos,
    NumeradorDeRecaudo numerador,
    EmisionDeRecaudo emision) : IRequestHandler<DecideReopenRequestCommand, Result<ReopenRequestDto>>
{
    public async Task<Result<ReopenRequestDto>> Handle(DecideReopenRequestCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<ReopenRequestDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var solicitud = await db.CashSessionReopenRequests.FirstOrDefaultAsync(r => r.PublicId == request.RequestPublicId, ct);
        if (solicitud is null) return Result.Failure<ReopenRequestDto>(ErroresDeRecaudo.NoEncontrado("La solicitud de reapertura"));
        if (solicitud.Status != CashSessionReopenRequestState.Pending) return Result.Failure<ReopenRequestDto>(ErroresDeRecaudo.ReaperturaNoPendiente());
        var sesion = await db.ReceiptsCashSessions.FirstAsync(s => s.Id == solicitud.CashSessionId, ct);
        var decide = await QuienDecide.PuedeAsync(db, alcance, permisos, segregacion, sesion, solicitud, usuario, ct);
        if (decide.IsFailure) return Result.Failure<ReopenRequestDto>(decide.Error);

        decimal? entregaDevuelta = null;
        if (request.Approve)
        {
            var estado = await CuadreDeLaSesion.EvaluarAsync(db, parametros, sesion, reloj.HoyLocal, seguir: true, ct);
            if (!estado.PermiteReabrir)
                return Falla("La cooperativa ya no permite reabrir cajas (Caja.CorreccionDelCuadre): rechace la solicitud y use el ajuste del supervisor.");
            if ((estado.Bloqueo ?? estado.BloqueoDeLaReapertura) is { } bloqueo) return Falla(bloqueo + " Rechace la solicitud.");

            // Cerrojos: setup → día (compartido) → sesiones por Id.
            var principalId = estado.EntregaPorRecibir?.CounterpartSessionId;
            await cerrojo.TomarSetupAsync(ct: ct);
            await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId], exclusivo: false, ct);
            await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones,
                new[] { sesion.Id, principalId ?? sesion.Id }.Distinct().OrderBy(i => i).Select(i => (long)i).ToList(), ct: ct);

            if (estado.EntregaPorRecibir is { } entrega)
            {
                var destino = await db.ReceiptsCashSessions.FirstAsync(s => s.Id == entrega.CounterpartSessionId, ct);
                var devuelta = await EntregasEntreCajas.RecibirAsync(db, cerrojo, numerador, emision, reloj, entrega, sesion, destino, [], 0m,
                    "Entrega devuelta: la caja se reabrió", usuario, ct);
                if (devuelta.IsFailure) return Result.Failure<ReopenRequestDto>(devuelta.Error);
                entregaDevuelta = entrega.Amount;
            }

            // El efecto contable del arqueo de cierre (con sus correcciones) se reversa medio por medio.
            var medios = await (from l in db.ReceiptsCashCountLines.AsNoTracking()
                                join c in db.ReceiptsCashCounts.AsNoTracking() on l.CashCountId equals c.Id
                                where c.CashSessionId == sesion.Id && c.Kind != CashCountKind.Surprise
                                select l.PaymentMeansId).Distinct().ToListAsync(ct);
            var vigentes = await db.ReceiptsCashCountLines.AsNoTracking().Where(l => l.CashCountId == estado.Vigente!.Id).ToListAsync(ct);
            var motivo = "Reapertura de la caja: " + solicitud.Reason;
            foreach (var medio in medios.OrderBy(m => m))
            {
                var efecto = await emision.EfectoDeLasDiferenciasAsync(sesion, medio, ct);
                await CuadreDeLaSesion.AjustarAsync(db, numerador, emision, reloj, sesion, SessionAdjustmentKind.ReopeningReversal, medio,
                    -(vigentes.FirstOrDefault(l => l.PaymentMeansId == medio)?.Difference ?? 0m), motivo, EmisionDeRecaudo.Netear(EmisionDeRecaudo.Espejo(efecto)),
                    usuario, ct);
            }
            await CuadreDeLaSesion.AnularFaltantesYSobrantesAsync(db, sesion.Id, null, ct);

            estado.Vigente!.ReplacedAt = reloj.UtcNow;
            sesion.Status = CashSessionState.Open;
            sesion.ClosedAt = null;
            sesion.ClosedByUserId = null;
            solicitud.Status = CashSessionReopenRequestState.Approved;
        }
        else solicitud.Status = CashSessionReopenRequestState.Rejected;
        solicitud.DecidedByUserId = usuario;
        solicitud.DecidedAt = reloj.UtcNow;
        solicitud.DecisionReason = request.Reason.Trim();
        await db.SaveChangesAsync(ct);
        if (request.Approve)
        {
            await SesionesDeCaja.ProyectarAsync(db, sesion, ct);
            await db.SaveChangesAsync(ct);
            await alertas.AtenderPorProcesoAsync(CierreDeSesion.ClaveDeLaAlerta(sesion), "La caja se reabrió.", ct);
        }
        return Result.Success(await CuadreDeLaSesion.SolicitudDtoAsync(db, solicitud, sesion, false, entregaDevuelta, ct));
    }

    private static Result<ReopenRequestDto> Falla(string motivo) => Result.Failure<ReopenRequestDto>(ErroresDeRecaudo.ReaperturaNoPermitida(motivo));
}
