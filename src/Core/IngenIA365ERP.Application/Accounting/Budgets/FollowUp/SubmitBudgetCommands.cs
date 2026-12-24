using FluentValidation;
using IngenIA365ERP.Application.Accounting.Budgets.Reports;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;

namespace IngenIA365ERP.Application.Accounting.Budgets.FollowUp;

/// <summary>Elaborado → enviado: desde aquí nadie lo cambia hasta que lo aprueben o lo devuelvan. (nuevo)</summary>
public sealed record SubmitBudgetCommand(int Year, string? Revision) : IRequest<Result<BudgetDto>>;

/// <summary>Enviado → en elaboración otra vez, con lo que hay que corregir. (nuevo)</summary>
public sealed record ReturnBudgetCommand(int Year, string? Reason) : IRequest<Result<BudgetDto>>;

public sealed class ReturnBudgetCommandValidator : AbstractValidator<ReturnBudgetCommand>
{
    public ReturnBudgetCommandValidator() => RuleFor(x => x.Reason).NotEmpty().WithMessage("Diga qué hay que corregir.").MaximumLength(200);
}

public sealed class SubmitBudgetCommandHandler(IApplicationDbContext db, IUserBranchScope alcance, IDateTimeService clock, ICurrentUserService user,
    AccountingAuditEmitter audit, ConfiguracionDePresupuesto configuracion) : IRequestHandler<SubmitBudgetCommand, Result<BudgetDto>>
{
    public async Task<Result<BudgetDto>> Handle(SubmitBudgetCommand request, CancellationToken ct)
    {
        var reglas = await configuracion.LeerAsync(ct);
        if (reglas.IsFailure) return Result.Failure<BudgetDto>(reglas.Error);
        if (!reglas.Value.UsaResponsables) return Result.Failure<BudgetDto>(FollowUpErrors.OwnersDisabled);
        var leido = await LeerAsync(db, request.Year, ct);
        if (leido.IsFailure) return Result.Failure<BudgetDto>(leido.Error);
        var (p, lineas) = leido.Value;
        if (EscrituraDePresupuesto.Cambiado(leido.Value, request.Revision) is { } cambiado) return Result.Failure<BudgetDto>(cambiado);
        if (p.SubmittedAt is not null) return Result.Failure<BudgetDto>(FollowUpErrors.AlreadySubmitted);
        if (lineas.Count == 0) return Result.Failure<BudgetDto>(FollowUpErrors.Empty);
        (p.SubmittedAt, p.SubmittedBy, p.ReturnReason) = (clock.UtcNow, user.UserName ?? "system", null);
        p.Revision++;
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.Budget.Submitted", nameof(Budget), p.PublicId, null, new { request.Year, p.Version, total = lineas.Sum(l => l.Amount) }, ct);
        return await ArmadoDePresupuesto.ArmarAsync(db, request.Year, null, await alcance.ObtenerAsync(ct), ct);
    }

    internal static async Task<Result<ArmadoDePresupuesto.Vigente>> LeerAsync(IApplicationDbContext db, int year, CancellationToken ct)
    {
        var ejercicio = await EscrituraDePresupuesto.EjercicioAsync(db, year, ct);
        if (ejercicio is null) return Result.Failure<ArmadoDePresupuesto.Vigente>(BudgetErrors.FiscalYearNotFound);
        var vigente = await ArmadoDePresupuesto.VigenteAsync(db, ejercicio.Id, ct);
        if (vigente is null) return Result.Failure<ArmadoDePresupuesto.Vigente>(BudgetErrors.NotFound);
        return vigente.Presupuesto.Status == BudgetStatus.Draft ? Result.Success(vigente) : Result.Failure<ArmadoDePresupuesto.Vigente>(BudgetErrors.NotDraft);
    }
}

public sealed class ReturnBudgetCommandHandler(IApplicationDbContext db, IUserBranchScope alcance, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit)
    : IRequestHandler<ReturnBudgetCommand, Result<BudgetDto>>
{
    public async Task<Result<BudgetDto>> Handle(ReturnBudgetCommand request, CancellationToken ct)
    {
        var leido = await SubmitBudgetCommandHandler.LeerAsync(db, request.Year, ct);
        if (leido.IsFailure) return Result.Failure<BudgetDto>(leido.Error);
        var p = leido.Value.Presupuesto;
        if (p.SubmittedAt is null) return Result.Failure<BudgetDto>(FollowUpErrors.NotSubmitted);
        var antes = new { p.SubmittedAt, p.SubmittedBy };
        (p.SubmittedAt, p.SubmittedBy, p.ReturnReason) = (null, null, request.Reason!.Trim());
        p.Revision++;
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.Budget.Returned", nameof(Budget), p.PublicId, antes, new { request.Year, p.Version, reason = p.ReturnReason, by = user.UserName, at = clock.UtcNow }, ct);
        return await ArmadoDePresupuesto.ArmarAsync(db, request.Year, null, await alcance.ObtenerAsync(ct), ct);
    }
}
