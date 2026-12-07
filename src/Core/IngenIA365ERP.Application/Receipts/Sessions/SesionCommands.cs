using System.Globalization;
using System.Text.Json.Serialization;
using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Setup;
using IngenIA365ERP.Application.Receipts.Vaults;
using IngenIA365ERP.Domain.Approvals;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Vaults;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Sessions;

// Feature 015, US2 (T0092; FR-022, FR-028 a FR-030, FR-181, FR-182; R-14; contracts/api.md §3; data-model §2): abrir la sesión con la base por
// denominaciones (sella los valores de la caja), consultarla, ver lo esperado (oculto con arqueo ciego), mover efectivo entre la caja, la bóveda y otra
// caja con doble custodia, y reclasificar un medio sin tocar el recibo. Toda escritura es una escritura de Recaudo (antes de activar,
// Receipts.NotActivated), lleva Idempotency-Key y toma los cerrojos en el orden fijo de data-model §0.5 con la numeración al final. (nuevo)

/// <summary><c>POST /api/receipts/sessions</c> (<c>Receipts.Session.Open</c>): abre la sesión del cajero en la caja con la base contada. (nuevo)</summary>
/// <remarks>2026-11-23: la base también se puede dar con un solo valor (<see cref="OpeningBaseTotal"/>, sin denominaciones) si
/// <c>Caja.FormaDeConteoDelEfectivo</c> no exige billetes.</remarks>
public sealed record OpenCashSessionCommand(Guid CashBoxPublicId, IReadOnlyList<DenominacionContadaDto> OpeningBase, decimal? OpeningBaseTotal = null)
    : IRequest<Result<CashSessionDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class OpenCashSessionCommandValidator : AbstractValidator<OpenCashSessionCommand>
{
    public OpenCashSessionCommandValidator()
    {
        RuleFor(x => x.CashBoxPublicId).NotEmpty().WithMessage("Indique la caja.");
        RuleFor(x => x.OpeningBase).NotNull();
        RuleForEach(x => x.OpeningBase).Must(d => d.Quantity >= 0).WithMessage("Una cantidad no puede ser negativa.");
        RuleFor(x => x.OpeningBaseTotal).GreaterThanOrEqualTo(0m).When(x => x.OpeningBaseTotal is not null).WithMessage("La base no puede ser negativa.");
    }
}

public sealed class OpenCashSessionCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    NumeradorDeRecaudo numerador,
    ParametrosDeCaja parametros) : IRequestHandler<OpenCashSessionCommand, Result<CashSessionDto>>
{
    public async Task<Result<CashSessionDto>> Handle(OpenCashSessionCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } cajero) return Result.Failure<CashSessionDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var hoy = reloj.HoyLocal;

        var visible = await AlcanceDePuntos.CajaVisibleAsync(db, alcance, request.CashBoxPublicId, seguir: false, ct);
        if (visible is not { } encontrada) return Result.Failure<CashSessionDto>(ErroresDeRecaudo.NoEncontrado("La caja"));
        var (caja, punto) = encontrada;
        if (!caja.VigenteEn(hoy) || !punto.VigenteEn(hoy)) return Result.Failure<CashSessionDto>(ErroresDeRecaudo.CajaNoVigente());
        var asignaciones = await db.CashBoxCashiers.AsNoTracking().Where(a => a.CashBoxId == caja.Id && a.UserId == cajero).ToListAsync(ct);
        // 2026-11-25: la asignación se exige con Caja.SoloCajerosAsignados (encendido por defecto, como desde la feature 015); apagado, abre quien tenga la
        // caja en su alcance.
        if (!asignaciones.Any(a => a.VigenteEn(hoy)) && await SoloCajerosAsignados.EsAsync(parametros, hoy, ct))
            return Result.Failure<CashSessionDto>(ErroresDeRecaudo.NoEsCajeroDeLaCaja());

        await cerrojo.TomarSetupAsync(ct: ct);

        // El día del punto: se crea con la primera sesión del día (UK (CollectionPointId, BusinessDate)).
        var dia = await db.CollectionPointDays.FirstOrDefaultAsync(d => d.CollectionPointId == punto.Id && d.BusinessDate == hoy, ct);
        if (dia is null)
        {
            dia = new CollectionPointDay { CollectionPointId = punto.Id, BusinessDate = hoy };
            db.CollectionPointDays.Add(dia);
            await db.SaveChangesAsync(ct);
        }
        if (dia.Status == CollectionPointDayStatus.Closed) return Result.Failure<CashSessionDto>(ErroresDeRecaudo.DiaCerrado());
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [dia.Id], exclusivo: false, ct);

        // Una sesión viva por caja (la base también lo exige) y, con Caja.UnaSesionPorCajero, una por cajero.
        var vivas = CashSession.Vivas;
        var deLaCaja = await db.ReceiptsCashSessions.AsNoTracking().FirstOrDefaultAsync(s => s.CashBoxId == caja.Id && vivas.Contains(s.Status), ct);
        if (deLaCaja is not null)
            return Result.Failure<CashSessionDto>(ErroresDeRecaudo.SesionYaAbierta(await SesionesDeCaja.NombreAsync(db, deLaCaja.CashierUserId, ct), deLaCaja.PublicId));
        var unaPorCajero = await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaUnaSesionPorCajero, hoy, ct);
        if (unaPorCajero)
        {
            var otra = await db.ReceiptsCashSessions.AsNoTracking().Where(s => s.CashierUserId == cajero && vivas.Contains(s.Status))
                .Select(s => s.CashBoxId).FirstOrDefaultAsync(ct);
            if (otra != 0)
                return Result.Failure<CashSessionDto>(ErroresDeRecaudo.CajeroExclusivo(
                    await db.CashBoxes.AsNoTracking().Where(c => c.Id == otra).Select(c => c.Code).FirstAsync(ct)));
        }

        var medios = await SesionesDeCaja.MediosDelPuntoAsync(db, punto.Id, hoy, ct);
        if (medios.Count == 0) return Result.Failure<CashSessionDto>(ErroresDeRecaudo.SinMediosEnElPunto());
        var efectivo = medios.FirstOrDefault(m => m.Class == PaymentMeansClass.Cash);

        var denominaciones = await SesionesDeCaja.DenominacionesAsync(db, request.OpeningBase, ct);
        if (denominaciones.IsFailure) return Result.Failure<CashSessionDto>(denominaciones.Error);
        var baseContada = denominaciones.Value.Sum(d => d.Valor);
        // 2026-11-23: sin billetes, la base puede venir como un solo valor, salvo que la cooperativa exija contarla por denominaciones.
        if (denominaciones.Value.Count == 0 && request.OpeningBaseTotal is > 0m)
        {
            if (await FormaDeConteoDelEfectivo.ExigeDenominacionesAsync(parametros, hoy, ct))
                return Result.Failure<CashSessionDto>(ErroresDeRecaudo.ConteoPorDenominaciones());
            baseContada = request.OpeningBaseTotal.Value;
        }
        if (baseContada > 0m && efectivo is null)
            return Result.Failure<CashSessionDto>(ErroresDeRecaudo.MovimientoInvalido("El punto no ofrece efectivo: la sesión abre sin base."));
        // 2026-11-26: como en el punto de venta, con el arqueo sencillo (Caja.ArqueoEstricto apagado) la base es lo que el cajero contó; con el
        // estricto, el fondo fijo no admite otra base.
        if (caja.BaseMode == CashBoxBaseMode.FixedFund && baseContada != caja.BaseAmount && await ArqueoEstricto.EsAsync(parametros, hoy, ct))
            return Result.Failure<CashSessionDto>(ErroresDeRecaudo.BaseDistintaDelFondo(caja.BaseAmount, baseContada));

        var tratamiento = await parametros.TextoAsync(ParametrosDeRecaudoYTesoreria.CajaTratamientoFaltante, hoy, ct) == nameof(CountTreatment.Expense)
            ? CountTreatment.Expense
            : CountTreatment.CashierReceivable;
        var sellados = new ValoresSelladosDeLaSesion(
            caja.BaseMode, caja.BaseAmount, caja.CashWarnCap, caja.CashBlockCap, caja.DailyCashOutCap,
            await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaArqueoCiego, hoy, ct),
            await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaDobleCustodia, hoy, ct),
            unaPorCajero,
            tratamiento,
            await parametros.EnteroAsync(ParametrosDeRecaudoYTesoreria.CajaSobrantesDiasAntesDeIngreso, hoy, ct),
            efectivo?.PaymentMeansId,
            medios);

        var sesion = new CashSession
        {
            CashBoxId = caja.Id,
            CashierUserId = cajero,
            CollectionPointDayId = dia.Id,
            Status = CashSessionState.Open,
            OpenedAt = reloj.UtcNow,
            OpeningBase = baseContada,
            SealedSettingsJson = sellados.Json(),
        };
        db.ReceiptsCashSessions.Add(sesion);
        await db.SaveChangesAsync(ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones, [sesion.Id], ct: ct);

        // El movimiento de apertura con sus denominaciones; la numeración al final.
        var (tipo, prefijo) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.CashMovement, punto.Id, ct);
        var apertura = new CashMovement
        {
            DocumentTypeId = tipo.Id,
            Kind = CashMovementKindR.Opening,
            CashSessionId = sesion.Id,
            FromMeansId = efectivo?.PaymentMeansId,
            Amount = baseContada,
            Reason = "Base de apertura",
            MovedAt = reloj.UtcNow,
            RegisteredByUserId = cajero,
        };
        await numerador.NumerarAsync(apertura, tipo.Code, prefijo, ct);
        db.CashMovements.Add(apertura);
        await db.SaveChangesAsync(ct);
        foreach (var (d, cantidad, valor) in denominaciones.Value)
            db.CashMovementDenominations.Add(new CashMovementDenomination { CashMovementId = apertura.Id, CashDenominationId = d.Id, Quantity = cantidad, Amount = valor });
        await db.SaveChangesAsync(ct);
        await SesionesDeCaja.ProyectarAsync(db, sesion, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(await SesionesDeCaja.DtoAsync(db, sesion, ct));
    }

}

/// <summary><c>GET /api/receipts/sessions/current</c> (<c>Receipts.Session.Open</c>): la sesión viva del cajero, o nada. (nuevo)</summary>
public sealed record GetCurrentSessionQuery : IRequest<Result<CashSessionDto?>>;

public sealed class GetCurrentSessionQueryHandler(IApplicationDbContext db, IActorActual actorActual) : IRequestHandler<GetCurrentSessionQuery, Result<CashSessionDto?>>
{
    public async Task<Result<CashSessionDto?>> Handle(GetCurrentSessionQuery request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Success<CashSessionDto?>(null);
        var vivas = CashSession.Vivas;
        var sesion = await db.ReceiptsCashSessions.AsNoTracking().Where(s => s.CashierUserId == usuario && vivas.Contains(s.Status))
            .OrderByDescending(s => s.Id).FirstOrDefaultAsync(ct);
        return Result.Success(sesion is null ? null : await SesionesDeCaja.DtoAsync(db, sesion, ct));
    }
}

/// <summary><c>GET /api/receipts/sessions?state=&amp;point=&amp;date=</c> (<c>Receipts.Session.View</c>): las sesiones al alcance. (nuevo)</summary>
public sealed record ListCashSessionsQuery(CashSessionState? State = null, Guid? CollectionPointPublicId = null, DateOnly? Date = null)
    : IRequest<Result<IReadOnlyList<CashSessionDto>>>;

public sealed class ListCashSessionsQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance)
    : IRequestHandler<ListCashSessionsQuery, Result<IReadOnlyList<CashSessionDto>>>
{
    private const int Maximo = 200;

    public async Task<Result<IReadOnlyList<CashSessionDto>>> Handle(ListCashSessionsQuery request, CancellationToken ct)
    {
        var mio = await alcance.ObtenerAsync(ct);
        var filas = await (from s in db.ReceiptsCashSessions.AsNoTracking()
                           join c in db.CashBoxes.AsNoTracking() on s.CashBoxId equals c.Id
                           join p in db.CollectionPoints.AsNoTracking() on c.CollectionPointId equals p.Id
                           join d in db.CollectionPointDays.AsNoTracking() on s.CollectionPointDayId equals d.Id
                           where (request.State == null || s.Status == request.State)
                                 && (request.CollectionPointPublicId == null || p.PublicId == request.CollectionPointPublicId)
                                 && (request.Date == null || d.BusinessDate == request.Date)
                           orderby s.Id descending
                           select new { s, CajaId = c.Id, PuntoId = p.Id, p.BranchId }).Take(Maximo * 2).ToListAsync(ct);
        var lista = new List<CashSessionDto>();
        foreach (var f in filas.Where(f => mio.IncluyeCaja(f.CajaId, f.PuntoId) || mio.IncluyeOficina(f.BranchId)).Take(Maximo))
            lista.Add(await SesionesDeCaja.DtoAsync(db, f.s, ct));
        return Result.Success<IReadOnlyList<CashSessionDto>>(lista);
    }
}

/// <summary><c>GET /api/receipts/sessions/{id}</c> (<c>Receipts.Session.View</c>). (nuevo)</summary>
public sealed record GetCashSessionQuery(Guid PublicId) : IRequest<Result<CashSessionDto>>;

public sealed class GetCashSessionQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance) : IRequestHandler<GetCashSessionQuery, Result<CashSessionDto>>
{
    public async Task<Result<CashSessionDto>> Handle(GetCashSessionQuery request, CancellationToken ct)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.PublicId, seguir: false, ct);
        return sesion is null
            ? Result.Failure<CashSessionDto>(ErroresDeRecaudo.NoEncontrado("La sesión"))
            : Result.Success(await SesionesDeCaja.DtoAsync(db, sesion, ct));
    }
}

/// <summary>
/// <c>GET /api/receipts/sessions/{id}/expected</c> (<c>Receipts.Session.ViewExpected</c>, lectura sensible): lo esperado por medio. Con arqueo ciego sellado
/// y la sesión abierta (nada contado todavía) responde <see cref="SessionExpectedDto.Hidden"/> sin valores (D6). (nuevo)
/// </summary>
public sealed record GetSessionExpectedQuery(Guid SessionPublicId) : IRequest<Result<SessionExpectedDto>>;

public sealed class GetSessionExpectedQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, ParametrosDeCaja parametros, IDateTimeService reloj)
    : IRequestHandler<GetSessionExpectedQuery, Result<SessionExpectedDto>>
{
    public async Task<Result<SessionExpectedDto>> Handle(GetSessionExpectedQuery request, CancellationToken ct)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure<SessionExpectedDto>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var sellados = ValoresSelladosDeLaSesion.De(sesion);
        // 2026-12-04: un arqueo anulado al reabrir la caja (ReplacedAt) no cuenta: el segundo cierre vuelve a ser ciego.
        var contado = await db.ReceiptsCashCounts.AsNoTracking()
            .AnyAsync(c => c.CashSessionId == sesion.Id && c.Kind != CashCountKind.Surprise && c.ReplacedAt == null, ct);
        // 2026-11-24: el arqueo ciego sellado rige con el arqueo estricto (Caja.ArqueoEstricto); 2026-12-02: con el sencillo, el cierre ciego
        // (Caja.CierreCiego). 2026-12-03: puede ocultar sólo el efectivo; entonces van los demás medios, sin el efectivo ni el total.
        var oculto = contado ? AlcanceDelCierreCiego.Ninguno : await CierreCiego.AlcanceAsync(parametros, sellados.BlindCount, reloj.HoyLocal, ct);
        if (oculto == AlcanceDelCierreCiego.TodosLosMedios)
            return Result.Success(new SessionExpectedDto(sesion.PublicId, true, [], null, false));
        var esperado = await SesionesDeCaja.EsperadoAsync(db, sesion, ct);
        var efectivo = esperado.Where(e => e.Medio.PaymentMeansId == sellados.CashMeansId).Sum(e => e.Expected);
        var efectivoOculto = oculto == AlcanceDelCierreCiego.SoloEfectivo;
        var dtos = esperado.Where(e => !CierreCiego.Oculta(oculto, e.Medio.PaymentMeansId == sellados.CashMeansId)).Select(e =>
        {
            var medio = sellados.Medio(e.Medio.PaymentMeansId)!;
            return new EsperadoDeMedioDto(medio.PublicId, medio.Code, e.Base, e.Cobros, e.Anulaciones, e.Entradas, e.Salidas, e.Expected);
        }).ToList();
        return Result.Success(new SessionExpectedDto(sesion.PublicId, false, dtos, efectivoOculto ? null : dtos.Sum(d => d.Expected),
            sellados.CashWarnCap is { } aviso && efectivo >= aviso, efectivoOculto));
    }
}

/// <summary>
/// <c>POST /api/receipts/sessions/{id}/movements</c> (<c>Receipts.Session.Move</c>): abastecer la caja desde la bóveda, retirar a la bóveda o trasladar a
/// otra caja abierta, en efectivo por denominaciones. Con <c>Caja.DobleCustodia</c> sellada, lo que toca la bóveda lleva un segundo custodio vigente de la
/// bóveda, otra persona (FR-182). Emite <c>MovimientoDeCajaRegistrado</c>. (nuevo)
/// </summary>
public sealed record RegisterCashMovementCommand(
    Guid SessionPublicId,
    CashMovementKindR Kind,
    IReadOnlyList<DenominacionContadaDto> Denominations,
    string Reason,
    Guid? CounterpartSessionPublicId = null,
    Guid? SecondCustodianUserPublicId = null,
    string? BagSeal = null,
    decimal? Total = null) : IRequest<Result<CashMovementDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class RegisterCashMovementCommandValidator : AbstractValidator<RegisterCashMovementCommand>
{
    public RegisterCashMovementCommandValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.Kind).Must(k => k is CashMovementKindR.SupplyFromVault or CashMovementKindR.WithdrawToVault or CashMovementKindR.TransferBetweenBoxes)
            .WithMessage("El movimiento es abastecer desde la bóveda, retirar a la bóveda o trasladar a otra caja.");
        // 2026-12-03 (pedido del dueño): la entrega a otra caja también admite un solo valor (Total), como la apertura y el arqueo; lo que toca la caja
        // fuerte se sigue contando por billetes, porque la caja fuerte lleva su saldo por denominación.
        RuleFor(x => x.Denominations).Must((x, d) => d.Count > 0 || (x.Total is > 0m && x.Kind == CashMovementKindR.TransferBetweenBoxes))
            .WithMessage(x => x.Kind == CashMovementKindR.TransferBetweenBoxes ? "Cuente el efectivo que entrega." : "Cuente el efectivo por denominaciones.");
        RuleFor(x => x.Total).GreaterThan(0m).When(x => x.Total is not null).WithMessage("El valor tiene que ser mayor que cero.");
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
        RuleFor(x => x.CounterpartSessionPublicId).NotEmpty().When(x => x.Kind == CashMovementKindR.TransferBetweenBoxes)
            .WithMessage("Indique la sesión de la caja que recibe.");
        RuleFor(x => x.BagSeal).MaximumLength(40);
    }
}

public sealed class RegisterCashMovementCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    NumeradorDeRecaudo numerador,
    SegregacionDeRecaudo segregacion,
    EmisionDeRecaudo emision,
    ParametrosDeCaja parametros) : IRequestHandler<RegisterCashMovementCommand, Result<CashMovementDto>>
{
    public async Task<Result<CashMovementDto>> Handle(RegisterCashMovementCommand request, CancellationToken ct)
    {
        var comprobado = await PrecondicionesDelMovimiento.ValidarAsync(db, alcance, actorActual, reloj, segregacion, parametros, request, seguir: true, ct);
        if (comprobado.IsFailure) return Result.Failure<CashMovementDto>(comprobado.Error);
        var movimientoValido = comprobado.Value;
        var (usuario, hoy, sesion, contraparte, boveda) = (movimientoValido.Usuario, movimientoValido.Hoy, movimientoValido.Sesion,
            movimientoValido.Contraparte, movimientoValido.Boveda);

        // Cerrojos: setup → día (compartido) → sesiones por Id → bóveda → numeración.
        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto,
            new[] { sesion.CollectionPointDayId, contraparte?.CollectionPointDayId ?? sesion.CollectionPointDayId }.Distinct().Select(i => (long)i).ToList(),
            exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones,
            new[] { sesion.Id, contraparte?.Id ?? sesion.Id }.Distinct().OrderBy(i => i).Select(i => (long)i).ToList(), ct: ct);
        if (boveda is not null) await cerrojo.BloquearAsync(NivelDeRecaudo.Boveda, TablasDeRecaudo.Bovedas, [boveda.Id], ct: ct);

        if (await PrecondicionesDelMovimiento.TopeAsync(db, parametros, movimientoValido, request.Kind, porEntrar: 0m, ct) is { } sinEfectivo)
            return Result.Failure<CashMovementDto>(sinEfectivo);
        // 2026-12-01, Caja.EntregaConConfirmacion: el traslado queda como entrega por recibir; entra a la otra caja cuando su cajero la cuenta.
        var porRecibir = request.Kind == CashMovementKindR.TransferBetweenBoxes
                         && await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaEntregaConConfirmacion, hoy, ct);
        var registrado = await RegistroDeMovimientoDeEfectivo.RegistrarAsync(db, numerador, emision, reloj, sesion, request.Kind, porRecibir, contraparte,
            boveda, movimientoValido.Segundo, movimientoValido.Efectivo, movimientoValido.Denominaciones, movimientoValido.Valor, request.Reason.Trim(),
            request.BagSeal, usuario, ct);
        if (registrado.IsFailure) return Result.Failure<CashMovementDto>(registrado.Error);
        return Result.Success(await MovimientosDeCaja.DtoAsync(db, registrado.Value, ct));
    }
}

/// <summary>
/// 2026-12-05 (revisión de la fase 2 de las cajas, <c>Caja.PuntoDeVentaEnRecaudo</c> en «Concentrar»): ¿el movimiento pasaría si antes entrara a la sesión
/// <see cref="CashToEnter"/> de efectivo de la caja del punto de venta unida? Las mismas reglas y el mismo tope de <see cref="RegisterCashMovementCommand"/>,
/// sin cerrojos ni escrituras. Lo pregunta el coordinador de la caja única antes de traspasar: si el movimiento se va a rechazar, el efectivo del punto de
/// venta no se mueve. Sin ruta. (nuevo)
/// </summary>
public sealed record CheckCashMovementQuery(RegisterCashMovementCommand Movement, decimal CashToEnter) : IRequest<Result>;

public sealed class CheckCashMovementQueryValidator : AbstractValidator<CheckCashMovementQuery>
{
    public CheckCashMovementQueryValidator()
    {
        RuleFor(x => x.Movement).NotNull().SetValidator(new RegisterCashMovementCommandValidator());
        RuleFor(x => x.CashToEnter).GreaterThanOrEqualTo(0m);
    }
}

public sealed class CheckCashMovementQueryHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    SegregacionDeRecaudo segregacion,
    ParametrosDeCaja parametros) : IRequestHandler<CheckCashMovementQuery, Result>
{
    public async Task<Result> Handle(CheckCashMovementQuery request, CancellationToken ct)
    {
        var comprobado = await PrecondicionesDelMovimiento.ValidarAsync(db, alcance, actorActual, reloj, segregacion, parametros, request.Movement,
            seguir: false, ct);
        if (comprobado.IsFailure) return Result.Failure(comprobado.Error);
        return await PrecondicionesDelMovimiento.TopeAsync(db, parametros, comprobado.Value, request.Movement.Kind, request.CashToEnter, ct) is { } error
            ? Result.Failure(error)
            : Result.Success();
    }
}

/// <summary>Un movimiento de efectivo que pasó sus reglas: quién, cuándo, las sesiones, la bóveda, el custodio, el medio efectivo y lo que lleva.</summary>
internal sealed record MovimientoComprobado(
    int Usuario,
    DateOnly Hoy,
    CashSession Sesion,
    ValoresSelladosDeLaSesion Sellados,
    int Efectivo,
    CashSession? Contraparte,
    Vault? Boveda,
    int? Segundo,
    IReadOnlyList<(Domain.Entities.Core.Payments.CashDenomination Denominacion, int Cantidad, decimal Valor)> Denominaciones,
    decimal Valor);

/// <summary>
/// 2026-12-05: las reglas de un movimiento de efectivo de la sesión (abastecer, llevar a la caja fuerte, trasladar a otra caja) en un solo sitio, para el
/// movimiento y para su comprobación previa (<see cref="CheckCashMovementQuery"/>). Con <c>seguir: false</c> no deja nada seguido en el contexto. (nuevo)
/// </summary>
internal static class PrecondicionesDelMovimiento
{
    public static async Task<Result<MovimientoComprobado>> ValidarAsync(IApplicationDbContext db, IAlcanceDeRecaudo alcance, IActorActual actorActual,
        IDateTimeService reloj, SegregacionDeRecaudo segregacion, ParametrosDeCaja parametros, RegisterCashMovementCommand request, bool seguir,
        CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Falla(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var hoy = reloj.HoyLocal;
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir, ct);
        if (sesion is null) return Falla(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var operable = SesionesDeCaja.Operable(sesion);
        if (operable.IsFailure) return Falla(operable.Error);
        var sellados = ValoresSelladosDeLaSesion.De(sesion);
        if (sellados.CashMeansId is not { } efectivo) return Falla(ErroresDeRecaudo.MovimientoInvalido("La sesión no tiene efectivo sellado."));
        var (oficina, _) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);

        CashSession? contraparte = null;
        if (request.Kind == CashMovementKindR.TransferBetweenBoxes)
        {
            contraparte = await SesionesDeCaja.VisibleAsync(db, alcance, request.CounterpartSessionPublicId!.Value, seguir, ct);
            if (contraparte is null || contraparte.Id == sesion.Id) return Falla(ErroresDeRecaudo.NoEncontrado("La sesión que recibe"));
            var operableContraparte = SesionesDeCaja.Operable(contraparte);
            if (operableContraparte.IsFailure) return Falla(operableContraparte.Error);
            if (ValoresSelladosDeLaSesion.De(contraparte).CashMeansId is null)
                return Falla(ErroresDeRecaudo.MovimientoInvalido("La caja que recibe no tiene efectivo sellado."));
            // 2026-12-01: el traslado es entre cajas de la misma oficina y del mismo día (antes admitía cualquier caja abierta al alcance).
            var (oficinaQueRecibe, _) = await SesionesDeCaja.OficinaYPuntoAsync(db, contraparte, ct);
            if (oficinaQueRecibe != oficina)
                return Falla(ErroresDeRecaudo.MovimientoInvalido("La caja que recibe es de otra oficina: el efectivo sólo pasa entre cajas de la misma oficina."));
            if (await DestinosDelEfectivo.DiaAsync(db, contraparte, ct) != await DestinosDelEfectivo.DiaAsync(db, sesion, ct))
                return Falla(ErroresDeRecaudo.MovimientoInvalido("La caja que recibe es de otro día: el efectivo sólo pasa entre cajas del mismo día."));
        }

        Vault? boveda = null;
        int? segundo = null;
        if (request.Kind is CashMovementKindR.SupplyFromVault or CashMovementKindR.WithdrawToVault)
        {
            boveda = await (seguir ? db.Vaults : db.Vaults.AsNoTracking()).FirstOrDefaultAsync(v => v.BranchId == oficina, ct);
            if (boveda is null) return Falla(ErroresDeRecaudo.MovimientoInvalido(DestinosDelEfectivo.SinBoveda));
            if (boveda.Status != ReceiptsCatalogStatus.Active) return Falla(ErroresDeRecaudo.BovedaInactiva());
            // 2026-12-01: con caja principal, Caja.QuienUsaLaBoveda dice si las demás cajas usan la caja fuerte.
            var uso = await DestinosDelEfectivo.PuedeUsarLaBovedaAsync(parametros, boveda, sesion, hoy, ct);
            if (uso.IsFailure) return Falla(uso.Error);
            // 2026-11-24: la doble custodia de la sesión rige sólo con el arqueo estricto (Caja.ArqueoEstricto).
            var estricta = sellados.DoubleCustody && await ArqueoEstricto.EsAsync(parametros, hoy, ct);
            var custodia = !estricta && await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaBovedaConCustodio, hoy, ct)
                ? await DestinosDelEfectivo.CustodioAsync(db, segregacion, boveda, usuario, request.SecondCustodianUserPublicId, hoy, ct)
                : await MovimientosDeBoveda.SegundoCustodioAsync(db, segregacion, boveda, usuario, request.SecondCustodianUserPublicId, estricta, hoy, ct);
            if (custodia.IsFailure) return Falla(custodia.Error);
            segundo = custodia.Value;
        }

        var denominaciones = await SesionesDeCaja.DenominacionesAsync(db, request.Denominations, ct);
        if (denominaciones.IsFailure) return Falla(denominaciones.Error);
        var valor = denominaciones.Value.Sum(d => d.Valor);
        // 2026-12-03: sin billetes, la entrega a otra caja puede venir con un solo valor, salvo que la cooperativa exija contar por denominaciones.
        if (denominaciones.Value.Count == 0 && request.Total is > 0m)
        {
            if (request.Kind != CashMovementKindR.TransferBetweenBoxes)
                return Falla(ErroresDeRecaudo.MovimientoInvalido("La caja fuerte lleva su saldo por billetes: cuente billete por billete lo que lleva o saca."));
            if (await FormaDeConteoDelEfectivo.ExigeDenominacionesAsync(parametros, hoy, ct)) return Falla(ErroresDeRecaudo.ConteoPorDenominaciones());
            valor = request.Total.Value;
        }
        if (valor <= 0m) return Falla(ErroresDeRecaudo.MovimientoInvalido("El movimiento tiene que llevar efectivo."));
        return Result.Success(new MovimientoComprobado(usuario, hoy, sesion, sellados, efectivo, contraparte, boveda, segundo, denominaciones.Value, valor));

        static Result<MovimientoComprobado> Falla(Error e) => Result.Failure<MovimientoComprobado>(e);
    }

    /// <summary>
    /// Si lo que sale de la sesión (llevar a la caja fuerte o trasladar) cabe en su efectivo más <paramref name="porEntrar"/> (lo que el traspaso del punto
    /// de venta traería): nulo si cabe o si <c>Caja.MovimientoSinTopeDeEfectivo</c> está en «Sí», o el rechazo. Al cajero que cuenta a ciegas el rechazo no
    /// le dice cuánto hay.
    /// </summary>
    public static async Task<Error?> TopeAsync(IApplicationDbContext db, ParametrosDeCaja parametros, MovimientoComprobado movimiento, CashMovementKindR clase,
        decimal porEntrar, CancellationToken ct)
    {
        // 2026-12-04, Caja.MovimientoSinTopeDeEfectivo: con «Sí» se entrega lo que el cajero digita (la caja única tiene en el cajón lo del punto de venta).
        if (clase is not (CashMovementKindR.WithdrawToVault or CashMovementKindR.TransferBetweenBoxes)
            || await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaMovimientoSinTopeDeEfectivo, movimiento.Hoy, ct))
            return null;
        var disponible = await SesionesDeCaja.EfectivoAsync(db, movimiento.Sesion, ct) + porEntrar;
        if (movimiento.Valor <= disponible) return null;
        // 2026-12-04 (fase 2 de las cajas): al cajero que cuenta a ciegas el rechazo no le dice cuánto hay.
        return movimiento.Sesion.CashierUserId == movimiento.Usuario
               && CierreCiego.Oculta(await CierreCiego.AlcanceAsync(parametros, movimiento.Sellados.BlindCount, movimiento.Hoy, ct), true)
            ? ErroresDeRecaudo.EfectivoInsuficienteSinCifra()
            : ErroresDeRecaudo.EfectivoInsuficiente(disponible);
    }
}

/// <summary>
/// 2026-12-03: lo común de registrar un movimiento de efectivo ya validado y con sus cerrojos tomados —abastecer, llevar a la bóveda, trasladar o entregar
/// a otra caja—: el saldo de la bóveda, el movimiento numerado con sus denominaciones, el de la bóveda, el hecho contable (la entrega por recibir no emite) y
/// la proyección de las dos sesiones. Lo usan el movimiento de la pantalla y la salida del efectivo al cerrar la caja (<see cref="SalidaDelEfectivoAlCerrar"/>),
/// que lo registra sobre la sesión ya cerrada. (nuevo)
/// </summary>
internal static class RegistroDeMovimientoDeEfectivo
{
    public static async Task<Result<CashMovement>> RegistrarAsync(IApplicationDbContext db, NumeradorDeRecaudo numerador, EmisionDeRecaudo emision,
        IDateTimeService reloj, CashSession sesion, CashMovementKindR clase, bool porRecibir, CashSession? contraparte, Vault? boveda, int? segundo,
        int efectivo, IReadOnlyList<(Domain.Entities.Core.Payments.CashDenomination Denominacion, int Cantidad, decimal Valor)> denominaciones, decimal valor,
        string motivo, string? sello, int usuario, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        if (clase == CashMovementKindR.SupplyFromVault)
        {
            var saldo = await MovimientosDeBoveda.DescontarAsync(db, boveda!, denominaciones, ct);
            if (saldo.IsFailure) return Result.Failure<CashMovement>(saldo.Error);
        }
        else if (clase == CashMovementKindR.WithdrawToVault)
            await MovimientosDeBoveda.SumarAsync(db, boveda!, denominaciones, ct);

        var (_, punto) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var (tipo, prefijo) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.CashMovement, punto, ct);
        var movimiento = new CashMovement
        {
            DocumentTypeId = tipo.Id,
            Kind = porRecibir ? CashMovementKindR.DeliveryToBox : clase,
            CashSessionId = sesion.Id,
            CounterpartSessionId = contraparte?.Id,
            VaultId = boveda?.Id,
            FromMeansId = efectivo,
            Amount = valor,
            Reason = motivo,
            SecondCustodianUserId = segundo,
            MovedAt = reloj.UtcNow,
            RegisteredByUserId = usuario,
        };
        db.CashMovements.Add(movimiento);
        if (boveda is not null)
        {
            var (tipoBoveda, prefijoBoveda) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.CashMovement, null, ct);
            await numerador.NumerarAsync(movimiento, tipo.Code, prefijo, ct);
            var deBoveda = new VaultMovement
            {
                VaultId = boveda.Id,
                Kind = clase == CashMovementKindR.SupplyFromVault ? VaultMovementKind.SupplyToBox : VaultMovementKind.ReceiveFromBox,
                Amount = clase == CashMovementKindR.SupplyFromVault ? -valor : valor,
                CustodianUserId = usuario,
                SecondCustodianUserId = segundo,
                BagSeal = sello,
                Reason = motivo,
                MovedAt = reloj.UtcNow,
                Number = await numerador.AsignarAsync(tipoBoveda.Code, MovimientosDeBoveda.PrefijoDeBoveda + prefijoBoveda, ct),
            };
            await db.SaveChangesAsync(ct);
            deBoveda.CashMovementId = movimiento.Id;
            db.VaultMovements.Add(deBoveda);
            await db.SaveChangesAsync(ct);
            MovimientosDeBoveda.AgregarDenominaciones(db, deBoveda, denominaciones, clase == CashMovementKindR.SupplyFromVault ? -1 : 1);
        }
        else
            await numerador.NumerarAsync(movimiento, tipo.Code, prefijo, ct);
        await db.SaveChangesAsync(ct);
        foreach (var (d, cantidad, monto) in denominaciones)
            db.CashMovementDenominations.Add(new CashMovementDenomination { CashMovementId = movimiento.Id, CashDenominationId = d.Id, Quantity = cantidad, Amount = monto });

        if (!porRecibir) await emision.MovimientoDeCajaAsync(movimiento, sesion, contraparte, boveda, hoy, tipo.Code, ct);
        await db.SaveChangesAsync(ct);
        await SesionesDeCaja.ProyectarAsync(db, sesion, ct);
        if (contraparte is not null) await SesionesDeCaja.ProyectarAsync(db, contraparte, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(movimiento);
    }
}

/// <summary>
/// <c>POST /api/receipts/sessions/{id}/reclassifications</c> (<c>Receipts.Session.Reclassify</c>): lo esperado de un medio pasa a otro (el cajero registró
/// transferencia lo que entró en efectivo, o al revés) <b>sin tocar el recibo</b> (US2-7). Desde efectivo exige el soporte cotejado adjunto y un aprobador
/// presente que no sea el cajero (FR-030). Entra al informe de excepciones y emite <c>MedioReclasificado</c>. (nuevo)
/// </summary>
public sealed record ReclassifyMeansCommand(
    Guid SessionPublicId,
    Guid FromMeansPublicId,
    Guid ToMeansPublicId,
    decimal Amount,
    string Reason,
    Guid? SupportAttachmentPublicId = null) : IRequest<Result<CashMovementDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }

    /// <summary>La solicitud aprobada que trae <c>X-Approval-Request</c> al repetir (no entra a la huella de la clave).</summary>
    [JsonIgnore] public Guid? ApprovalRequestPublicId { get; init; }
}

public sealed class ReclassifyMeansCommandValidator : AbstractValidator<ReclassifyMeansCommand>
{
    public ReclassifyMeansCommandValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.FromMeansPublicId).NotEmpty();
        RuleFor(x => x.ToMeansPublicId).NotEmpty().NotEqual(x => x.FromMeansPublicId).WithMessage("El medio de destino tiene que ser otro.");
        RuleFor(x => x.Amount).GreaterThan(0m);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public sealed class ReclassifyMeansCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    NumeradorDeRecaudo numerador,
    AprobacionPresenteEnCaja aprobacion,
    EmisionDeRecaudo emision,
    ParametrosDeCaja parametros) : IRequestHandler<ReclassifyMeansCommand, Result<CashMovementDto>>
{
    public async Task<Result<CashMovementDto>> Handle(ReclassifyMeansCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<CashMovementDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var hoy = reloj.HoyLocal;
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: true, ct);
        if (sesion is null) return Result.Failure<CashMovementDto>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var operable = SesionesDeCaja.Operable(sesion);
        if (operable.IsFailure) return Result.Failure<CashMovementDto>(operable.Error);
        var sellados = ValoresSelladosDeLaSesion.De(sesion);
        var desde = sellados.Means.FirstOrDefault(m => m.PublicId == request.FromMeansPublicId);
        var hacia = sellados.Means.FirstOrDefault(m => m.PublicId == request.ToMeansPublicId);
        if (desde is null || hacia is null) return Result.Failure<CashMovementDto>(ErroresDeRecaudo.NoEncontrado("El medio de la sesión"));
        var desdeEfectivo = desde.Class == PaymentMeansClass.Cash;
        // 2026-11-24: el soporte lo exige sólo el arqueo estricto (Caja.ArqueoEstricto).
        if (desdeEfectivo && request.SupportAttachmentPublicId is null && await ArqueoEstricto.EsAsync(parametros, hoy, ct))
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.SoporteRequerido());

        var (_, punto) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId],
            exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones, [sesion.Id], ct: ct);

        var esperado = (await SesionesDeCaja.EsperadoAsync(db, sesion, ct)).First(e => e.Medio.PaymentMeansId == desde.PaymentMeansId).Expected;
        if (request.Amount > esperado)
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido(
                string.Create(CultureInfo.InvariantCulture, $"El medio {desde.Code} sólo tiene {esperado:N0} esperado.")));

        Guid? solicitud = null;
        if (desdeEfectivo)
        {
            var obtenida = await aprobacion.ExigirAsync(new PedidoDeAprobacionPresente(
                ApprovalSubjects.CashMeansReclassification, sesion.PublicId,
                $"Reclasificar {request.Amount:N0} de {desde.Code} a {hacia.Code}", request.Amount, hoy,
                HuellaDeRecibo.Calcular(new { Desde = desde.PublicId, Hacia = hacia.PublicId, request.Amount }),
                null, [sesion.CashierUserId], request.ApprovalRequestPublicId), ct);
            if (obtenida.IsFailure) return Result.Failure<CashMovementDto>(obtenida.Error);
            solicitud = obtenida.Value.ApprovalRequestPublicId;
        }

        var (tipo, prefijo) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.CashMovement, punto, ct);
        var movimiento = new CashMovement
        {
            DocumentTypeId = tipo.Id,
            Kind = CashMovementKindR.MeansReclassification,
            CashSessionId = sesion.Id,
            FromMeansId = desde.PaymentMeansId,
            ToMeansId = hacia.PaymentMeansId,
            Amount = request.Amount,
            Reason = request.Reason.Trim(),
            SupportAttachmentPublicId = request.SupportAttachmentPublicId,
            ApprovalRequestPublicId = solicitud,
            MovedAt = reloj.UtcNow,
            RegisteredByUserId = usuario,
        };
        await numerador.NumerarAsync(movimiento, tipo.Code, prefijo, ct);
        db.CashMovements.Add(movimiento);
        await emision.MedioReclasificadoAsync(movimiento, sesion, null, hoy, tipo.Code, ct);
        await db.SaveChangesAsync(ct);
        await SesionesDeCaja.ProyectarAsync(db, sesion, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(await MovimientosDeCaja.DtoAsync(db, movimiento, ct));
    }
}

/// <summary>El DTO de un movimiento de caja. (nuevo)</summary>
public static class MovimientosDeCaja
{
    public static async Task<CashMovementDto> DtoAsync(IApplicationDbContext db, CashMovement m, CancellationToken ct)
    {
        async Task<Guid?> MedioAsync(int? id) => id is { } x
            ? await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(p => p.Id == x).Select(p => (Guid?)p.PublicId).FirstOrDefaultAsync(ct)
            : null;
        var contraparte = m.CounterpartSessionId is { } c
            ? await db.ReceiptsCashSessions.AsNoTracking().Where(s => s.Id == c).Select(s => (Guid?)s.PublicId).FirstOrDefaultAsync(ct)
            : null;
        var boveda = m.VaultId is { } v ? await db.Vaults.AsNoTracking().Where(x => x.Id == v).Select(x => (Guid?)x.PublicId).FirstOrDefaultAsync(ct) : null;
        return new CashMovementDto(m.PublicId, m.Number, m.Kind, m.Amount, await MedioAsync(m.FromMeansId), await MedioAsync(m.ToMeansId), contraparte, boveda,
            m.Reason, m.MovedAt);
    }
}
