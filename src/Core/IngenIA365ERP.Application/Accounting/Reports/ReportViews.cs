using FluentValidation;
using IngenIA365ERP.Application.Accounting.Budgets.FollowUp;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Reports;

/// <summary>Una vista guardada: los filtros y columnas de un informe, con nombre.</summary>
public sealed record ReportViewDto(Guid PublicId, string Name, string Settings, bool IsShared, string OwnerEmail, bool Mine);

/// <summary>Las propias y las compartidas con la empresa.</summary>
public sealed record ListReportViewsQuery(string ReportKey) : IRequest<Result<IReadOnlyList<ReportViewDto>>>;

public sealed class ListReportViewsQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<ListReportViewsQuery, Result<IReadOnlyList<ReportViewDto>>>
{
    public async Task<Result<IReadOnlyList<ReportViewDto>>> Handle(ListReportViewsQuery request, CancellationToken ct)
    {
        var yo = VistasGuardadas.Yo(user);
        return Result.Success<IReadOnlyList<ReportViewDto>>(await db.ReportViews.AsNoTracking().Where(v => v.ReportKey == request.ReportKey && !v.IsDeleted && (v.OwnerEmail == yo || v.IsShared))
            .OrderBy(v => v.Name).Select(v => new ReportViewDto(v.PublicId, v.Name, v.Settings, v.IsShared, v.OwnerEmail, v.OwnerEmail == yo)).ToListAsync(ct));
    }
}

/// <summary>
/// Guarda una vista; con el nombre de una propia, la reemplaza. Compartirla con la empresa exige <c>Accounting.Budget.Configure</c>: lo comprueba la
/// ruta y lo dice en <see cref="CanShare"/>. (nuevo)
/// </summary>
public sealed record SaveReportViewCommand(string ReportKey, string? Name, string? Settings, bool Share, bool CanShare) : IRequest<Result<ReportViewDto>>;

public sealed class SaveReportViewCommandValidator : AbstractValidator<SaveReportViewCommand>
{
    public SaveReportViewCommandValidator()
    {
        RuleFor(x => x.ReportKey).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Name).NotEmpty().WithMessage("Póngale un nombre a la vista.").MaximumLength(80);
        RuleFor(x => x.Settings).NotNull().MaximumLength(2000);
        RuleFor(x => x.Share).Must((x, compartir) => !compartir || x.CanShare).WithMessage("Compartir una vista con toda la empresa necesita el permiso de configurar el presupuesto.");
    }
}

public sealed class SaveReportViewCommandHandler(IApplicationDbContext db, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit) : IRequestHandler<SaveReportViewCommand, Result<ReportViewDto>>
{
    public async Task<Result<ReportViewDto>> Handle(SaveReportViewCommand request, CancellationToken ct)
    {
        var (yo, nombre, ahora) = (VistasGuardadas.Yo(user), request.Name!.Trim(), clock.UtcNow);
        var v = await db.ReportViews.FirstOrDefaultAsync(x => x.ReportKey == request.ReportKey && x.OwnerEmail == yo && x.Name == nombre && !x.IsDeleted, ct);
        if (v is null) db.ReportViews.Add(v = new ReportView { ReportKey = request.ReportKey, Name = nombre, OwnerEmail = yo, CreatedAt = ahora, CreatedBy = yo });
        else (v.UpdatedAt, v.UpdatedBy) = (ahora, yo);
        (v.Settings, v.IsShared) = (request.Settings!, request.Share);
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.ReportView.Saved", nameof(ReportView), v.PublicId, null, new { v.ReportKey, v.Name, v.IsShared }, ct);
        return Result.Success(new ReportViewDto(v.PublicId, v.Name, v.Settings, v.IsShared, v.OwnerEmail, true));
    }
}

public sealed record DeleteReportViewCommand(Guid Id) : IRequest<Result>;

public sealed class DeleteReportViewCommandHandler(IApplicationDbContext db, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit) : IRequestHandler<DeleteReportViewCommand, Result>
{
    public async Task<Result> Handle(DeleteReportViewCommand request, CancellationToken ct)
    {
        var yo = VistasGuardadas.Yo(user);
        var v = await db.ReportViews.FirstOrDefaultAsync(x => x.PublicId == request.Id && !x.IsDeleted && (x.IsShared || x.OwnerEmail == yo), ct);
        if (v is null) return Result.Failure(FollowUpErrors.ViewNotFound);
        if (v.OwnerEmail != yo) return Result.Failure(FollowUpErrors.ViewNotYours);
        (v.IsDeleted, v.DeletedAt, v.DeletedBy) = (true, clock.UtcNow, yo);
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.ReportView.Removed", nameof(ReportView), v.PublicId, new { v.ReportKey, v.Name }, null, ct);
        return Result.Success();
    }
}

internal static class VistasGuardadas
{
    public static string Yo(ICurrentUserService user) => (user.UserName ?? "system").Trim().ToLowerInvariant();
}
