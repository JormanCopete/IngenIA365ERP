using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Accounting.Budgeting;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Application.Accounting.Budgets.Projection;

// Contratos de /api/accounting/budgets/scenarios (feature 042, P2). Los textos de método, factor, reparto y detalle viajan por nombre.

public sealed record AssumptionInput(BudgetFactor Kind, decimal? BaseValue, decimal Value, bool IsEstimated, string? Source);

public sealed record RuleInput(string AccountPrefix, Guid? BranchPublicId, Guid? CostCenterPublicId, MetodoDeProyeccion Method, BudgetFactor Factor, decimal ExtraPercent,
    int FromMonth = 1, RepartoMensual Spread = RepartoMensual.Seasonal, IReadOnlyList<decimal>? SpreadPercents = null, decimal? FixedAmount = null, int? LastMonths = null,
    IReadOnlyDictionary<int, decimal>? YearWeights = null);

public sealed record ScenarioInput(string Name, string? Notes, BudgetDetail Detail, int HistoryFromYear, DateOnly HistoryUntil, IReadOnlyList<string>? ExcludedMonths,
    IReadOnlyList<string>? ExcludedVouchers, int RoundTo, IReadOnlyList<AssumptionInput>? Assumptions, IReadOnlyList<RuleInput>? Rules);

/// <summary>El ajuste de una línea: doce valores, o nulo para volver a lo calculado.</summary>
public sealed record ScenarioAdjustment(Guid LinePublicId, IReadOnlyList<decimal>? Amounts);

/// <summary><c>OfficialValue</c>: ya hay un dato publicado distinto del que se usó; la pantalla lo dice y propone recalcular.</summary>
public sealed record AssumptionDto(string Kind, decimal? BaseValue, decimal Value, decimal IncreasePercent, bool IsEstimated, string? Source, decimal? OfficialValue, string? OfficialSource);

public sealed record RuleDto(string AccountPrefix, string? AccountName, Guid? BranchPublicId, string? BranchName, Guid? CostCenterPublicId, string? CostCenterName, string Method,
    string Factor, decimal ExtraPercent, int FromMonth, string Spread, IReadOnlyList<decimal>? SpreadPercents, decimal? FixedAmount, int? LastMonths, IReadOnlyDictionary<int, decimal> YearWeights);

public sealed record ScenarioLineDto(Guid PublicId, string AccountCode, string AccountName, string? ParentCode, string? BranchName, string? CostCenterName, decimal BaseAmount,
    IReadOnlyList<decimal> Amounts, decimal Total, decimal CalculatedTotal, bool IsManual, bool Pending, string Explanation);

public sealed record ScenarioSummaryDto(Guid PublicId, int Year, string Name, string Revision, DateTime? CalculatedAt, DateTime? ConvertedAt, string? ConvertedBy, int Lines, int Pending,
    decimal Income, decimal Expense)
{
    public decimal Result => Income - Expense;
}

public sealed record ScenarioDto(ScenarioSummaryDto Summary, string? Notes, string Detail, int HistoryFromYear, DateOnly HistoryUntil, IReadOnlyList<string> ExcludedMonths,
    IReadOnlyList<string> ExcludedVouchers, int RoundTo, IReadOnlyList<AssumptionDto> Assumptions, IReadOnlyList<RuleDto> Rules, IReadOnlyList<ScenarioLineDto> Lines,
    IReadOnlyList<BudgetGroupDto> Groups, IReadOnlyList<string> OverlappedAccounts)
{
    /// <summary>Cuentas de resultado con historia a las que ninguna regla aplica: se dice al calcular, no se proyectan.</summary>
    public IReadOnlyList<string> WithoutRule { get; init; } = [];
}

public sealed record ScenarioListDto(int Year, IReadOnlyList<ScenarioSummaryDto> Scenarios, int TemplateRules);

public sealed record HistoryYearDto(int Year, string Source, int Months, bool MonthlyDetail, int Accounts, string? FileName, DateTime? LoadedAt, string? LoadedBy);

public static class ScenarioErrors
{
    public static readonly Error NotFound = new("Accounting.BudgetScenario.NotFound", "Ese escenario no existe.");
    public static readonly Error Changed = new("Concurrency.BudgetScenarioChanged", "Otra persona cambió este escenario después de que usted lo abrió. No se guardó nada: actualice y repita su cambio.");
    public static readonly Error NameTaken = new("Accounting.BudgetScenario.NameTaken", "Ya hay un escenario con ese nombre en el año.");
    public static readonly Error ScopeRestricted = new("Accounting.BudgetScenario.ScopeRestricted",
        "Proyectar usa la historia de toda la empresa y su usuario sólo ve algunas sucursales: lo debe hacer un usuario sin restricción de sucursal.");
    public static readonly Error WithoutRules = new("Accounting.BudgetScenario.WithoutRules", "Agregue al menos una regla: qué cuentas, con qué método y con qué aumento.");
    public static readonly Error NotCalculated = new("Accounting.BudgetScenario.NotCalculated", "El escenario no tiene valores: calcúlelo primero.");
    public static readonly Error LineNotFound = new("Accounting.BudgetScenario.LineNotFound", "Una de las cuentas ajustadas ya no está en el escenario: actualice la pantalla.");

    public static Error Invalid(string detalle) => new("Accounting.BudgetScenario.Invalid", detalle);
    public static Error AssumptionMissing(string factor) => new("Accounting.BudgetScenario.AssumptionMissing", $"Falta el supuesto de {factor}: escríbalo, con su fuente, y calcule otra vez.");
}

public static class NombresDeProyeccion
{
    public static string De(BudgetFactor f) => f switch
    {
        BudgetFactor.Ipc => "IPC", BudgetFactor.MinimumWage => "salario mínimo", BudgetFactor.TransportAllowance => "auxilio de transporte", BudgetFactor.Uvt => "UVT", _ => "porcentaje",
    };

    public static string De(MetodoDeProyeccion m) => m switch
    {
        MetodoDeProyeccion.SameMonth => "mismo mes del año anterior", MetodoDeProyeccion.Annualized => "acumulado anualizado", MetodoDeProyeccion.MultiYearAverage => "promedio de varios años",
        MetodoDeProyeccion.Trend => "tendencia", MetodoDeProyeccion.LastMonths => "últimos meses", _ => "valor fijo",
    };
}
