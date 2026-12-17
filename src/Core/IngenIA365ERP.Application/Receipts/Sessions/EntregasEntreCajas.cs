using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Sessions;

// 2026-12-01 (pedido del dueño), Caja.EntregaConConfirmacion: la entrega de efectivo a la caja principal (o a otra caja de la oficina) la confirma quien
// recibe. La entrega (DeliveryToBox) sale de inmediato de lo esperado de quien entrega; su recepción (DeliveryReceived, en la sesión que recibe) entra por lo
// que el cajero que recibe contó, y la diferencia vuelve a lo esperado de quien entregó, que la ve en su arqueo como faltante o sobrante. Una recepción en
// cero es una entrega devuelta: la devuelve quien recibe o la retira quien entregó mientras nadie la ha recibido. Ninguna de las dos cajas cierra con
// entregas por recibir. Sólo la recepción emite hecho contable (Caja ← Caja, por lo recibido). (nuevo)

/// <summary>
/// Una entrega por recibir, vista desde una de sus dos sesiones. <see cref="Incoming"/>: esta sesión la recibe. <see cref="FromClosing"/> (2026-12-03): es
/// el efectivo con que otra caja cerró (no se devuelve y su diferencia queda a cargo de quien la entregó). <see cref="ToVault"/>: un retiro del punto de
/// venta para la caja fuerte, que al recibirlo pasa a ella. (nuevo)
/// </summary>
public sealed record EntregaPorRecibirDto(Guid PublicId, string Number, bool Incoming, string? Counterpart, decimal Amount,
    IReadOnlyList<DenominacionDeEntregaDto> Denominations, string Reason, DateTime MovedAt, bool FromPointOfSale = false, bool FromClosing = false,
    bool ToVault = false);

/// <summary>Una denominación de lo entregado. (nuevo)</summary>
public sealed record DenominacionDeEntregaDto(Guid DenominationPublicId, decimal Value, int Quantity, decimal Amount);

/// <summary><c>GET /api/receipts/sessions/{id}/pending-deliveries</c>: lo que esta sesión tiene por recibir y lo que entregó y nadie ha recibido. (nuevo)</summary>
public sealed record ListPendingDeliveriesQuery(Guid SessionPublicId) : IRequest<Result<IReadOnlyList<EntregaPorRecibirDto>>>;

public sealed class ListPendingDeliveriesQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, ISender sender, ParametrosDeCaja parametros)
    : IRequestHandler<ListPendingDeliveriesQuery, Result<IReadOnlyList<EntregaPorRecibirDto>>>
{
    public async Task<Result<IReadOnlyList<EntregaPorRecibirDto>>> Handle(ListPendingDeliveriesQuery request, CancellationToken ct)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure<IReadOnlyList<EntregaPorRecibirDto>>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var entreCajas = await EntregasEntreCajas.PendientesAsync(db, sesion.Id, ct);
        // 2026-12-01: y los retiros de las cajas del punto de venta que recibe la caja principal (Caja.PuntoDeVentaEntregaALaCajaPrincipal).
        // 2026-12-17: también la caja principal olvidada, que tiene que recibirlos para cerrar.
        var delPunto = sesion.Status is CashSessionState.Open or CashSessionState.ForgottenOpen
            ? (await EntregasDelPuntoDeVenta.PendientesAsync(db, sender, parametros, sesion, null, ct)).Select(EntregasDelPuntoDeVenta.Dto)
            : [];
        return Result.Success<IReadOnlyList<EntregaPorRecibirDto>>([.. entreCajas, .. delPunto]);
    }
}

/// <summary>
/// <c>POST /api/receipts/sessions/{id}/deliveries/{deliveryId}/receive</c> (<c>Receipts.Session.Move</c>): la caja que recibe cuenta la entrega por
/// denominaciones y la confirma. Si cuenta distinto de lo entregado, exige el motivo y la diferencia vuelve al arqueo de quien entregó. (nuevo)
/// </summary>
public sealed record ReceiveCashDeliveryCommand(
    Guid SessionPublicId,
    Guid DeliveryPublicId,
    IReadOnlyList<DenominacionContadaDto> Denominations,
    string? Reason = null,
    decimal? Total = null) : IRequest<Result<CashMovementDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class ReceiveCashDeliveryCommandValidator : AbstractValidator<ReceiveCashDeliveryCommand>
{
    public ReceiveCashDeliveryCommandValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.DeliveryPublicId).NotEmpty();
        // 2026-12-03 (pedido del dueño): o billete por billete o un solo valor (Total), según Caja.FormaDeConteoDelEfectivo.
        RuleFor(x => x.Denominations).Must((x, d) => d.Count > 0 || x.Total is > 0m).WithMessage("Cuente lo que recibe.");
        RuleFor(x => x.Total).GreaterThan(0m).When(x => x.Total is not null).WithMessage("El valor tiene que ser mayor que cero.");
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class ReceiveCashDeliveryCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    NumeradorDeRecaudo numerador,
    SegregacionDeRecaudo segregacion,
    EmisionDeRecaudo emision,
    ISender sender,
    ParametrosDeCaja parametros) : IRequestHandler<ReceiveCashDeliveryCommand, Result<CashMovementDto>>
{
    public async Task<Result<CashMovementDto>> Handle(ReceiveCashDeliveryCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<CashMovementDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: true, ct);
        if (sesion is null) return Result.Failure<CashMovementDto>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var operable = SesionesDeCaja.Operable(sesion);
        var entrega = await db.CashMovements.AsNoTracking()
            .FirstOrDefaultAsync(m => m.PublicId == request.DeliveryPublicId && m.Kind == CashMovementKindR.DeliveryToBox && m.CounterpartSessionId == sesion.Id, ct);
        // 2026-12-01: si no es de otra caja de Recaudo, puede ser un retiro de una caja del punto de venta (Caja.PuntoDeVentaEntregaALaCajaPrincipal).
        if (entrega is null)
        {
            // 2026-12-17: el retiro del punto de venta no se devuelve, así que también lo recibe la caja principal olvidada (si no, no cerraría).
            if (operable.IsFailure && sesion.Status != CashSessionState.ForgottenOpen) return Result.Failure<CashMovementDto>(operable.Error);
            return await EntregasDelPuntoDeVenta.RecibirAsync(db, sender, parametros, cerrojo, numerador, segregacion, emision, reloj, sesion,
                request.DeliveryPublicId, request.Denominations, request.Reason, usuario, ct, request.Total);
        }
        var origen = await db.ReceiptsCashSessions.FirstAsync(s => s.Id == entrega.CashSessionId, ct);
        // 2026-12-03: la entrega con que otra caja cerró no se devuelve, así que también la recibe la caja principal que quedó olvidada (si no, no cerraría).
        var deCierre = SalidaDelEfectivoAlCerrar.EsEntregaDeCierre(entrega, origen);
        if (operable.IsFailure && !(deCierre && sesion.Status == CashSessionState.ForgottenOpen))
            return Result.Failure<CashMovementDto>(operable.Error);
        // Quien entregó no confirma su propia entrega.
        if (await segregacion.ImpideAsync(usuario, origen.CashierUserId, ct))
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido("La entrega la confirma quien la recibe, no quien la entregó."));

        var denominaciones = await SesionesDeCaja.DenominacionesAsync(db, request.Denominations, ct);
        if (denominaciones.IsFailure) return Result.Failure<CashMovementDto>(denominaciones.Error);
        var valor = denominaciones.Value.Sum(d => d.Valor);
        if (denominaciones.Value.Count == 0 && request.Total is > 0m)
        {
            if (await FormaDeConteoDelEfectivo.ExigeDenominacionesAsync(parametros, reloj.HoyLocal, ct))
                return Result.Failure<CashMovementDto>(ErroresDeRecaudo.ConteoPorDenominaciones());
            valor = request.Total.Value;
        }
        if (valor <= 0m)
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido("Cuente lo que recibe. Si no la recibe, devuélvala."));
        if (valor != entrega.Amount && string.IsNullOrWhiteSpace(request.Reason))
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido(deCierre
                ? $"Contó {valor:N0} y le entregaron {entrega.Amount:N0}: escriba el motivo de la diferencia, que queda a cargo de quien entregó (su caja ya cerró)."
                : $"Contó {valor:N0} y le entregaron {entrega.Amount:N0}: escriba el motivo de la diferencia, que vuelve al arqueo de quien entregó."));

        return await EntregasEntreCajas.RecibirAsync(db, cerrojo, numerador, emision, reloj, entrega, origen, sesion, denominaciones.Value, valor,
            string.IsNullOrWhiteSpace(request.Reason) ? "Entrega recibida" : request.Reason.Trim(), usuario, ct,
            deCierre ? await FaltanteDelArqueoSencillo.AlCajeroAsync(parametros, reloj.HoyLocal, ct) : null);
    }
}

/// <summary>
/// <c>POST /api/receipts/sessions/deliveries/{deliveryId}/return</c> (<c>Receipts.Session.Move</c>): la entrega por recibir vuelve entera a quien la entregó
/// —la devuelve quien la recibe o la retira quien la entregó—. Queda una recepción en cero con el motivo. (nuevo)
/// </summary>
public sealed record ReturnCashDeliveryCommand(Guid DeliveryPublicId, string Reason) : IRequest<Result<CashMovementDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class ReturnCashDeliveryCommandValidator : AbstractValidator<ReturnCashDeliveryCommand>
{
    public ReturnCashDeliveryCommandValidator()
    {
        RuleFor(x => x.DeliveryPublicId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Escriba por qué se devuelve la entrega.").MaximumLength(500);
    }
}

public sealed class ReturnCashDeliveryCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    NumeradorDeRecaudo numerador,
    EmisionDeRecaudo emision) : IRequestHandler<ReturnCashDeliveryCommand, Result<CashMovementDto>>
{
    public async Task<Result<CashMovementDto>> Handle(ReturnCashDeliveryCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<CashMovementDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var entrega = await db.CashMovements.AsNoTracking()
            .FirstOrDefaultAsync(m => m.PublicId == request.DeliveryPublicId && m.Kind == CashMovementKindR.DeliveryToBox, ct);
        // Lo retirado de una caja del punto de venta no vuelve: su sesión ya cerró con su arqueo.
        if (entrega?.CounterpartSessionId is not { } destinoId)
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.NoEncontrado("La entrega entre cajas de Recaudo (lo del punto de venta no se devuelve: recíbalo con lo que cuente)"));
        var origen = await db.ReceiptsCashSessions.FirstAsync(s => s.Id == entrega.CashSessionId, ct);
        var destino = await db.ReceiptsCashSessions.FirstAsync(s => s.Id == destinoId, ct);
        // 2026-12-03: la entrega con que una caja cerró no vuelve: su caja ya cerró con su arqueo.
        if (SalidaDelEfectivoAlCerrar.EsEntregaDeCierre(entrega, origen))
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido(
                "La entrega con que una caja cerró no se devuelve: su caja ya cerró. Recíbala con lo que cuente; si no cuadra, la diferencia queda a cargo de quien la entregó."));
        // La ve quien ve alguna de las dos cajas.
        if (await SesionesDeCaja.VisibleAsync(db, alcance, origen.PublicId, seguir: false, ct) is null
            && await SesionesDeCaja.VisibleAsync(db, alcance, destino.PublicId, seguir: false, ct) is null)
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.NoEncontrado("La entrega"));
        // Vuelve a lo esperado de quien entregó: su sesión tiene que seguir abierta.
        var operable = SesionesDeCaja.Operable(origen);
        if (operable.IsFailure) return Result.Failure<CashMovementDto>(operable.Error);
        // 2026-12-07 (pruebas de cajas): la retira quien la entregó o la devuelve la caja que la recibía, y el movimiento lo dice; hasta ese día las dos
        // quedaban como «Entrega devuelta».
        var retirada = usuario == origen.CashierUserId && usuario != destino.CashierUserId;
        var principal = await db.Vaults.AsNoTracking().AnyAsync(v => v.Mode == VaultMode.MainCashBox && v.MainCashBoxId == destino.CashBoxId, ct);
        return await EntregasEntreCajas.RecibirAsync(db, cerrojo, numerador, emision, reloj, entrega, origen, destino, [], 0m,
            EntregasEntreCajas.MotivoDeLaDevolucion(retirada, principal, request.Reason), usuario, ct);
    }
}

/// <summary>Lo común de las entregas entre cajas. (nuevo)</summary>
public static class EntregasEntreCajas
{
    /// <summary>2026-12-07: la entrega por recibir la retiró la caja que la entregó.</summary>
    public const string RetiradaPorQuienEntrego = "Entrega retirada por quien entregó";

    /// <summary>2026-12-07: la caja principal no la recibió y la devolvió.</summary>
    public const string DevueltaPorLaCajaPrincipal = "Entrega devuelta por la caja principal";

    /// <summary>2026-12-07: otra caja (no la principal) no la recibió y la devolvió.</summary>
    public const string DevueltaPorLaCajaQueLaRecibia = "Entrega devuelta por la caja que la recibía";

    /// <summary>El motivo de la recepción en cero: quién la deshizo y por qué. El rótulo sale de ahí (<see cref="RotuloDeLaDevolucion"/>).</summary>
    public static string MotivoDeLaDevolucion(bool retirada, bool porLaCajaPrincipal, string motivo) =>
        (retirada ? RetiradaPorQuienEntrego : porLaCajaPrincipal ? DevueltaPorLaCajaPrincipal : DevueltaPorLaCajaQueLaRecibia) + ": " + motivo.Trim();

    /// <summary>
    /// Cómo se rotula una entrega que volvió entera (recepción en cero), por el motivo que guardó: retirada por quien entregó o devuelta por quien la recibía.
    /// Las de antes del 2026-12-07 y las que devuelve el sistema (corrección del cuadre, reapertura) siguen como «Entrega devuelta».
    /// </summary>
    public static string RotuloDeLaDevolucion(string? motivo) =>
        new[] { RetiradaPorQuienEntrego, DevueltaPorLaCajaPrincipal, DevueltaPorLaCajaQueLaRecibia }
            .FirstOrDefault(p => motivo?.StartsWith(p, StringComparison.Ordinal) == true) ?? "Entrega devuelta";

    /// <summary>Las entregas por recibir de una sesión: las que recibe y las que entregó, sin recepción.</summary>
    public static async Task<IReadOnlyList<EntregaPorRecibirDto>> PendientesAsync(IApplicationDbContext db, int sesionId, CancellationToken ct)
    {
        var entregas = await db.CashMovements.AsNoTracking()
            .Where(m => m.Kind == CashMovementKindR.DeliveryToBox && (m.CashSessionId == sesionId || m.CounterpartSessionId == sesionId))
            .Where(m => !db.CashMovements.Any(r => r.DeliveryMovementId == m.Id))
            .OrderBy(m => m.MovedAt).ToListAsync(ct);
        if (entregas.Count == 0) return [];
        var otras = entregas.Select(m => m.CashSessionId == sesionId ? m.CounterpartSessionId : m.CashSessionId).OfType<int>().Distinct().ToList();
        var rotulos = await (from s in db.ReceiptsCashSessions.AsNoTracking()
                             join c in db.CashBoxes.AsNoTracking() on s.CashBoxId equals c.Id
                             join u in db.Users.AsNoTracking().IgnoreQueryFilters() on s.CashierUserId equals u.Id
                             where otras.Contains(s.Id)
                             select new { s.Id, Rotulo = c.Code + " · " + u.Username, s.ClosedAt }).ToDictionaryAsync(x => x.Id, ct);
        var ids = entregas.Select(m => m.Id).ToList();
        var billetes = await (from d in db.CashMovementDenominations.AsNoTracking()
                              join c in db.CashDenominations.AsNoTracking() on d.CashDenominationId equals c.Id
                              where ids.Contains(d.CashMovementId)
                              orderby c.Value descending
                              select new { d.CashMovementId, c.PublicId, c.Value, d.Quantity, d.Amount }).ToListAsync(ct);
        return entregas.Select(m =>
        {
            var entra = m.CounterpartSessionId == sesionId;
            var otra = entra ? m.CashSessionId : m.CounterpartSessionId;
            var cerro = entra && otra is { } x && rotulos.TryGetValue(x, out var origen) ? origen.ClosedAt : null;
            return new EntregaPorRecibirDto(m.PublicId, m.Number, entra, otra is { } o ? rotulos.GetValueOrDefault(o)?.Rotulo : null, m.Amount,
                billetes.Where(b => b.CashMovementId == m.Id).Select(b => new DenominacionDeEntregaDto(b.PublicId, b.Value, b.Quantity, b.Amount)).ToList(),
                m.Reason, m.MovedAt, FromClosing: cerro is { } c && m.MovedAt >= c);
        }).ToList();
    }

    /// <summary>El motivo que impide cerrar una sesión con entregas por recibir, o nulo.</summary>
    public static async Task<string?> BloqueoDelCierreAsync(IApplicationDbContext db, int sesionId, CancellationToken ct)
    {
        var pendientes = await PendientesAsync(db, sesionId, ct);
        if (pendientes.Count == 0) return null;
        var entran = pendientes.Where(p => p.Incoming).ToList();
        var salen = pendientes.Where(p => !p.Incoming).ToList();
        var partes = new List<string>();
        if (entran.Count > 0)
            partes.Add($"tiene {entran.Count} entrega(s) por recibir por {entran.Sum(p => p.Amount):N0} ({string.Join(", ", entran.Select(p => p.Counterpart))}): recíbalas o devuélvalas");
        if (salen.Count > 0)
            partes.Add($"entregó {salen.Sum(p => p.Amount):N0} que {string.Join(", ", salen.Select(p => p.Counterpart))} todavía no recibe: espere a que lo confirme o retire la entrega");
        return "La caja no cierra: " + string.Join("; ", partes) + ".";
    }

    /// <summary>Registra la recepción (o la devolución, en cero) de una entrega, sin validar quién: eso lo hace cada comando.</summary>
    internal static async Task<Result<CashMovementDto>> RecibirAsync(IApplicationDbContext db, ICerrojoDeRecaudo cerrojo, NumeradorDeRecaudo numerador,
        EmisionDeRecaudo emision, IDateTimeService reloj, CashMovement entrega, CashSession origen, CashSession destino,
        IReadOnlyList<(Domain.Entities.Core.Payments.CashDenomination Denominacion, int Cantidad, decimal Valor)> denominaciones, decimal valor, string motivo,
        int usuario, CancellationToken ct, bool? deCierreConFaltanteAlCajero = null)
    {
        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto,
            new[] { origen.CollectionPointDayId, destino.CollectionPointDayId }.Distinct().Select(i => (long)i).ToList(), exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones,
            new[] { origen.Id, destino.Id }.Distinct().OrderBy(i => i).Select(i => (long)i).ToList(), ct: ct);
        if (await db.CashMovements.AnyAsync(m => m.DeliveryMovementId == entrega.Id, ct))
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido("Esa entrega ya se recibió o se devolvió."));

        var (_, punto) = await SesionesDeCaja.OficinaYPuntoAsync(db, destino, ct);
        var (tipo, prefijo) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.CashMovement, punto, ct);
        var recepcion = new CashMovement
        {
            DocumentTypeId = tipo.Id,
            Kind = CashMovementKindR.DeliveryReceived,
            CashSessionId = destino.Id,
            CounterpartSessionId = origen.Id,
            DeliveryMovementId = entrega.Id,
            FromMeansId = entrega.FromMeansId,
            Amount = valor,
            Reason = motivo.Length > 500 ? motivo[..500] : motivo,
            MovedAt = reloj.UtcNow,
            RegisteredByUserId = usuario,
        };
        await numerador.NumerarAsync(recepcion, tipo.Code, prefijo, ct);
        db.CashMovements.Add(recepcion);
        await db.SaveChangesAsync(ct);
        foreach (var (d, cantidad, monto) in denominaciones)
            db.CashMovementDenominations.Add(new CashMovementDenomination { CashMovementId = recepcion.Id, CashDenominationId = d.Id, Quantity = cantidad, Amount = monto });
        // 2026-12-03: la entrega con que una caja cerró se contabiliza por lo entregado; la diferencia queda a cargo de su cajero (su caja ya cerró).
        if (deCierreConFaltanteAlCajero is { } faltanteAlCajero)
            await emision.RecepcionDeEntregaDeCierreAsync(recepcion, destino, origen, entrega.Amount, faltanteAlCajero, reloj.HoyLocal, tipo.Code, ct);
        else if (valor > 0m) await emision.MovimientoDeCajaAsync(recepcion, destino, origen, null, reloj.HoyLocal, tipo.Code, ct);
        await db.SaveChangesAsync(ct);
        await SesionesDeCaja.ProyectarAsync(db, origen, ct);
        if (valor > 0m) await SesionesDeCaja.ProyectarAsync(db, destino, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(await MovimientosDeCaja.DtoAsync(db, recepcion, ct));
    }
}
