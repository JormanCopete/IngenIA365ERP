using FluentValidation;

namespace IngenIA365ERP.Application.Accounting.Budgets.Projection;

public sealed class ImportBudgetHistoryCommandValidator : AbstractValidator<ImportBudgetHistoryCommand>
{
    public ImportBudgetHistoryCommandValidator()
    {
        RuleFor(x => x.File).NotNull();
        RuleFor(x => x.Reason).MaximumLength(200);
    }
}

public sealed class DeleteBudgetHistoryCommandValidator : AbstractValidator<DeleteBudgetHistoryCommand>
{
    public DeleteBudgetHistoryCommandValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(DateTime.UnixEpoch.Year, DateTime.MaxValue.Year).WithMessage("Elija el año.");
    }
}

public sealed class CalculateBudgetScenarioCommandValidator : AbstractValidator<CalculateBudgetScenarioCommand>
{
    public CalculateBudgetScenarioCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Revision).MaximumLength(100);
    }
}

public sealed class DeleteBudgetScenarioCommandValidator : AbstractValidator<DeleteBudgetScenarioCommand>
{
    public DeleteBudgetScenarioCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Revision).MaximumLength(100);
    }
}

public sealed class SaveBudgetRuleTemplateCommandValidator : AbstractValidator<SaveBudgetRuleTemplateCommand>
{
    public SaveBudgetRuleTemplateCommandValidator()
    {
        RuleFor(x => x.ScenarioId).NotEmpty();
    }
}

public sealed class ListBudgetScenariosQueryValidator : AbstractValidator<ListBudgetScenariosQuery>
{
    public ListBudgetScenariosQueryValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(DateTime.UnixEpoch.Year, DateTime.MaxValue.Year).WithMessage("Elija el año.");
    }
}

public sealed class GetBudgetScenarioQueryValidator : AbstractValidator<GetBudgetScenarioQuery>
{
    public GetBudgetScenarioQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}

public sealed class GetPublishedAssumptionsQueryValidator : AbstractValidator<GetPublishedAssumptionsQuery>
{
    public GetPublishedAssumptionsQueryValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(DateTime.UnixEpoch.Year, DateTime.MaxValue.Year).WithMessage("Elija el año.");
    }
}

/// <summary>Sin datos que validar.</summary>
public sealed class ListBudgetHistoryQueryValidator : AbstractValidator<ListBudgetHistoryQuery>;
