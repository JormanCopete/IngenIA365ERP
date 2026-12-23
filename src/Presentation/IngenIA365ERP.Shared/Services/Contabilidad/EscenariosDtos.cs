namespace IngenIA365ERP.Shared.Services.Contabilidad;

// Espejo de Application/Accounting/Budgets/Projection/ScenarioDtos.cs (feature 042, P2). El método, el factor, el reparto y el detalle viajan por nombre.

public sealed record ResumenDeEscenarioDto(Guid PublicId, int Year, string Name, string Revision, DateTime? CalculatedAt, DateTime? ConvertedAt, string? ConvertedBy, int Lines, int Pending,
    decimal Income, decimal Expense, decimal Result);

public sealed record EscenariosDelAnioDto(int Year, IReadOnlyList<ResumenDeEscenarioDto> Scenarios, int TemplateRules);

public sealed record SupuestoDeEscenarioDto(string Kind, decimal? BaseValue, decimal Value, decimal IncreasePercent, bool IsEstimated, string? Source, decimal? OfficialValue, string? OfficialSource);

public sealed record ReglaDeEscenarioDto(string AccountPrefix, string? AccountName, Guid? BranchPublicId, string? BranchName, Guid? CostCenterPublicId, string? CostCenterName, string Method,
    string Factor, decimal ExtraPercent, int FromMonth, string Spread, IReadOnlyList<decimal>? SpreadPercents, decimal? FixedAmount, int? LastMonths, IReadOnlyDictionary<int, decimal>? YearWeights);

public sealed record LineaDeEscenarioDto(Guid PublicId, string AccountCode, string AccountName, string? ParentCode, string? BranchName, string? CostCenterName, decimal BaseAmount,
    IReadOnlyList<decimal> Amounts, decimal Total, decimal CalculatedTotal, bool IsManual, bool Pending, string Explanation)
{
    public string Alcance => (BranchName ?? "Toda la empresa") + (CostCenterName is { } c ? $" · {c}" : "");
    public decimal Diferencia => Total - BaseAmount;
    /// <summary>Lo que la persona tiene que saber de la fila antes que nada.</summary>
    public string Estado => Pending ? "Por revisar" : IsManual ? "A mano" : "Calculado";
}

public sealed record EscenarioDto(ResumenDeEscenarioDto Summary, string? Notes, string Detail, int HistoryFromYear, DateOnly HistoryUntil, IReadOnlyList<string> ExcludedMonths,
    IReadOnlyList<string> ExcludedVouchers, int RoundTo, IReadOnlyList<SupuestoDeEscenarioDto> Assumptions, IReadOnlyList<ReglaDeEscenarioDto> Rules, IReadOnlyList<LineaDeEscenarioDto> Lines,
    IReadOnlyList<string>? OverlappedAccounts, IReadOnlyList<string>? WithoutRule);

public sealed record SupuestoPublicadoDto(string Kind, decimal? BaseValue, decimal? Value, string? Source);

/// <summary>Un año con historia para proyectar. <c>Source</c>: Ledger (el libro) o File (cargado desde un archivo).</summary>
public sealed record AnioDeHistoriaDto(int Year, string Source, int Months, bool MonthlyDetail, int Accounts, string? FileName, DateTime? LoadedAt, string? LoadedBy);

/// <summary>Un año del archivo del histórico, en la revisión (<c>extra.years</c>).</summary>
public sealed record AnioRevisadoDto(int Year, int Rows, decimal Income, decimal Expense, bool Replaces);

public sealed record CrearEscenarioRequest(int Year, string Name, Guid? CopyFrom);
public sealed record SupuestoInput(string Kind, decimal? BaseValue, decimal Value, bool IsEstimated, string? Source);
public sealed record ReglaInput(string AccountPrefix, Guid? BranchPublicId, Guid? CostCenterPublicId, string Method, string Factor, decimal ExtraPercent, int FromMonth, string Spread,
    IReadOnlyList<decimal>? SpreadPercents, decimal? FixedAmount, int? LastMonths, IReadOnlyDictionary<int, decimal>? YearWeights);
public sealed record EscenarioInput(string Name, string? Notes, string Detail, int HistoryFromYear, DateOnly HistoryUntil, IReadOnlyList<string> ExcludedMonths, IReadOnlyList<string> ExcludedVouchers,
    int RoundTo, IReadOnlyList<SupuestoInput> Assumptions, IReadOnlyList<ReglaInput> Rules);
public sealed record ConfigurarEscenarioRequest(string Revision, EscenarioInput Input);
public sealed record CalcularEscenarioRequest(string Revision, bool DiscardManual);
public sealed record AjusteDeEscenarioInput(Guid LinePublicId, IReadOnlyList<decimal>? Amounts);
public sealed record AjustarEscenarioRequest(string Revision, IReadOnlyList<AjusteDeEscenarioInput> Changes);
public sealed record ConvertirEscenarioRequest(string Revision, string BudgetRevision, bool ReplaceAll, string? Reason);
