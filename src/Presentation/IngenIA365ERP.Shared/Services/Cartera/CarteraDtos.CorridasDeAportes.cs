using System.Globalization;
using IngenIA365ERP.Shared.Configuration;

namespace IngenIA365ERP.Shared.Services.Cartera;

// 2026-12-01 (pedido del dueño): los DTOs de las corridas masivas de aportes (/api/lending/contribution-installment-runs y /contribution-opening-runs).
// Las respuestas traen los enums como número y aquí se leen como int; el pedido los manda por nombre. (nuevo)

/// <summary>Los filtros. Actualización: oficinas, estados, canales, cuota propia o de la línea y rango de la cuota. Apertura: los de la ficha del asociado.</summary>
public sealed record FiltrosDeCorridaDeAportesDto
{
    public IReadOnlyList<Guid>? BranchPublicIds { get; init; }
    public IReadOnlyList<string>? Statuses { get; init; }
    public IReadOnlyList<string>? Channels { get; init; }
    public bool WithoutChannel { get; init; }
    public bool? OwnInstallment { get; init; }
    public decimal? AmountFrom { get; init; }
    public decimal? AmountTo { get; init; }
    public IReadOnlyList<string>? DeductionTypes { get; init; }
    public IReadOnlyList<string>? DeductionPeriods { get; init; }
    public IReadOnlyList<Guid>? EmployerCompanyPublicIds { get; init; }
}

/// <summary>Lo que la respuesta trae de los filtros (los enums como número).</summary>
public sealed record FiltrosLeidosDeCorridaDeAportesDto
{
    public IReadOnlyList<Guid>? BranchPublicIds { get; init; }
    public IReadOnlyList<int>? Statuses { get; init; }
    public IReadOnlyList<int>? Channels { get; init; }
    public bool WithoutChannel { get; init; }
    public bool? OwnInstallment { get; init; }
    public decimal? AmountFrom { get; init; }
    public decimal? AmountTo { get; init; }
    public IReadOnlyList<string>? DeductionTypes { get; init; }
    public IReadOnlyList<string>? DeductionPeriods { get; init; }
}

/// <summary>Los datos de una corrida para crear o cambiar el borrador (enums por nombre).</summary>
public sealed record CorridaDeAportesRequest
{
    public Guid CreditLinePublicId { get; init; }
    public string Source { get; init; } = "Filters";
    public FiltrosDeCorridaDeAportesDto? Filters { get; init; }
    public string? Action { get; init; }
    public decimal? Amount { get; init; }
    public decimal? Percent { get; init; }
    public string? RepaymentChannel { get; init; }
    public DateOnly? EffectiveFrom { get; init; }
    public DateOnly? FirstDueDate { get; init; }
    public Guid? OfficePublicId { get; init; }
}

public sealed record ConfirmacionDeCorridaDeAportesRequest(string ExpectedPreviewSha256, string Reason);

public sealed record MotivoDeCorridaDeAportesRequest(string? Reason);

public sealed record MotivoContadoDeAportesDto(string Reason, int Count);

/// <summary>Una corrida con sus datos, sus conteos y lo que se puede hacer.</summary>
public sealed record CorridaDeAportesDto
{
    public Guid PublicId { get; init; }
    public string Number { get; init; } = string.Empty;
    public int Kind { get; init; }
    public int Status { get; init; }
    public Guid CreditLinePublicId { get; init; }
    public string CreditLineCode { get; init; } = string.Empty;
    public string CreditLineName { get; init; } = string.Empty;
    public int Source { get; init; }
    public FiltrosLeidosDeCorridaDeAportesDto? Filters { get; init; }
    public int FileRows { get; init; }
    public int? Action { get; init; }
    public decimal? Amount { get; init; }
    public decimal? Percent { get; init; }
    public int? RepaymentChannel { get; init; }
    public DateOnly? EffectiveFrom { get; init; }
    public bool WillBeScheduled { get; init; }
    public DateOnly? FirstDueDate { get; init; }
    public Guid? OfficePublicId { get; init; }
    public string? OfficeName { get; init; }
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
    public List<MotivoContadoDeAportesDto> SkippedByReason { get; init; } = [];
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

public sealed record CorridaDeAportesEnListaDto(
    Guid PublicId,
    string Number,
    int Kind,
    int Status,
    string CreditLineCode,
    string CreditLineName,
    int? Action,
    DateOnly? EffectiveFrom,
    int IncludedCount,
    int SkippedCount,
    int AppliedCount,
    int FailedCount,
    DateTime CreatedAt,
    DateTime? ConfirmedAt);

public sealed record LineaDeCorridaDeAportesDto(
    Guid PublicId,
    int Status,
    int? SourceRow,
    Guid PersonPublicId,
    string PersonDocument,
    string PersonName,
    Guid? AccountPublicId,
    string? AccountNumber,
    string? BranchName,
    decimal? BeforeAmount,
    int? BeforeChannel,
    decimal? EffectiveBefore,
    decimal? AfterAmount,
    int? AfterChannel,
    decimal? EffectiveAfter,
    string? RequestedNumber,
    DateOnly? FirstDueDate,
    string? Reason,
    string? ReasonDetail,
    DateTime? AppliedAt);

public sealed record PaginaDeLineasDeAportesDto(List<LineaDeCorridaDeAportesDto> Items, int Total, int Page, int PageSize);

public sealed record LineaDeAportesParaCorridaDto(Guid CreditLinePublicId, string Code, string Name, decimal? Installment, int Periodicity, byte? DueDay,
    decimal RoundingUnit);

public sealed record OpcionesDeCorridaDeAportesDto(List<LineaDeAportesParaCorridaDto> Lines, List<int> Channels, bool InstallmentFromAccount,
    bool MultipleAccountsPerMember, DateOnly Today);

public sealed record CuotaPropiaContadaDto(decimal Amount, int Accounts);

public sealed record ResumenDeCuotasPropiasDto(int FollowingLine, int WithOwn, List<CuotaPropiaContadaDto> ByAmount);

public sealed record TandaDeAperturaDto(CorridaDeAportesDto Run, int Opened, int Failed, int Pending);

/// <summary>Los textos de las corridas masivas de aportes.</summary>
public static class TextosDeCorridasDeAportes
{
    public const int Actualizacion = 1, Apertura = 2;
    public const int Borrador = 1, Programada = 2, EnCurso = 3, Aplicada = 4, Descartada = 5, Deshecha = 6;
    public const int LineaIncluida = 1, LineaOmitida = 2, LineaAplicada = 3, LineaFallida = 4, LineaDeshecha = 5;
    public const int PonerValor = 1, Porcentaje = 2, SeguirLinea = 3, SoloCanal = 4;
    public const int OrigenFiltros = 1, OrigenPlano = 2;

    public static IReadOnlyList<(int Valor, string Nombre, string Texto)> Estados { get; } =
    [
        (Borrador, "Draft", "Borrador"), (Programada, "Scheduled", "Programada"), (EnCurso, "Running", "En curso"), (Aplicada, "Completed", "Aplicada"),
        (Descartada, "Discarded", "Descartada"), (Deshecha, "Undone", "Deshecha"),
    ];

    public static string Estado(int estado) => Estados.FirstOrDefault(e => e.Valor == estado).Texto ?? estado.ToString(CultureInfo.InvariantCulture);

    public static IReadOnlyList<(int Valor, string Nombre, string Texto)> EstadosDeLinea { get; } =
    [
        (LineaIncluida, "Included", "Incluida"), (LineaOmitida, "Skipped", "Omitida"), (LineaAplicada, "Applied", "Aplicada"),
        (LineaFallida, "Failed", "Fallida"), (LineaDeshecha, "Undone", "Deshecha"),
    ];

    public static string EstadoDeLinea(int estado) => EstadosDeLinea.FirstOrDefault(e => e.Valor == estado).Texto ?? estado.ToString(CultureInfo.InvariantCulture);

    public static IReadOnlyList<(int Valor, string Nombre, string Texto)> Acciones { get; } =
    [
        (PonerValor, "SetAmount", "Poner un valor"), (Porcentaje, "ChangePercent", "Subir o bajar un porcentaje"),
        (SeguirLinea, "FollowLine", "Volver a la cuota de la línea"), (SoloCanal, "KeepAmount", "Cambiar sólo el canal de pago"),
    ];

    public static string Accion(int? accion) => accion is { } a ? Acciones.FirstOrDefault(x => x.Valor == a).Texto ?? "—" : "—";

    public static string NombreDeAccion(int accion) => Acciones.FirstOrDefault(x => x.Valor == accion).Nombre ?? "SetAmount";

    /// <summary>Los canales de pago de una cuenta de aportes (valor del enum, nombre y texto).</summary>
    public static IReadOnlyList<(int Valor, string Nombre, string Texto)> Canales { get; } =
        [(1, "Cashier", "Caja"), (2, "OwnPayroll", "Nómina"), (3, "PaymasterDeduction", "Pagaduría (libranza)")];

    public static string Canal(int? canal) => canal is { } c ? Canales.FirstOrDefault(x => x.Valor == c).Texto ?? "—" : "Sin canal fijo";

    public static string? NombreDeCanal(int? canal) => canal is { } c ? Canales.FirstOrDefault(x => x.Valor == c).Nombre : null;

    /// <summary>La cuota: la propia o «la de la línea».</summary>
    public static string Cuota(decimal? propia, decimal? rige) =>
        propia is { } p ? TextosDeCreditos.Pesos(p) : rige is { } r ? $"{TextosDeCreditos.Pesos(r)} (de la línea)" : "La de la línea";

    public static string Motivo(string? motivo) => motivo switch
    {
        null or "" => "",
        "NoChange" => "Ya tiene ese valor",
        "FollowsLine" => "Sigue la cuota de la línea (el porcentaje sólo cambia una cuota propia)",
        "NoInstallment" => "No cobra cuota (cero)",
        "AccountClosed" => "Cuenta cerrada o no operable",
        "AccountNotFound" => "La cuenta no existe",
        "OtherLine" => "Es de otra línea",
        "Duplicated" => "Repetida en el plano",
        "ChangedSincePreview" => "Cambió desde la vista previa",
        "ScheduledInOtherRun" => "Ya está en otra actualización programada",
        "OutOfScope" => "Fuera de su alcance de oficinas",
        "AlreadyHasAccount" => "Ya tiene cuenta de aportes",
        "NumberInUse" => "El número de cuenta ya existe",
        "NoOffice" => "Sin oficina",
        "MemberDataIncomplete" => "Le faltan datos de la persona",
        "NotAssociate" => "No es asociado",
        "Withdrawn" => "Retirado",
        "Deceased" => "Fallecido",
        "WithdrawalInProgress" => "Retiro en trámite",
        _ => motivo,
    };

    /// <summary>El mes desde el que rige, «diciembre de 2026».</summary>
    public static string Mes(DateOnly? fecha) => fecha is { } f ? f.ToString("MMMM 'de' yyyy", CulturaDelProducto.Cultura) : "—";
}
