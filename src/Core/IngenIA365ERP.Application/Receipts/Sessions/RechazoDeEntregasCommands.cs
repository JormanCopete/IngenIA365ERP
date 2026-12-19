using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Inventory.Cash;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Vaults;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Vaults;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Sessions;

// 2026-12-19 (pedido del dueño), Caja.RechazoDeEntregasDelPuntoDeVenta: la caja principal (desde Mi caja) o un supervisor (desde Cajas del día, sin sesión)
// rechaza una entrega de una caja del punto de venta que no le llegó y dice dónde quedó el dinero:
//   · «quedó en la caja del cajero» (BackToRegister): Recaudo no asienta nada; marca el retiro en Comercial y la siguiente sesión de esa caja lo recibe al
//     abrir, con el espejo exacto del retiro;
//   · «está en la caja fuerte» (Vault): entra a la caja fuerte contado por billetes, con un custodio, contra el puente del punto de venta;
//   · «a cargo del cajero» (ChargedToCashier): nadie lo tiene; queda como faltante del cajero del punto de venta, contra el puente.
// La entrega se rechaza entera y una vez (una entrega se recibe o se rechaza); nunca la rechaza quien la entregó; con motivo de al menos 10 caracteres; la
// fecha contable es la del rechazo. Las de la caja única no llegan aquí (su efectivo entra a Recaudo con su arqueo). (nuevo)

/// <summary>Un rechazo registrado. (nuevo)</summary>
public sealed record PosDeliveryRejectionDto(Guid PublicId, Guid DeliveryPublicId, string DeliveryNumber, PosDeliveryRejectionOutcome Outcome, decimal Amount,
    decimal? CountedAmount, string Reason, string? VaultMovementNumber, DateTime RejectedAt);

/// <summary>Las salidas que la cooperativa admite hoy, por su nombre del parámetro (vacía: no se rechaza). (nuevo)</summary>
public sealed record PoliticaDeRechazoDeEntregasDto(IReadOnlyList<string> Outcomes);

/// <summary>Las entregas del punto de venta por recibir de una oficina con caja principal (para el supervisor). (nuevo)</summary>
public sealed record EntregasDelPuntoDeVentaDeLaOficinaDto(Guid BranchPublicId, string BranchName, IReadOnlyList<EntregaPorRecibirDto> Deliveries);

/// <summary><c>GET /api/receipts/pos-deliveries/rejection-policy</c> (<c>Receipts.Session.View</c>): qué salidas admite hoy el rechazo. (nuevo)</summary>
public sealed record GetPosDeliveryRejectionPolicyQuery : IRequest<Result<PoliticaDeRechazoDeEntregasDto>>;

public sealed class GetPosDeliveryRejectionPolicyQueryHandler(ParametrosDeCaja parametros, IDateTimeService reloj)
    : IRequestHandler<GetPosDeliveryRejectionPolicyQuery, Result<PoliticaDeRechazoDeEntregasDto>>
{
    public async Task<Result<PoliticaDeRechazoDeEntregasDto>> Handle(GetPosDeliveryRejectionPolicyQuery request, CancellationToken ct)
    {
        var salidas = RechazoDeEntregasDelPuntoDeVenta.Leer(
            await parametros.TextoAsync(ParametrosDeRecaudoYTesoreria.CajaRechazoDeEntregasDelPuntoDeVenta, reloj.HoyLocal, ct));
        return Result.Success(new PoliticaDeRechazoDeEntregasDto(salidas.Select(RechazoDeEntregasDelPuntoDeVenta.Nombre).ToList()));
    }
}

/// <summary>
/// <c>GET /api/receipts/pos-deliveries/pending</c> (<c>Receipts.Session.RejectPosDelivery</c>): las entregas del punto de venta por recibir de las oficinas del
/// alcance con caja principal, hasta hoy, para que un supervisor las rechace cuando la caja principal no está. (nuevo)
/// </summary>
public sealed record ListPendingPosDeliveriesQuery : IRequest<Result<IReadOnlyList<EntregasDelPuntoDeVentaDeLaOficinaDto>>>;

public sealed class ListPendingPosDeliveriesQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, ISender sender, ParametrosDeCaja parametros,
    IDateTimeService reloj) : IRequestHandler<ListPendingPosDeliveriesQuery, Result<IReadOnlyList<EntregasDelPuntoDeVentaDeLaOficinaDto>>>
{
    public async Task<Result<IReadOnlyList<EntregasDelPuntoDeVentaDeLaOficinaDto>>> Handle(ListPendingPosDeliveriesQuery request, CancellationToken ct)
    {
        var mio = await alcance.ObtenerAsync(ct);
        var hoy = reloj.HoyLocal;
        var oficinas = await (from v in db.Vaults.AsNoTracking()
                              join b in db.Branches.AsNoTracking() on v.BranchId equals b.Id
                              where v.Mode == VaultMode.MainCashBox
                              orderby b.Name
                              select new { b.Id, b.PublicId, b.Name }).ToListAsync(ct);
        var lista = new List<EntregasDelPuntoDeVentaDeLaOficinaDto>();
        foreach (var o in oficinas.Where(o => mio.IncluyeOficina(o.Id)))
        {
            var pendientes = await EntregasDelPuntoDeVenta.PendientesDeLaOficinaAsync(db, sender, parametros, o.Id, hoy, null, ct);
            if (pendientes.Count > 0) lista.Add(new EntregasDelPuntoDeVentaDeLaOficinaDto(o.PublicId, o.Name, pendientes.Select(EntregasDelPuntoDeVenta.Dto).ToList()));
        }
        return Result.Success<IReadOnlyList<EntregasDelPuntoDeVentaDeLaOficinaDto>>(lista);
    }
}

/// <summary>
/// <c>POST /api/receipts/sessions/{id}/pos-deliveries/{retiro}/reject</c> (desde la sesión de la caja principal) y
/// <c>POST /api/receipts/pos-deliveries/{retiro}/reject</c> (el supervisor, con la oficina), con <c>Receipts.Session.RejectPosDelivery</c>. (nuevo)
/// </summary>
public sealed record RejectPosDeliveryCommand(
    Guid DeliveryPublicId,
    PosDeliveryRejectionOutcome Outcome,
    string Reason,
    IReadOnlyList<DenominacionContadaDto>? Denominations = null,
    Guid? SessionPublicId = null,
    Guid? BranchPublicId = null) : IRequest<Result<PosDeliveryRejectionDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class RejectPosDeliveryCommandValidator : AbstractValidator<RejectPosDeliveryCommand>
{
    /// <summary>El motivo más corto que se acepta.</summary>
    public const int MotivoMinimo = 10;

    public RejectPosDeliveryCommandValidator()
    {
        RuleFor(x => x.DeliveryPublicId).NotEmpty();
        RuleFor(x => x.Outcome).IsInEnum().WithMessage("Diga dónde quedó el dinero.");
        RuleFor(x => x.Reason).NotEmpty().Must(r => r is not null && r.Trim().Length >= MotivoMinimo)
            .WithMessage($"Escriba el motivo del rechazo (al menos {MotivoMinimo} caracteres).").MaximumLength(500);
        RuleFor(x => x).Must(x => x.SessionPublicId is not null || x.BranchPublicId is not null)
            .WithMessage("Indique la sesión de la caja principal o la oficina.");
        RuleFor(x => x.Denominations).Must(d => d is { Count: > 0 }).When(x => x.Outcome == PosDeliveryRejectionOutcome.Vault)
            .WithMessage("Cuente billete por billete lo que está en la caja fuerte.");
    }
}

public sealed class RejectPosDeliveryCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    NumeradorDeRecaudo numerador,
    SegregacionDeRecaudo segregacion,
    EmisionDeRecaudo emision,
    ISender sender,
    ParametrosDeCaja parametros) : IRequestHandler<RejectPosDeliveryCommand, Result<PosDeliveryRejectionDto>>
{
    public async Task<Result<PosDeliveryRejectionDto>> Handle(RejectPosDeliveryCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Falla(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var hoy = reloj.HoyLocal;

        // (1) La salida la admite la cooperativa.
        var admitidas = RechazoDeEntregasDelPuntoDeVenta.Leer(
            await parametros.TextoAsync(ParametrosDeRecaudoYTesoreria.CajaRechazoDeEntregasDelPuntoDeVenta, hoy, ct));
        if (admitidas.Count == 0)
            return Falla(ErroresDeRecaudo.MovimientoInvalido(
                "La cooperativa no rechaza entregas del punto de venta (Recaudo → Configuración → Parámetros, «Caja.RechazoDeEntregasDelPuntoDeVenta»)."));
        if (!admitidas.Contains(request.Outcome))
            return Falla(ErroresDeRecaudo.MovimientoInvalido(
                $"La cooperativa no admite rechazar con «{RechazoDeEntregasDelPuntoDeVenta.Rotulo(request.Outcome)}»."));

        // (2) La entrega por recibir: desde la sesión de la caja principal o, sin ella, desde la oficina.
        CashSession? sesion = null;
        int oficina;
        RetiroDelPuntoDeVentaDto? retiro;
        if (request.SessionPublicId is { } sesionId)
        {
            sesion = await SesionesDeCaja.VisibleAsync(db, alcance, sesionId, seguir: true, ct);
            if (sesion is null) return Falla(ErroresDeRecaudo.NoEncontrado("La sesión"));
            if (sesion.Status is not (CashSessionState.Open or CashSessionState.ForgottenOpen)) return Falla(ErroresDeRecaudo.SesionNoAbierta());
            oficina = (await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct)).Oficina;
            retiro = (await EntregasDelPuntoDeVenta.PendientesAsync(db, sender, parametros, sesion, request.DeliveryPublicId, ct)).FirstOrDefault();
        }
        else
        {
            var deLaOficina = await db.Branches.AsNoTracking().Where(b => b.PublicId == request.BranchPublicId).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct);
            if (deLaOficina is not { } o || !(await alcance.ObtenerAsync(ct)).IncluyeOficina(o)) return Falla(ErroresDeRecaudo.NoEncontrado("La oficina"));
            oficina = o;
            retiro = (await EntregasDelPuntoDeVenta.PendientesDeLaOficinaAsync(db, sender, parametros, oficina, hoy, request.DeliveryPublicId, ct))
                .FirstOrDefault();
        }
        if (retiro is null) return Falla(ErroresDeRecaudo.NoEncontrado("La entrega del punto de venta por recibir"));

        // (3) Nunca quien la entregó (ni con Caja.UnaPersonaHaceTodo: rechazarla es decir dónde quedó su dinero).
        if (await segregacion.MismaPersonaAsync(usuario, retiro.CashierUserId, ct))
            return Falla(ErroresDeRecaudo.MovimientoInvalido("La entrega la rechaza la caja principal o un supervisor, no quien la entregó."));

        // (4) Lo que pide cada salida, antes de bloquear.
        Vault? boveda = null;
        int? segundo = null;
        IReadOnlyList<(Domain.Entities.Core.Payments.CashDenomination Denominacion, int Cantidad, decimal Valor)> billetes = [];
        int? personaDelCajero = null;
        switch (request.Outcome)
        {
            case PosDeliveryRejectionOutcome.Vault:
                boveda = await db.Vaults.FirstOrDefaultAsync(v => v.BranchId == oficina, ct);
                if (boveda is null) return Falla(ErroresDeRecaudo.MovimientoInvalido(DestinosDelEfectivo.SinBoveda));
                if (boveda.Status != ReceiptsCatalogStatus.Active) return Falla(ErroresDeRecaudo.BovedaInactiva());
                var custodia = await DestinosDelEfectivo.CustodioAsync(db, segregacion, boveda, usuario, null, hoy, ct);
                if (custodia.IsFailure)
                    return Falla(ErroresDeRecaudo.MovimientoInvalido(
                        "El dinero está en la caja fuerte: lo rechaza un custodio de la caja fuerte, que lo cuenta. " + custodia.Error.Message));
                segundo = custodia.Value;
                var contadas = await SesionesDeCaja.DenominacionesAsync(db, request.Denominations ?? [], ct);
                if (contadas.IsFailure) return Falla(contadas.Error);
                billetes = contadas.Value;
                if (billetes.Sum(b => b.Valor) <= 0m) return Falla(ErroresDeRecaudo.MovimientoInvalido("Cuente lo que está en la caja fuerte."));
                break;
            case PosDeliveryRejectionOutcome.ChargedToCashier:
                personaDelCajero = await db.Users.AsNoTracking().Where(u => u.Id == retiro.CashierUserId).Select(u => u.PersonId).FirstOrDefaultAsync(ct);
                if (personaDelCajero is null)
                    return Falla(ErroresDeRecaudo.MovimientoInvalido(
                        $"El cajero {retiro.CashierName} no tiene persona asociada a su usuario: no se le puede cargar el faltante. Asóciela en Seguridad → Usuarios."));
                break;
        }

        // (5) Los cerrojos y la relectura: una entrega se recibe o se rechaza, una vez.
        await cerrojo.TomarSetupAsync(ct: ct);
        if (sesion is not null)
        {
            await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId], exclusivo: false, ct);
            await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones, [sesion.Id], ct: ct);
        }
        if (boveda is not null) await cerrojo.BloquearAsync(NivelDeRecaudo.Boveda, TablasDeRecaudo.Bovedas, [boveda.Id], ct: ct);
        if (await db.CashMovements.AnyAsync(m => m.PosMovementDocumentPublicId == retiro.DocumentPublicId, ct))
            return Falla(ErroresDeRecaudo.MovimientoInvalido("Ese retiro del punto de venta ya se recibió: no se rechaza."));
        if (await db.PosDeliveryRejections.AnyAsync(r => r.PosMovementDocumentPublicId == retiro.DocumentPublicId, ct))
            return Falla(ErroresDeRecaudo.MovimientoInvalido("Ese retiro del punto de venta ya se rechazó."));

        var motivo = request.Reason.Trim();
        var rechazo = new PosDeliveryRejection
        {
            PosMovementDocumentPublicId = retiro.DocumentPublicId,
            PosMovementNumber = retiro.Number,
            Outcome = request.Outcome,
            Amount = retiro.Amount,
            Reason = motivo,
            BranchId = oficina,
            PosCashierUserId = retiro.CashierUserId,
            CashSessionId = sesion?.Id,
            RejectedByUserId = usuario,
            RejectedAt = reloj.UtcNow,
        };
        VaultMovement? movimiento = null;
        switch (request.Outcome)
        {
            case PosDeliveryRejectionOutcome.BackToRegister:
                var marcado = await sender.Send(new MarkPosWithdrawalForReturnCommand(retiro.DocumentPublicId), ct);
                if (marcado.IsFailure) return Falla(marcado.Error);
                break;
            case PosDeliveryRejectionOutcome.Vault:
                var contado = billetes.Sum(b => b.Valor);
                await MovimientosDeBoveda.SumarAsync(db, boveda!, billetes, ct);
                var (tipo, prefijo) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.CashMovement, null, ct);
                var texto = $"Entrega rechazada de {EntregasDelPuntoDeVenta.Rotulo(retiro)} ({retiro.Number}): {motivo}";
                movimiento = new VaultMovement
                {
                    VaultId = boveda!.Id,
                    Kind = VaultMovementKind.ReceiveFromPointOfSale,
                    Amount = contado,
                    CustodianUserId = usuario,
                    SecondCustodianUserId = segundo,
                    Reason = texto.Length > 500 ? texto[..500] : texto,
                    MovedAt = reloj.UtcNow,
                    Number = await numerador.AsignarAsync(tipo.Code, MovimientosDeBoveda.PrefijoDeBoveda + prefijo, ct),
                };
                db.VaultMovements.Add(movimiento);
                await db.SaveChangesAsync(ct);
                MovimientosDeBoveda.AgregarDenominaciones(db, movimiento, billetes, 1);
                await emision.RechazoALaCajaFuerteAsync(movimiento, boveda, retiro.Amount, retiro.CashierUserId,
                    await FaltanteDelArqueoSencillo.AlCajeroAsync(parametros, hoy, ct), hoy, tipo.Code, ct);
                rechazo.CountedAmount = contado;
                rechazo.VaultMovementId = movimiento.Id;
                break;
        }
        db.PosDeliveryRejections.Add(rechazo);
        await db.SaveChangesAsync(ct);
        if (request.Outcome == PosDeliveryRejectionOutcome.ChargedToCashier)
        {
            db.CashierReceivables.Add(new CashierReceivable
            {
                CashierPersonId = personaDelCajero!.Value,
                BranchId = oficina,
                PosDeliveryRejectionId = rechazo.Id,
                Amount = retiro.Amount,
                Balance = retiro.Amount,
            });
            await emision.RechazoACargoDelCajeroAsync(rechazo, hoy, ct);
        }
        await db.SaveChangesAsync(ct);
        return Result.Success(new PosDeliveryRejectionDto(rechazo.PublicId, retiro.DocumentPublicId, retiro.Number, rechazo.Outcome, rechazo.Amount,
            rechazo.CountedAmount, rechazo.Reason, movimiento?.Number, rechazo.RejectedAt));
    }

    private static Result<PosDeliveryRejectionDto> Falla(Error error) => Result.Failure<PosDeliveryRejectionDto>(error);
}
