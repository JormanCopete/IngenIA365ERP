using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Budgets.Projection;

public sealed record ListBudgetScenariosQuery(int Year) : IRequest<Result<ScenarioListDto>>;

public sealed class ListBudgetScenariosQueryHandler(IApplicationDbContext db, ArmadoDeEscenario armado) : IRequestHandler<ListBudgetScenariosQuery, Result<ScenarioListDto>>
{
    public async Task<Result<ScenarioListDto>> Handle(ListBudgetScenariosQuery request, CancellationToken ct)
    {
        if (await armado.SinAlcanceAsync(ct) is { } restringido) return Result.Failure<ScenarioListDto>(restringido);
        var escenarios = await db.BudgetScenarios.AsNoTracking().Where(e => e.Year == request.Year && !e.IsDeleted).OrderBy(e => e.Name).ToListAsync(ct);
        var ids = escenarios.Select(e => e.Id).ToList();
        var lineas = (await db.BudgetScenarioLines.AsNoTracking().Where(l => ids.Contains(l.ScenarioId) && !l.IsDeleted).Select(l => new { Linea = l, l.Account!.Code }).ToListAsync(ct))
            .ToLookup(x => x.Linea.ScenarioId);
        var plantilla = await db.BudgetRules.CountAsync(r => r.ScenarioId == null && !r.IsDeleted, ct);
        return Result.Success(new ScenarioListDto(request.Year, escenarios.Select(e => ArmadoDeEscenario.Resumir(e, lineas[e.Id].Select(x => (x.Linea, x.Code)))).ToList(), plantilla));
    }
}

public sealed record GetBudgetScenarioQuery(Guid Id) : IRequest<Result<ScenarioDto>>;

public sealed class GetBudgetScenarioQueryHandler(ArmadoDeEscenario armado) : IRequestHandler<GetBudgetScenarioQuery, Result<ScenarioDto>>
{
    public Task<Result<ScenarioDto>> Handle(GetBudgetScenarioQuery request, CancellationToken ct) => armado.ArmarAsync(request.Id, ct);
}

/// <summary>Lo publicado para el año: lo que la pantalla ofrece como supuesto.</summary>
public sealed record GetPublishedAssumptionsQuery(int Year) : IRequest<Result<IReadOnlyList<PublishedAssumptionDto>>>;

public sealed record PublishedAssumptionDto(string Kind, decimal? BaseValue, decimal? Value, string? Source);

public sealed class GetPublishedAssumptionsQueryHandler(SupuestosPublicados publicados) : IRequestHandler<GetPublishedAssumptionsQuery, Result<IReadOnlyList<PublishedAssumptionDto>>>
{
    public async Task<Result<IReadOnlyList<PublishedAssumptionDto>>> Handle(GetPublishedAssumptionsQuery request, CancellationToken ct) =>
        Result.Success<IReadOnlyList<PublishedAssumptionDto>>((await publicados.LeerAsync(request.Year, ct)).Select(p => new PublishedAssumptionDto(p.Kind.ToString(), p.BaseValue, p.Value, p.Source)).ToList());
}

/// <summary>Los años con historia: los del histórico cargado y los que tiene el libro.</summary>
public sealed record ListBudgetHistoryQuery : IRequest<Result<IReadOnlyList<HistoryYearDto>>>;

public sealed class ListBudgetHistoryQueryHandler(IApplicationDbContext db, IUserBranchScope alcance) : IRequestHandler<ListBudgetHistoryQuery, Result<IReadOnlyList<HistoryYearDto>>>
{
    public async Task<Result<IReadOnlyList<HistoryYearDto>>> Handle(ListBudgetHistoryQuery request, CancellationToken ct)
    {
        if ((await alcance.ObtenerAsync(ct)).Restringido) return Result.Failure<IReadOnlyList<HistoryYearDto>>(ScenarioErrors.ScopeRestricted);
        var libro = await db.JournalEntries.AsNoTracking().Where(e => e.IsPosted && e.Document!.Kind != Domain.Enums.Accounting.DocumentKind.Opening)
            .GroupBy(e => new { e.Date.Year, e.Date.Month }).Select(g => new { g.Key.Year, g.Key.Month }).ToListAsync(ct);
        var cargado = await db.BudgetHistory.AsNoTracking().Where(h => !h.IsDeleted)
            .GroupBy(h => new { h.Year, h.Month, h.FileName, h.CreatedAt, h.CreatedBy }).Select(g => g.Key).ToListAsync(ct);
        var cuentas = await db.BudgetHistory.AsNoTracking().Where(h => !h.IsDeleted).GroupBy(h => h.Year).Select(g => new { g.Key, N = g.Select(h => h.AccountId).Distinct().Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        return Result.Success<IReadOnlyList<HistoryYearDto>>(libro.GroupBy(l => l.Year).Select(g => new HistoryYearDto(g.Key, "Ledger", g.Count(), true, 0, null, null, null))
            .Concat(cargado.GroupBy(h => h.Year).Select(g =>
            {
                var ultimo = g.MaxBy(h => h.CreatedAt)!;
                var meses = g.Where(h => h.Month is not null).Select(h => h.Month).Distinct().Count();
                return new HistoryYearDto(g.Key, "File", meses == 0 ? 12 : meses, meses > 0, cuentas[g.Key], ultimo.FileName, ultimo.CreatedAt, ultimo.CreatedBy);
            }))
            .OrderByDescending(y => y.Year).ThenBy(y => y.Source, StringComparer.Ordinal).ToList());
    }
}
