using FluentValidation;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Deposits;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Deposits.BulkAccounts;

// 2026-12-01 (pedido del dueño): los comandos de las corridas masivas de aportes. Cada clase tiene su ruta y su permiso
// (/api/lending/contribution-installment-runs con Lending.Accounts.BulkInstallments, /api/lending/contribution-opening-runs con Lending.Accounts.BulkOpen):
// el comando lleva la clase de su ruta y una corrida de otra clase responde como si no existiera. Toda escritura lleva Idempotency-Key. (nuevos)

public sealed class ContributionBulkRunInputValidator : AbstractValidator<ContributionBulkRunInput>
{
    public ContributionBulkRunInputValidator()
    {
        RuleFor(x => x.CreditLinePublicId).NotEmpty().WithMessage("Elija la línea de aportes.");
        RuleFor(x => x.Source).IsInEnum();
        RuleFor(x => x.Action).IsInEnum().When(x => x.Action is not null);
        RuleFor(x => x.RepaymentChannel).IsInEnum().When(x => x.RepaymentChannel is not null);
    }
}

// ------------------------------------------------------------------------------------------------------------------ crear --

/// <summary>Arma el borrador de una corrida y calcula su vista previa (<c>POST</c>, 201).</summary>
public sealed record CreateContributionBulkRunCommand(ContributionBulkRunKind Kind, ContributionBulkRunInput Input)
    : IRequest<Result<ContributionBulkRunDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class CreateContributionBulkRunCommandValidator : AbstractValidator<CreateContributionBulkRunCommand>
{
    public CreateContributionBulkRunCommandValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Input).NotNull().SetValidator(new ContributionBulkRunInputValidator());
    }
}

public sealed class CreateContributionBulkRunCommandHandler(
    IApplicationDbContext db,
    CorridasMasivasDeAportes corridas,
    NumeradorDeCartera numerador,
    IActorActual actorActual,
    IDateTimeService reloj) : IRequestHandler<CreateContributionBulkRunCommand, Result<ContributionBulkRunDto>>
{
    public async Task<Result<ContributionBulkRunDto>> Handle(CreateContributionBulkRunCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<ContributionBulkRunDto>(ErroresDeGobierno.SinUsuario());
        if (!await corridas.AportesActivadosAsync(ct)) return Result.Failure<ContributionBulkRunDto>(ErroresDeCorridasDeAportes.AportesSinActivar());
        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var run = new ContributionBulkRun { Number = await numerador.NumeroDeCorridaDeAportesAsync(ct), Kind = request.Kind, PreparedByUserId = usuario };
            var aplicada = await corridas.AplicarEntradaAsync(run, request.Input, ct);
            if (aplicada.IsFailure) return Result.Failure<ContributionBulkRunDto>(aplicada.Error);
            var calculo = await corridas.CalcularAsync(run, ct);
            if (calculo.IsFailure) return Result.Failure<ContributionBulkRunDto>(calculo.Error);
            db.ContributionBulkRuns.Add(run);
            await db.SaveChangesAsync(ct);
            await corridas.EscribirVistaAsync(run, calculo.Value, reloj.UtcNow, ct);
            await db.SaveChangesAsync(ct);
            return Result.Success(await corridas.DtoAsync(run, calculo.Value.CuotaDeLaLinea, ct));
        }, ct);
    }
}

// ------------------------------------------------------------------------------------------------------- cambiar y recalcular --

/// <summary>Cambia los datos del borrador y recalcula (<c>PUT /{id}</c>) o, sin datos, sólo recalcula (<c>POST /{id}/preview</c>).</summary>
public sealed record UpdateContributionBulkRunCommand(ContributionBulkRunKind Kind, Guid RunPublicId, ContributionBulkRunInput? Input)
    : IRequest<Result<ContributionBulkRunDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class UpdateContributionBulkRunCommandValidator : AbstractValidator<UpdateContributionBulkRunCommand>
{
    public UpdateContributionBulkRunCommandValidator()
    {
        RuleFor(x => x.RunPublicId).NotEmpty();
        RuleFor(x => x.Input!).SetValidator(new ContributionBulkRunInputValidator()).When(x => x.Input is not null);
    }
}

public sealed class UpdateContributionBulkRunCommandHandler(IApplicationDbContext db, CorridasMasivasDeAportes corridas, IDateTimeService reloj)
    : IRequestHandler<UpdateContributionBulkRunCommand, Result<ContributionBulkRunDto>>
{
    public async Task<Result<ContributionBulkRunDto>> Handle(UpdateContributionBulkRunCommand request, CancellationToken ct) =>
        await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var run = await corridas.LeerAsync(request.RunPublicId, request.Kind, seguir: true, ct);
            if (run is null) return Result.Failure<ContributionBulkRunDto>(ErroresDeCorridasDeAportes.Inexistente());
            if (run.ExigirBorrador() is { } noBorrador) return Result.Failure<ContributionBulkRunDto>(ErroresDeCorridasDeAportes.De(noBorrador));
            if (request.Input is not null)
            {
                var aplicada = await corridas.AplicarEntradaAsync(run, request.Input, ct);
                if (aplicada.IsFailure) return Result.Failure<ContributionBulkRunDto>(aplicada.Error);
            }
            var calculo = await corridas.CalcularAsync(run, ct);
            if (calculo.IsFailure) return Result.Failure<ContributionBulkRunDto>(calculo.Error);
            await corridas.EscribirVistaAsync(run, calculo.Value, reloj.UtcNow, ct);
            await db.SaveChangesAsync(ct);
            return Result.Success(await corridas.DtoAsync(run, calculo.Value.CuotaDeLaLinea, ct));
        }, ct);
}

// ------------------------------------------------------------------------------------------------------- descartar o cancelar --

/// <summary>
/// Descarta el borrador o cancela la actualización programada antes de que llegue su mes (<c>POST /{id}/discard</c>; la programada, con motivo y en la
/// auditoría).
/// </summary>
public sealed record DiscardContributionBulkRunCommand(ContributionBulkRunKind Kind, Guid RunPublicId, string? Reason)
    : IRequest<Result<ContributionBulkRunDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class DiscardContributionBulkRunCommandValidator : AbstractValidator<DiscardContributionBulkRunCommand>
{
    public DiscardContributionBulkRunCommandValidator()
    {
        RuleFor(x => x.RunPublicId).NotEmpty();
        RuleFor(x => x.Reason).MaximumLength(ContributionBulkRun.LargoDelMotivo);
    }
}

public sealed class DiscardContributionBulkRunCommandHandler(
    IApplicationDbContext db,
    CorridasMasivasDeAportes corridas,
    NumeradorDeCartera numerador,
    LendingAuditEmitter auditoria,
    IActorActual actorActual,
    IDateTimeService reloj) : IRequestHandler<DiscardContributionBulkRunCommand, Result<ContributionBulkRunDto>>
{
    public async Task<Result<ContributionBulkRunDto>> Handle(DiscardContributionBulkRunCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<ContributionBulkRunDto>(ErroresDeGobierno.SinUsuario());
        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            await numerador.SerializarCorridasDeAportesAsync(ct);
            var run = await corridas.LeerAsync(request.RunPublicId, request.Kind, seguir: true, ct);
            if (run is null) return Result.Failure<ContributionBulkRunDto>(ErroresDeCorridasDeAportes.Inexistente());
            if (run.Status is not (ContributionBulkRunStatus.Draft or ContributionBulkRunStatus.Scheduled))
                return Result.Failure<ContributionBulkRunDto>(new Error(ErroresDeCorridasDeAportes.CodigoEstadoInvalido,
                    "Sólo se descarta un borrador o se cancela una actualización programada que todavía no se aplicó."));
            var programada = run.Status == ContributionBulkRunStatus.Scheduled;
            if (programada && string.IsNullOrWhiteSpace(request.Reason))
                return Result.Failure<ContributionBulkRunDto>(ErroresDeCorridasDeAportes.Datos("Diga por qué se cancela la actualización programada.", "reason"));
            run.Descartar(usuario, request.Reason, reloj.UtcNow);
            await db.SaveChangesAsync(ct);
            if (programada)
                await auditoria.EmitirCorridaDeAportesAsync(AuditEventTypes.LendingContributionBulkDiscarded, run.PublicId,
                    new { run.Number, run.EffectiveFrom, reason = request.Reason!.Trim() }, ct);
            return Result.Success(await corridas.DtoAsync(run, null, ct));
        }, ct);
    }
}

// ---------------------------------------------------------------------------------------------------------------- confirmar --

/// <summary>
/// Confirma la corrida (<c>POST /{id}/confirm</c>) con la huella de la vista previa que vio la persona y un motivo: vuelve a calcular y, si algo cambió,
/// responde <c>PreviewChanged</c>. Una actualización del mes en curso se aplica en la misma transacción; la de un mes que todavía no empieza queda
/// programada; una apertura queda en curso y la pantalla abre las cuentas por tandas (<see cref="AdvanceContributionOpeningRunCommand"/>).
/// </summary>
public sealed record ConfirmContributionBulkRunCommand(ContributionBulkRunKind Kind, Guid RunPublicId, string ExpectedPreviewSha256, string Reason)
    : IRequest<Result<ContributionBulkRunDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ConfirmContributionBulkRunCommandValidator : AbstractValidator<ConfirmContributionBulkRunCommand>
{
    public ConfirmContributionBulkRunCommandValidator()
    {
        RuleFor(x => x.RunPublicId).NotEmpty();
        RuleFor(x => x.ExpectedPreviewSha256).NotEmpty().WithMessage("Confirme la vista previa que revisó.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Diga el motivo (queda en la auditoría).").MaximumLength(ContributionBulkRun.LargoDelMotivo);
    }
}

public sealed class ConfirmContributionBulkRunCommandHandler(
    IApplicationDbContext db,
    CorridasMasivasDeAportes corridas,
    AplicacionDeCuotasMasivas aplicacion,
    NumeradorDeCartera numerador,
    LendingAuditEmitter auditoria,
    IActorActual actorActual,
    IDateTimeService reloj) : IRequestHandler<ConfirmContributionBulkRunCommand, Result<ContributionBulkRunDto>>
{
    public async Task<Result<ContributionBulkRunDto>> Handle(ConfirmContributionBulkRunCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<ContributionBulkRunDto>(ErroresDeGobierno.SinUsuario());
        if (!await corridas.AportesActivadosAsync(ct)) return Result.Failure<ContributionBulkRunDto>(ErroresDeCorridasDeAportes.AportesSinActivar());
        var resultado = await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            await numerador.SerializarCorridasDeAportesAsync(ct);
            var run = await corridas.LeerAsync(request.RunPublicId, request.Kind, seguir: true, ct);
            if (run is null) return Result.Failure<(ContributionBulkRun, decimal?, int?)>(ErroresDeCorridasDeAportes.Inexistente());
            if (run.ExigirBorrador() is { } noBorrador) return Result.Failure<(ContributionBulkRun, decimal?, int?)>(ErroresDeCorridasDeAportes.De(noBorrador));
            var calculo = await corridas.CalcularAsync(run, ct);
            if (calculo.IsFailure) return Result.Failure<(ContributionBulkRun, decimal?, int?)>(calculo.Error);
            if (!string.Equals(calculo.Value.Huella, request.ExpectedPreviewSha256, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(calculo.Value.Huella, run.PreviewSha256, StringComparison.OrdinalIgnoreCase))
                return Result.Failure<(ContributionBulkRun, decimal?, int?)>(ErroresDeCorridasDeAportes.VistaCambiada());
            if (calculo.Value.Incluidas == 0) return Result.Failure<(ContributionBulkRun, decimal?, int?)>(ErroresDeCorridasDeAportes.NadaQueAplicar());

            var ahora = reloj.UtcNow;
            var programada = run.Kind == ContributionBulkRunKind.InstallmentUpdate && run.EffectiveFrom is { } desde
                             && ReglasDeCorridasDeAportes.Programada(desde, reloj.HoyLocal);
            run.Confirmar(usuario, request.Reason, programada, ahora);
            await db.SaveChangesAsync(ct);
            int? aplicadas = null;
            if (run.Kind == ContributionBulkRunKind.InstallmentUpdate && !programada) aplicadas = await aplicacion.AplicarAsync(run, ahora, ct);
            return Result.Success((run, calculo.Value.CuotaDeLaLinea, aplicadas));
        }, ct);
        if (resultado.IsFailure) return Result.Failure<ContributionBulkRunDto>(resultado.Error);

        var (hecha, cuota, aplicadasAhora) = resultado.Value;
        await auditoria.EmitirCorridaDeAportesAsync(AuditEventTypes.LendingContributionBulkConfirmed, hecha.PublicId, new
        {
            hecha.Number, kind = hecha.Kind.ToString(), creditLine = hecha.CreditLineId, action = hecha.Action?.ToString(), hecha.Amount, hecha.Percent,
            channel = hecha.RepaymentChannel?.ToString(), hecha.EffectiveFrom, hecha.FirstDueDate, included = hecha.IncludedCount, reason = hecha.Reason,
            status = hecha.Status.ToString(),
        }, ct);
        if (aplicadasAhora is { } n)
            await auditoria.EmitirCorridaDeAportesAsync(AuditEventTypes.LendingContributionBulkApplied, hecha.PublicId,
                new { hecha.Number, kind = hecha.Kind.ToString(), hecha.EffectiveFrom, applied = n, scheduled = false }, ct);
        return Result.Success(await corridas.DtoAsync(hecha, cuota, ct));
    }
}

// -------------------------------------------------------------------------------------------------------------- deshacer --

/// <summary>
/// Deshace una actualización aplicada (<c>POST /{id}/undo</c>, con motivo): cada cuenta vuelve a la cuota y el canal de antes, si ninguna generó todavía
/// una cuota con el valor nuevo (<see cref="AplicacionDeCuotasMasivas.DeshacerAsync"/>).
/// </summary>
public sealed record UndoContributionBulkRunCommand(Guid RunPublicId, string Reason) : IRequest<Result<ContributionBulkRunDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class UndoContributionBulkRunCommandValidator : AbstractValidator<UndoContributionBulkRunCommand>
{
    public UndoContributionBulkRunCommandValidator()
    {
        RuleFor(x => x.RunPublicId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Diga por qué se deshace.").MaximumLength(ContributionBulkRun.LargoDelMotivo);
    }
}

public sealed class UndoContributionBulkRunCommandHandler(
    IApplicationDbContext db,
    CorridasMasivasDeAportes corridas,
    AplicacionDeCuotasMasivas aplicacion,
    NumeradorDeCartera numerador,
    LendingAuditEmitter auditoria,
    IActorActual actorActual,
    IDateTimeService reloj) : IRequestHandler<UndoContributionBulkRunCommand, Result<ContributionBulkRunDto>>
{
    public async Task<Result<ContributionBulkRunDto>> Handle(UndoContributionBulkRunCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<ContributionBulkRunDto>(ErroresDeGobierno.SinUsuario());
        var resultado = await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            await numerador.SerializarCorridasDeAportesAsync(ct);
            var run = await corridas.LeerAsync(request.RunPublicId, ContributionBulkRunKind.InstallmentUpdate, seguir: true, ct);
            if (run is null) return Result.Failure<(ContributionBulkRun, int)>(ErroresDeCorridasDeAportes.Inexistente());
            if (run.Status != ContributionBulkRunStatus.Completed)
                return Result.Failure<(ContributionBulkRun, int)>(new Error(ErroresDeCorridasDeAportes.CodigoEstadoInvalido,
                    "Sólo se deshace una actualización aplicada. Una programada se cancela."));
            var deshecha = await aplicacion.DeshacerAsync(run, usuario, request.Reason, reloj.UtcNow, ct);
            return deshecha.IsFailure ? Result.Failure<(ContributionBulkRun, int)>(deshecha.Error) : Result.Success((run, deshecha.Value));
        }, ct);
        if (resultado.IsFailure) return Result.Failure<ContributionBulkRunDto>(resultado.Error);
        var (hecha, cuentas) = resultado.Value;
        await auditoria.EmitirCorridaDeAportesAsync(AuditEventTypes.LendingContributionBulkUndone, hecha.PublicId,
            new { hecha.Number, undone = cuentas, reason = request.Reason.Trim() }, ct);
        return Result.Success(await corridas.DtoAsync(hecha, null, ct));
    }
}

// ----------------------------------------------------------------------------------------------------- apertura por tandas --

/// <summary>
/// Abre las cuentas de la tanda siguiente de una apertura confirmada (<c>POST /{id}/next</c>): la pantalla la llama hasta que no quedan pendientes; si se
/// interrumpe, se continúa con las mismas. Al no quedar ninguna, la corrida queda aplicada.
/// </summary>
public sealed record AdvanceContributionOpeningRunCommand(Guid RunPublicId) : IRequest<Result<ContributionOpeningBatchDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class AdvanceContributionOpeningRunCommandHandler(
    IApplicationDbContext db,
    CorridasMasivasDeAportes corridas,
    AperturaMasivaDeAportes apertura,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj) : IRequestHandler<AdvanceContributionOpeningRunCommand, Result<ContributionOpeningBatchDto>>
{
    public async Task<Result<ContributionOpeningBatchDto>> Handle(AdvanceContributionOpeningRunCommand request, CancellationToken ct)
    {
        var run = await corridas.LeerAsync(request.RunPublicId, ContributionBulkRunKind.AccountOpening, seguir: true, ct);
        if (run is null) return Result.Failure<ContributionOpeningBatchDto>(ErroresDeCorridasDeAportes.Inexistente());
        if (run.Status != ContributionBulkRunStatus.Running)
            return Result.Failure<ContributionOpeningBatchDto>(new Error(ErroresDeCorridasDeAportes.CodigoEstadoInvalido,
                "La apertura no está en curso: confírmela primero (o ya terminó)."));
        var id = run.Id;
        var (abiertas, fallidas) = await apertura.TandaAsync(run, AperturaMasivaDeAportes.TamanoDeTanda, ct);

        // La apertura de cada cuenta puede descartar lo seguido: la corrida se vuelve a leer.
        db.DescartarCambios();
        run = await db.ContributionBulkRuns.FirstAsync(r => r.Id == id, ct);
        await corridas.RecontarAsync(run, ct);
        var termino = run.IncludedCount == 0 && run.Status == ContributionBulkRunStatus.Running;
        if (termino) run.Completar(reloj.UtcNow);
        await db.SaveChangesAsync(ct);
        if (termino)
            await auditoria.EmitirCorridaDeAportesAsync(AuditEventTypes.LendingContributionBulkApplied, run.PublicId,
                new { run.Number, kind = run.Kind.ToString(), applied = run.AppliedCount, failed = run.FailedCount, skipped = run.SkippedCount }, ct);
        return Result.Success(new ContributionOpeningBatchDto(await corridas.DtoAsync(run, null, ct), abiertas, fallidas, run.IncludedCount));
    }
}
