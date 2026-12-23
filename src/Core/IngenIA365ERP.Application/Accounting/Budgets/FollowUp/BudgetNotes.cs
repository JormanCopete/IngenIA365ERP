using FluentValidation;
using IngenIA365ERP.Application.Accounting.Budgets.Reports;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Budgets.FollowUp;

public sealed record BudgetNoteDto(Guid PublicId, int Month, string Text, string? BranchName, string? CostCenterName, string? CreatedBy, DateTime CreatedAt, bool Mine);

/// <summary>Las explicaciones de una cuenta en el año.</summary>
public sealed record ListBudgetNotesQuery(int Year, Guid AccountPublicId) : IRequest<Result<IReadOnlyList<BudgetNoteDto>>>;

public sealed class ListBudgetNotesQueryHandler(IApplicationDbContext db, IUserBranchScope alcance, ICurrentUserService user) : IRequestHandler<ListBudgetNotesQuery, Result<IReadOnlyList<BudgetNoteDto>>>
{
    public async Task<Result<IReadOnlyList<BudgetNoteDto>>> Handle(ListBudgetNotesQuery request, CancellationToken ct)
    {
        var sucursales = await alcance.ObtenerAsync(ct);
        var notas = await db.BudgetNotes.AsNoTracking().Where(n => n.Year == request.Year && n.Account!.PublicId == request.AccountPublicId && !n.IsDeleted)
            .OrderByDescending(n => n.Month).ThenByDescending(n => n.CreatedAt)
            .Select(n => new { n.PublicId, n.Month, n.Text, n.BranchId, Sucursal = n.Branch!.Name, Centro = n.CostCenter!.Name, n.CreatedBy, n.CreatedAt }).ToListAsync(ct);
        return Result.Success<IReadOnlyList<BudgetNoteDto>>(notas.Where(n => n.BranchId is null || sucursales.Permite(n.BranchId.Value))
            .Select(n => new BudgetNoteDto(n.PublicId, n.Month, n.Text, n.Sucursal, n.Centro, n.CreatedBy, n.CreatedAt, string.Equals(n.CreatedBy, user.UserName, StringComparison.OrdinalIgnoreCase))).ToList());
    }
}

/// <summary>Por qué se desvió una cuenta en un mes. Con responsables encendidos, cada uno explica lo suyo. (nuevo)</summary>
public sealed record AddBudgetNoteCommand(int Year, int Month, Guid AccountPublicId, Guid? BranchPublicId, Guid? CostCenterPublicId, string? Text) : IRequest<Result<Guid>>;

public sealed class AddBudgetNoteCommandValidator : AbstractValidator<AddBudgetNoteCommand>
{
    public AddBudgetNoteCommandValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(DateTime.UnixEpoch.Year, DateTime.MaxValue.Year);
        RuleFor(x => x.Month).InclusiveBetween(1, ArmadoDePresupuesto.Meses);
        RuleFor(x => x.AccountPublicId).NotEmpty();
        RuleFor(x => x.Text).NotEmpty().WithMessage("Escriba la explicación.").MaximumLength(500);
    }
}

public sealed class AddBudgetNoteCommandHandler(IApplicationDbContext db, IUserBranchScope alcance, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit,
    ConfiguracionDePresupuesto configuracion, GuardaDelPresupuesto guarda) : IRequestHandler<AddBudgetNoteCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(AddBudgetNoteCommand request, CancellationToken ct)
    {
        var cuenta = await db.ChartOfAccounts.AsNoTracking().Where(a => a.PublicId == request.AccountPublicId && !a.IsDeleted).Select(a => new { a.Id, a.Code }).FirstOrDefaultAsync(ct);
        if (cuenta is null) return Result.Failure<Guid>(BudgetErrors.AccountNotFound(request.AccountPublicId));
        int? sucursal = null, centro = null;
        if (request.BranchPublicId is { } s)
        {
            var b = await db.Branches.AsNoTracking().Where(x => x.PublicId == s && !x.IsDeleted).Select(x => new { x.Id, x.Name }).FirstOrDefaultAsync(ct);
            if (b is null) return Result.Failure<Guid>(BudgetErrors.BranchNotFound);
            if (!(await alcance.ObtenerAsync(ct)).Permite(b.Id)) return Result.Failure<Guid>(BudgetErrors.BranchOutOfScope(b.Name));
            sucursal = b.Id;
        }
        if (request.CostCenterPublicId is { } c && (centro = await db.CostCenters.Where(x => x.PublicId == c && !x.IsDeleted).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct)) is null)
            return Result.Failure<Guid>(BudgetErrors.CostCenterNotFound);
        var reglas = await configuracion.LeerAsync(ct);
        if (reglas.IsFailure) return Result.Failure<Guid>(reglas.Error);
        if (reglas.Value.UsaResponsables && await guarda.MiasAsync(ct) is { Count: > 0 } mias && !mias.Any(m => Explica(m, cuenta.Code, sucursal, centro)))
            return Result.Failure<Guid>(FollowUpErrors.NotYours(cuenta.Code));

        var nota = new BudgetNote
        {
            Year = request.Year, Month = (byte)request.Month, AccountId = cuenta.Id, BranchId = sucursal, CostCenterId = centro, Text = request.Text!.Trim(),
            CreatedAt = clock.UtcNow, CreatedBy = user.UserName ?? "system",
        };
        db.BudgetNotes.Add(nota);
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.BudgetNote.Added", nameof(BudgetNote), nota.PublicId, null, new { request.Year, request.Month, accountCode = cuenta.Code, nota.Text }, ct);
        return Result.Success(nota.PublicId);
    }

    /// <summary>El responsable de una sucursal puede explicar su cuenta aunque no diga la sucursal: la nota no cambia ningún valor.</summary>
    private static bool Explica(BudgetOwner o, string codigo, int? sucursal, int? centro) =>
        codigo.StartsWith(o.AccountPrefix, StringComparison.Ordinal) && (o.BranchId is null || sucursal is null || o.BranchId == sucursal) && (o.CostCenterId is null || centro is null || o.CostCenterId == centro);
}

/// <summary>Quita una explicación propia; las de otra persona se quedan. (nuevo)</summary>
public sealed record DeleteBudgetNoteCommand(Guid Id) : IRequest<Result>;

public sealed class DeleteBudgetNoteCommandHandler(IApplicationDbContext db, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit) : IRequestHandler<DeleteBudgetNoteCommand, Result>
{
    public async Task<Result> Handle(DeleteBudgetNoteCommand request, CancellationToken ct)
    {
        var n = await db.BudgetNotes.FirstOrDefaultAsync(x => x.PublicId == request.Id && !x.IsDeleted, ct);
        if (n is null || !string.Equals(n.CreatedBy, user.UserName, StringComparison.OrdinalIgnoreCase)) return Result.Failure(FollowUpErrors.NoteNotFound);
        (n.IsDeleted, n.DeletedAt, n.DeletedBy) = (true, clock.UtcNow, user.UserName ?? "system");
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.BudgetNote.Removed", nameof(BudgetNote), n.PublicId, new { n.Year, n.Month, n.Text }, null, ct);
        return Result.Success();
    }
}
