using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Treasury.Common;
using IngenIA365ERP.Application.Treasury.PaymentFiles;
using IngenIA365ERP.Application.Treasury.Results;
using IngenIA365ERP.Domain.Enums.Treasury;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Treasury.Batches;

// Feature 034 (2026-12-04, pedido del dueño: «simplificar el flujo de Tesorería por lo menos un 50 %»). Dos operaciones que juntan pasos que la persona hacía
// uno por uno, con los mismos comandos de siempre (sus validaciones, su segregación y su auditoría):
//   «Pagar ahora»: armar el lote, enviarlo a aprobación y, si la persona puede aprobar (TES/UnaPersonaHaceTodo y el permiso), aprobarlo. Antes: tres pasos.
//   «Confirmar pagado»: con el lote aprobado por el portal, marcarlo enviado; y con el lote enviado, registrar pagadas todas sus órdenes con una constancia.
//   Antes: marcar enviado en Lotes y registrar el resultado orden por orden en Resultados del giro.
// Un flujo por el portal pasa de cinco pasos (armar, enviar, aprobar, marcar enviado, registrar el resultado) a dos (Pagar ahora, Confirmar pagado).

/// <summary>El lote después de una operación del flujo simple: su etapa en palabras, qué sigue y, si no llegó tan lejos, por qué. (nuevo)</summary>
public sealed record LoteAvanzadoDto(PaymentBatchDto Batch, string Stage, string NextStep, string? Pending);

/// <summary>Quién puede qué en el flujo simple. (nuevo)</summary>
public sealed class PermisosDelFlujoSimple(ICurrentUserPermissions permisos, ParametrosDeTesoreria parametros)
{
    public const string Aprobar = "Treasury.Batches.Approve";
    public const string MarcarEnviado = "Treasury.PaymentFiles.MarkSent";
    public const string RegistrarResultados = "Treasury.Results.Register";

    public async Task<bool> TieneAsync(string permiso, CancellationToken ct) => permisos.EsMaestroGlobal || (await permisos.ListAsync(ct)).Contains(permiso);

    /// <summary>Aprueba en el mismo paso sólo si la empresa tiene «una persona hace todo» y la persona tiene el permiso de aprobar.</summary>
    public async Task<bool> ApruebaAsync(DateOnly fecha, CancellationToken ct) =>
        await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.TesoreriaUnaPersonaHaceTodo, fecha, ct) && await TieneAsync(Aprobar, ct);

    public static string QueSigue(PaymentBatchDto lote) => (lote.Status, lote.Form) switch
    {
        (PaymentBatchState.Draft, _) => $"Enviar el lote {lote.Number} a aprobación.",
        (PaymentBatchState.PendingApproval, _) => $"Aprobar el lote {lote.Number} (lo aprueba quien tiene ese permiso).",
        (PaymentBatchState.Approved, PaymentBatchForm.File) => $"Generar el archivo del lote {lote.Number}, cargarlo en el banco y marcarlo enviado.",
        (PaymentBatchState.Approved, PaymentBatchForm.BankPortal) => "Hacer el pago en el portal del banco y, con la constancia, «Confirmar pagado».",
        (PaymentBatchState.Approved, _) => "Emitir los cheques y entregarlos.",
        (PaymentBatchState.Sent or PaymentBatchState.PartiallyConfirmed, PaymentBatchForm.Checks) => "Entregar cada cheque y registrar su constancia en Cheques girados.",
        (PaymentBatchState.Sent or PaymentBatchState.PartiallyConfirmed, _) => "Cuando el banco confirme, «Confirmar pagado» con la constancia.",
        _ => "Siga el pago en la bandeja.",
    };
}

/// <summary>
/// <c>POST /api/treasury/payment-batches/pay-now</c> (<c>Treasury.Batches.Prepare</c>, con clave): arma el lote, lo envía a aprobación y, si la persona puede, lo
/// aprueba, en una transacción. El armado y el envío son obligatorios (si fallan, no queda nada); la aprobación es opcional: si la rechaza (segregación, montos,
/// otro nivel), el lote queda por aprobar y lo dice. (nuevo)
/// </summary>
public sealed record PayOrdersNowCommand(
    Guid BankAccountPublicId,
    PaymentBatchForm Form,
    DateOnly PayDate,
    IReadOnlyList<Guid> OrderPublicIds,
    Guid? BankFileFormatPublicId = null,
    Guid? LiquidityFundUsePublicId = null,
    string? Note = null) : IRequest<Result<LoteAvanzadoDto>>, IOperacionIdempotente, IEscrituraDeTesoreria
{
    public Guid OperationKey { get; init; }
}

public sealed class PayOrdersNowCommandValidator : AbstractValidator<PayOrdersNowCommand>
{
    public PayOrdersNowCommandValidator()
    {
        RuleFor(x => x.BankAccountPublicId).NotEmpty().WithMessage("Elija la cuenta del banco de origen.");
        RuleFor(x => x.Form).IsInEnum();
        RuleFor(x => x.OrderPublicIds).NotEmpty().WithMessage("Elija las órdenes que se pagan.");
        RuleFor(x => x.OrderPublicIds).Must(l => l is null || l.Count <= 500).WithMessage("A lo sumo 500 órdenes por lote.");
        RuleFor(x => x.Note).MaximumLength(200);
    }
}

public sealed class PayOrdersNowCommandHandler(IApplicationDbContext db, ISender sender, ICerrojoDeTesoreria cerrojo, PermisosDelFlujoSimple permisos)
    : IRequestHandler<PayOrdersNowCommand, Result<LoteAvanzadoDto>>
{
    public async Task<Result<LoteAvanzadoDto>> Handle(PayOrdersNowCommand request, CancellationToken ct)
    {
        var aprueba = await permisos.ApruebaAsync(request.PayDate, ct);
        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            // Los cerrojos de lo que ya existe, en su orden y antes de numerar (como el egreso directo): setup, la cuenta de origen y las órdenes.
            await cerrojo.TomarSetupAsync(ct: ct);
            var cuenta = await db.OwnBankAccounts.AsNoTracking().Where(c => c.PublicId == request.BankAccountPublicId).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
            if (cuenta is null) return Result.Failure<LoteAvanzadoDto>(ErroresDeTesoreria.NoEncontrado("La cuenta de origen"));
            await cerrojo.BloquearAsync(NivelDeTesoreria.CuentaDeOrigen, [cuenta.Value], exclusivo: true, ct);
            var ordenes = await db.PaymentOrders.AsNoTracking().Where(o => request.OrderPublicIds.Contains(o.PublicId)).Select(o => (long)o.Id).ToListAsync(ct);
            if (ordenes.Count > 0) await cerrojo.BloquearAsync(NivelDeTesoreria.Ordenes, ordenes.Order().ToList(), ct: ct);

            var creado = await sender.Send(new CreatePaymentBatchCommand(request.BankAccountPublicId, request.Form, request.PayDate, request.OrderPublicIds,
                request.BankFileFormatPublicId, request.LiquidityFundUsePublicId, request.Note) { OperationKey = Guid.NewGuid() }, ct);
            if (creado.IsFailure) return Result.Failure<LoteAvanzadoDto>(creado.Error);
            var lote = creado.Value;
            if (lote.OrderCount == 0)
                return Result.Failure<LoteAvanzadoDto>(new ErrorConDatos("Treasury.PayNow.NothingFits",
                    "No se armó el lote: ninguna de las órdenes cabe. " + string.Join(" ", lote.Pending.Select(p => $"{p.OrderNumber}: {NombresDeTesoreria.Motivo(p.Reason)}")),
                    new { pending = lote.Pending }));
            var interno = await db.PaymentBatches.AsNoTracking().Where(b => b.PublicId == lote.PublicId).Select(b => b.Id).SingleAsync(ct);
            cerrojo.AnotarFilasPropias(NivelDeTesoreria.Lote, [interno]);

            if (lote.Status == PaymentBatchState.Draft)
            {
                var enviado = await sender.Send(new SubmitPaymentBatchCommand(lote.PublicId) { OperationKey = Guid.NewGuid() }, ct);
                if (enviado.IsFailure) return Result.Failure<LoteAvanzadoDto>(enviado.Error);
                lote = enviado.Value;
            }

            string? pendiente = null;
            if (lote.Status == PaymentBatchState.PendingApproval && aprueba)
            {
                var guardado = await TransaccionExplicita.PuntoDeGuardadoAsync(db, ct);
                var aprobado = await sender.Send(new ApprovePaymentBatchCommand(lote.PublicId) { OperationKey = Guid.NewGuid() }, ct);
                if (aprobado.IsSuccess) lote = aprobado.Value;
                else
                {
                    await TransaccionExplicita.VolverAAsync(db, guardado, ct);
                    pendiente = $"El lote quedó por aprobar: {aprobado.Error.Message}";
                }
            }
            else if (lote.Status == PaymentBatchState.PendingApproval)
                pendiente = "El lote quedó por aprobar: lo aprueba otra persona con el permiso de aprobar lotes.";
            if (lote.Status == PaymentBatchState.PendingApproval && pendiente is null) pendiente = "Faltan aprobaciones de otro nivel para el lote.";
            return Result.Success(new LoteAvanzadoDto(lote, NombresDeTesoreria.EtapaDeLote(lote.Status), PermisosDelFlujoSimple.QueSigue(lote), pendiente));
        }, ct);
    }
}

/// <summary>
/// <c>POST /api/treasury/payment-batches/{id}/confirm-paid</c> (<c>Treasury.Results.Register</c>, con clave): con el lote aprobado por el portal, lo marca enviado
/// (con quién digitó y quién autorizó); con el lote enviado, registra pagadas todas sus órdenes enviadas con una sola constancia (adjunta al lote). Son dos
/// operaciones de siempre, una tras otra: si la segunda no cabe (por ejemplo, la empresa exige que registre el resultado una tercera persona), el lote queda
/// enviado y lo dice; volver a pedirlo sólo registra lo que falta. (nuevo)
/// </summary>
public sealed record ConfirmBatchPaidCommand(
    Guid BatchPublicId,
    DateOnly OccurredOn,
    string? TreasuryReference,
    Guid? SupportAttachmentPublicId,
    string? UploadedAtBankBy = null,
    string? AuthorizedAtBankBy = null) : IRequest<Result<LoteAvanzadoDto>>, IOperacionIdempotente, IEscrituraDeTesoreria
{
    public Guid OperationKey { get; init; }
}

public sealed class ConfirmBatchPaidCommandValidator : AbstractValidator<ConfirmBatchPaidCommand>
{
    public ConfirmBatchPaidCommandValidator()
    {
        RuleFor(x => x.BatchPublicId).NotEmpty();
        RuleFor(x => x.SupportAttachmentPublicId).NotEmpty().WithMessage("Adjunte la constancia del pago.");
        RuleFor(x => x.TreasuryReference).MaximumLength(60);
        RuleFor(x => x.UploadedAtBankBy).MaximumLength(150);
        RuleFor(x => x.AuthorizedAtBankBy).MaximumLength(150);
    }
}

public sealed class ConfirmBatchPaidCommandHandler(IApplicationDbContext db, ISender sender, IDateTimeService reloj, IActorActual actorActual, PermisosDelFlujoSimple permisos,
    ICerrojoDeTesoreria cerrojo)
    : IRequestHandler<ConfirmBatchPaidCommand, Result<LoteAvanzadoDto>>
{
    public async Task<Result<LoteAvanzadoDto>> Handle(ConfirmBatchPaidCommand request, CancellationToken ct)
    {
        if (request.OccurredOn > reloj.HoyLocal)
            return Result.Failure<LoteAvanzadoDto>(new Error("Treasury.ConfirmPaid.FutureDate", "La fecha del pago no puede ser posterior a hoy."));
        var visto = await sender.Send(new GetPaymentBatchQuery(request.BatchPublicId), ct);
        if (visto.IsFailure) return Result.Failure<LoteAvanzadoDto>(visto.Error);
        var lote = visto.Value;

        // Las órdenes del lote: si alguna es de Recaudo (la devolución de un saldo a favor), sus cerrojos van antes que los de Tesorería y no se pueden pedir
        // dos veces en la misma transacción; por eso ese lote se marca enviado y el pago se confirma en una segunda pulsación.
        var ids = lote.Items.Select(i => i.OrderPublicId).ToList();
        var ordenes = await db.PaymentOrders.AsNoTracking().Where(o => ids.Contains(o.PublicId)).Select(o => new { o.Id, o.PublicId, o.Status, o.Origin }).ToListAsync(ct);
        var conRecaudo = ordenes.Any(o => o.Origin == PaymentOrderOrigin.Receipts);
        var marcadoAhora = false;

        // Un lote de cheques no se confirma aquí, en ningún estado: cada cheque se confirma al entregarlo, con su constancia de entrega (FR-113).
        if (lote.Form == PaymentBatchForm.Checks)
            return Result.Failure<LoteAvanzadoDto>(new Error("Treasury.ConfirmPaid.Checks",
                $"El lote {lote.Number} es de cheques: cada cheque se confirma al entregarlo, en Cheques girados."));

        // 1. Por el portal y aprobado: marcarlo enviado (los nombres, si no vienen, son de quien confirma).
        if (lote.Status == PaymentBatchState.Approved)
        {
            if (lote.Form != PaymentBatchForm.BankPortal)
                return Result.Failure<LoteAvanzadoDto>(new Error("Treasury.ConfirmPaid.NotSent",
                    $"El lote {lote.Number} todavía no se ha enviado: genere el archivo, cárguelo en el banco y márquelo enviado."));
            if (!await permisos.TieneAsync(PermisosDelFlujoSimple.MarcarEnviado, ct))
                return Result.Failure<LoteAvanzadoDto>(new Error("Treasury.ConfirmPaid.PermissionMissing",
                    $"Le falta el permiso de marcar lotes enviados ({PermisosDelFlujoSimple.MarcarEnviado})."));
            var actor = await actorActual.ObtenerAsync(ct);
            if (!conRecaudo)
            {
                // Los cerrojos de los dos pasos, en su orden y antes de numerar nada: así el registro del resultado los encuentra tomados.
                await cerrojo.TomarSetupAsync(ct: ct);
                var cuenta = await db.PaymentBatches.AsNoTracking().Where(b => b.PublicId == lote.PublicId).Select(b => new { b.Id, b.BankAccountId }).SingleAsync(ct);
                await cerrojo.BloquearAsync(NivelDeTesoreria.CuentaDeOrigen, [cuenta.BankAccountId], exclusivo: true, ct);
                await cerrojo.BloquearAsync(NivelDeTesoreria.Lote, [cuenta.Id], ct: ct);
                await cerrojo.BloquearAsync(NivelDeTesoreria.Ordenes, ordenes.Select(o => (long)o.Id).Order().ToList(), ct: ct);
            }
            var enviado = await sender.Send(new MarkPaymentBatchSentByPortalCommand(lote.PublicId,
                string.IsNullOrWhiteSpace(request.UploadedAtBankBy) ? actor.Clave : request.UploadedAtBankBy.Trim(),
                string.IsNullOrWhiteSpace(request.AuthorizedAtBankBy) ? actor.Clave : request.AuthorizedAtBankBy.Trim()) { OperationKey = Guid.NewGuid() }, ct);
            if (enviado.IsFailure) return Result.Failure<LoteAvanzadoDto>(enviado.Error);
            lote = enviado.Value;
            marcadoAhora = true;
        }
        // Enviado, o confirmado en parte (unas órdenes ya tienen resultado): se confirman las que siguen enviadas.
        if (lote.Status is not (PaymentBatchState.Sent or PaymentBatchState.PartiallyConfirmed))
            return Result.Failure<LoteAvanzadoDto>(new Error("Treasury.ConfirmPaid.NotSent",
                $"El lote {lote.Number} está {NombresDeTesoreria.EtapaDeLote(lote.Status).ToLowerInvariant()}: sólo se confirma un lote aprobado por el portal o enviado."));

        // 2. Registrar pagadas sus órdenes enviadas, todas con la misma constancia, en un punto de guardado: si no cabe, el lote queda enviado.
        var enviadas = await db.PaymentOrders.AsNoTracking().Where(o => ids.Contains(o.PublicId) && o.Status == PaymentOrderState.Sent).Select(o => o.PublicId).ToListAsync(ct);
        string? pendiente = null;
        if (enviadas.Count == 0) pendiente = "Ninguna orden del lote espera confirmación: ya se registró su resultado.";
        else if (marcadoAhora && conRecaudo)
            pendiente = "El lote quedó enviado. Tiene devoluciones de Recaudo: pulse «Confirmar pagado» otra vez para registrar el pago.";
        else
        {
            var guardado = await TransaccionExplicita.PuntoDeGuardadoAsync(db, ct);
            var resultado = await sender.Send(new RegisterDisbursementResultsBulkCommand(
                enviadas.Select(o => new RegisterDisbursementResultsBulkCommand.Item(o, nameof(DisbursementOutcome.Disbursed), request.OccurredOn,
                    string.IsNullOrWhiteSpace(request.TreasuryReference) ? null : request.TreasuryReference.Trim(), null, null)).ToList(),
                request.SupportAttachmentPublicId) { OperationKey = Guid.NewGuid() }, ct);
            if (resultado.IsFailure)
            {
                await TransaccionExplicita.VolverAAsync(db, guardado, ct);
                pendiente = $"El lote quedó enviado, pero no se registró el pago: {resultado.Error.Message}";
            }
        }

        var final = await sender.Send(new GetPaymentBatchQuery(lote.PublicId), ct);
        if (final.IsSuccess) lote = final.Value;
        return Result.Success(new LoteAvanzadoDto(lote, NombresDeTesoreria.EtapaDeLote(lote.Status),
            pendiente is null ? "Pago confirmado: el comprobante de pago está en Comprobantes de pago." : PermisosDelFlujoSimple.QueSigue(lote), pendiente));
    }
}
