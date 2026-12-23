using FluentValidation;

namespace IngenIA365ERP.Application.Accounting.Reports;

public sealed class ListReportViewsQueryValidator : AbstractValidator<ListReportViewsQuery>
{
    public ListReportViewsQueryValidator()
    {
        RuleFor(x => x.ReportKey).NotEmpty().MaximumLength(60);
    }
}

public sealed class DeleteReportViewCommandValidator : AbstractValidator<DeleteReportViewCommand>
{
    public DeleteReportViewCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}
