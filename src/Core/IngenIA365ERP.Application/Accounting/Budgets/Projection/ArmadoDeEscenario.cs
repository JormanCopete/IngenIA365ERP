using System.Globalization;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Accounting.Budgeting;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Budgets.Projection;

/// <summary>Leer y armar escenarios; lo comparten la consulta y todos los comandos, que devuelven el escenario como queda.</summary>
public sealed class ArmadoDeEscenario(IApplicationDbContext db, IUserBranchScope alcance, SupuestosPublicados publicados)
{
    private static readonly char[] Coma = [';'];

    public static string Revision(BudgetScenario e) => e.Revision.ToString(CultureInfo.InvariantCulture);
    public static List<string> Partes(string texto) => [.. texto.Split(Coma, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    public static Dictionary<int, decimal> Pesos(string texto) => Partes(texto).Select(p => p.Split(':'))
        .ToDictionary(p => int.Parse(p[0], CultureInfo.InvariantCulture), p => decimal.Parse(p[1], CultureInfo.InvariantCulture));

    public static string Pesos(IReadOnlyDictionary<int, decimal>? pesos) => pesos is null
        ? string.Empty
        : string.Join(';', pesos.Where(p => p.Value > 0m).OrderBy(p => p.Key).Select(p => FormattableString.Invariant($"{p.Key}:{p.Value:0.####}")));

    public static AlcanceDeCuentas Alcance(BudgetRule r) => new(r.AccountPrefix, r.BranchId, r.CostCenterId);

    /// <summary>Proyectar necesita ver toda la empresa; nulo si se puede.</summary>
    public async Task<Error?> SinAlcanceAsync(CancellationToken ct) => (await alcance.ObtenerAsync(ct)).Restringido ? ScenarioErrors.ScopeRestricted : null;

    /// <summary>El escenario para escribir, con supuestos y reglas vivos; y con sus líneas si se piden. <paramref name="revision"/> es la que se leyó.</summary>
    public async Task<Result<BudgetScenario>> ParaEscribirAsync(Guid id, string? revision, bool conLineas, CancellationToken ct)
    {
        if (await SinAlcanceAsync(ct) is { } restringido) return Result.Failure<BudgetScenario>(restringido);
        var e = await db.BudgetScenarios.FirstOrDefaultAsync(x => x.PublicId == id && !x.IsDeleted, ct);
        if (e is null) return Result.Failure<BudgetScenario>(ScenarioErrors.NotFound);
        if (revision != Revision(e)) return Result.Failure<BudgetScenario>(ScenarioErrors.Changed);
        e.Assumptions = await db.BudgetAssumptions.Where(a => a.ScenarioId == e.Id && !a.IsDeleted).ToListAsync(ct);
        e.Rules = await db.BudgetRules.Where(r => r.ScenarioId == e.Id && !r.IsDeleted).ToListAsync(ct);
        if (conLineas) e.Lines = await db.BudgetScenarioLines.Where(l => l.ScenarioId == e.Id && !l.IsDeleted).ToListAsync(ct);
        return Result.Success(e);
    }

    public async Task<Result<ScenarioDto>> ArmarAsync(Guid id, CancellationToken ct, IReadOnlyList<string>? sinRegla = null)
    {
        if (await SinAlcanceAsync(ct) is { } restringido) return Result.Failure<ScenarioDto>(restringido);
        var e = await db.BudgetScenarios.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == id && !x.IsDeleted, ct);
        if (e is null) return Result.Failure<ScenarioDto>(ScenarioErrors.NotFound);
        var plan = await JerarquiaDelPlan.CargarAsync(db, ct);
        var sucursales = await db.Branches.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(b => b.Id, b => (b.PublicId, b.Name), ct);
        var centros = await db.CostCenters.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(c => c.Id, c => (c.PublicId, c.Name), ct);
        var supuestos = await db.BudgetAssumptions.AsNoTracking().Where(a => a.ScenarioId == e.Id && !a.IsDeleted).ToListAsync(ct);
        var reglas = await db.BudgetRules.AsNoTracking().Where(r => r.ScenarioId == e.Id && !r.IsDeleted).ToListAsync(ct);
        var lineas = await db.BudgetScenarioLines.AsNoTracking().Where(l => l.ScenarioId == e.Id && !l.IsDeleted).ToListAsync(ct);
        var oficiales = (await publicados.LeerAsync(e.Year, ct)).ToDictionary(p => p.Kind);

        var filas = lineas.Select(l => (Linea: l, Cuenta: plan.PorId(l.AccountId))).Where(x => x.Cuenta is not null).OrderBy(x => x.Cuenta!.Code, StringComparer.Ordinal).ToList();
        var grupos = filas.SelectMany(f => plan.Ancestros(f.Cuenta!)).DistinctBy(c => c.Id).OrderBy(c => c.Code, StringComparer.Ordinal)
            .Select(c => new BudgetGroupDto(c.Code, c.Name, c.Level, c.ParentId is { } p ? plan.PorId(p)?.Code : null)).ToList();
        return Result.Success(new ScenarioDto(Resumir(e, filas.Select(f => (f.Linea, f.Cuenta!.Code))), e.Notes, e.Detail.ToString(), e.HistoryFromYear, e.HistoryUntil,
            Partes(e.ExcludedMonths), Partes(e.ExcludedVouchers), e.RoundTo,
            supuestos.OrderBy(a => a.Kind).Select(a =>
            {
                var oficial = oficiales.GetValueOrDefault(a.Kind);
                var distinto = oficial?.Value is { } v && v != a.Value;
                return new AssumptionDto(a.Kind.ToString(), a.BaseValue, a.Value, Math.Round(a.Increase * 100m, 2), a.IsEstimated, a.Source, distinto ? oficial!.Value : null, distinto ? oficial!.Source : null);
            }).ToList(),
            reglas.OrderBy(r => r.AccountPrefix, StringComparer.Ordinal).ThenBy(r => Alcance(r).Especificidad).Select(r => new RuleDto(r.AccountPrefix, plan.PorCodigo(r.AccountPrefix)?.Name,
                r.BranchId is { } s ? sucursales[s].PublicId : null, r.BranchId is { } s2 ? sucursales[s2].Name : null,
                r.CostCenterId is { } c ? centros[c].PublicId : null, r.CostCenterId is { } c2 ? centros[c2].Name : null,
                r.Method.ToString(), r.Factor.ToString(), r.ExtraPercent, r.FromMonth, r.Spread.ToString(), r.SpreadPercents, r.FixedAmount, r.LastMonths, Pesos(r.YearWeights))).ToList(),
            filas.Select(f => new ScenarioLineDto(f.Linea.PublicId, f.Cuenta!.Code, f.Cuenta.Name, f.Cuenta.ParentId is { } p ? plan.PorId(p)?.Code : null,
                f.Linea.BranchId is { } s ? sucursales[s].Name : null, f.Linea.CostCenterId is { } c ? centros[c].Name : null, f.Linea.BaseAmount,
                f.Linea.Current, f.Linea.Current.Sum(), f.Linea.Calculated.Sum(), f.Linea.Manual is not null, f.Linea.Pending, f.Linea.Explanation)).ToList(),
            grupos,
            AlcancesCruzados.Cuentas(lineas.Select(l => (l.AccountId, l.BranchId, l.CostCenterId))).Select(i => plan.PorId(i)?.Code).OfType<string>().Order(StringComparer.Ordinal).ToList())
        { WithoutRule = sinRegla ?? [] });
    }

    /// <summary>Los totales de un escenario: ingresos (clase 4) y costos y gastos (las demás de resultado). Lo que falta por revisar no suma.</summary>
    public static ScenarioSummaryDto Resumir(BudgetScenario e, IEnumerable<(BudgetScenarioLine Linea, string Cuenta)> lineas)
    {
        var filas = lineas.ToList();
        decimal Suma(Func<string, bool> cuales) => filas.Where(f => !f.Linea.Pending && cuales(f.Cuenta)).Sum(f => f.Linea.Current.Sum());
        return new(e.PublicId, e.Year, e.Name, Revision(e), e.CalculatedAt, e.ConvertedAt, e.ConvertedBy, filas.Count, filas.Count(f => f.Linea.Pending),
            Suma(c => c.StartsWith('4')), Suma(c => HistoriaParaProyectar.EsDeResultado(c) && !c.StartsWith('4')));
    }
}
