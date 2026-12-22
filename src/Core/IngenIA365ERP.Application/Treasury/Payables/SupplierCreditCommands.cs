using FluentValidation;
using IngenIA365ERP.Application.Common.Approvals;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Paging;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Treasury.Accounting;
using IngenIA365ERP.Application.Treasury.Common;
using IngenIA365ERP.Application.Treasury.Orders;
using IngenIA365ERP.Domain.Entities.Treasury.Payments;
using IngenIA365ERP.Domain.Enums.Treasury;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Treasury.Payables;

// Feature 039: el saldo a favor de un proveedor se ve, se aplica —todo o en parte— a una factura o cuenta por pagar abierta suya, y se retira mientras el pago no
// haya salido.

/// <summary>Un uso del saldo a favor. (nuevo)</summary>
public sealed record SupplierCreditApplicationDto(Guid PublicId, string TargetNumber, string? OrderNumber, decimal Amount, DateOnly AppliedOn, string AppliedBy, bool ClosedOrder,
    DateTime? ReversedAt, string? ReversedBy, string? ReversalReason, bool CanReverse);

/// <summary>El saldo a favor que dejó una nota crédito: su origen, lo usado y lo disponible. <c>Absorbed</c>: lo que la nota bajó de la propia factura. (nuevo)</summary>
public sealed record SupplierCreditDto(Guid PublicId, Guid SupplierPersonPublicId, string SupplierName, string SupplierDocument, Guid NotePublicId, string NoteNumber,
    string SupplierNoteNumber, string InvoiceNumber, bool IsPriorInvoice, DateOnly IssueDate, decimal NoteAmount, decimal Absorbed, decimal Original, decimal Used,
    decimal Available, SupplierCreditState Status, IReadOnlyList<SupplierCreditApplicationDto> Applications);

/// <summary><c>GET /api/treasury/supplier-credits</c>: los saldos a favor de proveedores, con su origen y sus usos (feature 039). (nuevo)</summary>
public sealed record ListSupplierCreditsQuery(Guid? PersonPublicId, bool OnlyAvailable, PageRequest Page) : IRequest<Result<PagedResult<SupplierCreditDto>>>;

public sealed class ListSupplierCreditsQueryHandler(IApplicationDbContext db) : IRequestHandler<ListSupplierCreditsQuery, Result<PagedResult<SupplierCreditDto>>>
{
    public async Task<Result<PagedResult<SupplierCreditDto>>> Handle(ListSupplierCreditsQuery request, CancellationToken ct)
    {
        // La nota que sólo bajó su propia factura no dejó saldo: no es un saldo a favor.
        var consulta = db.SupplierCredits.AsNoTracking().Where(c => c.OriginalAmount > 0m);
        if (request.PersonPublicId is { } persona) consulta = consulta.Where(c => db.People.Any(p => p.Id == c.SupplierPersonId && p.PublicId == persona));
        if (request.OnlyAvailable) consulta = consulta.Where(c => c.Status == SupplierCreditState.Available && c.OriginalAmount > c.UsedAmount);
        var total = await consulta.LongCountAsync(ct);
        var filas = await consulta.OrderByDescending(c => c.IssueDate).ThenByDescending(c => c.Id).Skip((request.Page.SafePage - 1) * request.Page.SafePageSize)
            .Take(request.Page.SafePageSize).ToListAsync(ct);
        return Result.Success(new PagedResult<SupplierCreditDto>(await DtosAsync(db, filas, ct), request.Page.SafePage, request.Page.SafePageSize, total));
    }

    internal static async Task<IReadOnlyList<SupplierCreditDto>> DtosAsync(IApplicationDbContext db, IReadOnlyList<SupplierCredit> filas, CancellationToken ct)
    {
        var ids = filas.Select(c => c.Id).ToList();
        var usos = await db.SupplierCreditApplications.AsNoTracking().Where(a => ids.Contains(a.SupplierCreditId)).OrderBy(a => a.Id).ToListAsync(ct);
        var idsDeOrden = usos.Select(a => a.PaymentOrderId).OfType<int>().Distinct().ToList();
        var ordenes = await db.PaymentOrders.AsNoTracking().Where(o => idsDeOrden.Contains(o.Id)).ToDictionaryAsync(o => o.Id, ct);
        var personas = filas.Select(c => c.SupplierPersonId).Distinct().ToList();
        var nombres = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => personas.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        return filas.Select(c =>
        {
            var p = nombres[c.SupplierPersonId];
            return new SupplierCreditDto(c.PublicId, p.PublicId, Receipts.CashDesk.OperacionesDeCaja.Nombre(p), p.TaxId, c.NotePublicId, c.NoteNumber, c.SupplierNoteNumber,
                c.InvoiceNumber, c.IsPriorInvoice, c.IssueDate, c.NoteAmount, c.AbsorbedAmount, c.OriginalAmount, c.UsedAmount, c.Disponible(), c.Status,
                usos.Where(a => a.SupplierCreditId == c.Id).Select(a =>
                {
                    var orden = a.PaymentOrderId is int o ? ordenes.GetValueOrDefault(o) : null;
                    return new SupplierCreditApplicationDto(a.PublicId, a.TargetNumber, orden?.Number, a.Amount, a.AppliedOn, a.AppliedByName, a.ClosedOrder, a.ReversedAt,
                        a.ReversedByName, a.ReversalReason, a.Vigente && (orden is null || !OrdenesPorAjustar.YaSalio(orden)));
                }).ToList());
        }).ToList();
    }
}

/// <summary>
/// <c>POST /api/treasury/supplier-credits/{id}/applications</c> (<c>Treasury.Payables.ApplyCredit</c>, con clave; feature 039): paga con el saldo a favor, todo o
/// en parte, una orden de factura de proveedor o de cuenta por pagar (<see cref="PaymentOrderPublicId"/>), o una cuenta por pagar contable sin orden
/// (<see cref="CrossDocument"/>). Baja lo que se gira y, en cero, cierra la orden sin giro; en Contabilidad mueve el cruce. (nuevo)
/// </summary>
public sealed record ApplySupplierCreditCommand(Guid CreditPublicId, decimal Amount, Guid? PaymentOrderPublicId = null, string? CrossDocument = null)
    : IRequest<Result<SupplierCreditDto>>, IOperacionIdempotente, IEscrituraDeTesoreria
{
    public Guid OperationKey { get; init; }
}

public sealed class ApplySupplierCreditCommandValidator : AbstractValidator<ApplySupplierCreditCommand>
{
    public ApplySupplierCreditCommandValidator()
    {
        RuleFor(x => x.CreditPublicId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0m).WithMessage("Escriba cuánto del saldo a favor se usa.").PrecisionScale(18, 2, true).WithMessage("El valor admite hasta 2 decimales.");
        RuleFor(x => x.CrossDocument).MaximumLength(SupplierCredit.LargoDelCruce);
        RuleFor(x => x.PaymentOrderPublicId).Must((x, o) => o is not null ^ !string.IsNullOrWhiteSpace(x.CrossDocument))
            .WithMessage("Elija la factura o la cuenta por pagar que se paga con el saldo a favor.");
    }
}

public sealed class ApplySupplierCreditCommandHandler(
    IApplicationDbContext db,
    DeudaPorCruce deuda,
    IActorActual actorActual,
    ICerrojoDeTesoreria cerrojo,
    IMotorDeAprobaciones motor,
    ValidadorDeOrdenes validador,
    ParametrosDeTesoreria parametros,
    EmisionDeTesoreria emision,
    AuditoriaDeTesoreria auditoria,
    IDateTimeService reloj) : IRequestHandler<ApplySupplierCreditCommand, Result<SupplierCreditDto>>
{
    public const string Evento = "Treasury.SupplierCredit.Applied";

    public Task<Result<SupplierCreditDto>> Handle(ApplySupplierCreditCommand request, CancellationToken ct) =>
        TransaccionExplicita.EjecutarAsync(db, () => AplicarAsync(request, ct), ct);

    private async Task<Result<SupplierCreditDto>> AplicarAsync(ApplySupplierCreditCommand request, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        var previa = await emision.ValidacionPreviaDelSaldoAFavorAsync(hoy, ct);
        if (previa.IsFailure) return Falla(previa.Error);

        // Con la configuración en exclusivo no hay otra aplicación, conversión ni anulación a la vez: el saldo se lee ya bloqueado.
        await cerrojo.TomarSetupAsync(exclusivo: true, ct: ct);
        var credito = await db.SupplierCredits.FirstOrDefaultAsync(c => c.PublicId == request.CreditPublicId, ct);
        if (credito is null) return Falla(ErroresDeTesoreria.NoEncontrado("El saldo a favor"));
        if (credito.Status != SupplierCreditState.Available) return Falla(ErroresDeSaldosAFavor.NoDisponible(credito.NoteNumber));
        if (request.Amount > credito.Disponible()) return Falla(ErroresDeSaldosAFavor.SobreElSaldo(credito.Disponible()));

        var actor = await actorActual.ObtenerAsync(ct);
        var ahora = reloj.UtcNow;
        var aplicacion = new SupplierCreditApplication
        {
            Credit = credito, SupplierCreditId = credito.Id, Amount = request.Amount, AppliedOn = hoy, AppliedAt = ahora,
            AppliedByName = CuentasPorPagarDeTesoreria.Recortar(actor.Clave, 150),
        };
        PaymentOrder? orden = null;
        if (request.PaymentOrderPublicId is { } idDeOrden)
        {
            orden = await db.PaymentOrders.FirstOrDefaultAsync(o => o.PublicId == idDeOrden, ct);
            if (orden is null) return Falla(ErroresDeTesoreria.NoEncontrado("La orden de pago"));
            if (orden.BeneficiaryPersonId != credito.SupplierPersonId) return Falla(ErroresDeSaldosAFavor.OtroProveedor());
            var motivo = $"Saldo a favor de la nota {credito.NoteNumber}";
            if (orden.Origin is not (PaymentOrderOrigin.SupplierInvoice or PaymentOrderOrigin.AccountingPayable) || AgrupacionDeOrdenes.EsAgrupadora(orden) || orden.VoidRequested
                || !CuentasPorPagarDeTesoreria.Abiertas.Contains(orden.Status) || OrdenesPorAjustar.YaSalio(orden)
                || !await OrdenesPorAjustar.DesagruparSiHaceFaltaAsync(db, motor, orden, motivo, ahora, ct))
                return Descartar(ErroresDeSaldosAFavor.OrdenNoAplica(orden.Number, NombresDeTesoreria.Orden(orden.Status)));
            if (request.Amount > orden.NetAmount) return Descartar(ErroresDeSaldosAFavor.SobreLaDeuda($"la orden {orden.Number}", orden.NetAmount));
            await OrdenesPorAjustar.SacarDelLoteAsync(db, motor, orden, motivo, ahora, ct);

            aplicacion.PaymentOrderId = orden.Id;
            aplicacion.IsAccountingPayable = orden.Origin == PaymentOrderOrigin.AccountingPayable;
            aplicacion.TargetCrossDocument = orden.CruceDelPago;
            aplicacion.TargetNumber = CuentasPorPagarDeTesoreria.Recortar(orden.CruceDelPago, 60);
            aplicacion.ClosedOrder = request.Amount == orden.NetAmount;
            if (aplicacion.ClosedOrder)
                (orden.Status, orden.VoidRequested, orden.VoidReason) = (PaymentOrderState.Voided, false,
                    CuentasPorPagarDeTesoreria.Recortar($"{OrdenesPorAjustar.MotivoSaldoEnCero} de la nota {credito.NoteNumber}: se cerró sin giro.", 500));
            else
                await CuentasPorPagarDeTesoreria.ReajustarAsync(orden, orden.NetAmount - request.Amount, orden.GrossAmount - request.Amount, validador, parametros, ct);
        }
        else
        {
            var cruce = request.CrossDocument!.Trim();
            var proveedor = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => p.Id == credito.SupplierPersonId).Select(p => p.PublicId).FirstAsync(ct);
            var cuenta = (await deuda.CuentasPorPagarAsync(new FiltroDeCuentasPorPagar(proveedor, null), ct)).FirstOrDefault(c => c.Number == cruce);
            if (cuenta is null) return Falla(ErroresDeTesoreriaT2Pagos.CuentaPorPagarInexistente(cruce));
            var abiertas = CuentasPorPagarDeTesoreria.Abiertas.ToList();
            var enOrdenes = await db.PaymentOrders.Where(o => o.Origin == PaymentOrderOrigin.AccountingPayable && o.BeneficiaryPersonId == credito.SupplierPersonId
                                                              && o.OriginOrderNumber == cruce && abiertas.Contains(o.Status)).SumAsync(o => o.NetAmount, ct);
            if (request.Amount > cuenta.Pending - enOrdenes) return Falla(ErroresDeSaldosAFavor.SobreLaDeuda(cruce, Math.Max(0m, cuenta.Pending - enOrdenes)));
            aplicacion.IsAccountingPayable = true;
            aplicacion.TargetCrossDocument = cruce;
            aplicacion.TargetNumber = cruce;
        }

        credito.Usar(request.Amount);
        db.SupplierCreditApplications.Add(aplicacion);
        await emision.SaldoAFavorDeProveedorAsync(credito, aplicacion, orden, hoy, reverso: false, ct);
        await auditoria.AgregarAsync(Evento, "SupplierCredit", credito.PublicId, new { available = credito.Disponible() + request.Amount },
            new { available = credito.Disponible(), note = credito.NoteNumber, target = aplicacion.TargetNumber, order = orden?.Number, amount = request.Amount,
                closedOrder = aplicacion.ClosedOrder, application = aplicacion.PublicId, by = actor.Clave }, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success((await ListSupplierCreditsQueryHandler.DtosAsync(db, [credito], ct))[0]);
    }

    private Result<SupplierCreditDto> Descartar(Error error)
    {
        db.DescartarCambios();
        return Falla(error);
    }

    private static Result<SupplierCreditDto> Falla(Error error) => Result.Failure<SupplierCreditDto>(error);
}

/// <summary>
/// <c>POST /api/treasury/supplier-credits/applications/{id}/reversal</c> (<c>Treasury.Payables.ApplyCredit</c>, con clave y motivo; feature 039): retira una
/// aplicación mientras el pago no haya salido: la orden vuelve a su valor (o se reabre) y el saldo vuelve a estar disponible. (nuevo)
/// </summary>
public sealed record ReverseSupplierCreditApplicationCommand(Guid ApplicationPublicId, string Reason)
    : IRequest<Result<SupplierCreditDto>>, IOperacionIdempotente, IEscrituraDeTesoreria, IConMotivo
{
    public Guid OperationKey { get; init; }
}

public sealed class ReverseSupplierCreditApplicationCommandValidator : ValidadorConMotivo<ReverseSupplierCreditApplicationCommand>
{
    public ReverseSupplierCreditApplicationCommandValidator() => RuleFor(x => x.ApplicationPublicId).NotEmpty();
}

public sealed class ReverseSupplierCreditApplicationCommandHandler(
    IApplicationDbContext db,
    IActorActual actorActual,
    ICerrojoDeTesoreria cerrojo,
    IMotorDeAprobaciones motor,
    ValidadorDeOrdenes validador,
    ParametrosDeTesoreria parametros,
    EmisionDeTesoreria emision,
    AuditoriaDeTesoreria auditoria,
    IDateTimeService reloj) : IRequestHandler<ReverseSupplierCreditApplicationCommand, Result<SupplierCreditDto>>
{
    public const string Evento = "Treasury.SupplierCredit.ApplicationReversed";

    public Task<Result<SupplierCreditDto>> Handle(ReverseSupplierCreditApplicationCommand request, CancellationToken ct) =>
        TransaccionExplicita.EjecutarAsync(db, () => RetirarAsync(request, ct), ct);

    private async Task<Result<SupplierCreditDto>> RetirarAsync(ReverseSupplierCreditApplicationCommand request, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        var previa = await emision.ValidacionPreviaDelSaldoAFavorAsync(hoy, ct);
        if (previa.IsFailure) return Falla(previa.Error);
        await cerrojo.TomarSetupAsync(exclusivo: true, ct: ct);
        var aplicacion = await db.SupplierCreditApplications.Include(a => a.Credit).FirstOrDefaultAsync(a => a.PublicId == request.ApplicationPublicId, ct);
        if (aplicacion is null) return Falla(ErroresDeTesoreria.NoEncontrado("La aplicación del saldo a favor"));
        if (!aplicacion.Vigente) return Falla(ErroresDeSaldosAFavor.YaRetirada());
        var credito = aplicacion.Credit!;
        var ahora = reloj.UtcNow;
        var motivo = CuentasPorPagarDeTesoreria.Recortar(request.Reason, 500);

        PaymentOrder? orden = null;
        if (aplicacion.PaymentOrderId is int id)
        {
            orden = await db.PaymentOrders.FirstAsync(o => o.Id == id, ct);
            var texto = $"Se retiró el saldo a favor de la nota {credito.NoteNumber}";
            if (OrdenesPorAjustar.YaSalio(orden) || !await OrdenesPorAjustar.DesagruparSiHaceFaltaAsync(db, motor, orden, texto, ahora, ct))
                return Descartar(ErroresDeSaldosAFavor.PagoYaSalio(aplicacion.TargetNumber));
            if (OrdenesPorAjustar.CerradaEnCero(orden))
            {
                orden.VoidReason = null;
                await CuentasPorPagarDeTesoreria.ReajustarAsync(orden, aplicacion.Amount, aplicacion.Amount, validador, parametros, ct);
            }
            else if (CuentasPorPagarDeTesoreria.Abiertas.Contains(orden.Status) || orden.Status == PaymentOrderState.Rejected)
            {
                await OrdenesPorAjustar.SacarDelLoteAsync(db, motor, orden, texto, ahora, ct);
                await CuentasPorPagarDeTesoreria.ReajustarAsync(orden, orden.NetAmount + aplicacion.Amount, orden.GrossAmount + aplicacion.Amount, validador, parametros, ct);
            }
            // Anulada por una persona: la deuda vuelve sola a la lista de cuentas por pagar contables.
        }
        else if (await db.PaymentOrders.AnyAsync(o => o.Origin == PaymentOrderOrigin.AccountingPayable && o.BeneficiaryPersonId == credito.SupplierPersonId
                     && o.OriginOrderNumber == aplicacion.TargetCrossDocument && o.ReceivedAt >= aplicacion.AppliedAt
                     && (o.Status == PaymentOrderState.Sent || o.Status == PaymentOrderState.Disbursed), ct))
        {
            return Falla(ErroresDeSaldosAFavor.PagoYaSalio(aplicacion.TargetNumber));
        }

        var actor = await actorActual.ObtenerAsync(ct);
        credito.Devolver(aplicacion.Amount);
        (aplicacion.ReversedAt, aplicacion.ReversedByName, aplicacion.ReversalReason, aplicacion.ReversalPublicId) =
            (ahora, CuentasPorPagarDeTesoreria.Recortar(actor.Clave, 150), motivo, Guid.NewGuid());
        await emision.SaldoAFavorDeProveedorAsync(credito, aplicacion, orden, hoy, reverso: true, ct);
        await auditoria.AgregarAsync(Evento, "SupplierCredit", credito.PublicId, new { available = credito.Disponible() - aplicacion.Amount },
            new { available = credito.Disponible(), note = credito.NoteNumber, target = aplicacion.TargetNumber, order = orden?.Number, amount = aplicacion.Amount, reason = motivo,
                application = aplicacion.PublicId, by = actor.Clave }, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success((await ListSupplierCreditsQueryHandler.DtosAsync(db, [credito], ct))[0]);
    }

    private Result<SupplierCreditDto> Descartar(Error error)
    {
        db.DescartarCambios();
        return Falla(error);
    }

    private static Result<SupplierCreditDto> Falla(Error error) => Result.Failure<SupplierCreditDto>(error);
}
