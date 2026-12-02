using System.Text.Json;
using IngenIA365ERP.Domain.Enums.Lending;

namespace IngenIA365ERP.Application.Lending.Deposits.BulkAccounts;

// 2026-12-01 (pedido del dueño): las entradas y respuestas de las corridas masivas de aportes (/api/lending/contribution-installment-runs y
// /api/lending/contribution-opening-runs). (nuevos)

/// <summary>
/// Los filtros de una corrida. En la actualización miran las cuentas de la línea (oficina, estado, canal, cuota propia o de la línea y rango de la cuota que
/// rige); en la apertura, la ficha de los asociados activos (agencia, tipo y período de descuento, empresa), como los cargos masivos. Vacío = sin filtro.
/// </summary>
public sealed record ContributionBulkFiltersInput
{
    public IReadOnlyList<Guid>? BranchPublicIds { get; init; }

    /// <summary>Actualización: activas, inactivas o las dos (vacío).</summary>
    public IReadOnlyList<MemberAccountStatus>? Statuses { get; init; }

    /// <summary>Actualización: los canales de pago de las cuentas que entran.</summary>
    public IReadOnlyList<RepaymentChannel>? Channels { get; init; }

    /// <summary>Actualización: también (o sólo, sin <see cref="Channels"/>) las cuentas sin canal fijo.</summary>
    public bool WithoutChannel { get; init; }

    /// <summary>Actualización: sólo las de cuota propia (sí), sólo las que siguen la línea (no) o todas (nulo).</summary>
    public bool? OwnInstallment { get; init; }

    /// <summary>Actualización: la cuota que rige hoy, desde.</summary>
    public decimal? AmountFrom { get; init; }

    /// <summary>Actualización: la cuota que rige hoy, hasta.</summary>
    public decimal? AmountTo { get; init; }

    /// <summary>Apertura: el tipo de descuento de la ficha del asociado (C, N…).</summary>
    public IReadOnlyList<string>? DeductionTypes { get; init; }

    /// <summary>Apertura: el período de descuento de la ficha del asociado (M, Q…).</summary>
    public IReadOnlyList<string>? DeductionPeriods { get; init; }

    /// <summary>Apertura: la empresa empleadora de la ficha del asociado.</summary>
    public IReadOnlyList<Guid>? EmployerCompanyPublicIds { get; init; }
}

/// <summary>Los datos de una corrida. La actualización usa la acción, sus valores y el mes; la apertura, la cuota, la fecha del primer descuento, el canal y la oficina.</summary>
public sealed record ContributionBulkRunInput
{
    public Guid CreditLinePublicId { get; init; }

    public ContributionBulkSource Source { get; init; } = ContributionBulkSource.Filters;

    public ContributionBulkFiltersInput? Filters { get; init; }

    /// <summary>Actualización: qué se le hace a la cuota.</summary>
    public ContributionInstallmentAction? Action { get; init; }

    /// <summary>Actualización: el valor que se pone. Apertura: la cuota de las cuentas nuevas (vacío = la de la línea).</summary>
    public decimal? Amount { get; init; }

    /// <summary>Actualización: el porcentaje que sube (o baja, negativo).</summary>
    public decimal? Percent { get; init; }

    /// <summary>Actualización: el canal nuevo (vacío = no cambia). Apertura: el canal de las cuentas nuevas.</summary>
    public RepaymentChannel? RepaymentChannel { get; init; }

    /// <summary>Actualización: el primer día del mes desde el que rige.</summary>
    public DateOnly? EffectiveFrom { get; init; }

    /// <summary>Apertura: la fecha del primer descuento.</summary>
    public DateOnly? FirstDueDate { get; init; }

    /// <summary>Apertura: la oficina de la cuenta si el asociado no tiene una en su ficha.</summary>
    public Guid? OfficePublicId { get; init; }
}

/// <summary>Una fila del plano ya resuelta: la persona y, en la actualización, la cuenta; lo que trae propio la fila (vacío = lo de la corrida).</summary>
public sealed record FilaDeCorridaDeAportes(
    int Row,
    int PersonId,
    int? AccountId,
    decimal? Amount,
    RepaymentChannel? Channel,
    DateOnly? FirstDueDate,
    string? Number);

/// <summary>Lo que el borrador guarda de dónde salen las cuentas o los asociados (<c>FiltersJson</c>): los filtros o las filas del plano.</summary>
public sealed record OrigenDeCorridaDeAportes(ContributionBulkFiltersInput? Filters, IReadOnlyList<FilaDeCorridaDeAportes>? Rows)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Escribir() => JsonSerializer.Serialize(this, Json);

    public static OrigenDeCorridaDeAportes Leer(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new OrigenDeCorridaDeAportes(new ContributionBulkFiltersInput(), null);
        try
        {
            return JsonSerializer.Deserialize<OrigenDeCorridaDeAportes>(json, Json) ?? new OrigenDeCorridaDeAportes(new ContributionBulkFiltersInput(), null);
        }
        catch (JsonException)
        {
            return new OrigenDeCorridaDeAportes(new ContributionBulkFiltersInput(), null);
        }
    }
}

/// <summary>Cuántas cuentas quedaron fuera por un motivo.</summary>
public sealed record ContributionBulkReasonCountDto(string Reason, int Count);

/// <summary>Una corrida masiva de aportes con sus datos, sus conteos y lo que se puede hacer con ella.</summary>
public sealed record ContributionBulkRunDto
{
    public Guid PublicId { get; init; }
    public string Number { get; init; } = string.Empty;
    public ContributionBulkRunKind Kind { get; init; }
    public ContributionBulkRunStatus Status { get; init; }
    public Guid CreditLinePublicId { get; init; }
    public string CreditLineCode { get; init; } = string.Empty;
    public string CreditLineName { get; init; } = string.Empty;
    public ContributionBulkSource Source { get; init; }
    public ContributionBulkFiltersInput Filters { get; init; } = new();
    public int FileRows { get; init; }
    public ContributionInstallmentAction? Action { get; init; }
    public decimal? Amount { get; init; }
    public decimal? Percent { get; init; }
    public RepaymentChannel? RepaymentChannel { get; init; }
    public DateOnly? EffectiveFrom { get; init; }

    /// <summary>Si al confirmarla queda programada (el mes todavía no empieza).</summary>
    public bool WillBeScheduled { get; init; }

    public DateOnly? FirstDueDate { get; init; }
    public Guid? OfficePublicId { get; init; }
    public string? OfficeName { get; init; }

    /// <summary>La cuota de la línea (a la fecha desde la que rige, o hoy en la apertura); nula si depende del ingreso de cada asociado.</summary>
    public decimal? LineInstallment { get; init; }

    public string? Reason { get; init; }
    public string? PreviewSha256 { get; init; }
    public DateTime? PreviewedAt { get; init; }
    public int TotalLines { get; init; }
    public int IncludedCount { get; init; }
    public int SkippedCount { get; init; }
    public int AppliedCount { get; init; }
    public int FailedCount { get; init; }
    public int UndoneCount { get; init; }
    public IReadOnlyList<ContributionBulkReasonCountDto> SkippedByReason { get; init; } = [];
    public bool CanConfirm { get; init; }
    public bool CanUndo { get; init; }
    public string? PreparedByName { get; init; }
    public string? ConfirmedByName { get; init; }
    public DateTime? ConfirmedAt { get; init; }
    public DateTime? CompletedAt { get; init; }
    public string? DiscardReason { get; init; }
    public DateTime? DiscardedAt { get; init; }
    public string? UndoReason { get; init; }
    public DateTime? UndoneAt { get; init; }
    public DateTime CreatedAt { get; init; }
}

/// <summary>Una corrida en la lista.</summary>
public sealed record ContributionBulkRunListItemDto(
    Guid PublicId,
    string Number,
    ContributionBulkRunKind Kind,
    ContributionBulkRunStatus Status,
    string CreditLineCode,
    string CreditLineName,
    ContributionInstallmentAction? Action,
    DateOnly? EffectiveFrom,
    int IncludedCount,
    int SkippedCount,
    int AppliedCount,
    int FailedCount,
    DateTime CreatedAt,
    DateTime? ConfirmedAt);

/// <summary>Una cuenta (o un asociado) de la corrida.</summary>
public sealed record ContributionBulkLineDto(
    Guid PublicId,
    ContributionBulkLineStatus Status,
    int? SourceRow,
    Guid PersonPublicId,
    string PersonDocument,
    string PersonName,
    Guid? AccountPublicId,
    string? AccountNumber,
    string? BranchName,
    decimal? BeforeAmount,
    RepaymentChannel? BeforeChannel,
    decimal? EffectiveBefore,
    decimal? AfterAmount,
    RepaymentChannel? AfterChannel,
    decimal? EffectiveAfter,
    string? RequestedNumber,
    DateOnly? FirstDueDate,
    string? Reason,
    string? ReasonDetail,
    DateTime? AppliedAt);

/// <summary>Una página de las cuentas de una corrida.</summary>
public sealed record ContributionBulkLinePageDto(IReadOnlyList<ContributionBulkLineDto> Items, int Total, int Page, int PageSize);

/// <summary>Una línea de aportes que se puede elegir, con la cuota que propone hoy.</summary>
public sealed record ContributionBulkLineOptionDto(
    Guid CreditLinePublicId,
    string Code,
    string Name,
    decimal? Installment,
    RepaymentPeriodicity Periodicity,
    byte? DueDay,
    decimal RoundingUnit);

/// <summary>Lo que la pantalla necesita para armar una corrida.</summary>
public sealed record ContributionBulkOptionsDto(
    IReadOnlyList<ContributionBulkLineOptionDto> Lines,
    IReadOnlyList<RepaymentChannel> Channels,
    bool InstallmentFromAccount,
    bool MultipleAccountsPerMember,
    DateOnly Today);

/// <summary>Una cuota propia y cuántas cuentas la tienen.</summary>
public sealed record OwnInstallmentAmountDto(decimal Amount, int Accounts);

/// <summary>Las cuentas vivas de una línea de aportes que siguen la cuota de la línea y las que tienen una propia, por valor.</summary>
public sealed record OwnInstallmentSummaryDto(int FollowingLine, int WithOwn, IReadOnlyList<OwnInstallmentAmountDto> ByAmount);

/// <summary>Lo que hizo una tanda de la apertura.</summary>
public sealed record ContributionOpeningBatchDto(ContributionBulkRunDto Run, int Opened, int Failed, int Pending);
