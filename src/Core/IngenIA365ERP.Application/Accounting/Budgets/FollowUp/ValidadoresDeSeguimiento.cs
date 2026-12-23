using FluentValidation;

namespace IngenIA365ERP.Application.Accounting.Budgets.FollowUp;

public sealed class ListBudgetNotesQueryValidator : AbstractValidator<ListBudgetNotesQuery>
{
    public ListBudgetNotesQueryValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(DateTime.UnixEpoch.Year, DateTime.MaxValue.Year).WithMessage("Elija el año.");
        RuleFor(x => x.AccountPublicId).NotEmpty();
    }
}

public sealed class DeleteBudgetNoteCommandValidator : AbstractValidator<DeleteBudgetNoteCommand>
{
    public DeleteBudgetNoteCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}

/// <summary>Sin datos que validar.</summary>
public sealed class ListBudgetOwnersQueryValidator : AbstractValidator<ListBudgetOwnersQuery>;

public sealed class DeleteBudgetOwnerCommandValidator : AbstractValidator<DeleteBudgetOwnerCommand>
{
    public DeleteBudgetOwnerCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}

/// <summary>Sin datos que validar.</summary>
public sealed class GetBudgetSettingsQueryValidator : AbstractValidator<GetBudgetSettingsQuery>;

public sealed class SubmitBudgetCommandValidator : AbstractValidator<SubmitBudgetCommand>
{
    public SubmitBudgetCommandValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(DateTime.UnixEpoch.Year, DateTime.MaxValue.Year).WithMessage("Elija el año.");
        RuleFor(x => x.Revision).MaximumLength(100);
    }
}
