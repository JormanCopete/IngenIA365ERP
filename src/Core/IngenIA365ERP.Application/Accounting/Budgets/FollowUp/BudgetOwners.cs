using FluentValidation;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Budgets.FollowUp;

public sealed record BudgetOwnerDto(Guid PublicId, string UserEmail, string AccountPrefix, string? AccountName, Guid? BranchPublicId, string? BranchName, Guid? CostCenterPublicId, string? CostCenterName);

public sealed record ListBudgetOwnersQuery : IRequest<Result<IReadOnlyList<BudgetOwnerDto>>>;

public sealed class ListBudgetOwnersQueryHandler(IApplicationDbContext db) : IRequestHandler<ListBudgetOwnersQuery, Result<IReadOnlyList<BudgetOwnerDto>>>
{
    public async Task<Result<IReadOnlyList<BudgetOwnerDto>>> Handle(ListBudgetOwnersQuery request, CancellationToken ct) =>
        Result.Success<IReadOnlyList<BudgetOwnerDto>>(await db.BudgetOwners.AsNoTracking().Where(o => !o.IsDeleted).OrderBy(o => o.UserEmail).ThenBy(o => o.AccountPrefix)
            .Select(o => new BudgetOwnerDto(o.PublicId, o.UserEmail, o.AccountPrefix, db.ChartOfAccounts.Where(a => a.Code == o.AccountPrefix && !a.IsDeleted).Select(a => a.Name).FirstOrDefault(),
                o.Branch!.PublicId, o.Branch.Name, o.CostCenter!.PublicId, o.CostCenter.Name)).ToListAsync(ct));
}

/// <summary>Agrega un responsable. Para cambiarlo se quita y se agrega: no hay nada más que el quién y el qué. (nuevo)</summary>
public sealed record AddBudgetOwnerCommand(string UserEmail, string? AccountPrefix, Guid? BranchPublicId, Guid? CostCenterPublicId) : IRequest<Result<Guid>>;

public sealed class AddBudgetOwnerCommandValidator : AbstractValidator<AddBudgetOwnerCommand>
{
    public AddBudgetOwnerCommandValidator()
    {
        RuleFor(x => x.UserEmail).NotEmpty().WithMessage("Escriba el correo del usuario.").EmailAddress().WithMessage("Ese correo no es válido.").MaximumLength(256);
        RuleFor(x => x.AccountPrefix).MaximumLength(20).Matches("^[0-9]*$").WithMessage("Las cuentas se dicen con números: una clase, un grupo o una cuenta.");
    }
}

public sealed class AddBudgetOwnerCommandHandler(IApplicationDbContext db, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit) : IRequestHandler<AddBudgetOwnerCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(AddBudgetOwnerCommand request, CancellationToken ct)
    {
        var correo = request.UserEmail.Trim().ToLowerInvariant();
        var prefijo = request.AccountPrefix?.Trim() ?? string.Empty;
        if (prefijo.Length > 0 && !await db.ChartOfAccounts.AnyAsync(a => a.Code.StartsWith(prefijo) && !a.IsDeleted, ct)) return Result.Failure<Guid>(FollowUpErrors.PrefixUnknown(prefijo));
        int? sucursal = null, centro = null;
        if (request.BranchPublicId is { } s && (sucursal = await db.Branches.Where(b => b.PublicId == s && !b.IsDeleted).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct)) is null)
            return Result.Failure<Guid>(BudgetErrors.BranchNotFound);
        if (request.CostCenterPublicId is { } c && (centro = await db.CostCenters.Where(b => b.PublicId == c && !b.IsDeleted).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct)) is null)
            return Result.Failure<Guid>(BudgetErrors.CostCenterNotFound);
        if (await db.BudgetOwners.AnyAsync(o => !o.IsDeleted && o.UserEmail == correo && o.AccountPrefix == prefijo && o.BranchId == sucursal && o.CostCenterId == centro, ct))
            return Result.Failure<Guid>(FollowUpErrors.OwnerDuplicate);
        var nuevo = new BudgetOwner { UserEmail = correo, AccountPrefix = prefijo, BranchId = sucursal, CostCenterId = centro, CreatedAt = clock.UtcNow, CreatedBy = user.UserName ?? "system" };
        db.BudgetOwners.Add(nuevo);
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.BudgetOwner.Added", nameof(BudgetOwner), nuevo.PublicId, null, new { userEmail = correo, accountPrefix = prefijo, request.BranchPublicId, request.CostCenterPublicId }, ct);
        return Result.Success(nuevo.PublicId);
    }
}

public sealed record DeleteBudgetOwnerCommand(Guid Id) : IRequest<Result>;

public sealed class DeleteBudgetOwnerCommandHandler(IApplicationDbContext db, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit) : IRequestHandler<DeleteBudgetOwnerCommand, Result>
{
    public async Task<Result> Handle(DeleteBudgetOwnerCommand request, CancellationToken ct)
    {
        var o = await db.BudgetOwners.FirstOrDefaultAsync(x => x.PublicId == request.Id && !x.IsDeleted, ct);
        if (o is null) return Result.Failure(FollowUpErrors.OwnerNotFound);
        (o.IsDeleted, o.DeletedAt, o.DeletedBy) = (true, clock.UtcNow, user.UserName ?? "system");
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.BudgetOwner.Removed", nameof(BudgetOwner), o.PublicId, new { o.UserEmail, o.AccountPrefix }, null, ct);
        return Result.Success();
    }
}
