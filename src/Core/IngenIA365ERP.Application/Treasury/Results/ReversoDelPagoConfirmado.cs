using System.Globalization;
using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Integration.Contracts.Treasury;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Treasury.Accounting;
using IngenIA365ERP.Application.Treasury.Common;
using IngenIA365ERP.Application.Treasury.Orders;
using IngenIA365ERP.Domain.Entities.Treasury.Payments;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Treasury;
using IngenIA365ERP.Domain.Treasury.Resultados;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Treasury.Results;

// Feature 034, D-04 (2026-12-04, pedido del dueño): el reverso controlado de un pago confirmado por error. Sólo los pagos que nadie fuera de Tesorería conoce —la
// cuenta por pagar contable (también la del egreso directo) y la orden manual—, por transferencia o pago a tercero; los de un origen siguen FR-199 de la 015. Una
// persona con Treasury.Payments.Reverse, que no es quien confirmó el pago, lo reversa con motivo y fecha: la orden queda «Reversada» (final; su resultado «girada» no
// cambia, se suma uno «reversado»), su comprobante de pago queda anulado y Contabilidad recibe el espejo exacto del pago (PagoGiradoReversado). (nuevo)

/// <summary>Una línea del espejo contable, para la vista previa: el rol en palabras, el lado y el valor. (nuevo)</summary>
public sealed record LineaDelReversoDto(string Role, string RoleName, string Side, decimal Amount, string? CrossDocument, string OriginalFact);

/// <summary>
/// La vista previa del reverso de un pago: si se puede (y si no, por qué), qué se reversa, qué efectos tiene y el espejo contable. <c>Today</c> es el tope de la
/// fecha; <c>PaidOn</c>, el piso. (nuevo)
/// </summary>
public sealed record ReversoDelPagoDto(
    Guid OrderPublicId,
    string OrderNumber,
    string Beneficiary,
    string Origin,
    string Form,
    decimal Amount,
    DateOnly? PaidOn,
    string? TreasuryReference,
    string? VoucherNumber,
    bool CanReverse,
    string? ProblemCode,
    string? Problem,
    IReadOnlyList<string> GroupedOrders,
    IReadOnlyList<string> Effects,
    IReadOnlyList<LineaDelReversoDto> Lines,
    bool PostsToAccounting,
    DateOnly Today);

/// <summary>Lo que hace falta para reversar una orden: la orden, su «girada», las agrupadas que pagó y los hechos de su pago. (nuevo)</summary>
internal sealed record PagoAReversar(PaymentOrder Orden, DisbursementResult? Girado, IReadOnlyList<PaymentOrder> Agrupadas, IReadOnlyList<HechoDelPago> Hechos,
    PaymentBatch? Lote);

/// <summary>Las reglas del reverso, comunes a la vista previa y al comando. (nuevo)</summary>
internal static class ReversosDePagos
{
    /// <summary>Lee la orden (con alcance) y lo que hace falta para reversarla; el error si no existe o está fuera del alcance.</summary>
    public static async Task<Result<PagoAReversar>> LeerAsync(IApplicationDbContext db, IAlcanceDeTesoreria alcance, EmisionDeTesoreria emision, Guid publicId,
        bool seguimiento, CancellationToken ct)
    {
        var consulta = seguimiento ? db.PaymentOrders : db.PaymentOrders.AsNoTracking();
        var orden = await consulta.FirstOrDefaultAsync(o => o.PublicId == publicId, ct);
        if (orden is null) return Result.Failure<PagoAReversar>(ErroresDeTesoreria.NoEncontrado("La orden de pago"));
        var lote = await ResultadosDelGiro.LoteAsync(db, orden.Id, ct);
        if (lote is not null && !(await alcance.ObtenerAsync(ct)).IncluyeCuenta(lote.BankAccountId))
            return Result.Failure<PagoAReversar>(ErroresDeTesoreria.NoEncontrado("La orden de pago"));
        var girado = await db.DisbursementResults.AsNoTracking()
            .FirstOrDefaultAsync(r => r.PaymentOrderId == orden.Id && r.Outcome == DisbursementOutcome.Disbursed, ct);
        var agrupadas = AgrupacionDeOrdenes.EsAgrupadora(orden)
            ? await (seguimiento ? db.PaymentOrders : db.PaymentOrders.AsNoTracking())
                .Where(o => o.ConsolidatedIntoOrderId == orden.Id && o.Status == PaymentOrderState.Disbursed).OrderBy(o => o.Id).ToListAsync(ct)
            : [];
        var hechos = girado is null ? [] : await emision.HechosDelPagoAsync([orden.PublicId, .. agrupadas.Select(a => a.PublicId)], ct);
        return Result.Success(new PagoAReversar(orden, girado, agrupadas, hechos, lote));
    }

    /// <summary>El impedimento del reverso (sin la fecha ni la persona), o nulo si cabe.</summary>
    public static async Task<Error?> ImpedimentoAsync(IApplicationDbContext db, PagoAReversar p, CancellationToken ct)
    {
        var orden = p.Orden;
        if (orden.Status == PaymentOrderState.Reversed) return ErroresDeTesoreria.ReversoYaReversada(orden.Number);
        var esAgrupada = orden.ConsolidatedIntoOrderId is not null && !AgrupacionDeOrdenes.EsAgrupadora(orden);
        var codigo = ReversoDelPago.Evaluar(orden.Status, orden.Form, orden.Origin, esAgrupada, p.Agrupadas.Select(a => a.Origin));
        if (codigo is not null)
        {
            var agrupadora = esAgrupada
                ? await db.PaymentOrders.AsNoTracking().Where(o => o.Id == orden.ConsolidatedIntoOrderId).Select(o => o.Number).FirstOrDefaultAsync(ct)
                : null;
            return ErroresDeTesoreria.ReversoNoAdmitido(codigo, orden.Number, NombresDeTesoreria.Orden(orden.Status), NombresDeTesoreria.Origen(orden.Origin), agrupadora);
        }
        if (p.Girado is null) return ErroresDeTesoreria.ReversoNoAdmitido(ReversoDelPago.CodigoNoPagada, orden.Number, NombresDeTesoreria.Orden(orden.Status),
            NombresDeTesoreria.Origen(orden.Origin), null);
        if (p.Girado.StatementLinePublicId is not null) return ErroresDeTesoreria.ReversoEnExtracto(orden.Number);
        // Las listas se arman antes: EF no traduce un lambda sobre una colección en memoria dentro de la consulta.
        var ordenes = p.Agrupadas.Select(a => a.Id).Append(orden.Id).ToList();
        var resultados = await db.DisbursementResults.AsNoTracking()
            .Where(r => r.Outcome == DisbursementOutcome.Disbursed && ordenes.Contains(r.PaymentOrderId))
            .Select(r => r.PublicId).ToListAsync(ct);
        if (await db.TreasuryReconciliationMatches.AsNoTracking().AnyAsync(m => m.IsLive && resultados.Contains(m.RecordPublicId), ct))
            return ErroresDeTesoreria.ReversoConciliado(orden.Number);
        if (p.Hechos.Any(h => h.Estado is DeliveryStatus.Rejected or DeliveryStatus.ValidationFailed))
            return ErroresDeTesoreria.ReversoOriginalRechazado(orden.Number);
        return null;
    }

    /// <summary>Los efectos del reverso, en palabras de la persona.</summary>
    public static IReadOnlyList<string> Efectos(PagoAReversar p, string? comprobante, bool contabiliza)
    {
        var orden = p.Orden;
        var efectos = new List<string>
        {
            $"La orden {orden.Number} queda «Reversada»: su pago no cuenta en los informes ni en la conciliación." +
            (comprobante is null ? string.Empty : $" El comprobante de pago {comprobante} queda anulado."),
        };
        if (p.Agrupadas.Count > 0)
            efectos.Add($"También se reversan las {p.Agrupadas.Count} órdenes que pagó: {string.Join(", ", p.Agrupadas.Select(a => a.Number))}.");
        efectos.Add(contabiliza
            ? "Contabilidad recibe el espejo exacto del pago: el débito vuelve al banco y el crédito a lo que el pago había cancelado."
            : "El pago no pasó a Contabilidad, así que el reverso tampoco.");
        var deCuentaPorPagar = orden.Origin == PaymentOrderOrigin.AccountingPayable || p.Agrupadas.Any(a => a.Origin == PaymentOrderOrigin.AccountingPayable);
        efectos.Add(deCuentaPorPagar
            ? "La cuenta por pagar vuelve a «Por pagar» en la Bandeja cuando Contabilidad registre el reverso: prográmela otra vez si hay que pagarla."
            : "Si hay que pagarla, registre una orden manual nueva.");
        return efectos;
    }

    public static IReadOnlyList<LineaDelReversoDto> Lineas(IReadOnlyList<HechoDelPago> hechos) =>
        hechos.SelectMany(h => EmisionDeTesoreria.Espejo(h.Mensaje.Type, h.Mensaje.PayloadJson))
            .Select(l => new LineaDelReversoDto(l.Role, NombresDeTesoreria.Rol(l.Role), l.Side, l.Amount, l.CrossDocument, l.OriginalFactType)).ToList();
}

/// <summary>
/// <c>GET /api/treasury/payment-orders/{id}/reversal</c> (<c>Treasury.Payments.Reverse</c>): la vista previa del reverso de un pago confirmado. Si no se puede,
/// <c>CanReverse = false</c> con el código y el mensaje; no falla por eso. (nuevo)
/// </summary>
public sealed record GetPaymentReversalQuery(Guid OrderPublicId) : IRequest<Result<ReversoDelPagoDto>>;

public sealed class GetPaymentReversalQueryHandler(
    IApplicationDbContext db,
    IAlcanceDeTesoreria alcance,
    EmisionDeTesoreria emision,
    IDateTimeService reloj) : IRequestHandler<GetPaymentReversalQuery, Result<ReversoDelPagoDto>>
{
    public async Task<Result<ReversoDelPagoDto>> Handle(GetPaymentReversalQuery request, CancellationToken ct)
    {
        var leido = await ReversosDePagos.LeerAsync(db, alcance, emision, request.OrderPublicId, seguimiento: false, ct);
        if (leido.IsFailure) return Result.Failure<ReversoDelPagoDto>(leido.Error);
        var p = leido.Value;
        var impedimento = await ReversosDePagos.ImpedimentoAsync(db, p, ct);
        var comprobante = await db.PaymentVouchers.AsNoTracking().Where(v => v.PaymentOrderId == p.Orden.Id).Select(v => v.Number).FirstOrDefaultAsync(ct);
        var contabiliza = p.Hechos.Count > 0 && EmisionDeTesoreria.ModoDelEspejo(p.Hechos) != DeliveryMode.NotPosted;
        return Result.Success(new ReversoDelPagoDto(p.Orden.PublicId, p.Orden.Number, p.Orden.BeneficiaryName, NombresDeTesoreria.Origen(p.Orden.Origin),
            NombresDeTesoreria.Forma(p.Orden.Form), p.Orden.NetAmount, p.Girado?.OccurredOn, p.Girado?.TreasuryReference, comprobante, impedimento is null,
            impedimento?.Code, impedimento?.Message, p.Agrupadas.Select(a => a.Number).ToList(),
            impedimento is null ? ReversosDePagos.Efectos(p, comprobante, contabiliza) : [], impedimento is null ? ReversosDePagos.Lineas(p.Hechos) : [], contabiliza,
            reloj.HoyLocal));
    }
}

/// <summary>
/// <c>POST /api/treasury/payment-orders/{id}/reversal</c> (<c>Treasury.Payments.Reverse</c>, con clave): reversa un pago confirmado por error con su motivo y fecha
/// (entre la del pago y hoy; sin fecha, hoy). Todo en un guardado: los resultados «reversado» de la orden y de sus agrupadas, sus estados, el espejo contable y la
/// auditoría <c>Treasury.Payment.Reversed</c>. Con «Bloquear» y sin la regla del banco, no reversa (<c>Treasury.Prevalidation.NotPostable</c>). (nuevo)
/// </summary>
public sealed record ReversePaymentCommand(Guid OrderPublicId, string Reason, DateOnly? ReversedOn = null)
    : IRequest<Result<DisbursementResultDto>>, IOperacionIdempotente, IEscrituraDeTesoreria
{
    public Guid OperationKey { get; init; }
}

public sealed class ReversePaymentCommandValidator : AbstractValidator<ReversePaymentCommand>
{
    public ReversePaymentCommandValidator()
    {
        RuleFor(x => x.OrderPublicId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Escriba el motivo del reverso: queda en el recorrido del pago y en la auditoría.")
            .MinimumLength(10).WithMessage("El motivo debe decir qué pasó (al menos 10 caracteres).")
            .MaximumLength(500);
    }
}

public sealed class ReversePaymentCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeTesoreria alcance,
    IActorActual actorActual,
    ICerrojoDeTesoreria cerrojo,
    SegregacionDeTesoreria segregacion,
    RegistroDeResultadosDelGiro registro,
    EmisionDeTesoreria emision,
    AuditoriaDeTesoreria auditoria,
    IDateTimeService reloj) : IRequestHandler<ReversePaymentCommand, Result<DisbursementResultDto>>
{
    public const string Evento = "Treasury.Payment.Reversed";

    public async Task<Result<DisbursementResultDto>> Handle(ReversePaymentCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<DisbursementResultDto>(ErroresDeTesoreria.NoEncontrado("El usuario"));
        var hoy = reloj.HoyLocal;
        var fecha = request.ReversedOn ?? hoy;
        var motivo = request.Reason.Trim();

        // Primera lectura, sin cerrojos: lo que no cabe se rechaza antes de bloquear nada.
        var previa = await ReversosDePagos.LeerAsync(db, alcance, emision, request.OrderPublicId, seguimiento: false, ct);
        if (previa.IsFailure) return Result.Failure<DisbursementResultDto>(previa.Error);
        if (await ReversosDePagos.ImpedimentoAsync(db, previa.Value, ct) is { } antes) return Result.Failure<DisbursementResultDto>(antes);
        var girado = previa.Value.Girado!;
        if (ReversoDelPago.EvaluarFecha(girado.OccurredOn, fecha, hoy) is { } codigoDeFecha)
            return Result.Failure<DisbursementResultDto>(ErroresDeTesoreria.ReversoFecha(codigoDeFecha, girado.OccurredOn, hoy));
        if (await segregacion.ReversaQuienConfirmoAsync(girado.RecordedByUserId, usuario, ct))
            return Result.Failure<DisbursementResultDto>(ErroresDeTesoreria.ReversoPorQuienConfirmo(previa.Value.Orden.Number));
        if (previa.Value.Hechos.Count > 0 && EmisionDeTesoreria.ModoDelEspejo(previa.Value.Hechos) != DeliveryMode.NotPosted)
        {
            var cuenta = previa.Value.Lote is null ? null : await db.OwnBankAccounts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == previa.Value.Lote.BankAccountId, ct);
            var validacion = await emision.ValidacionPreviaAsync([PagoGiradoReversadoV1.Type], cuenta, fecha, ct);
            if (validacion.IsFailure) return Result.Failure<DisbursementResultDto>(validacion.Error);
        }

        // Con los cerrojos, se relee y se vuelve a revisar: otra persona pudo reversarla o conciliarla entretanto.
        await ResultadosDelGiro.BloquearAsync(db, cerrojo, registro, [previa.Value.Orden, .. previa.Value.Agrupadas], ct);
        var leido = await ReversosDePagos.LeerAsync(db, alcance, emision, request.OrderPublicId, seguimiento: true, ct);
        if (leido.IsFailure) return Result.Failure<DisbursementResultDto>(leido.Error);
        var p = leido.Value;
        if (await ReversosDePagos.ImpedimentoAsync(db, p, ct) is { } despues) return Result.Failure<DisbursementResultDto>(despues);

        var ahora = reloj.UtcNow;
        var reverso = Reverso(p.Orden, p.Girado!, fecha, motivo, actor, usuario, ahora);
        db.DisbursementResults.Add(reverso);
        p.Orden.Status = PaymentOrderState.Reversed;
        foreach (var agrupada in p.Agrupadas)
        {
            var suyo = await db.DisbursementResults.AsNoTracking()
                .FirstAsync(r => r.PaymentOrderId == agrupada.Id && r.Outcome == DisbursementOutcome.Disbursed, ct);
            db.DisbursementResults.Add(Reverso(agrupada, suyo, fecha, $"Reversada con la orden agrupada {p.Orden.Number}: {motivo}", actor, usuario, ahora));
            agrupada.Status = PaymentOrderState.Reversed;
        }

        var mensaje = await emision.PagoGiradoReversadoAsync(p.Orden, reverso, p.Girado!, p.Hechos, p.Agrupadas.Select(a => a.PublicId).ToList(), ct);
        reverso.EmittedMessagePublicId = mensaje?.PublicId;
        var comprobante = await db.PaymentVouchers.AsNoTracking().Where(v => v.PaymentOrderId == p.Orden.Id).Select(v => v.Number).FirstOrDefaultAsync(ct);
        await auditoria.AgregarAsync(Evento, "PaymentOrder", p.Orden.PublicId, null, new
        {
            order = p.Orden.Number, origin = p.Orden.Origin.ToString(), amount = p.Girado!.Amount, paidOn = p.Girado.OccurredOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            reversedOn = fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), reason = motivo, voucher = comprobante,
            grouped = p.Agrupadas.Select(a => a.Number).ToList(), message = mensaje?.PublicId, reversedFacts = p.Hechos.Select(h => h.Mensaje.PublicId).ToList(),
            by = actor.Clave,
        }, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(ResultadosDelGiro.Dto(reverso, p.Orden));
    }

    private static DisbursementResult Reverso(PaymentOrder orden, DisbursementResult girado, DateOnly fecha, string motivo, Actor actor, int usuario, DateTime ahora) => new()
    {
        PaymentOrderId = orden.Id, Outcome = DisbursementOutcome.Reversed, OccurredOn = fecha, Amount = girado.Amount, TreasuryReference = girado.TreasuryReference,
        Reason = motivo.Length <= 500 ? motivo : motivo[..500], Source = PaymentResponseSource.Manual, RecordedByUserId = usuario,
        RecordedByCentralUserId = actor.CentralUserId, RecordedByName = actor.Clave.Length <= 150 ? actor.Clave : actor.Clave[..150], RecordedAt = ahora,
    };
}
