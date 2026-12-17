using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Vaults;
using IngenIA365ERP.Domain.Entities.Core.Payments;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Vaults;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Sessions;

// 2026-12-03 (pedido del dueño): al arquear para cerrar, el cajero elige a dónde va el efectivo que contó: queda en la caja, se le entrega a la caja principal
// o se lleva a la caja fuerte. La caja cierra sin esperar a nadie. La entrega a la caja principal queda por recibir en la sesión que la principal tiene de
// ese día, aunque haya quedado olvidada (2026-12-17), o en la que tenga abierta después; la principal la cuenta y, si no cuadra, la diferencia queda a cargo de quien la entregó (o al gasto, Caja.FaltanteDelArqueoSencillo) o a sobrantes,
// porque su caja ya cerró con su arqueo. La principal no cierra mientras la tenga por recibir y la entrega del cierre no se devuelve. Llevarlo a la caja
// fuerte es el retiro de siempre, con las mismas reglas (quién usa la caja fuerte, el custodio) y contado por denominaciones. Sale todo el efectivo contado.
// (nuevo)

/// <summary>A dónde va el efectivo contado al cerrar la caja. Sin destino, queda en la caja. (nuevo)</summary>
public enum DestinoDelEfectivoAlCerrar
{
    /// <summary>Se le entrega a la caja principal de la oficina, que lo recibe contándolo.</summary>
    MainCashBox = 1,

    /// <summary>Se lleva a la caja fuerte o bóveda de la oficina.</summary>
    Vault = 2,
}

/// <summary>El destino del efectivo al cerrar y, para la caja fuerte con custodio, el custodio que lo recibe si quien cierra no lo es. (nuevo)</summary>
public sealed record SalidaDelEfectivoDto(DestinoDelEfectivoAlCerrar Destination, Guid? CustodianUserPublicId = null);

/// <summary>Las reglas de la salida del efectivo al cerrar la caja. (nuevo)</summary>
public static class SalidaDelEfectivoAlCerrar
{
    /// <summary>El motivo de la entrega del cierre a la caja principal.</summary>
    public const string MotivoALaPrincipal = "Entrega del cierre de la caja";

    /// <summary>El motivo del retiro del cierre a la caja fuerte.</summary>
    public const string MotivoALaBoveda = "Llevado a la caja fuerte al cerrar la caja";

    /// <summary>Lo que sale al cerrar, ya validado: el destino, el efectivo contado y la sesión de la principal o la caja fuerte con su custodio.</summary>
    internal sealed record Plan(DestinoDelEfectivoAlCerrar Destino, int Efectivo, decimal Valor,
        IReadOnlyList<(CashDenomination Denominacion, int Cantidad, decimal Valor)> Denominaciones, CashSession? Principal, Vault? Boveda, int? Segundo);

    /// <summary>
    /// Si una entrega es la del cierre de su caja: se registró con la caja ya cerrada. Su diferencia no vuelve a lo esperado de la caja que la entregó (ya cerró
    /// con su arqueo): queda a cargo de su cajero en la contabilidad.
    /// </summary>
    public static bool EsEntregaDeCierre(CashMovement entrega, CashSession origen) =>
        entrega.Kind == CashMovementKindR.DeliveryToBox && origen.ClosedAt is { } cerro && entrega.MovedAt >= cerro;

    /// <summary>
    /// Valida la salida antes de arquear, sin escribir: el efectivo contado (por denominaciones o por total), y la caja principal que lo recibe o la caja
    /// fuerte que esta caja puede usar, contado por denominaciones y con su custodio. Sin salida o sin efectivo contado no sale nada (nulo).
    /// </summary>
    internal static async Task<Result<Plan?>> PrepararAsync(IApplicationDbContext db, ParametrosDeCaja parametros, SegregacionDeRecaudo segregacion,
        CashSession sesion, SalidaDelEfectivoDto? salida, IReadOnlyList<ConteoDeMedioDto> contado, int usuario, DateOnly hoy, CancellationToken ct)
    {
        if (salida is null) return Result.Success<Plan?>(null);
        var sellados = ValoresSelladosDeLaSesion.De(sesion);
        if (sellados.CashMeansId is not { } efectivo) return Falla("La caja no tiene efectivo sellado: no hay efectivo que entregar.");
        var efectivoPublicId = sellados.Medio(efectivo)?.PublicId;
        var conteo = contado.FirstOrDefault(m => m.PaymentMeansPublicId == efectivoPublicId);
        var denominaciones = await SesionesDeCaja.DenominacionesAsync(db, conteo?.Denominations, ct);
        if (denominaciones.IsFailure) return Result.Failure<Plan?>(denominaciones.Error);
        var valor = denominaciones.Value.Count > 0 ? denominaciones.Value.Sum(d => d.Valor) : conteo?.Total ?? 0m;
        if (valor <= 0m) return Result.Success<Plan?>(null);

        var (oficina, _) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var boveda = await db.Vaults.FirstOrDefaultAsync(v => v.BranchId == oficina, ct);
        if (boveda is null) return Falla(DestinosDelEfectivo.SinBoveda);
        if (boveda.Status != ReceiptsCatalogStatus.Active) return Result.Failure<Plan?>(ErroresDeRecaudo.BovedaInactiva());

        if (salida.Destination == DestinoDelEfectivoAlCerrar.MainCashBox)
        {
            if (boveda.Mode != VaultMode.MainCashBox || boveda.MainCashBoxId is not { } cajaPrincipal)
                return Falla("Esta oficina no trabaja con caja principal: deje el efectivo en la caja o llévelo a la caja fuerte.");
            if (cajaPrincipal == sesion.CashBoxId)
                return Falla("Esta es la caja principal: deje el efectivo en la caja o llévelo a la caja fuerte.");
            var abierta = await DestinosDelEfectivo.SesionQueRecibeElCierreAsync(db, sesion, cajaPrincipal, ct);
            if (abierta is null)
                return Falla("La caja principal no está abierta: deje el efectivo en la caja o llévelo a la caja fuerte.");
            if (await segregacion.MismaPersonaAsync(sesion.CashierUserId, abierta.CashierUserId, ct))
                return Falla("Usted también atiende la caja principal y no puede recibir su propia entrega: deje el efectivo en la caja o llévelo a la caja fuerte.");
            var principal = await db.ReceiptsCashSessions.FirstAsync(s => s.Id == abierta.Id, ct);
            return Result.Success<Plan?>(new Plan(salida.Destination, efectivo, valor, denominaciones.Value, principal, null, null));
        }

        var uso = await DestinosDelEfectivo.PuedeUsarLaBovedaAsync(parametros, boveda, sesion, hoy, ct);
        if (uso.IsFailure) return Result.Failure<Plan?>(uso.Error);
        if (denominaciones.Value.Count == 0)
            return Falla("Para llevar el efectivo a la caja fuerte, cuéntelo por billetes y monedas: la caja fuerte lleva su saldo por denominación.");
        // Las mismas reglas del retiro a la caja fuerte de la pantalla (RegisterCashMovementCommand).
        var estricta = sellados.DoubleCustody && await ArqueoEstricto.EsAsync(parametros, hoy, ct);
        var custodia = !estricta && await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaBovedaConCustodio, hoy, ct)
            ? await DestinosDelEfectivo.CustodioAsync(db, segregacion, boveda, usuario, salida.CustodianUserPublicId, hoy, ct)
            : await MovimientosDeBoveda.SegundoCustodioAsync(db, segregacion, boveda, usuario, salida.CustodianUserPublicId, estricta, hoy, ct);
        if (custodia.IsFailure) return Result.Failure<Plan?>(custodia.Error);
        return Result.Success<Plan?>(new Plan(salida.Destination, efectivo, valor, denominaciones.Value, null, boveda, custodia.Value));

        static Result<Plan?> Falla(string mensaje) => Result.Failure<Plan?>(ErroresDeRecaudo.MovimientoInvalido(mensaje));
    }

    /// <summary>Registra la salida sobre la sesión ya cerrada: la entrega por recibir a la caja principal o el retiro a la caja fuerte.</summary>
    internal static Task<Result<CashMovement>> RegistrarAsync(IApplicationDbContext db, NumeradorDeRecaudo numerador, EmisionDeRecaudo emision,
        IDateTimeService reloj, CashSession sesion, Plan plan, int usuario, CancellationToken ct) =>
        plan.Destino == DestinoDelEfectivoAlCerrar.MainCashBox
            ? RegistroDeMovimientoDeEfectivo.RegistrarAsync(db, numerador, emision, reloj, sesion, CashMovementKindR.TransferBetweenBoxes, porRecibir: true,
                plan.Principal, null, null, plan.Efectivo, plan.Denominaciones, plan.Valor, MotivoALaPrincipal, null, usuario, ct)
            : RegistroDeMovimientoDeEfectivo.RegistrarAsync(db, numerador, emision, reloj, sesion, CashMovementKindR.WithdrawToVault, porRecibir: false,
                null, plan.Boveda, plan.Segundo, plan.Efectivo, plan.Denominaciones, plan.Valor, MotivoALaBoveda, null, usuario, ct);
}

/// <summary>
/// 2026-12-03: ¿la salida del efectivo al cerrar pasaría? Lo pregunta la ruta del arqueo antes de cerrar la caja del punto de venta de la caja única, para
/// no cerrarla si el destino se va a rechazar. No escribe. Sin ruta propia. (nuevo)
/// </summary>
public sealed record CheckClosingCashOutQuery(Guid SessionPublicId, IReadOnlyList<ConteoDeMedioDto> Means, SalidaDelEfectivoDto CashOut) : IRequest<Result>;

public sealed class CheckClosingCashOutQueryHandler(
    IApplicationDbContext db, IAlcanceDeRecaudo alcance, IActorActual actorActual, ParametrosDeCaja parametros, SegregacionDeRecaudo segregacion,
    IDateTimeService reloj) : IRequestHandler<CheckClosingCashOutQuery, Result>
{
    public async Task<Result> Handle(CheckClosingCashOutQuery request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var plan = await SalidaDelEfectivoAlCerrar.PrepararAsync(db, parametros, segregacion, sesion, request.CashOut, request.Means, usuario, reloj.HoyLocal, ct);
        return plan.IsFailure ? Result.Failure(plan.Error) : Result.Success();
    }
}
