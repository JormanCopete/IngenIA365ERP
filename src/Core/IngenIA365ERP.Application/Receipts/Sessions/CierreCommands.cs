using System.Globalization;
using System.Security.Cryptography;
using FluentValidation;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Approvals;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Approvals;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Sessions;

// Feature 015, US2 (T0093; FR-031 a FR-034, FR-183, FR-184; D6, D7, Q7; contracts/api.md §3): registrar lo contado y cerrar, aprobar una diferencia por
// otra persona, cerrar la sesión olvidada con testigo, ajustar una sesión cerrada, el arqueo sorpresivo y el cierre del día del punto. Una sesión cerrada no
// se reabre. (nuevo)

/// <summary>El permiso con monto para aprobar diferencias de arqueo.</summary>
internal static class PermisosDeCaja
{
    public const string AprobarDiferencia = "Receipts.Count.ApproveDifference";
}

/// <summary>
/// <c>POST /api/receipts/sessions/{id}/count</c> (<c>Receipts.Session.Close</c>): registra lo contado por medio (con arqueo ciego, sin haber visto lo
/// esperado) y cierra: sin diferencias sobre la tolerancia, <c>Closed</c>; con ellas, <c>ClosedWithDifferencePending</c> hasta que otra persona las apruebe.
/// (nuevo)
/// </summary>
/// <remarks>2026-12-03: con <see cref="CashOut"/>, el efectivo contado sale al cerrar a la caja principal (queda por recibir) o a la caja fuerte
/// (<see cref="SalidaDelEfectivoAlCerrar"/>). Sin él, queda en la caja.</remarks>
public sealed record RegisterClosingCountCommand(Guid SessionPublicId, IReadOnlyList<ConteoDeMedioDto> Means, SalidaDelEfectivoDto? CashOut = null)
    : IRequest<Result<CashCountDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class RegisterClosingCountCommandValidator : AbstractValidator<RegisterClosingCountCommand>
{
    public RegisterClosingCountCommandValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.Means).NotNull();
        RuleForEach(x => x.Means).ChildRules(m => m.RuleFor(c => c.Reason).MaximumLength(500));
        RuleFor(x => x.CashOut!.Destination).IsInEnum().When(x => x.CashOut is not null).WithMessage("Elija a dónde va el efectivo al cerrar.");
    }
}

public sealed class RegisterClosingCountCommandHandler(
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
    EmisionDeRecaudo emision,
    ISender sender) : IRequestHandler<RegisterClosingCountCommand, Result<CashCountDto>>
{
    public async Task<Result<CashCountDto>> Handle(RegisterClosingCountCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<CashCountDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var previa = await PrecondicionesDelCierre.DelArqueoAsync(db, alcance, parametros, segregacion, reloj, request.SessionPublicId, usuario, seguir: true, ct,
            sender);
        if (previa.IsFailure) return Result.Failure<CashCountDto>(previa.Error);
        var (sesion, olvidada) = (previa.Value.Sesion, previa.Value.Olvidada);
        // 2026-12-03: a dónde va el efectivo al cerrar, validado antes de escribir.
        var salida = await SalidaDelEfectivoAlCerrar.PrepararAsync(db, parametros, segregacion, sesion, request.CashOut, request.Means, usuario, reloj.HoyLocal, ct);
        if (salida.IsFailure) return Result.Failure<CashCountDto>(salida.Error);
        var principal = salida.Value?.Principal;

        // Cerrojos: setup → día (compartido) → sesiones por Id → bóveda.
        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto,
            new[] { sesion.CollectionPointDayId, principal?.CollectionPointDayId ?? sesion.CollectionPointDayId }.Distinct().Select(i => (long)i).ToList(),
            exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones,
            new[] { sesion.Id, principal?.Id ?? sesion.Id }.Distinct().OrderBy(i => i).Select(i => (long)i).ToList(), ct: ct);
        if (salida.Value?.Boveda is { } boveda) await cerrojo.BloquearAsync(NivelDeRecaudo.Boveda, TablasDeRecaudo.Bovedas, [boveda.Id], ct: ct);
        if (principal is not null
            && await db.ReceiptsCashSessions.AsNoTracking().Where(s => s.Id == principal.Id).Select(s => s.Status).FirstAsync(ct)
                is not (CashSessionState.Open or CashSessionState.ForgottenOpen))
            return Result.Failure<CashCountDto>(ErroresDeRecaudo.MovimientoInvalido(
                "La caja principal acaba de cerrar: deje el efectivo en la caja o llévelo a la caja fuerte."));

        var registrado = await arqueos.RegistrarAsync(sesion, olvidada ? CashCountKind.Deferred : CashCountKind.Closing, request.Means, usuario, null, null, reloj.UtcNow, ct);
        if (registrado.IsFailure) return Result.Failure<CashCountDto>(registrado.Error);
        var dto = await CierreDeSesion.CerrarAsync(db, arqueos, alertas, sesion, registrado.Value, usuario, reloj, ct);
        if (salida.Value is { } plan)
        {
            var salio = await SalidaDelEfectivoAlCerrar.RegistrarAsync(db, numerador, emision, reloj, sesion, plan, usuario, ct);
            if (salio.IsFailure) return Result.Failure<CashCountDto>(salio.Error);
        }
        if (olvidada)
            await alertas.AtenderPorProcesoAsync($"Recaudo.SesionOlvidada:{sesion.PublicId:N}", "Sesión olvidada cerrada por su cajero con arqueo diferido.", ct);
        return Result.Success(dto);
    }
}

/// <summary>Lo común de cerrar una sesión con su arqueo. (nuevo)</summary>
internal static class CierreDeSesion
{
    /// <summary>El motivo con que queda aprobada la diferencia que resuelve el arqueo sencillo al cerrar.</summary>
    public const string MotivoDelArqueoSencillo = "Resuelta al cerrar: arqueo sencillo (Caja.ArqueoEstricto apagado).";

    public static async Task<CashCountDto> CerrarAsync(IApplicationDbContext db, ArqueosDeSesion arqueos, IAlertas alertas, CashSession sesion,
        ArqueosDeSesion.ArqueoRegistrado registrado, int cerro, IDateTimeService reloj, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        foreach (var linea in registrado.Lineas.Where(l => l.Difference != 0m && l.WithinTolerance))
            await arqueos.AplicarDiferenciaAsync(linea, sesion, cerro, hoy, ct);
        // 2026-11-24 (pedido del dueño): con el arqueo sencillo la diferencia sobre la tolerancia queda resuelta al cerrar, con su motivo y el faltante al
        // gasto, sin que otra persona la apruebe. Queda aprobada por quien cerró y lo dice el motivo de la aprobación.
        if (!registrado.Estricto)
            foreach (var linea in registrado.Lineas.Where(l => l.PorAprobar))
            {
                linea.ApprovedByUserId = cerro;
                linea.ApprovedAt = reloj.UtcNow;
                linea.ApprovalReason = MotivoDelArqueoSencillo;
                await arqueos.AplicarDiferenciaAsync(linea, sesion, cerro, hoy, ct);
            }
        var pendiente = registrado.Lineas.Any(l => l.PorAprobar);
        sesion.Status = pendiente ? CashSessionState.ClosedWithDifferencePending : CashSessionState.Closed;
        sesion.ClosedAt = reloj.UtcNow;
        sesion.ClosedByUserId = cerro;
        await db.SaveChangesAsync(ct);
        await SesionesDeCaja.ProyectarAsync(db, sesion, ct);
        await db.SaveChangesAsync(ct);
        if (pendiente) await AlertarDiferenciaPorAprobarAsync(db, alertas, sesion, registrado.Resultado.MontoAAprobar, ct);
        return await SesionesDeCaja.ArqueoDtoAsync(db, registrado.Arqueo, sesion.Status, ct);
    }

    /// <summary>La alerta de la diferencia sobre la tolerancia que tiene que aprobar otra persona (arqueo estricto).</summary>
    public static async Task AlertarDiferenciaPorAprobarAsync(IApplicationDbContext db, IAlertas alertas, CashSession sesion, decimal monto, CancellationToken ct)
    {
        var oficina = await (from c in db.CashBoxes.AsNoTracking()
                             join p in db.CollectionPoints.AsNoTracking() on c.CollectionPointId equals p.Id
                             join b in db.Branches.AsNoTracking() on p.BranchId equals b.Id
                             where c.Id == sesion.CashBoxId
                             select b.PublicId).FirstOrDefaultAsync(ct);
        await alertas.LevantarAsync(new AlertaALevantar(TiposDeAlerta.RecaudoDiferenciaPorAprobar, "Diferencia de arqueo por aprobar",
            string.Create(CultureInfo.InvariantCulture, $"La sesión cerró con diferencias sobre la tolerancia por {monto:N0}."),
            "CashSession", sesion.PublicId, DedupKey: ClaveDeLaAlerta(sesion), ModuloDeOrigen: "Receipts",
            ScopeBranchPublicId: oficina), ct);
    }

    /// <summary>La clave de la alerta de la diferencia por aprobar de una sesión.</summary>
    public static string ClaveDeLaAlerta(CashSession sesion) => $"Recaudo.DiferenciaPorAprobar:{sesion.PublicId:N}";
}

/// <summary>
/// <c>POST /api/receipts/sessions/{id}/differences/{lineId}/approve</c> (<c>Receipts.Count.ApproveDifference</c>, con monto): otra persona —ni el cajero, ni
/// quien contó, ni el testigo— aprueba con motivo la diferencia sobre la tolerancia y decide el tratamiento del faltante (cuenta por cobrar al cajero o gasto;
/// el defecto es el sellado de <c>Caja.TratamientoFaltante</c>). Aprobada la última, la sesión queda <c>Closed</c>. Emite <c>DiferenciaDeArqueoAprobada</c>.
/// (nuevo)
/// </summary>
public sealed record ApproveCountDifferenceCommand(Guid SessionPublicId, Guid LinePublicId, string Reason, CountTreatment? Treatment = null)
    : IRequest<Result<CashCountDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class ApproveCountDifferenceCommandValidator : AbstractValidator<ApproveCountDifferenceCommand>
{
    public ApproveCountDifferenceCommandValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.LinePublicId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Escriba el motivo de la aprobación.").MaximumLength(500);
    }
}

public sealed class ApproveCountDifferenceCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    SegregacionDeRecaudo segregacion,
    ArqueosDeSesion arqueos,
    IAlertas alertas,
    ParametrosDeCaja parametros) : IRequestHandler<ApproveCountDifferenceCommand, Result<CashCountDto>>
{
    public async Task<Result<CashCountDto>> Handle(ApproveCountDifferenceCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } aprobador) return Result.Failure<CashCountDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var hoy = reloj.HoyLocal;
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: true, ct);
        if (sesion is null) return Result.Failure<CashCountDto>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var linea = await (from l in db.ReceiptsCashCountLines
                           join c in db.ReceiptsCashCounts on l.CashCountId equals c.Id
                           where l.PublicId == request.LinePublicId && c.CashSessionId == sesion.Id && c.ReplacedAt == null
                           select l).FirstOrDefaultAsync(ct);
        if (linea is null) return Result.Failure<CashCountDto>(ErroresDeRecaudo.NoEncontrado("La línea del arqueo"));
        if (!linea.PorAprobar || sesion.Status != CashSessionState.ClosedWithDifferencePending)
            return Result.Failure<CashCountDto>(ErroresDeRecaudo.LineaSinDiferenciaPendiente());
        var arqueo = await db.ReceiptsCashCounts.AsNoTracking().FirstAsync(c => c.Id == linea.CashCountId, ct);

        var participantes = new List<int> { sesion.CashierUserId, arqueo.CountedByUserId };
        if (arqueo.WitnessUserId is { } testigo) participantes.Add(testigo);
        if (sesion.ClosedByUserId is { } cerro) participantes.Add(cerro);
        // 2026-11-16 (pedido del dueño): con Caja.CajeroApruebaSuDiferencia, en la cooperativa donde una sola persona atiende la caja, quien contó o cerró
        // aprueba su propia diferencia con motivo; el tope del permiso sigue rigiendo y la aprobación queda con su nombre en la línea y en el hecho.
        // 2026-12-03 (feature 031): con Caja.UnaPersonaHaceTodo también (EvaluarAsync ya no lo impide).
        if ((await segregacion.EvaluarAsync(aprobador, participantes, ct)).Impide
            && !await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaCajeroApruebaSuDiferencia, hoy, ct))
            return Result.Failure<CashCountDto>(ErroresDeRecaudo.AutoaprobacionDeArqueo());
        var monto = Math.Abs(linea.Difference);
        if (await LimitesDePermisoPorUsuario.DeAsync(db, aprobador, PermisosDeCaja.AprobarDiferencia, hoy, ct) is { } maximo && maximo < monto)
            return Result.Failure<CashCountDto>(ErroresDeRecaudo.AtribucionDeArqueoInsuficiente(maximo, monto));

        if (request.Treatment is { } tratamiento)
        {
            var valido = linea.Difference > 0m
                ? tratamiento == CountTreatment.Surplus
                : tratamiento is CountTreatment.CashierReceivable or CountTreatment.Expense;
            if (!valido) return Result.Failure<CashCountDto>(ErroresDeRecaudo.TratamientoInvalido());
        }
        // 2026-12-04: la diferencia de un medio bancario sin cuenta propia se rechaza aquí, antes de emitir, no después en Contabilidad.
        var cuenta = await arqueos.ComprobarCuentaDelMedioAsync(sesion, linea.PaymentMeansId, ct);
        if (cuenta.IsFailure) return Result.Failure<CashCountDto>(cuenta.Error);

        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId], exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones, [sesion.Id], ct: ct);

        // La aprobación se escribe una sola vez en la línea ([EscrituraUnica]); el tratamiento elegido viaja en el hecho y en su efecto.
        linea.ApprovedByUserId = aprobador;
        linea.ApprovedAt = reloj.UtcNow;
        linea.ApprovalReason = request.Reason.Trim();
        var efecto = request.Treatment is { } elegido && elegido != linea.Treatment ? CopiaConTratamiento(linea, elegido) : linea;
        await arqueos.AplicarDiferenciaAsync(efecto, sesion, aprobador, hoy, ct);

        var quedan = await (from l in db.ReceiptsCashCountLines
                            join c in db.ReceiptsCashCounts on l.CashCountId equals c.Id
                            where c.CashSessionId == sesion.Id && c.ReplacedAt == null && l.Id != linea.Id && l.Difference != 0m && !l.WithinTolerance
                                  && l.ApprovedAt == null
                            select l.Id).AnyAsync(ct);
        if (!quedan)
        {
            sesion.Status = CashSessionState.Closed;
            await alertas.AtenderPorProcesoAsync(CierreDeSesion.ClaveDeLaAlerta(sesion), "Diferencias aprobadas.", ct);
        }
        await db.SaveChangesAsync(ct);
        return Result.Success(await SesionesDeCaja.ArqueoDtoAsync(db, arqueo, sesion.Status, ct));
    }

    /// <summary>
    /// La línea es un hecho y su tratamiento no se reescribe: el aprobador que elige otro tratamiento lo aplica sobre una copia sin seguimiento (con el mismo
    /// Id y PublicId), y el hecho y la cuenta por cobrar o el gasto llevan el elegido (DT §2.7).
    /// </summary>
    private static CashCountLine CopiaConTratamiento(CashCountLine l, CountTreatment tratamiento) => new()
    {
        Id = l.Id,
        PublicId = l.PublicId,
        CashCountId = l.CashCountId,
        PaymentMeansId = l.PaymentMeansId,
        Method = l.Method,
        Expected = l.Expected,
        Counted = l.Counted,
        Difference = l.Difference,
        Tolerance = l.Tolerance,
        WithinTolerance = l.WithinTolerance,
        Reason = l.Reason,
        Treatment = tratamiento,
        ApprovalRequestPublicId = l.ApprovalRequestPublicId,
        ApprovedByUserId = l.ApprovedByUserId,
        ApprovedAt = l.ApprovedAt,
        ApprovalReason = l.ApprovalReason,
    };
}

/// <summary>
/// <c>POST /api/receipts/sessions/{id}/close-forgotten</c> (<c>Receipts.Session.CloseForgotten</c>): el supervisor cierra la sesión olvidada con un arqueo
/// diferido y un testigo, otra persona que él y que el cajero (FR-034). Una diferencia sobre la tolerancia la aprueba un tercero. (nuevo)
/// </summary>
public sealed record CloseForgottenSessionCommand(Guid SessionPublicId, Guid? WitnessUserPublicId, IReadOnlyList<ConteoDeMedioDto> Means)
    : IRequest<Result<CashCountDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class CloseForgottenSessionCommandValidator : AbstractValidator<CloseForgottenSessionCommand>
{
    public CloseForgottenSessionCommandValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.Means).NotNull();
    }
}

public sealed class CloseForgottenSessionCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    SegregacionDeRecaudo segregacion,
    ArqueosDeSesion arqueos,
    IAlertas alertas,
    ParametrosDeCaja parametros) : IRequestHandler<CloseForgottenSessionCommand, Result<CashCountDto>>
{
    public async Task<Result<CashCountDto>> Handle(CloseForgottenSessionCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } supervisor) return Result.Failure<CashCountDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var previa = await PrecondicionesDelCierre.DeLaOlvidadaAsync(db, alcance, parametros, segregacion, reloj, request.SessionPublicId,
            request.WitnessUserPublicId, supervisor, seguir: true, ct);
        if (previa.IsFailure) return Result.Failure<CashCountDto>(previa.Error);
        var (sesion, idTestigo) = (previa.Value.Sesion, previa.Value.Testigo);

        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId], exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones, [sesion.Id], ct: ct);

        var registrado = await arqueos.RegistrarAsync(sesion, CashCountKind.Deferred, request.Means, supervisor, idTestigo, null, reloj.UtcNow, ct);
        if (registrado.IsFailure) return Result.Failure<CashCountDto>(registrado.Error);
        sesion.WitnessUserId = idTestigo;
        var dto = await CierreDeSesion.CerrarAsync(db, arqueos, alertas, sesion, registrado.Value, supervisor, reloj, ct);
        await alertas.AtenderPorProcesoAsync($"Recaudo.SesionOlvidada:{sesion.PublicId:N}", "Sesión cerrada con arqueo diferido.", ct);
        return Result.Success(dto);
    }
}

/// <summary>
/// Lo que se comprueba antes de arquear para cerrar, sin tocar nada (2026-11-25): lo comparten los comandos del cierre y la comprobación previa de la caja
/// única (<see cref="CheckClosingCountQuery"/>), así la comprobación y el cierre deciden lo mismo. (nuevo)
/// </summary>
internal static class PrecondicionesDelCierre
{
    /// <summary>El arqueo de cierre de <c>POST …/count</c>: la sesión abierta y operable, o la olvidada que su cajero puede cerrar.</summary>
    public static async Task<Result<(CashSession Sesion, bool Olvidada)>> DelArqueoAsync(IApplicationDbContext db, IAlcanceDeRecaudo alcance,
        ParametrosDeCaja parametros, SegregacionDeRecaudo segregacion, IDateTimeService reloj, Guid sesionPublicId, int usuario, bool seguir, CancellationToken ct,
        ISender? sender = null)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, sesionPublicId, seguir, ct);
        if (sesion is null) return Falla(ErroresDeRecaudo.NoEncontrado("La sesión"));
        // 2026-11-16 (pedido del dueño): con Caja.CajeroCierraSuSesionOlvidada, el mismo cajero cierra su sesión olvidada —en las cooperativas pequeñas una
        // sola persona atiende la caja—; queda como arqueo diferido sin testigo y atiende la alerta de la sesión olvidada. Sin el parámetro, la cierra el
        // supervisor con testigo (CloseForgottenSessionCommand).
        var olvidada = sesion.Status == CashSessionState.ForgottenOpen;
        if (olvidada)
        {
            if (!await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaCajeroCierraSuSesionOlvidada, reloj.HoyLocal, ct)
                && await ArqueoEstricto.EsAsync(parametros, reloj.HoyLocal, ct))
                return Falla(ErroresDeRecaudo.OlvidadaLaCierraElSupervisor());
            if (!await segregacion.MismaPersonaAsync(usuario, sesion.CashierUserId, ct))
                return Falla(ErroresDeRecaudo.OlvidadaLaCierraElSupervisor());
        }
        else
        {
            var operable = SesionesDeCaja.Operable(sesion);
            if (operable.IsFailure) return Falla(operable.Error);
        }
        // 2026-12-01, Caja.EntregaConConfirmacion: ninguna de las dos cajas cierra con entregas por recibir.
        if (await EntregasEntreCajas.BloqueoDelCierreAsync(db, sesion.Id, ct) is { } bloqueo) return Falla(ErroresDeRecaudo.MovimientoInvalido(bloqueo));
        // 2026-12-03 (pedido del dueño): la caja principal tampoco cierra con retiros del punto de venta por recibir (Caja.PuntoDeVentaEntregaALaCajaPrincipal).
        // 2026-12-17 (pedido del dueño): tampoco cuando su cajero la cierra olvidada, al día siguiente; hasta ese día cerraba y la entrega quedaba sin recibir.
        if (sender is not null && await EntregasDelPuntoDeVenta.BloqueoDelCierreAsync(db, sender, parametros, sesion, ct) is { } delPunto)
            return Falla(ErroresDeRecaudo.MovimientoInvalido(delPunto));
        return Result.Success((sesion, olvidada));

        static Result<(CashSession, bool)> Falla(Error e) => Result.Failure<(CashSession, bool)>(e);
    }

    /// <summary>La sesión olvidada que cierra un supervisor (<c>POST …/close-forgotten</c>) y su testigo.</summary>
    public static async Task<Result<(CashSession Sesion, int? Testigo)>> DeLaOlvidadaAsync(IApplicationDbContext db, IAlcanceDeRecaudo alcance,
        ParametrosDeCaja parametros, SegregacionDeRecaudo segregacion, IDateTimeService reloj, Guid sesionPublicId, Guid? testigoPublicId, int supervisor,
        bool seguir, CancellationToken ct)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, sesionPublicId, seguir, ct);
        if (sesion is null) return Falla(ErroresDeRecaudo.NoEncontrado("La sesión"));
        if (sesion.Status != CashSessionState.ForgottenOpen) return Falla(ErroresDeRecaudo.NoEsOlvidada());
        // 2026-11-24: con el arqueo sencillo (Caja.ArqueoEstricto apagado) el testigo es opcional; si viene, sigue siendo otra persona.
        var estricto = await ArqueoEstricto.EsAsync(parametros, reloj.HoyLocal, ct);
        int? idTestigo = null;
        if (testigoPublicId is { } pedido && pedido != Guid.Empty)
        {
            idTestigo = await db.Users.AsNoTracking().Where(u => u.PublicId == pedido).Select(u => (int?)u.Id).FirstOrDefaultAsync(ct);
            if (idTestigo is not { } t || await segregacion.AlgunaEsLaMismaAsync(t, [supervisor, sesion.CashierUserId], ct))
                return Falla(ErroresDeRecaudo.TestigoRequerido());
        }
        if (estricto && (idTestigo is null || await segregacion.MismaPersonaAsync(supervisor, sesion.CashierUserId, ct)))
            return Falla(ErroresDeRecaudo.TestigoRequerido());
        if (await EntregasEntreCajas.BloqueoDelCierreAsync(db, sesion.Id, ct) is { } bloqueo) return Falla(ErroresDeRecaudo.MovimientoInvalido(bloqueo));
        return Result.Success((sesion, idTestigo));

        static Result<(CashSession, int?)> Falla(Error e) => Result.Failure<(CashSession, int?)>(e);
    }
}

/// <summary>
/// 2026-11-25, caja única: ¿el arqueo de cierre (o el de la olvidada, con <see cref="Forgotten"/>) pasaría, contando lo que la caja vinculada del punto de
/// venta recibió y todavía no entró a Recaudo (<see cref="FromPointOfSale"/>, por <c>PaymentMeansId</c>)? Lo pregunta el coordinador antes de cerrar esa
/// caja; no escribe nada ni deja auditoría. Sin ruta. (nuevo)
/// </summary>
public sealed record CheckClosingCountQuery(Guid SessionPublicId, IReadOnlyList<ConteoDeMedioDto> Means, bool Forgotten, Guid? WitnessUserPublicId,
    IReadOnlyDictionary<int, decimal> FromPointOfSale) : IRequest<Result>;

public sealed class CheckClosingCountQueryValidator : AbstractValidator<CheckClosingCountQuery>
{
    public CheckClosingCountQueryValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.Means).NotNull();
        RuleForEach(x => x.Means).ChildRules(m => m.RuleFor(c => c.Reason).MaximumLength(500));
    }
}

public sealed class CheckClosingCountQueryHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ArqueosDeSesion arqueos,
    ParametrosDeCaja parametros,
    SegregacionDeRecaudo segregacion,
    ISender sender) : IRequestHandler<CheckClosingCountQuery, Result>
{
    public async Task<Result> Handle(CheckClosingCountQuery request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure(ErroresDeRecaudo.NoEncontrado("El usuario"));
        CashSession sesion;
        if (request.Forgotten)
        {
            var previa = await PrecondicionesDelCierre.DeLaOlvidadaAsync(db, alcance, parametros, segregacion, reloj, request.SessionPublicId,
                request.WitnessUserPublicId, usuario, seguir: false, ct);
            if (previa.IsFailure) return Result.Failure(previa.Error);
            sesion = previa.Value.Sesion;
        }
        else
        {
            var previa = await PrecondicionesDelCierre.DelArqueoAsync(db, alcance, parametros, segregacion, reloj, request.SessionPublicId, usuario,
                seguir: false, ct, sender);
            if (previa.IsFailure) return Result.Failure(previa.Error);
            sesion = previa.Value.Sesion;
        }
        return await arqueos.ComprobarAsync(sesion, request.Means, request.FromPointOfSale, ct);
    }
}

/// <summary>
/// <c>POST /api/receipts/sessions/{id}/adjustments</c> (<c>Receipts.Session.Adjust</c>): el ajuste de una sesión <c>Closed</c> —corrige lo contado o el medio—
/// con soporte, aprobado por un aprobador presente que no es quien lo registra ni el cajero (US2-5). La sesión no se reabre. Emite
/// <c>AjusteDeSesionRegistrado</c> enlazado con la diferencia que corrige. (nuevo)
/// </summary>
public sealed record RegisterSessionAdjustmentCommand(
    Guid SessionPublicId,
    SessionAdjustmentKind Kind,
    Guid PaymentMeansPublicId,
    decimal Amount,
    string Reason,
    Guid? SupportAttachmentPublicId) : IRequest<Result<CashSessionAdjustmentDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }

    [System.Text.Json.Serialization.JsonIgnore] public Guid? ApprovalRequestPublicId { get; init; }
}

public sealed class RegisterSessionAdjustmentCommandValidator : AbstractValidator<RegisterSessionAdjustmentCommand>
{
    public RegisterSessionAdjustmentCommandValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.PaymentMeansPublicId).NotEmpty();
        RuleFor(x => x.Amount).NotEqual(0m).WithMessage("El ajuste tiene un valor distinto de cero.");
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public sealed class RegisterSessionAdjustmentCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    NumeradorDeRecaudo numerador,
    AprobacionPresenteEnCaja aprobacion,
    EmisionDeRecaudo emision,
    ParametrosDeCaja parametros) : IRequestHandler<RegisterSessionAdjustmentCommand, Result<CashSessionAdjustmentDto>>
{
    public async Task<Result<CashSessionAdjustmentDto>> Handle(RegisterSessionAdjustmentCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<CashSessionAdjustmentDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var hoy = reloj.HoyLocal;
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure<CashSessionAdjustmentDto>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        if (sesion.Status != CashSessionState.Closed) return Result.Failure<CashSessionAdjustmentDto>(ErroresDeRecaudo.SesionNoCerrada());
        // 2026-11-24: el soporte lo exige sólo el arqueo estricto (Caja.ArqueoEstricto).
        if (request.SupportAttachmentPublicId is null && await ArqueoEstricto.EsAsync(parametros, hoy, ct))
            return Result.Failure<CashSessionAdjustmentDto>(ErroresDeRecaudo.SoporteRequerido());
        var medio = ValoresSelladosDeLaSesion.De(sesion).Means.FirstOrDefault(m => m.PublicId == request.PaymentMeansPublicId);
        if (medio is null) return Result.Failure<CashSessionAdjustmentDto>(ErroresDeRecaudo.NoEncontrado("El medio de la sesión"));

        var obtenida = await aprobacion.ExigirAsync(new PedidoDeAprobacionPresente(
            ApprovalSubjects.CashSessionAdjustment, sesion.PublicId, $"Ajuste de {request.Amount:N0} en {medio.Code}", Math.Abs(request.Amount), hoy,
            HuellaDeRecibo.Calcular(new { request.Kind, medio.PublicId, request.Amount }), null, [sesion.CashierUserId],
            request.ApprovalRequestPublicId), ct);
        if (obtenida.IsFailure) return Result.Failure<CashSessionAdjustmentDto>(obtenida.Error);

        var (_, punto) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId], exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones, [sesion.Id], ct: ct);

        // El hecho de la diferencia que corrige: la de la línea del medio en el arqueo que cerró la sesión, si la tuvo.
        var lineaPublicId = await (from l in db.ReceiptsCashCountLines.AsNoTracking()
                                   join c in db.ReceiptsCashCounts.AsNoTracking() on l.CashCountId equals c.Id
                                   where c.CashSessionId == sesion.Id && l.PaymentMeansId == medio.PaymentMeansId && l.Difference != 0m
                                         && c.Kind != CashCountKind.Surprise && c.ReplacedAt == null
                                   orderby c.Id descending
                                   select (Guid?)l.PublicId).FirstOrDefaultAsync(ct);
        var original = lineaPublicId is { } p
            ? await db.IntegrationMessages.AsNoTracking().Where(m => m.OriginPublicId == p).OrderByDescending(m => m.Id).FirstOrDefaultAsync(ct)
            : null;

        var (tipo, prefijo) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.SessionAdjustment, punto, ct);
        var ajuste = new CashSessionAdjustment
        {
            CashSessionId = sesion.Id,
            Kind = request.Kind,
            PaymentMeansId = medio.PaymentMeansId,
            Amount = request.Amount,
            Reason = request.Reason.Trim(),
            ApprovalRequestPublicId = obtenida.Value.ApprovalRequestPublicId ?? Guid.Empty,
            ApprovedByUserId = obtenida.Value.AprobadorUserId ?? usuario,
            SupportAttachmentPublicId = request.SupportAttachmentPublicId,
            AdjustedAt = reloj.UtcNow,
            RegisteredByUserId = usuario,
        };
        await numerador.NumerarAsync(ajuste, tipo.Code, prefijo, ct);
        db.CashSessionAdjustments.Add(ajuste);
        await emision.AjusteDeSesionAsync(ajuste, sesion, original, hoy, tipo.Code, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(new CashSessionAdjustmentDto(ajuste.PublicId, ajuste.Number, ajuste.Kind, medio.PublicId, ajuste.Amount, ajuste.Reason, ajuste.AdjustedAt));
    }
}

/// <summary>
/// <c>POST /api/receipts/surprise-counts</c> (<c>Receipts.Session.SurpriseCount</c>): el arqueo sorpresivo de una sesión abierta, con su acta y un testigo
/// opcional. Queda como hecho y no cierra la sesión ni mueve dinero: una diferencia se explica en el acta (FR-033). La bóveda se arquea con un movimiento de
/// conteo (<c>RegisterVaultMovementCommand</c>). (nuevo)
/// </summary>
public sealed record RegisterSurpriseCountCommand(Guid SessionPublicId, Guid? MinutesAttachmentPublicId, IReadOnlyList<ConteoDeMedioDto> Means,
    Guid? WitnessUserPublicId = null) : IRequest<Result<CashCountDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }

    /// <summary>
    /// 2026-11-25, caja única: lo que la caja vinculada del punto de venta lleva recibido (por <c>PaymentMeansId</c>), que se cuenta en el mismo cajón. Lo
    /// pone la ruta con el coordinador; no viaja en el cuerpo.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<int, decimal>? DelPuntoDeVenta { get; init; }
}

public sealed class RegisterSurpriseCountCommandValidator : AbstractValidator<RegisterSurpriseCountCommand>
{
    public RegisterSurpriseCountCommandValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.Means).NotNull();
    }
}

public sealed class RegisterSurpriseCountCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    ArqueosDeSesion arqueos,
    ParametrosDeCaja parametros) : IRequestHandler<RegisterSurpriseCountCommand, Result<CashCountDto>>
{
    public async Task<Result<CashCountDto>> Handle(RegisterSurpriseCountCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<CashCountDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure<CashCountDto>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        if (sesion.Status is not (CashSessionState.Open or CashSessionState.ForgottenOpen)) return Result.Failure<CashCountDto>(ErroresDeRecaudo.SesionNoAbierta());
        // 2026-11-24: el acta la exige sólo el arqueo estricto (Caja.ArqueoEstricto).
        var acta = request.MinutesAttachmentPublicId is { } a && a != Guid.Empty ? a : (Guid?)null;
        if (acta is null && await ArqueoEstricto.EsAsync(parametros, reloj.HoyLocal, ct)) return Result.Failure<CashCountDto>(ErroresDeRecaudo.ActaRequerida());
        int? testigo = null;
        if (request.WitnessUserPublicId is { } t)
        {
            testigo = await db.Users.AsNoTracking().Where(u => u.PublicId == t).Select(u => (int?)u.Id).FirstOrDefaultAsync(ct);
            if (testigo is null) return Result.Failure<CashCountDto>(ErroresDeRecaudo.TestigoRequerido());
        }

        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId], exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones, [sesion.Id], ct: ct);

        var registrado = await arqueos.RegistrarAsync(sesion, CashCountKind.Surprise, request.Means, usuario, testigo, acta,
            reloj.UtcNow, ct, request.DelPuntoDeVenta);
        if (registrado.IsFailure) return Result.Failure<CashCountDto>(registrado.Error);
        await db.SaveChangesAsync(ct);
        return Result.Success(await SesionesDeCaja.ArqueoDtoAsync(db, registrado.Value.Arqueo, sesion.Status, ct));
    }
}

/// <summary>
/// <c>POST /api/receipts/collection-points/{id}/days/{date}/close</c> (<c>Receipts.Day.Close</c>): cierra el día del punto una sola vez, con todas sus
/// sesiones <c>Closed</c> (<c>Receipts.Day.SessionsOpen</c>) y sin diferencias por aprobar (<c>.DifferencesPending</c>), con el día en exclusivo. Si quien
/// cierra es el suplente con una suplencia vigente del punto, el cierre la registra (FR-184). Deja los totales por medio y el código de verificación del
/// informe (FR-156). (nuevo)
/// </summary>
public sealed record CloseCollectionPointDayCommand(Guid CollectionPointPublicId, DateOnly BusinessDate)
    : IRequest<Result<DayCloseDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class CloseCollectionPointDayCommandValidator : AbstractValidator<CloseCollectionPointDayCommand>
{
    public CloseCollectionPointDayCommandValidator() => RuleFor(x => x.CollectionPointPublicId).NotEmpty();
}

public sealed class CloseCollectionPointDayCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo) : IRequestHandler<CloseCollectionPointDayCommand, Result<DayCloseDto>>
{
    public async Task<Result<DayCloseDto>> Handle(CloseCollectionPointDayCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var punto = await Setup.AlcanceDePuntos.PuntoVisibleAsync(db, alcance, request.CollectionPointPublicId, seguir: false, ct);
        if (punto is null) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.NoEncontrado("El punto de recaudo"));
        var dia = await db.CollectionPointDays.FirstOrDefaultAsync(d => d.CollectionPointId == punto.Id && d.BusinessDate == request.BusinessDate, ct);
        if (dia is null) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.NoEncontrado("El día del punto"));
        if (dia.Status == CollectionPointDayStatus.Closed) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.DiaCerrado());

        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [dia.Id], exclusivo: true, ct);

        var sesiones = await db.ReceiptsCashSessions.AsNoTracking().Where(s => s.CollectionPointDayId == dia.Id).ToListAsync(ct);
        var abiertas = sesiones.Count(s => s.Status is CashSessionState.Open or CashSessionState.Closing or CashSessionState.ForgottenOpen);
        if (abiertas > 0) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.DiaConSesionesAbiertas(abiertas));
        var pendientes = sesiones.Count(s => s.Status == CashSessionState.ClosedWithDifferencePending);
        if (pendientes > 0) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.DiaConDiferencias(pendientes));
        // 2026-12-04, Caja.CorreccionDelCuadre: una solicitud para reabrir una caja del día se decide antes de cerrarlo.
        var idsDelDia = sesiones.Select(s => s.Id).ToList();
        var reaperturas = await db.CashSessionReopenRequests.AsNoTracking()
            .CountAsync(r => idsDelDia.Contains(r.CashSessionId) && r.Status == CashSessionReopenRequestState.Pending, ct);
        if (reaperturas > 0) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.DiaConReaperturasPendientes(reaperturas));

        var suplencias = await db.SupervisorDelegations.AsNoTracking().Where(s => s.CollectionPointId == punto.Id && s.DelegateUserId == usuario).ToListAsync(ct);
        var suplencia = suplencias.FirstOrDefault(s => s.VigenteEn(request.BusinessDate) || s.VigenteEn(reloj.HoyLocal));

        // Los totales por medio salen de la última línea de cada medio en el arqueo que cerró cada sesión (cierre o diferido).
        var ids = sesiones.Select(s => s.Id).ToList();
        var lineas = await (from l in db.ReceiptsCashCountLines.AsNoTracking()
                            join c in db.ReceiptsCashCounts.AsNoTracking() on l.CashCountId equals c.Id
                            where c.CashSessionId != null && ids.Contains(c.CashSessionId.Value) && c.Kind != CashCountKind.Surprise && c.ReplacedAt == null
                            select new { l.PaymentMeansId, l.Expected, l.Counted, l.Difference }).ToListAsync(ct);
        // 2026-12-03: el efectivo que cada caja entregó a la caja principal o llevó a la caja fuerte al cerrar ya no está en ella: lo cuenta la principal o lo
        // guarda la caja fuerte. Se descuenta de lo esperado y de lo contado (la diferencia no cambia), como si hubiera salido antes del arqueo.
        var cerradas = sesiones.Where(s => s.ClosedAt != null).ToDictionary(s => s.Id);
        var salidas = (await db.CashMovements.AsNoTracking()
                .Where(m => ids.Contains(m.CashSessionId) && (m.Kind == CashMovementKindR.DeliveryToBox || m.Kind == CashMovementKindR.WithdrawToVault)
                            // 2026-12-04: la entrega del cierre devuelta al corregir el arqueo (recepción en cero) volvió a la caja.
                            && !db.CashMovements.Any(r => r.DeliveryMovementId == m.Id && r.Amount == 0m))
                .ToListAsync(ct))
            .Where(m => m.FromMeansId != null && cerradas.TryGetValue(m.CashSessionId, out var s) && SesionesDeCaja.EsSalidaDelCierre(m, s))
            .GroupBy(m => m.FromMeansId!.Value).ToDictionary(g => g.Key, g => g.Sum(m => m.Amount));
        var porMedio = lineas.GroupBy(l => l.PaymentMeansId)
            .Select(g => new DayCloseLine
            {
                PaymentMeansId = g.Key,
                Expected = g.Sum(x => x.Expected) - salidas.GetValueOrDefault(g.Key),
                Counted = g.Sum(x => x.Counted) - salidas.GetValueOrDefault(g.Key),
                Difference = g.Sum(x => x.Difference),
            })
            .ToList();
        // 2026-11-26: un día reabierto se vuelve a cerrar con la versión siguiente.
        var version = await db.ReceiptsDayCloses.AsNoTracking().Where(c => c.CollectionPointDayId == dia.Id).Select(c => (int?)c.Version).MaxAsync(ct);
        var cierre = new DayClose
        {
            CollectionPointDayId = dia.Id,
            Version = (version ?? 0) + 1,
            SessionCount = sesiones.Count,
            // 2026-11-26: los recibos vigentes y, aparte, los anulados (hasta ese día los anulados se contaban como recibos y las anulaciones salían en cero).
            ReceiptCount = await db.IssuedReceipts.AsNoTracking()
                .CountAsync(r => r.CashSessionId != null && ids.Contains(r.CashSessionId.Value) && r.Status != ReceiptState.Voided, ct),
            VoidingCount = await db.IssuedReceipts.AsNoTracking()
                .CountAsync(r => r.CashSessionId != null && ids.Contains(r.CashSessionId.Value) && r.Status == ReceiptState.Voided, ct),
            Expected = porMedio.Sum(l => l.Expected),
            Counted = porMedio.Sum(l => l.Counted),
            Difference = porMedio.Sum(l => l.Difference),
            ClosedAt = reloj.UtcNow,
            ClosedByUserId = usuario,
            SupervisorDelegationId = suplencia?.Id,
            VerificationCode = CodigoDeVerificacion(),
        };
        db.ReceiptsDayCloses.Add(cierre);
        dia.Status = CollectionPointDayStatus.Closed;
        dia.ClosedByUserId = usuario;
        dia.ClosedAt = cierre.ClosedAt;
        await db.SaveChangesAsync(ct);
        foreach (var l in porMedio) { l.DayCloseId = cierre.Id; db.ReceiptsDayCloseLines.Add(l); }
        await db.SaveChangesAsync(ct);
        return Result.Success(await CierresDelDia.DtoAsync(db, cierre, ct));
    }

    /// <summary>El código de verificación del informe: 16 caracteres aleatorios en base 32 sin ambiguos (FR-156).</summary>
    public static string CodigoDeVerificacion()
    {
        const string alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var bytes = RandomNumberGenerator.GetBytes(16);
        return new string(bytes.Select(b => alfabeto[b % alfabeto.Length]).ToArray());
    }
}

/// <summary>El DTO del cierre del día. (nuevo)</summary>
public static class CierresDelDia
{
    public static async Task<DayCloseDto> DtoAsync(IApplicationDbContext db, DayClose c, CancellationToken ct)
    {
        var dia = await (from d in db.CollectionPointDays.AsNoTracking()
                         join p in db.CollectionPoints.AsNoTracking() on d.CollectionPointId equals p.Id
                         where d.Id == c.CollectionPointDayId
                         select new { p.PublicId, d.BusinessDate }).FirstAsync(ct);
        var lineas = await (from l in db.ReceiptsDayCloseLines.AsNoTracking()
                            join m in db.PaymentMeans.AsNoTracking().IgnoreQueryFilters() on l.PaymentMeansId equals m.Id
                            where l.DayCloseId == c.Id
                            orderby m.Code
                            select new DayCloseLineDto(m.PublicId, m.Code, l.Expected, l.Counted, l.Difference, m.Name)).ToListAsync(ct);
        // 2026-11-26, caja única: lo que entró del punto de venta va incluido en lo esperado y se dice aparte (el cierre del día del punto de venta ya no lo suma).
        var delPunto = await (from m in db.CashMovements.AsNoTracking()
                              join s in db.ReceiptsCashSessions.AsNoTracking() on m.CashSessionId equals s.Id
                              where s.CollectionPointDayId == c.CollectionPointDayId
                                    && (m.Kind == CashMovementKindR.FromPointOfSale || m.Kind == CashMovementKindR.ToPointOfSale)
                              // 2026-12-05: lo que volvió al punto de venta para una devolución resta.
                              select (decimal?)(m.Kind == CashMovementKindR.ToPointOfSale ? -m.Amount : m.Amount)).SumAsync(ct) ?? 0m;
        var reapertura = await (from r in db.ReceiptsDayCloseReopenings.AsNoTracking()
                                join u in db.Users.AsNoTracking().IgnoreQueryFilters() on r.ReopenedByUserId equals u.Id
                                where r.DayCloseId == c.Id
                                select new { r.ReopenedAt, r.Reason, u.Username }).FirstOrDefaultAsync(ct);
        return new DayCloseDto(c.PublicId, dia.PublicId, dia.BusinessDate, c.SessionCount, c.ReceiptCount, c.VoidingCount, c.Expected, c.Counted, c.Difference,
            c.ClosedAt, c.VerificationCode, c.SupervisorDelegationId is not null, lineas, delPunto, c.Version, reapertura?.ReopenedAt, reapertura?.Reason,
            reapertura?.Username);
    }

    /// <summary>
    /// 2026-11-26: el cierre vigente del día (el de mayor versión, si no se reabrió), o nulo si el día no está cerrado (nunca se cerró, o se reabrió y no
    /// se ha vuelto a cerrar).
    /// </summary>
    public static async Task<DayClose?> VigenteAsync(IApplicationDbContext db, int collectionPointDayId, CancellationToken ct)
    {
        var ultimo = await db.ReceiptsDayCloses.AsNoTracking().Where(c => c.CollectionPointDayId == collectionPointDayId)
            .OrderByDescending(c => c.Version).FirstOrDefaultAsync(ct);
        if (ultimo is null) return null;
        return await db.ReceiptsDayCloseReopenings.AsNoTracking().AnyAsync(r => r.DayCloseId == ultimo.Id, ct) ? null : ultimo;
    }
}

/// <summary>
/// <c>POST /api/receipts/collection-points/{id}/days/{date}/reopen</c> (<c>Receipts.Day.Close</c>, el supervisor): reabre el día cerrado con su motivo
/// (2026-11-26, pedido del dueño, como el punto de venta). El cierre no se toca: una <see cref="DayCloseReopening"/> dice que dejó de regir, el día vuelve a
/// <c>Open</c> (se pueden abrir sesiones si es el de hoy) y el siguiente cierre es la versión siguiente. (nuevo)
/// </summary>
public sealed record ReopenCollectionPointDayCommand(Guid CollectionPointPublicId, DateOnly BusinessDate, string Reason)
    : IRequest<Result<DayCloseDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class ReopenCollectionPointDayCommandValidator : AbstractValidator<ReopenCollectionPointDayCommand>
{
    public ReopenCollectionPointDayCommandValidator()
    {
        RuleFor(x => x.CollectionPointPublicId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Diga por qué reabre el día.").MaximumLength(500);
    }
}

public sealed class ReopenCollectionPointDayCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo) : IRequestHandler<ReopenCollectionPointDayCommand, Result<DayCloseDto>>
{
    public async Task<Result<DayCloseDto>> Handle(ReopenCollectionPointDayCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var punto = await Setup.AlcanceDePuntos.PuntoVisibleAsync(db, alcance, request.CollectionPointPublicId, seguir: false, ct);
        if (punto is null) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.NoEncontrado("El punto de recaudo"));
        var dia = await db.CollectionPointDays.FirstOrDefaultAsync(d => d.CollectionPointId == punto.Id && d.BusinessDate == request.BusinessDate, ct);
        if (dia is null) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.NoEncontrado("El día del punto"));

        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [dia.Id], exclusivo: true, ct);
        var vigente = dia.Status == CollectionPointDayStatus.Closed ? await CierresDelDia.VigenteAsync(db, dia.Id, ct) : null;
        if (vigente is null) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.DiaNoCerrado());

        db.ReceiptsDayCloseReopenings.Add(new DayCloseReopening
        {
            DayCloseId = vigente.Id,
            Reason = request.Reason.Trim(),
            ReopenedAt = reloj.UtcNow,
            ReopenedByUserId = usuario,
        });
        dia.Status = CollectionPointDayStatus.Open;
        dia.ClosedByUserId = null;
        dia.ClosedAt = null;
        await db.SaveChangesAsync(ct);
        return Result.Success(await CierresDelDia.DtoAsync(db, vigente, ct));
    }
}
