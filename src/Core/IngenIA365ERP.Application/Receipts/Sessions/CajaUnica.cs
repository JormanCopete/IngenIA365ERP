using System.Security.Cryptography;
using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Inventory.Cash;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Setup;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.Receipts.Sessions;

// 2026-11-23 (pedido del dueño), caja única (Caja.SesionUnica): quien vende y recauda abre y cierra una sola caja. La sesión de Recaudo es la dueña del
// dinero; la del punto de venta de su caja (RCD_CashBoxes.PosCashRegisterPublicId) abre con ella, con base cero, y al arquear se cierra cuadrada —su
// efectivo a la caja fuerte— y lo que recibió entra a la sesión de Recaudo (CashMovementKindR.FromPointOfSale) para contarlo todo junto. Cada paso es un
// comando con su propia transacción y su propia clave derivada: el coordinador no abre ninguna (TransaccionExplicita: nadie envía por ISender dentro
// de la suya) y repetir un paso es inocuo. (nuevo)

/// <summary>La caja del punto de venta de la caja única, para la pantalla de la sesión. Lo esperado sale nulo con arqueo ciego. (nuevo)</summary>
public sealed record CajaUnicaDto(bool Enabled, Guid? PosCashRegisterPublicId, Guid? PosSessionPublicId, string? CashRegisterCode, string? PointOfSaleName,
    bool PosSessionOpen, IReadOnlyList<CajaUnicaMedioDto> Means, IReadOnlyList<CajaUnicaMedioDto>? Credits = null);

public sealed record CajaUnicaMedioDto(Guid PaymentMeansPublicId, string Code, decimal? Expected);

/// <summary>
/// Lo que recibió la caja vinculada del punto de venta entra a la sesión de Recaudo (<c>POST</c> interno del coordinador; sin ruta): un movimiento
/// <see cref="CashMovementKindR.FromPointOfSale"/> por medio sellado en la sesión, una sola vez por sesión. El efectivo emite <c>Caja</c> ←
/// <c>PuenteDelPuntoDeVenta</c>; los demás medios sólo cuentan en el arqueo. (nuevo)
/// </summary>
public sealed record RegisterPointOfSaleIntakeCommand(Guid SessionPublicId, Guid PosSessionPublicId, IReadOnlyList<LoDelPuntoDeVentaDto> Means)
    : IRequest<Result>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class RegisterPointOfSaleIntakeCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    NumeradorDeRecaudo numerador,
    EmisionDeRecaudo emision) : IRequestHandler<RegisterPointOfSaleIntakeCommand, Result>
{
    public async Task<Result> Handle(RegisterPointOfSaleIntakeCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: true, ct);
        if (sesion is null) return Result.Failure(ErroresDeRecaudo.NoEncontrado("La sesión"));
        if (sesion.Status is not (CashSessionState.Open or CashSessionState.ForgottenOpen)) return Result.Failure(ErroresDeRecaudo.SesionNoAbierta());

        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId], exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones, [sesion.Id], ct: ct);
        // 2026-12-04: la entrada del cierre no tiene documento del punto de venta; los traspasos (fase 2 de las cajas) sí, y no cuentan aquí.
        if (await db.CashMovements.AsNoTracking().AnyAsync(m => m.CashSessionId == sesion.Id && m.Kind == CashMovementKindR.FromPointOfSale
                                                                 && m.PosMovementDocumentPublicId == null, ct))
            return Result.Success();

        var sellados = ValoresSelladosDeLaSesion.De(sesion);
        var hoy = reloj.HoyLocal;
        var (_, punto) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var (tipo, prefijo) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.CashMovement, punto, ct);
        foreach (var m in request.Means.Where(m => m.Expected > 0m))
        {
            var medio = sellados.Means.FirstOrDefault(x => x.PaymentMeansId == m.PaymentMeansId);
            if (medio is null) continue; // PrepararCierreAsync ya rechazó un medio con valor que Recaudo no recibe
            var movimiento = new CashMovement
            {
                DocumentTypeId = tipo.Id,
                Kind = CashMovementKindR.FromPointOfSale,
                CashSessionId = sesion.Id,
                FromMeansId = m.PaymentMeansId,
                Amount = m.Expected,
                Reason = $"Recibido en la caja del punto de venta (sesión {request.PosSessionPublicId:N})",
                MovedAt = reloj.UtcNow,
                RegisteredByUserId = usuario,
            };
            await numerador.NumerarAsync(movimiento, tipo.Code, prefijo, ct);
            db.CashMovements.Add(movimiento);
            await db.SaveChangesAsync(ct);
            if (medio.Class == PaymentMeansClass.Cash) await emision.MovimientoDeCajaAsync(movimiento, sesion, null, null, hoy, tipo.Code, ct);
        }
        await db.SaveChangesAsync(ct);
        await SesionesDeCaja.ProyectarAsync(db, sesion, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>
/// 2026-12-04 (pedido del dueño, fase 2 de las cajas, <c>Caja.PuntoDeVentaEnRecaudo</c> en «Concentrar»): el traspaso del efectivo de la caja del punto de
/// venta unida entra a la sesión de Recaudo (sin ruta; lo pide el coordinador). Un movimiento <see cref="CashMovementKindR.FromPointOfSale"/> enlazado al
/// retiro del punto de venta (<c>PosMovementDocumentPublicId</c>, único): el mismo traspaso no entra dos veces. Emite <c>Caja</c> ←
/// <c>PuenteDelPuntoDeVenta</c>, como la entrada del cierre. (nuevo)
/// </summary>
public sealed record RegisterPointOfSaleSweepCommand(Guid SessionPublicId, TraspasoDelPuntoDeVentaDto Sweep)
    : IRequest<Result>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class RegisterPointOfSaleSweepCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    NumeradorDeRecaudo numerador,
    EmisionDeRecaudo emision) : IRequestHandler<RegisterPointOfSaleSweepCommand, Result>
{
    public async Task<Result> Handle(RegisterPointOfSaleSweepCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: true, ct);
        if (sesion is null) return Result.Failure(ErroresDeRecaudo.NoEncontrado("La sesión"));
        if (sesion.Status is not (CashSessionState.Open or CashSessionState.ForgottenOpen)) return Result.Failure(ErroresDeRecaudo.SesionNoAbierta());
        var traspaso = request.Sweep;
        if (traspaso.Amount <= 0m) return Result.Success();
        if (ValoresSelladosDeLaSesion.De(sesion).Medio(traspaso.PaymentMeansId) is null)
            return Result.Failure(ErroresDeRecaudo.MovimientoInvalido("La caja de Recaudo no recibe el efectivo del punto de venta: no tiene ese medio sellado."));

        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId], exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones, [sesion.Id], ct: ct);
        if (await db.CashMovements.AsNoTracking().AnyAsync(m => m.PosMovementDocumentPublicId == traspaso.DocumentPublicId, ct)) return Result.Success();
        // 2026-12-05: el traspaso inverso no deja Recaudo en negativo; se revisa con la sesión bloqueada.
        if (traspaso.ToPointOfSale && await SesionesDeCaja.EfectivoAsync(db, sesion, ct) is var enCaja && enCaja < traspaso.Amount)
            return Result.Failure(ErroresDeRecaudo.MovimientoInvalido(
                $"La caja de Recaudo tiene {enCaja:N0} en efectivo y el punto de venta {traspaso.CashRegisterCode} recibió {traspaso.Amount:N0} para una "
                + $"devolución ({traspaso.Number}): entre a esta caja el efectivo que falta para registrar su salida."));

        var (_, punto) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var (tipo, prefijo) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.CashMovement, punto, ct);
        // 2026-12-05: el traspaso inverso sale de Recaudo hacia la caja unida del punto de venta (una devolución en efectivo).
        var texto = traspaso.ToPointOfSale
            ? $"Efectivo para una devolución en el punto de venta {traspaso.CashRegisterCode} · {traspaso.PointOfSaleName} ({traspaso.Number})"
            : $"Traspaso del punto de venta {traspaso.CashRegisterCode} · {traspaso.PointOfSaleName} ({traspaso.Number})";
        var movimiento = new CashMovement
        {
            DocumentTypeId = tipo.Id,
            Kind = traspaso.ToPointOfSale ? CashMovementKindR.ToPointOfSale : CashMovementKindR.FromPointOfSale,
            CashSessionId = sesion.Id,
            PosMovementDocumentPublicId = traspaso.DocumentPublicId,
            FromMeansId = traspaso.PaymentMeansId,
            Amount = traspaso.Amount,
            Reason = texto.Length > 500 ? texto[..500] : texto,
            MovedAt = reloj.UtcNow,
            RegisteredByUserId = usuario,
        };
        await numerador.NumerarAsync(movimiento, tipo.Code, prefijo, ct);
        db.CashMovements.Add(movimiento);
        await db.SaveChangesAsync(ct);
        await emision.MovimientoDeCajaAsync(movimiento, sesion, null, null, reloj.HoyLocal, tipo.Code, ct);
        await db.SaveChangesAsync(ct);
        await SesionesDeCaja.ProyectarAsync(db, sesion, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>
/// <c>PUT /api/receipts/cash-boxes/{id}/point-of-sale-register</c> (configuración de Recaudo): la caja del punto de venta que abre y cierra con esta caja de
/// Recaudo en la caja única, o ninguna. Una caja del punto de venta va con una sola caja de Recaudo. (nuevo)
/// </summary>
public sealed record LinkPointOfSaleRegisterCommand(Guid CashBoxPublicId, Guid? PosCashRegisterPublicId)
    : IRequest<Result<CashBoxDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class LinkPointOfSaleRegisterCommandValidator : AbstractValidator<LinkPointOfSaleRegisterCommand>
{
    public LinkPointOfSaleRegisterCommandValidator() => RuleFor(x => x.CashBoxPublicId).NotEmpty();
}

public sealed class LinkPointOfSaleRegisterCommandHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, IDateTimeService reloj)
    : IRequestHandler<LinkPointOfSaleRegisterCommand, Result<CashBoxDto>>
{
    public async Task<Result<CashBoxDto>> Handle(LinkPointOfSaleRegisterCommand request, CancellationToken ct)
    {
        var hallada = await AlcanceDePuntos.CajaVisibleAsync(db, alcance, request.CashBoxPublicId, seguir: true, ct);
        if (hallada is null) return Result.Failure<CashBoxDto>(ErroresDeRecaudo.NoEncontrado("La caja"));
        var (caja, punto) = hallada.Value;
        if (request.PosCashRegisterPublicId is { } pos)
        {
            if (!await db.CashRegisters.AsNoTracking().AnyAsync(r => r.PublicId == pos && r.IsActive, ct))
                return Result.Failure<CashBoxDto>(ErroresDeRecaudo.NoEncontrado("La caja del punto de venta"));
            var otra = await db.CashBoxes.AsNoTracking().Where(c => c.Id != caja.Id && c.PosCashRegisterPublicId == pos).Select(c => c.Code).FirstOrDefaultAsync(ct);
            if (otra is not null)
                return Result.Failure<CashBoxDto>(ErroresDeRecaudo.MovimientoInvalido($"Esa caja del punto de venta ya está unida a la caja de Recaudo {otra}."));
        }
        caja.PosCashRegisterPublicId = request.PosCashRegisterPublicId;
        await db.SaveChangesAsync(ct);
        return Result.Success(SetupMapeos.Caja(caja, punto, await SetupMapeos.CajerosVigentesAsync(db, caja.Id, reloj.HoyLocal, ct)));
    }
}

/// <summary>
/// El coordinador de la caja única: abre, informa y prepara el cierre de la caja del punto de venta vinculada. Sin transacción propia. (nuevo)
/// 2026-11-25 (revisión de la caja única, pedido del dueño: «simple y seguro»):
/// <list type="bullet">
/// <item>el cierre se <b>comprueba antes</b> de tocar la caja del punto de venta (<see cref="CheckClosingCountQuery"/> con lo que ésta recibió): un arqueo
/// que se va a rechazar ya no la deja cerrada con Recaudo abierta;</item>
/// <item>lo que entra a Recaudo es lo que <b>contó</b> el cierre cuadrado (no el esperado en vivo, que tras el retiro a la caja fuerte deja el efectivo en
/// cero), y si ya entró no se vuelve a pedir: repetir el arqueo, con o sin otro cuerpo, ya no choca con su clave;</item>
/// <item>cerrada la caja del punto de venta con el arqueo, no se abre otra en la misma sesión (lo de esa segunda nunca entraba);</item>
/// <item>un medio que en el punto de venta quedó en negativo (salió más de lo que entró) se rechaza antes de cerrar, con qué hacer;</item>
/// <item>la sesión de Recaudo tiene que estar al alcance de quien pregunta, y la caja del punto de venta la abre su cajero.</item>
/// </list>
/// </summary>
public sealed class CajaUnica(IApplicationDbContext db, ISender sender, ParametrosDeCaja parametros, IDateTimeService reloj, IAlcanceDeRecaudo alcance,
    IActorActual actorActual, SegregacionDeRecaudo segregacion, ILogger<CajaUnica> logger)
{
    private static readonly IReadOnlyDictionary<int, decimal> Nada = new Dictionary<int, decimal>();

    /// <summary>Si la caja única rige y qué caja del punto de venta va con la caja de la sesión (al alcance de quien pregunta).</summary>
    private async Task<(bool Rige, Guid? Caja, CashSession? Sesion)> LeerAsync(Guid sesionDeRecaudo, CancellationToken ct)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, sesionDeRecaudo, seguir: false, ct);
        if (sesion is null) return (false, null, null);
        var caja = await db.CashBoxes.AsNoTracking().Where(c => c.Id == sesion.CashBoxId).Select(c => c.PosCashRegisterPublicId).FirstOrDefaultAsync(ct);
        var rige = await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaSesionUnica, reloj.HoyLocal, ct);
        return (rige, caja, sesion);
    }

    /// <summary>¿Ya entró a la sesión lo de la caja del punto de venta?</summary>
    private Task<bool> YaEntroAsync(Guid sesionDeRecaudo, CancellationToken ct) =>
        (from m in db.CashMovements.AsNoTracking()
         join s in db.ReceiptsCashSessions.AsNoTracking() on m.CashSessionId equals s.Id
         where s.PublicId == sesionDeRecaudo && m.Kind == CashMovementKindR.FromPointOfSale && m.PosMovementDocumentPublicId == null
         select m.Id).AnyAsync(ct);

    /// <summary>
    /// Abre la caja del punto de venta vinculada si la caja única rige, la caja tiene una y no hay una abierta ya. La abre el cajero de la sesión; si la de
    /// esta sesión ya se cerró con el arqueo, no abre otra (<c>Receipts.SingleSession.PointOfSaleAlreadyClosed</c>). El error, tal cual.
    /// </summary>
    public async Task<Result> AbrirAsync(Guid sesionDeRecaudo, Guid clave, CancellationToken ct)
    {
        var (rige, caja, sesion) = await LeerAsync(sesionDeRecaudo, ct);
        if (sesion is null) return Result.Failure(ErroresDeRecaudo.NoEncontrado("La sesión"));
        if (!rige || caja is not { } registro || sesion.Status != CashSessionState.Open) return Result.Success();
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario || !await segregacion.MismaPersonaAsync(usuario, sesion.CashierUserId, ct))
            return Result.Failure(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var vinculada = await sender.Send(new GetLinkedCashSessionQuery(sesionDeRecaudo), ct);
        if (vinculada.IsSuccess && vinculada.Value is { Open: true }) return Result.Success();
        if ((vinculada.IsSuccess && vinculada.Value is { Open: false }) || await YaEntroAsync(sesionDeRecaudo, ct))
            return Result.Failure(ErroresDeRecaudo.PuntoDeVentaYaCerrado());
        var abierta = await sender.Send(new Inventory.Cash.OpenCashSessionCommand(registro)
        {
            OperationKey = Derivada(clave, "abrir-punto-de-venta"),
            LinkedSessionPublicId = sesionDeRecaudo,
        }, ct);
        return abierta.IsSuccess ? Result.Success() : Result.Failure(abierta.Error);
    }

    /// <summary>
    /// 2026-12-07 (pruebas de cajas): al abrir la sesión de Recaudo, abre la caja del punto de venta vinculada y, si no puede, devuelve el motivo para la
    /// pantalla en vez de callarlo. La sesión de Recaudo queda abierta igual (abrir es otro paso, con su propia transacción) y se reintenta con
    /// <c>POST /{id}/point-of-sale/open</c>. Hasta ese día el resultado se descartaba: con un cajero sin persona y el faltante a su cargo, Recaudo abría y el
    /// punto de venta no, sin aviso. Nulo si abrió o no había nada que abrir.
    /// </summary>
    public async Task<string?> AbrirConLaSesionAsync(Guid sesionDeRecaudo, Guid clave, CancellationToken ct)
    {
        var r = await AbrirAsync(sesionDeRecaudo, clave, ct);
        if (r.IsSuccess) return null;
        logger.LogWarning("Caja única: la caja del punto de venta de la sesión {Sesion} no abrió: {Codigo}", sesionDeRecaudo, r.Error.Code);
        return MotivoSinAbrir(r.Error);
    }

    /// <summary>Qué decirle al cajero cuando la caja del punto de venta no abrió con su sesión: qué falta, con sus palabras.</summary>
    public static string MotivoSinAbrir(Error error) => error.Code switch
    {
        ErroresDeCaja.CashierWithoutPersonCode =>
            "La caja del punto de venta no se abrió: el cajero no tiene persona vinculada y el faltante del arqueo va a su cargo. Vincúlelo en " +
            "Seguridad › Usuarios (campo «Persona») y ábrala con «Abrir la caja del punto de venta».",
        _ => $"La caja del punto de venta no se abrió: {error.Message}",
    };

    /// <summary>
    /// Lo que la caja vinculada recibió y todavía no entró a la sesión, por <c>PaymentMeansId</c> (sólo los medios que se arquean y en positivo): abierta, su
    /// esperado en vivo; cerrada, lo que contó su cierre. Vacío si no hay caja vinculada o si ya entró.
    /// </summary>
    public async Task<(SesionVinculadaDto? Vinculada, bool YaEntro, IReadOnlyDictionary<int, decimal> Pendiente)> PendienteAsync(Guid sesionDeRecaudo,
        CancellationToken ct)
    {
        var leida = await sender.Send(new GetLinkedCashSessionQuery(sesionDeRecaudo), ct);
        if (leida.IsFailure || leida.Value is not { } vinculada) return (null, false, Nada);
        if (await YaEntroAsync(sesionDeRecaudo, ct)) return (vinculada, true, Nada);
        return (vinculada, false, Pendiente(vinculada));
    }

    private static IReadOnlyDictionary<int, decimal> Pendiente(SesionVinculadaDto vinculada) =>
        vinculada.Means.Where(m => m.CountMethod != CashCountMethod.None && m.Expected > 0m)
            .GroupBy(m => m.PaymentMeansId).ToDictionary(g => g.Key, g => g.Sum(m => m.Expected));

    /// <summary>
    /// Antes del arqueo que cierra (o del de la olvidada), en este orden: si lo del punto de venta ya entró, nada más; un medio en negativo, rechazado;
    /// <paramref name="comprobar"/> (el arqueo de Recaudo con lo pendiente, sin escribir); cerrar cuadrada la caja vinculada si sigue abierta, y entrar lo
    /// que contó. Sin caja vinculada no hace nada. Cada escritura con su clave derivada: repetir es inocuo.
    /// </summary>
    public async Task<Result> PrepararCierreAsync(Guid sesionDeRecaudo, Guid clave, Func<IReadOnlyDictionary<int, decimal>, Task<Result>> comprobar,
        CancellationToken ct)
    {
        // 2026-12-04: un traspaso que salió del punto de venta y no alcanzó a entrar a Recaudo entra antes de medir el arqueo.
        var entrados = await EntrarTraspasosAsync(sesionDeRecaudo, ct);
        if (entrados.IsFailure) return entrados;
        var (vinculada, yaEntro, pendiente) = await PendienteAsync(sesionDeRecaudo, ct);
        if (vinculada is null || yaEntro) return Result.Success();
        if (vinculada.Open && vinculada.Means.FirstOrDefault(m => m.CountMethod != CashCountMethod.None && m.Expected < 0m) is { } negativo)
            return Result.Failure(ErroresDeRecaudo.PuntoDeVentaEnNegativo(negativo.Code, negativo.Expected));
        // 2026-11-26: un medio del punto de venta que esta sesión no arquea no entraba a Recaudo y nadie lo contaba; se rechaza con qué hacer.
        var sesion = await db.ReceiptsCashSessions.AsNoTracking().FirstAsync(s => s.PublicId == sesionDeRecaudo, ct);
        var sellados = ValoresSelladosDeLaSesion.De(sesion);
        if (vinculada.Means.FirstOrDefault(m => m.CountMethod != CashCountMethod.None && m.Expected > 0m && sellados.Medio(m.PaymentMeansId) is null) is { } ajeno)
            return Result.Failure(ErroresDeRecaudo.PuntoDeVentaConMedioAjeno(ajeno.Code, ajeno.Expected));

        var comprobado = await comprobar(pendiente);
        if (comprobado.IsFailure) return comprobado;

        if (vinculada.Open)
        {
            var cerrada = await sender.Send(CajaVinculada.Cierre(vinculada, Derivada(clave, "cerrar-punto-de-venta")), ct);
            if (cerrada.IsFailure) return Result.Failure(cerrada.Error);
            var releida = await sender.Send(new GetLinkedCashSessionQuery(sesionDeRecaudo), ct);
            if (releida.IsFailure) return Result.Failure(releida.Error);
            vinculada = releida.Value ?? vinculada;
        }
        return await sender.Send(new RegisterPointOfSaleIntakeCommand(sesionDeRecaudo, vinculada.PublicId,
            vinculada.Means.Where(m => m.CountMethod != CashCountMethod.None).ToList())
        {
            OperationKey = Derivada(clave, "entrar-punto-de-venta"),
        }, ct);
    }

    /// <summary>Las salidas de una sesión de Recaudo que, con «Concentrar», llevan antes el traspaso: entregar a otra caja y llevar a la caja fuerte.</summary>
    public static bool SaleConTraspaso(CashMovementKindR clase) => clase is CashMovementKindR.WithdrawToVault or CashMovementKindR.TransferBetweenBoxes;

    /// <summary>
    /// 2026-12-04 (pedido del dueño, fase 2 de las cajas, <c>Caja.PuntoDeVentaEnRecaudo</c> en «Concentrar»): una salida del efectivo de la sesión de
    /// Recaudo —entregar a la caja principal, llevar a la caja fuerte o consignar al banco (<c>Caja.ConsignacionDesdeLaCaja</c>)— con todo el efectivo de la
    /// caja del punto de venta unida, que pasa antes a la sesión (el traspaso). Sin «Concentrar» en la oficina, sin caja unida abierta o sin efectivo en
    /// ella, sólo la salida. (nuevo)
    /// </summary>
    /// <remarks>
    /// 2026-12-05 (revisión del #416): antes el traspaso se hacía primero y, si la salida se rechazaba, el efectivo quedaba en Recaudo. Ahora, en este orden:
    /// <list type="number">
    /// <item>Una petición que ya se hizo (su clave está confirmada) responde como la primera vez, sin traspasar.</item>
    /// <item>Entran los traspasos que salieron del punto de venta y no alcanzaron a entrar.</item>
    /// <item><paramref name="comprobar"/> con lo que entraría, sin escribir: si la salida se va a rechazar, el efectivo no se mueve.</item>
    /// <item>El traspaso y su entrada, y la salida.</item>
    /// <item>Si algo falla después del traspaso, el efectivo vuelve a la caja del punto de venta (el traspaso inverso) y se responde con el error.</item>
    /// </list>
    /// Cada paso lleva su clave, derivada de la de la petición y de los traspasos que ya tiene la sesión: repetir la petición después de un fallo vuelve a
    /// traspasar, y repetirla a la vez no traspasa dos veces.
    /// </remarks>
    public async Task<Result<T>> ConTraspasoAsync<T>(Guid sesionDeRecaudo, Guid clave, Func<decimal, Task<Result>> comprobar, Func<Task<Result<T>>> salir,
        CancellationToken ct)
    {
        if (await YaSeHizoAsync(clave, ct)) return await salir();
        var porEntrar = await EfectivoPorTraspasarAsync(sesionDeRecaudo, ct);
        if (porEntrar <= 0m) return await salir();
        var pendientes = await EntrarTraspasosAsync(sesionDeRecaudo, ct);
        if (pendientes.IsFailure) return Result.Failure<T>(pendientes.Error);
        var comprobado = await comprobar(porEntrar);
        if (comprobado.IsFailure) return Result.Failure<T>(comprobado.Error);

        var retirado = await sender.Send(new SweepLinkedCashSessionCommand(sesionDeRecaudo)
        {
            OperationKey = await PasoAsync(sesionDeRecaudo, clave, "traspasar-punto-de-venta", ct),
        }, ct);
        if (retirado.IsFailure) return Result.Failure<T>(retirado.Error);
        if (retirado.Value is not { } traspaso) return await salir();

        Result<T> salida;
        try
        {
            var entrado = await EntrarTraspasosAsync(sesionDeRecaudo, ct);
            salida = entrado.IsSuccess ? await salir() : Result.Failure<T>(entrado.Error);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            await DeshacerTraspasoAsync(sesionDeRecaudo, traspaso, clave, ct);
            throw;
        }
        if (salida.IsFailure) await DeshacerTraspasoAsync(sesionDeRecaudo, traspaso, clave, ct);
        return salida;
    }

    /// <summary>
    /// El traspaso inverso de un traspaso cuya salida falló: el efectivo vuelve a la caja del punto de venta que lo dio y sale de Recaudo. Lo que haya quedado
    /// en el contexto de la salida fallida se descarta antes (la transacción ya se revirtió). Si no se puede devolver queda en Recaudo, donde los libros lo
    /// dejan, y se anota: no cambia la respuesta.
    /// </summary>
    private async Task DeshacerTraspasoAsync(Guid sesionDeRecaudo, TraspasoDelPuntoDeVentaDto traspaso, Guid clave, CancellationToken ct)
    {
        try
        {
            db.DescartarCambios();
            if (traspaso.PosSessionPublicId is not { } puntoDeVenta) return;
            var devuelto = await sender.Send(new CoverLinkedCashSessionCommand(puntoDeVenta, traspaso.Amount)
            {
                OperationKey = await PasoAsync(sesionDeRecaudo, clave, "deshacer-traspaso", ct),
            }, ct);
            var entrado = devuelto.IsSuccess ? await EntrarTraspasosAsync(sesionDeRecaudo, ct) : Result.Failure(devuelto.Error);
            if (entrado.IsFailure)
                logger.LogWarning("[CajaUnica.TraspasoSinDeshacer] La salida de la sesión {Sesion} falló y el traspaso {Traspaso} ({Valor}) no volvió al punto de venta: {Codigo}.",
                    sesionDeRecaudo, traspaso.Number, traspaso.Amount, entrado.Error.Code);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "[CajaUnica.TraspasoSinDeshacer] La salida de la sesión {Sesion} falló y el traspaso {Traspaso} ({Valor}) no volvió al punto de venta.",
                sesionDeRecaudo, traspaso.Number, traspaso.Amount);
        }
    }

    /// <summary>
    /// 2026-12-05: la nota que espera aprobación también trae de Recaudo lo que falte antes de que la aprobación la confirme (la confirmación por aprobación
    /// corre dentro de la transacción de la decisión, donde el coordinador no puede enviar). Sólo si la solicitud es de un documento de inventario; para
    /// cualquier otra, o si no es una aprobación, sólo decide. (nuevo)
    /// </summary>
    /// <remarks>
    /// 2026-12-05 (revisión del #416): con la regla de <see cref="ConReintegrosCubiertosAsync{T}"/>: si la decisión no pasa, lo traído vuelve a Recaudo.
    /// </remarks>
    public async Task<Result<T>> ConReintegrosDeLaAprobacionAsync<T>(Guid solicitudPublicId, bool aprueba, Guid clave, Func<Task<Result<T>>> decidir,
        CancellationToken ct)
    {
        if (!aprueba) return await decidir();
        var documento = await db.ApprovalRequests.AsNoTracking()
            .Where(a => a.PublicId == solicitudPublicId && a.SourceType == IngenIA365ERP.Domain.Approvals.ApprovalSourceTypes.InventoryDocument)
            .Select(a => (Guid?)a.SourcePublicId).FirstOrDefaultAsync(ct);
        return documento is { } nota ? await ConReintegrosCubiertosAsync(nota, clave, decidir, ct) : await decidir();
    }

    /// <summary>
    /// 2026-12-05 (pedido del dueño, opción B): confirma una nota de venta que devuelve efectivo desde una caja del punto de venta unida a Recaudo que concentra
    /// su efectivo, trayendo antes de la sesión de Recaudo lo que le falta a la caja (el traspaso inverso): un ingreso del sistema en el punto de venta y su
    /// salida <see cref="CashMovementKindR.ToPointOfSale"/> en Recaudo. Así el punto de venta nunca queda en negativo. Si quien confirma no ve la sesión de
    /// Recaudo, responde eso (<c>Inventory.CreditNote.RefundNeedsReceiptsScope</c>). (nuevo)
    /// </summary>
    /// <remarks>
    /// 2026-12-05 (revisión del #416): si a alguna caja Recaudo tampoco le alcanza, no se trae nada y la confirmación responde con lo que falta
    /// (<c>Inventory.CreditNote.RefundExceedsCash</c>); si la confirmación falla después de traer, lo traído vuelve a Recaudo con un traspaso por ese valor.
    /// Una petición que ya se hizo responde como la primera sin mover nada. Cada paso con su clave, como en <see cref="ConTraspasoAsync{T}"/>.
    /// </remarks>
    public async Task<Result<T>> ConReintegrosCubiertosAsync<T>(Guid notaPublicId, Guid clave, Func<Task<Result<T>>> confirmar, CancellationToken ct)
    {
        if (await YaSeHizoAsync(clave, ct)) return await confirmar();
        var cubiertos = await CubrirReintegrosAsync(notaPublicId, clave, ct);
        if (cubiertos.IsFailure) return Result.Failure<T>(cubiertos.Error);
        if (cubiertos.Value.Count == 0) return await confirmar();

        Result<T> confirmada;
        try
        {
            confirmada = await confirmar();
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            await DevolverReintegrosAsync(cubiertos.Value, clave, ct);
            throw;
        }
        if (confirmada.IsFailure) await DevolverReintegrosAsync(cubiertos.Value, clave, ct);
        return confirmada;
    }

    /// <summary>
    /// Lo que trae de Recaudo para la nota: nada si a alguna caja no le alcanza (la confirmación responde con lo que falta). Si un paso falla, devuelve lo
    /// ya traído y responde el error.
    /// </summary>
    private async Task<Result<IReadOnlyList<(Guid Recaudo, TraspasoDelPuntoDeVentaDto Traido)>>> CubrirReintegrosAsync(Guid notaPublicId, Guid clave,
        CancellationToken ct)
    {
        IReadOnlyList<(Guid, TraspasoDelPuntoDeVentaDto)> nada = [];
        var faltas = await sender.Send(new IngenIA365ERP.Application.Inventory.Sales.GetCashRefundShortfallsQuery(notaPublicId), ct);
        if (faltas.IsFailure) return Result.Failure<IReadOnlyList<(Guid, TraspasoDelPuntoDeVentaDto)>>(faltas.Error);
        foreach (var porSesion in faltas.Value.GroupBy(f => f.ReceiptsSessionPublicId))
        {
            var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, porSesion.Key, seguir: false, ct);
            // Sin acceso a la sesión de Recaudo el sistema no puede traer el efectivo: se dice así, no «su caja de Recaudo no alcanza».
            if (sesion is null)
            {
                var f = porSesion.First();
                return Result.Failure<IReadOnlyList<(Guid, TraspasoDelPuntoDeVentaDto)>>(
                    IngenIA365ERP.Application.Inventory.Sales.ErroresDeVentas.RefundNeedsReceiptsScope(f.CashRegisterCode, f.PaymentMeansCode, f.Available,
                        f.Refund, f.BlindCount));
            }
            if (sesion.Status != CashSessionState.Open) return Result.Success(nada); // la confirmación responde por la caja
            // Aviso sin cerrojo; el traspaso inverso lo vuelve a mirar con la sesión de Recaudo bloqueada y lo ya traído descontado.
            if (await IngenIA365ERP.Application.Inventory.Sales.EfectivoParaReintegros.DisponibleEnRecaudoAsync(db, porSesion.Key, ct)
                < porSesion.Sum(f => f.Shortfall))
                return Result.Success(nada);
        }

        var traidos = new List<(Guid, TraspasoDelPuntoDeVentaDto)>();
        foreach (var f in faltas.Value)
        {
            var traido = await sender.Send(new CoverLinkedCashSessionCommand(f.PosSessionPublicId, f.Shortfall)
            {
                OperationKey = await PasoAsync(f.ReceiptsSessionPublicId, clave, $"cubrir-reintegro:{f.PosSessionPublicId:N}", ct),
            }, ct);
            // Si en el entretanto otro se llevó el efectivo de Recaudo, no se trae nada (vuelve lo ya traído) y la confirmación responde con lo que falta.
            if (traido.IsFailure && traido.Error.Code == IngenIA365ERP.Application.Inventory.Sales.ErroresDeVentas.RefundExceedsCashCode)
            {
                await DevolverReintegrosAsync(traidos, clave, ct);
                return Result.Success(nada);
            }
            if (traido.IsSuccess) traidos.Add((f.ReceiptsSessionPublicId, traido.Value));
            var entrado = traido.IsSuccess ? await EntrarTraspasosAsync(f.ReceiptsSessionPublicId, ct) : Result.Failure(traido.Error);
            if (entrado.IsFailure)
            {
                await DevolverReintegrosAsync(traidos, clave, ct);
                return Result.Failure<IReadOnlyList<(Guid, TraspasoDelPuntoDeVentaDto)>>(entrado.Error);
            }
        }
        return Result.Success<IReadOnlyList<(Guid, TraspasoDelPuntoDeVentaDto)>>(traidos);
    }

    /// <summary>Lo traído para una nota que no se confirmó vuelve a Recaudo: un traspaso de la caja del punto de venta por ese valor. Lo que falle se anota.</summary>
    private async Task DevolverReintegrosAsync(IReadOnlyList<(Guid Recaudo, TraspasoDelPuntoDeVentaDto Traido)> traidos, Guid clave, CancellationToken ct)
    {
        db.DescartarCambios();
        foreach (var (recaudo, traido) in traidos)
        {
            try
            {
                var devuelto = await sender.Send(new SweepLinkedCashSessionCommand(recaudo)
                {
                    Amount = traido.Amount,
                    OperationKey = await PasoAsync(recaudo, clave, $"devolver-reintegro:{traido.PosSessionPublicId:N}", ct),
                }, ct);
                var entrado = devuelto.IsSuccess ? await EntrarTraspasosAsync(recaudo, ct) : Result.Failure(devuelto.Error);
                if (entrado.IsFailure)
                    logger.LogWarning("[CajaUnica.ReintegroSinDevolver] La nota no se confirmó y lo traído de la sesión {Sesion} ({Traido}, {Valor}) no volvió a Recaudo: {Codigo}.",
                        recaudo, traido.Number, traido.Amount, entrado.Error.Code);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                db.DescartarCambios();
                logger.LogWarning(ex, "[CajaUnica.ReintegroSinDevolver] La nota no se confirmó y lo traído de la sesión {Sesion} ({Traido}, {Valor}) no volvió a Recaudo.",
                    recaudo, traido.Number, traido.Amount);
            }
        }
    }

    /// <summary>
    /// 2026-12-05: el efectivo de la caja del punto de venta unida que <see cref="ConTraspasoAsync{T}"/> traería a la sesión (cero sin «Concentrar», sin caja
    /// unida abierta, con la sesión cerrada o si la sesión no recibe ese medio). Para mostrar el tope antes de la salida; la salida lo vuelve a contar. (nuevo)
    /// </summary>
    /// <remarks>
    /// 2026-12-05 (revisión del #416): la cifra la da el punto de venta con el mismo criterio con que traspasa (<see cref="GetLinkedCashToSweepQuery"/>: el
    /// medio efectivo principal); antes sumaba todos los medios de la clase efectivo y, con dos, mostraba más de lo que pasaba.
    /// </remarks>
    public async Task<decimal> EfectivoPorTraspasarAsync(Guid sesionDeRecaudo, CancellationToken ct)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, sesionDeRecaudo, seguir: false, ct);
        if (sesion is null || sesion.Status != CashSessionState.Open) return 0m;
        var (oficina, _) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        if (!await PuntoDeVentaEnRecaudo.OficinaConcentraAsync(db, parametros, oficina, reloj.HoyLocal, ct)) return 0m;
        var porTraspasar = await sender.Send(new GetLinkedCashToSweepQuery(sesionDeRecaudo), ct);
        if (porTraspasar.IsFailure || porTraspasar.Value is not { Amount: > 0m } efectivo) return 0m;
        // El traspaso entra a la sesión por ese medio: si la sesión no lo tiene sellado no entraría, así que no se cuenta ni se traspasa.
        return ValoresSelladosDeLaSesion.De(sesion).Medio(efectivo.PaymentMeansId) is null ? 0m : efectivo.Amount;
    }

    /// <summary>¿La petición con esta clave ya se hizo? Su resultado quedó guardado: repetirla responde igual y no hay que traspasar.</summary>
    private Task<bool> YaSeHizoAsync(Guid clave, CancellationToken ct) =>
        db.OperationKeys.AsNoTracking().IgnoreQueryFilters().AnyAsync(k => k.Key == clave && k.ResultJson != null, ct);

    /// <summary>
    /// La clave de un paso: la de la petición, el paso y cuántos traspasos tiene ya la sesión. Así, la misma petición repetida a la vez da la misma clave (no
    /// mueve dos veces) y repetida después de un fallo, que ya dejó su traspaso y su inverso, da otra (vuelve a mover).
    /// </summary>
    private async Task<Guid> PasoAsync(Guid sesionDeRecaudo, Guid clave, string paso, CancellationToken ct)
    {
        var hechos = await sender.Send(new ListLinkedSweepsQuery(sesionDeRecaudo), ct);
        return Derivada(clave, $"{paso}:{(hechos.IsSuccess ? hechos.Value.Count : 0)}");
    }

    /// <summary>Los traspasos de la caja unida que todavía no entraron a la sesión de Recaudo, cada uno con su clave (la del documento).</summary>
    private async Task<Result> EntrarTraspasosAsync(Guid sesionDeRecaudo, CancellationToken ct)
    {
        var traspasos = await sender.Send(new ListLinkedSweepsQuery(sesionDeRecaudo), ct);
        if (traspasos.IsFailure) return Result.Failure(traspasos.Error);
        if (traspasos.Value.Count == 0) return Result.Success();
        var ids = traspasos.Value.Select(t => (Guid?)t.DocumentPublicId).ToList();
        var entrados = await db.CashMovements.AsNoTracking().Where(m => ids.Contains(m.PosMovementDocumentPublicId))
            .Select(m => m.PosMovementDocumentPublicId).ToListAsync(ct);
        foreach (var t in traspasos.Value.Where(t => !entrados.Contains(t.DocumentPublicId)))
        {
            var entrado = await sender.Send(new RegisterPointOfSaleSweepCommand(sesionDeRecaudo, t)
            {
                OperationKey = Derivada(t.DocumentPublicId, "entrar-traspaso"),
            }, ct);
            if (entrado.IsFailure) return entrado;
        }
        return Result.Success();
    }

    /// <summary>
    /// Para la pantalla: si rige, la caja del punto de venta y lo que recibió y todavía no entró a Recaudo (lo que ya entró está en lo esperado de Recaudo).
    /// Con arqueo ciego, sin cifras.
    /// </summary>
    public async Task<Result<CajaUnicaDto>> EstadoAsync(Guid sesionDeRecaudo, CancellationToken ct)
    {
        var (rige, caja, sesion) = await LeerAsync(sesionDeRecaudo, ct);
        if (sesion is null) return Result.Failure<CajaUnicaDto>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var (vinculada, _, pendiente) = await PendienteAsync(sesionDeRecaudo, ct);
        // 2026-12-03: el cierre ciego puede ocultar sólo el efectivo; los demás medios llevan su cifra.
        var ciego = await CierreCiego.AlcanceAsync(parametros, ValoresSelladosDeLaSesion.De(sesion).BlindCount, reloj.HoyLocal, ct);
        var medios = vinculada is null
            ? []
            : vinculada.Means.Where(m => pendiente.ContainsKey(m.PaymentMeansId)).GroupBy(m => m.PaymentMeansId)
                .Select(g => new CajaUnicaMedioDto(g.First().PaymentMeansPublicId, g.First().Code,
                    CierreCiego.Oculta(ciego, g.First().Class == PaymentMeansClass.Cash) ? null : pendiente[g.Key])).ToList();
        // 2026-12-01 (pedido del dueño): lo vendido a crédito en el punto de venta, informativo en el arqueo (no entra a la caja ni se cuenta).
        var creditos = vinculada is null
            ? []
            : vinculada.Means.Where(m => IngenIA365ERP.Domain.Sales.Payments.ClasesDeMedio.EsCredito(m.Class) && m.Expected != 0m).GroupBy(m => m.PaymentMeansId)
                .Select(g => new CajaUnicaMedioDto(g.First().PaymentMeansPublicId, g.First().Code, g.Sum(x => x.Expected))).ToList();
        return Result.Success(new CajaUnicaDto(rige, caja, vinculada?.PublicId, vinculada?.CashRegisterCode, vinculada?.PointOfSaleName,
            vinculada?.Open ?? false, medios, creditos));
    }

    /// <summary>Una clave de operación por paso, derivada de la de la petición: la misma petición repetida da las mismas claves.</summary>
    public static Guid Derivada(Guid clave, string paso)
    {
        var bytes = MD5.HashData([.. clave.ToByteArray(), .. System.Text.Encoding.UTF8.GetBytes(paso)]);
        return new Guid(bytes);
    }
}
