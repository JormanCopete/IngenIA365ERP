using System.Globalization;
using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Integration.Treasury;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.CashDesk;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Egresos;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Disbursements;

// 2026-12-04 (pedido del dueño: «que la caja principal pueda hacer salidas de caja … retiros parciales o totales hacia bancos para consignar»): la consignación
// desde la caja (Caja.ConsignacionDesdeLaCaja). Es un egreso de caja de la clase BankDeposit: sale del efectivo esperado de la sesión como cualquier egreso, deja la
// remesa en tránsito en Tesorería por IRemesasDeTesoreria en la misma transacción y emite EgresoDeCajaEntregado con EfectivoEnTransito ← Caja. Tesorería la confirma
// como la remesa de la bóveda (RemesaConfirmada: Banco ← EfectivoEnTransito). Sin migración: la remesa va en ModuleAuthorization*, la cuenta propia en Product*, el
// soporte en SignatureAttachmentPublicId y quien lleva el dinero es el beneficiario.

/// <summary>Lo que necesita la pantalla para consignar desde la caja de la sesión. (nuevo)</summary>
public sealed record OpcionesDeConsignacionDto(
    bool Allowed,
    string? NotAllowedReason,
    decimal? ExpectedCash,
    IReadOnlyList<CuentaBancariaPropiaDto> Accounts,
    Guid? CashierPersonPublicId,
    string? CashierPersonName,
    bool ConfirmWithBankSlipAllowed = false);

/// <summary>Los errores de la consignación desde la caja. (nuevo)</summary>
public static class ErroresDeConsignacion
{
    public const string CodigoNoPermitida = "Receipts.BankDeposit.NotAllowed";
    public const string CodigoCuentaInvalida = "Receipts.BankDeposit.AccountNotAllowed";
    public const string CodigoSinPortador = "Receipts.BankDeposit.CarrierRequired";
    public const string CodigoRemesaRechazada = "Receipts.BankDeposit.RemittanceRejected";
    public const string CodigoSoloEnSuSesion = "Receipts.BankDeposit.VoidOnlyInItsSession";

    public static Error NoPermitida(string motivo) => new(CodigoNoPermitida, motivo);

    public static Error CuentaInvalida() => new(CodigoCuentaInvalida, "La cuenta no es una cuenta propia de recaudo activa de la oficina de la caja.");

    public static Error SinPortador() => new(CodigoSinPortador,
        "Indique quién lleva el dinero al banco: su usuario no está vinculado a una persona.");

    public static Error RemesaRechazada(string mensaje) => new(CodigoRemesaRechazada, $"Tesorería no registró la remesa: {mensaje}");

    public const string CodigoConstanciaNoPermitida = "Receipts.BankDeposit.BankSlipConfirmationNotAllowed";
    public const string CodigoSinConstancia = "Receipts.BankDeposit.BankSlipRequired";

    public static Error ConstanciaNoPermitida() => new(CodigoConstanciaNoPermitida,
        "La cooperativa no deja confirmar la consignación desde la caja: queda en tránsito y la confirma Tesorería (Caja.ConsignacionConfirmaConConstancia).");

    public static Error SinConstancia() => new(CodigoSinConstancia, "Para dejarla confirmada adjunte la constancia del banco.");

    public static Error SoloEnSuSesion() => new(CodigoSoloEnSuSesion,
        "La consignación se anula en la misma sesión que la registró, mientras siga abierta: el efectivo vuelve a esa caja.");
}

/// <summary>Las reglas de quién consigna desde su caja. (nuevo)</summary>
public static class ConsignacionDesdeLaCaja
{
    public const string PermisoDeRemesar = "Receipts.Vault.Remit";

    /// <summary>Si la caja de la sesión puede consignar según <c>Caja.ConsignacionDesdeLaCaja</c>: nulo si puede, o el motivo.</summary>
    public static async Task<string?> MotivoParaNoAsync(IApplicationDbContext db, ParametrosDeCaja parametros, CashSession sesion, DateOnly hoy, CancellationToken ct)
    {
        var modo = await parametros.TextoAsync(ParametrosDeRecaudoYTesoreria.CajaConsignacionDesdeLaCaja, hoy, ct) ?? ParametrosDeRecaudoYTesoreria.ConsignacionNo;
        if (modo == ParametrosDeRecaudoYTesoreria.ConsignacionTodasLasCajas) return null;
        if (modo != ParametrosDeRecaudoYTesoreria.ConsignacionSoloCajaPrincipal)
            return "La cooperativa no consigna desde la caja (parámetro Caja.ConsignacionDesdeLaCaja): lleve el efectivo a la caja fuerte y despache la remesa desde la bóveda.";
        var (oficina, _) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var esPrincipal = await db.Vaults.AsNoTracking()
            .AnyAsync(v => v.BranchId == oficina && v.Mode == VaultMode.MainCashBox && v.MainCashBoxId == sesion.CashBoxId && v.Status == ReceiptsCatalogStatus.Active, ct);
        return esPrincipal ? null : "Sólo la caja principal de la oficina consigna desde la caja: entréguele el efectivo a ella.";
    }

    /// <summary>El efectivo que la sesión puede consignar (lo esperado del medio efectivo).</summary>
    public static Task<decimal> EfectivoAsync(IApplicationDbContext db, CashSession sesion, CancellationToken ct) => SesionesDeCaja.EfectivoAsync(db, sesion, ct);

    /// <summary>
    /// 2026-12-05: si el usuario es el cajero de la sesión y su cierre es ciego para el efectivo (<c>Caja.CierreCiego</c>, sellado en la sesión), no ve la
    /// cifra del efectivo esperado: ni en las opciones ni en el rechazo por falta de efectivo. (nuevo)
    /// </summary>
    public static async Task<bool> CiegoParaAsync(ParametrosDeCaja parametros, CashSession sesion, int? usuario, DateOnly hoy, CancellationToken ct) =>
        usuario is { } u && sesion.CashierUserId == u
        && CierreCiego.Oculta(await CierreCiego.AlcanceAsync(parametros, ValoresSelladosDeLaSesion.De(sesion).BlindCount, hoy, ct), true);
}

/// <summary><c>GET /api/receipts/sessions/{id}/bank-deposit-options</c> (<c>Receipts.Disbursements.View</c> o <c>.Register</c>). (nuevo)</summary>
public sealed record GetBankDepositOptionsQuery(Guid SessionPublicId) : IRequest<Result<OpcionesDeConsignacionDto>>;

public sealed class GetBankDepositOptionsQueryHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ParametrosDeCaja parametros,
    ICuentasBancariasPropias cuentas,
    CajaUnica? cajaUnica = null) : IRequestHandler<GetBankDepositOptionsQuery, Result<OpcionesDeConsignacionDto>>
{
    public async Task<Result<OpcionesDeConsignacionDto>> Handle(GetBankDepositOptionsQuery request, CancellationToken ct)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure<OpcionesDeConsignacionDto>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var motivo = await ConsignacionDesdeLaCaja.MotivoParaNoAsync(db, parametros, sesion, reloj.HoyLocal, ct);
        decimal? efectivo = await ConsignacionDesdeLaCaja.EfectivoAsync(db, sesion, ct);
        // 2026-12-05 (Caja.PuntoDeVentaEnRecaudo en «Concentrar»): el efectivo de la caja del punto de venta unida entra a la sesión al consignar.
        if (cajaUnica is not null) efectivo += await cajaUnica.EfectivoPorTraspasarAsync(sesion.PublicId, ct);
        IReadOnlyList<CuentaBancariaPropiaDto> lista = [];
        if (motivo is null)
        {
            var (oficina, _) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
            var publica = await db.Branches.AsNoTracking().Where(b => b.Id == oficina).Select(b => (Guid?)b.PublicId).FirstOrDefaultAsync(ct);
            lista = await cuentas.DeRecaudoAsync(publica, ct);
        }
        var actor = await actorActual.ObtenerAsync(ct);
        var persona = actor.UserId is { } u
            ? await (from us in db.Users.AsNoTracking().IgnoreQueryFilters()
                     join p in db.People.AsNoTracking().IgnoreQueryFilters() on us.PersonId equals p.Id
                     where us.Id == u
                     select p).FirstOrDefaultAsync(ct)
            : null;
        // 2026-12-05: al cajero que cuenta a ciegas (Caja.CierreCiego) la consignación no le dice cuánto efectivo espera la caja.
        if (await ConsignacionDesdeLaCaja.CiegoParaAsync(parametros, sesion, actor.UserId, reloj.HoyLocal, ct)) efectivo = null;
        var conConstancia = motivo is null
                            && await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaConsignacionConfirmaConConstancia, reloj.HoyLocal, ct);
        return Result.Success(new OpcionesDeConsignacionDto(motivo is null, motivo, efectivo, lista, persona?.PublicId,
            persona is null ? null : OperacionesDeCaja.Nombre(persona), conConstancia));
    }
}

/// <summary>
/// <c>POST /api/receipts/cash-disbursements/bank-deposits</c> (<c>Receipts.Disbursements.Register</c> y <c>Receipts.Vault.Remit</c>, con clave) (nuevo): la caja
/// consigna efectivo al banco. En una transacción: el egreso <c>BankDeposit</c> numerado, la remesa en tránsito de Tesorería y el hecho
/// <c>EgresoDeCajaEntregado</c> (<c>EfectivoEnTransito</c> ← <c>Caja</c>). No causa GMF ni cuenta para el tope diario de egresos; no deja la caja en negativo salvo
/// <c>Caja.MovimientoSinTopeDeEfectivo</c>. Con <c>ConfirmWithBankSlip</c> (sólo si <c>Caja.ConsignacionConfirmaConConstancia</c>) el soporte es la constancia del
/// banco y la remesa queda confirmada en la misma transacción (<c>RemesaConfirmada</c>, 2026-12-05).
/// </summary>
public sealed record RegisterCashBankDepositCommand(
    Guid SessionPublicId,
    Guid OwnBankAccountPublicId,
    decimal Amount,
    Guid? CarriedByPersonPublicId = null,
    string? BagSeal = null,
    Guid? SupportAttachmentPublicId = null,
    string? Reason = null,
    bool ConfirmWithBankSlip = false) : IRequest<Result<CashDisbursementDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class RegisterCashBankDepositCommandValidator : AbstractValidator<RegisterCashBankDepositCommand>
{
    public RegisterCashBankDepositCommandValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.OwnBankAccountPublicId).NotEmpty().WithMessage("Elija la cuenta del banco donde se consigna.");
        RuleFor(x => x.Amount).GreaterThan(0m).WithMessage("El valor a consignar tiene que ser positivo.");
        RuleFor(x => x.BagSeal).MaximumLength(40);
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class RegisterCashBankDepositCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    NumeradorDeRecaudo numerador,
    ParametrosDeCaja parametros,
    ICuentasBancariasPropias cuentas,
    IRemesasDeTesoreria remesas,
    EmisionDeRecaudo emision,
    AuditoriaDeRecaudo auditoria) : IRequestHandler<RegisterCashBankDepositCommand, Result<CashDisbursementDto>>
{
    public async Task<Result<CashDisbursementDto>> Handle(RegisterCashBankDepositCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } cajero) return Result.Failure<CashDisbursementDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var clave = request.OperationKey == Guid.Empty ? Guid.NewGuid() : request.OperationKey;
        if (await db.CashDisbursements.AsNoTracking().FirstOrDefaultAsync(e => e.OperationKey == clave, ct) is { } ya)
            return Result.Success(await EgresosDeCaja.DtoAsync(db, ya, ct));

        var comprobada = await PrecondicionesDeLaConsignacion.ValidarAsync(db, alcance, reloj, parametros, cuentas, request, cajero, ct);
        if (comprobada.IsFailure) return Result.Failure<CashDisbursementDto>(comprobada.Error);
        var (sesion, hoy, oficina, punto, oficinaPublica, cuenta, portador, _) = comprobada.Value;
        var valor = request.Amount;
        if (await PrecondicionesDeLaConsignacion.TopeAsync(db, parametros, comprobada.Value, cajero, valor, porEntrar: 0m, ct) is { } sinEfectivo)
            return Result.Failure<CashDisbursementDto>(sinEfectivo);

        // Cerrojos de Recaudo en su orden y, después, Tesorería (orden global Recaudo → Tesorería).
        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId], exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones, [sesion.Id], ct: ct);
        if (await PrecondicionesDeLaConsignacion.TopeAsync(db, parametros, comprobada.Value, cajero, valor, porEntrar: 0m, ct) is { } sinEfectivoTrasElCerrojo)
            return Result.Failure<CashDisbursementDto>(sinEfectivoTrasElCerrojo);

        var (tipo, prefijo) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.CashDisbursement, punto, ct);
        var egreso = new CashDisbursement
        {
            Number = await numerador.AsignarAsync(tipo.Code, prefijo, ct), DocumentTypeId = tipo.Id, Kind = CashDisbursementKind.BankDeposit, CashSessionId = sesion.Id,
            CashBoxId = sesion.CashBoxId, CollectionPointId = punto, BranchId = oficina, CashierUserId = cajero, BeneficiaryPersonId = portador, Amount = valor,
            ProductPublicId = cuenta.PublicId, ProductNumber = cuenta.Code, SignatureAttachmentPublicId = request.SupportAttachmentPublicId,
            IdempotencyKey = string.Create(CultureInfo.InvariantCulture, $"{ClavesDeRecaudo.Codigo}:{clave:N}"), OperationKey = clave, OperationDate = hoy,
            RegisteredAt = reloj.UtcNow, Reason = string.IsNullOrWhiteSpace(request.Reason) ? "Consignación al banco" : request.Reason.Trim(),
            VerificationCode = CloseCollectionPointDayCommandHandler.CodigoDeVerificacion(),
        };

        var boveda = await db.Vaults.AsNoTracking().Where(v => v.BranchId == oficina).Select(v => (Guid?)v.PublicId).FirstOrDefaultAsync(ct);
        RemesaRegistradaDto remesa;
        try
        {
            remesa = await remesas.RegistrarAsync(new SolicitudDeRemesa(clave, cuenta.PublicId, oficinaPublica, valor, hoy, egreso.Number, egreso.PublicId,
                boveda, string.IsNullOrWhiteSpace(request.BagSeal) ? null : request.BagSeal.Trim(), request.SupportAttachmentPublicId), ct);
            if (request.ConfirmWithBankSlip)
                await remesas.ConfirmarConConstanciaAsync(remesa.RemittancePublicId, egreso.PublicId, request.SupportAttachmentPublicId!.Value, cajero, hoy, ct);
        }
        catch (InvalidOperationException ex)
        {
            return Result.Failure<CashDisbursementDto>(ErroresDeConsignacion.RemesaRechazada(ex.Message));
        }
        (egreso.ModuleAuthorizationPublicId, egreso.ModuleAuthorizationNumber) = (remesa.RemittancePublicId, remesa.Number);

        db.CashDisbursements.Add(egreso);
        await db.SaveChangesAsync(ct);
        await SesionesDeCaja.ProyectarAsync(db, await db.ReceiptsCashSessions.FirstAsync(s => s.Id == sesion.Id, ct), ct);
        await emision.EgresoDeCajaEntregadoAsync(egreso, tipo.Code, ct);
        await auditoria.AgregarAsync("Receipts.Disbursement.BankDeposit", "CashDisbursement", egreso.PublicId, null,
            new { number = egreso.Number, remittance = remesa.Number, account = cuenta.Code, amount = valor, seal = request.BagSeal, confirmed = request.ConfirmWithBankSlip,
                by = actor.Clave }, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(await EgresosDeCaja.DtoAsync(db, egreso, ct));
    }
}

/// <summary>
/// 2026-12-05 (revisión de la fase 2 de las cajas, <c>Caja.PuntoDeVentaEnRecaudo</c> en «Concentrar»): ¿la consignación pasaría si antes entrara a la
/// sesión <see cref="CashToEnter"/> de efectivo de la caja del punto de venta unida? Las mismas reglas y el mismo tope de
/// <see cref="RegisterCashBankDepositCommand"/>, sin cerrojos ni escrituras (tampoco pregunta a Tesorería). Lo pregunta el coordinador de la caja única
/// antes de traspasar: si la consignación se va a rechazar, el efectivo del punto de venta no se mueve. Sin ruta. (nuevo)
/// </summary>
public sealed record CheckCashBankDepositQuery(RegisterCashBankDepositCommand Deposit, decimal CashToEnter) : IRequest<Result>;

public sealed class CheckCashBankDepositQueryValidator : AbstractValidator<CheckCashBankDepositQuery>
{
    public CheckCashBankDepositQueryValidator()
    {
        RuleFor(x => x.Deposit).NotNull().SetValidator(new RegisterCashBankDepositCommandValidator());
        RuleFor(x => x.CashToEnter).GreaterThanOrEqualTo(0m);
    }
}

public sealed class CheckCashBankDepositQueryHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ParametrosDeCaja parametros,
    ICuentasBancariasPropias cuentas) : IRequestHandler<CheckCashBankDepositQuery, Result>
{
    public async Task<Result> Handle(CheckCashBankDepositQuery request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } cajero) return Result.Failure(ErroresDeRecaudo.NoEncontrado("El usuario"));
        // Una consignación que ya se registró con esta clave responde como la primera: no hay nada que comprobar.
        var clave = request.Deposit.OperationKey;
        if (clave != Guid.Empty && await db.CashDisbursements.AsNoTracking().AnyAsync(e => e.OperationKey == clave, ct)) return Result.Success();
        var comprobada = await PrecondicionesDeLaConsignacion.ValidarAsync(db, alcance, reloj, parametros, cuentas, request.Deposit, cajero, ct);
        if (comprobada.IsFailure) return Result.Failure(comprobada.Error);
        return await PrecondicionesDeLaConsignacion.TopeAsync(db, parametros, comprobada.Value, cajero, request.Deposit.Amount, request.CashToEnter, ct) is { } error
            ? Result.Failure(error)
            : Result.Success();
    }
}

/// <summary>Una consignación que pasó sus reglas: la sesión, el día, la oficina y el punto, la cuenta, quien lleva el dinero y si rige el tope.</summary>
internal sealed record ConsignacionComprobada(
    CashSession Sesion,
    DateOnly Hoy,
    int Oficina,
    int Punto,
    Guid OficinaPublica,
    CuentaBancariaPropiaDto Cuenta,
    int Portador,
    bool SinTope);

/// <summary>
/// 2026-12-05: las reglas de la consignación desde la caja en un solo sitio, para la consignación y para su comprobación previa
/// (<see cref="CheckCashBankDepositQuery"/>). No deja nada seguido en el contexto. (nuevo)
/// </summary>
internal static class PrecondicionesDeLaConsignacion
{
    public static async Task<Result<ConsignacionComprobada>> ValidarAsync(IApplicationDbContext db, IAlcanceDeRecaudo alcance, IDateTimeService reloj,
        ParametrosDeCaja parametros, ICuentasBancariasPropias cuentas, RegisterCashBankDepositCommand request, int cajero, CancellationToken ct)
    {
        if (await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct) is not { } sesion)
            return Falla(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var operable = SesionesDeCaja.Operable(sesion);
        if (operable.IsFailure) return Falla(operable.Error);
        if (sesion.CashierUserId != cajero) return Falla(ErroresDeRecaudo.NoEsCajeroDeLaCaja());
        var hoy = reloj.HoyLocal;
        if (await ConsignacionDesdeLaCaja.MotivoParaNoAsync(db, parametros, sesion, hoy, ct) is { } motivo)
            return Falla(ErroresDeConsignacion.NoPermitida(motivo));

        var (oficina, punto) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var oficinaPublica = await db.Branches.AsNoTracking().Where(b => b.Id == oficina).Select(b => b.PublicId).FirstAsync(ct);
        var cuenta = (await cuentas.DeRecaudoAsync(oficinaPublica, ct)).FirstOrDefault(c => c.PublicId == request.OwnBankAccountPublicId);
        if (cuenta is null) return Falla(ErroresDeConsignacion.CuentaInvalida());

        // Quien lleva el dinero: el pedido o la persona del usuario.
        int? portador = request.CarriedByPersonPublicId is { } p
            ? await db.People.AsNoTracking().Where(x => x.PublicId == p).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct)
            : await db.Users.AsNoTracking().IgnoreQueryFilters().Where(x => x.Id == cajero).Select(x => x.PersonId).FirstOrDefaultAsync(ct);
        if (portador is null)
            return Falla(request.CarriedByPersonPublicId is null ? ErroresDeConsignacion.SinPortador() : ErroresDeRecaudo.NoEncontrado("Quien lleva el dinero"));

        if (request.ConfirmWithBankSlip)
        {
            if (!await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaConsignacionConfirmaConConstancia, hoy, ct))
                return Falla(ErroresDeConsignacion.ConstanciaNoPermitida());
            if (request.SupportAttachmentPublicId is null) return Falla(ErroresDeConsignacion.SinConstancia());
        }

        var sinTope = await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaMovimientoSinTopeDeEfectivo, hoy, ct);
        return Result.Success(new ConsignacionComprobada(sesion, hoy, oficina, punto, oficinaPublica, cuenta, portador.Value, sinTope));

        static Result<ConsignacionComprobada> Falla(Error e) => Result.Failure<ConsignacionComprobada>(e);
    }

    /// <summary>
    /// Si <paramref name="valor"/> cabe en el efectivo de la sesión más <paramref name="porEntrar"/> (lo que el traspaso del punto de venta traería): nulo si
    /// cabe o si <c>Caja.MovimientoSinTopeDeEfectivo</c> está en «Sí», o el rechazo. Al cajero que cuenta a ciegas (<c>Caja.CierreCiego</c>) el rechazo no
    /// le dice cuánto hay.
    /// </summary>
    public static async Task<Error?> TopeAsync(IApplicationDbContext db, ParametrosDeCaja parametros, ConsignacionComprobada consignacion, int cajero,
        decimal valor, decimal porEntrar, CancellationToken ct)
    {
        if (consignacion.SinTope) return null;
        var efectivo = await SesionesDeCaja.EfectivoAsync(db, consignacion.Sesion, ct) + porEntrar;
        if (ReglasDeEgresoDeCaja.AlcanzaElEfectivo(efectivo, valor)) return null;
        return await ConsignacionDesdeLaCaja.CiegoParaAsync(parametros, consignacion.Sesion, cajero, consignacion.Hoy, ct)
            ? ErroresDeEgreso.EfectivoInsuficienteSinCifra()
            : ErroresDeEgreso.EfectivoInsuficiente(efectivo, valor);
    }
}
