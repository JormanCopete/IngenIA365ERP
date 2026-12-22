namespace IngenIA365ERP.Shared.Services.Cartera;

// Feature 013, US4 (T0507): los espejos de contracts/api.md §8.1 (consultas del crédito, estado de cuenta y liquidación), §16.4 (corridas) y
// §16.5 (integridad del libro). Estados, clases y conceptos viajan como texto (su nombre en el dominio); la pantalla los traduce con
// TextosDeCreditos. Sólo PublicId hacia afuera. (nuevo)

// --------------------------------------------------------------------------------------------- §8.1 créditos --

/// <summary>Una referencia por PublicId con su texto visible.</summary>
public sealed record ReferenciaDeCreditoDto(Guid PublicId, string Name);

/// <summary>La línea del crédito.</summary>
public sealed record LineaDelCreditoDto(Guid PublicId, string Code, string Name);

/// <summary>Un crédito en la lista: los saldos son los de la posición diaria vigente (<see cref="PositionDate"/>), nunca la autoridad.</summary>
public sealed record CreditoEnListaDto(
    Guid PublicId,
    string Number,
    ReferenciaDeCreditoDto Debtor,
    LineaDelCreditoDto Line,
    ReferenciaDeCreditoDto Office,
    string Status,
    string Origin,
    decimal DisbursedAmount,
    decimal PrincipalBalance,
    int DaysPastDue,
    DateOnly? PositionDate,
    string? InformativeRating,
    IReadOnlyList<string> Marks);

public sealed record CondicionesDelCreditoDto(
    int Version,
    string RateKind,
    decimal? EffectiveAnnual,
    string? IndexCode,
    decimal? Margin,
    string DayCount,
    string RateEquivalence,
    string Rounding,
    string AllocationOrder,
    string PrepaymentPreference,
    string RulesVersion)
{
    /// <summary>K6b: la unidad del capital («Pesos» o «Uvr»).</summary>
    public string DenominationUnit { get; init; } = "Pesos";

    public bool EnUvr => DenominationUnit == "Uvr";

    /// <summary>2026-11-24 (feature 025, HU2; FR-012): la mensual vencida pactada (fracción); nula en E.A. La E.A. de arriba es entonces la derivada. (nuevo)</summary>
    public decimal? MonthlyRate { get; init; }

}

public sealed record MontosDelCreditoDto(decimal Approved, decimal Disbursed, int Tranches);

public sealed record MarcasDelCreditoDto(bool Restructured, int RestructuringCount, bool ValidationFailed, bool Suspended, bool UsuryCapped);

public sealed record VinculosDelCreditoDto(Guid? Application, Guid? OriginLoan, string? OriginLinkKind);

public sealed record GarantiaDelCreditoDto(Guid PublicId, string Kind, string Description, decimal AdmissibleValue, string Status);

public sealed record BloqueoDelDeudorDto(Guid PublicId, string Kind, DateOnly Since, bool Automatic);

/// <summary><c>LoanDto</c> (§8.1).</summary>
public sealed record CreditoDto(
    Guid PublicId,
    string Number,
    string Status,
    string Origin,
    ReferenciaDeCreditoDto Debtor,
    IReadOnlyList<ReferenciaDeCreditoDto> CoDebtors,
    ReferenciaDeCreditoDto Office,
    LineaDelCreditoDto Line,
    string Modality,
    string? Subsegment,
    CondicionesDelCreditoDto? Terms,
    MontosDelCreditoDto Amounts,
    MarcasDelCreditoDto Marks,
    VinculosDelCreditoDto Links,
    IReadOnlyList<GarantiaDelCreditoDto> Collaterals,
    Guid? PromissoryNote,
    IReadOnlyList<BloqueoDelDeudorDto> Blocks,
    string? InvoiceReference)
{
    /// <summary>US6 (T0603): la validación fallida de la venta que lo originó (código, motivo y confirmación por excepción); nula si no la tuvo.</summary>
    public ValidacionFallidaDelCreditoDto? ValidationFailure { get; init; }

    /// <summary>2026-12-21 (feature 039): con qué se reconoce la obligación («ABC123 · 045 · DIC-2026»); nula si nació sin referencia.</summary>
    public string? DisplayReference { get; init; }

    /// <summary>2026-11-27 (feature 028, T054): los créditos nuevos que lo recogieron con su desembolso («Recogido por el crédito … el …»).</summary>
    public IReadOnlyList<VinculoDeRecogidaDto> PaidOffBy { get; init; } = [];

    /// <summary>2026-11-27 (feature 028, T054): lo que recogió el desembolso de este crédito («Recogió: …»).</summary>
    public IReadOnlyList<VinculoDeRecogidaDto> PaidOff { get; init; } = [];
}

/// <summary>
/// 2026-11-27 (feature 028, T054): un vínculo de recogida visto desde un crédito: el otro lado (el crédito nuevo que lo recogió o el producto que éste
/// recogió), la fecha valor del desembolso, el modo (<c>Total</c>, <c>Partial</c>…), lo aplicado y si se reversó.
/// </summary>
public sealed record VinculoDeRecogidaDto(string Kind, Guid? LoanPublicId, string Number, DateOnly Date, string Mode, decimal Applied, bool Reversed)
{
    private const string Reversado = " (reversado al anular el crédito nuevo)";

    /// <summary>2026-11-27 (feature 028, E2, T072): la cuota causada que la recogida dejó a su canal, lo que debe, cuándo quedó pagada y el canal.</summary>
    public int? LeftInstallmentNumber { get; init; }

    public decimal? LeftInstallmentAmount { get; init; }

    public DateTime? LeftInstallmentSettledAt { get; init; }

    /// <summary>La forma de pago del crédito recogido (<c>PaymasterDeduction</c>, <c>OwnPayroll</c>, <c>Cashier</c>…).</summary>
    public string? LeftInstallmentChannel { get; init; }

    /// <summary>¿Dejó una cuota a su canal y todavía se debe?</summary>
    public bool CuotaDejadaPendiente => LeftInstallmentNumber is not null && LeftInstallmentSettledAt is null && !Reversed;

    /// <summary>«Cuota dejada a la pagaduría: cuota 7 por $ 312.400» (a la nómina, o a su canal si se paga en caja).</summary>
    public string CuotaDejada => LeftInstallmentNumber is { } n
        ? $"Cuota dejada {(LeftInstallmentChannel switch { "PaymasterDeduction" => "a la pagaduría", "OwnPayroll" => "a la nómina", _ => "a su canal" })}: "
          + $"cuota {n} por {TextosDeRecogida.Pesos(LeftInstallmentAmount ?? 0m)}"
        : string.Empty;

    /// <summary>«Recogido por el crédito {número} el {fecha}».</summary>
    public string RecogidoPor => $"Recogido por el crédito {Number} el {Date:dd/MM/yyyy}" + (Reversed ? Reversado : string.Empty);

    /// <summary>Un producto recogido, para la lista «Recogió: …»: «crédito 65-78925 (total, $ 5.098.457)».</summary>
    public string Recogido =>
        $"{(Kind switch { "Account" => "cuenta", "CommercialReceivable" => "factura", _ => "crédito" })} {Number} "
        + $"({(Mode switch { "Partial" => "parcial", "Installments" => "cuotas", "Deposit" => "abono", _ => "total" })}, {TextosDeRecogida.Pesos(Applied)}, "
        + $"el {Date:dd/MM/yyyy}){(Reversed ? Reversado : string.Empty)}";
}

/// <summary>La validación fallida de la obligación de una venta (FR-052, B8).</summary>
public sealed record ValidacionFallidaDelCreditoDto(string Code, string? Reason, DateTime? ConfirmedByExceptionAt);

/// <summary>Una cuota del plan guardado.</summary>
public sealed record CuotaDelPlanDto(int Number, DateOnly PeriodStart, DateOnly DueDate, DateOnly ExigibleDate, decimal OpeningPrincipal,
    decimal Principal, decimal Interest, decimal GraceInterest, decimal Insurance, decimal OtherCharges, decimal Total, decimal ClosingPrincipal,
    bool IsExtraordinary, bool IsGraceInstallment)
{
    /// <summary>K6b: la cuota en UVR de un plan en UVR; nula en pesos.</summary>
    public CuotaDelPlanEnUvrDto? Uvr { get; init; }

    /// <summary>2026-11-16 (pedido del dueño; feature 024, fase 2): la administración de la cuota, aparte del seguro.</summary>
    public decimal Administration { get; init; }
}

/// <summary>Los valores en UVR de una cuota del plan guardado.</summary>
public sealed record CuotaDelPlanEnUvrDto(decimal? OpeningPrincipal, decimal? Principal, decimal? Interest, decimal? Insurance, decimal? Total,
    decimal? ClosingPrincipal);

/// <summary>Una versión del plan con sus cuotas (<c>GET /{id}/schedule?version=</c>).</summary>
public sealed record PlanDelCreditoDto(int Version, DateOnly ValidFrom, string Reason, string RulesVersion, int FirstRegeneratedInstallment,
    decimal PrincipalBase, IReadOnlyList<CuotaDelPlanDto> Installments)
{
    /// <summary>K6b: en un plan en UVR, la UVR con que se valoraron en pesos sus cuotas.</summary>
    public decimal? UvrValue { get; init; }
}

/// <summary>Una versión del plan, sin cuotas (<c>GET /{id}/schedule/versions</c> y el estado de cuenta).</summary>
public sealed record VersionDelPlanDto(int Version, DateOnly ValidFrom, string Cause, string RulesVersion, int InstallmentCount, int FirstRegeneratedInstallment);

public sealed record RecaudadorDeOperacionDto(string? Code, string? Class);

/// <summary>Una operación del crédito.</summary>
public sealed record OperacionDelCreditoDto(
    Guid PublicId,
    string Number,
    string Kind,
    DateOnly ValueDate,
    DateOnly AccountingDate,
    DateTime RegisteredAt,
    decimal Amount,
    RecaudadorDeOperacionDto? Collector,
    string? MeansClass,
    Guid? Payer,
    string? ReceiptReference,
    Guid? ReversedBy,
    Guid? Reverses,
    string Actor);

public sealed record DistribucionDeOperacionDto(int? Installment, string Concept, decimal Amount);

public sealed record MensajeDeOperacionDto(string Type, Guid MessagePublicId, string Status);

/// <summary>El comprobante de aplicación: la operación, su distribución, sus mensajes y, en un pago o su reverso, el recibo (FR-077; US5).</summary>
public sealed record ComprobanteDeOperacionDto(OperacionDelCreditoDto Operation, IReadOnlyList<DistribucionDeOperacionDto> Distribution,
    IReadOnlyList<MensajeDeOperacionDto> Messages, ReciboDeOperacionDto? Receipt = null);

/// <summary>Una fila del libro (sólo lectura).</summary>
public sealed record FilaDelLibroDto(
    Guid PublicId,
    string Kind,
    string Concept,
    int? Installment,
    decimal Amount,
    DateOnly ValueDate,
    DateOnly AccountingDate,
    DateTime RegisteredAt,
    Guid? OperationPublicId,
    Guid? ProcessRunPublicId,
    Guid? ReversesTransaction,
    Guid? ReversedBy,
    Guid? MessagePublicId)
{
    /// <summary>K6b: en un crédito en UVR, el monto en UVR y la UVR de la fecha valor.</summary>
    public decimal? UvrAmount { get; init; }

    public decimal? UvrValue { get; init; }

    /// <summary>2026-11-26 (pedido del dueño): el recibo del recaudador de la operación que dejó la fila; nulo sin recibo.</summary>
    public string? ReceiptNumber { get; init; }

    /// <summary>2026-11-27 (feature 028, T054): lo que la fila dice además de su clase («Recogido con el crédito …»); nulo si nada.</summary>
    public string? Description { get; init; }
}

// ------------------------------------------------------------------------------------- estado de cuenta (FR-069) --

public sealed record CuotaDelEstadoDto(int Number, DateOnly DueDate, DateOnly ExigibleDate, string Status, decimal Principal, decimal Interest,
    decimal Insurance, decimal Total, IReadOnlyDictionary<string, decimal> Owed)
{
    /// <summary>2026-11-16 (pedido del dueño; feature 024, fase 2): la administración de la cuota, aparte del seguro.</summary>
    public decimal Administration { get; init; }
}

public sealed record NoAplicadoDto(int Installment, DateOnly DueDate, string Origin, string Reason, string? ReasonText, decimal ExpectedAmount,
    decimal NotDeductedAmount);

public sealed record MarcasDelEstadoDto(bool Suspended, bool UsuryCapped, bool Restructured, int RestructuringCount);

/// <summary>El estado de cuenta a D con la información hasta R.</summary>
public sealed record EstadoDeCuentaDto(
    Guid LoanPublicId,
    string Number,
    string Status,
    DateOnly Date,
    DateTime? RecordedAsOf,
    string Fingerprint,
    int DaysPastDue,
    int? OldestUnpaidInstallment,
    int InstallmentsPastDue,
    decimal ToPayOff,
    IReadOnlyDictionary<string, decimal> Balances,
    IReadOnlyList<CuotaDelEstadoDto> Installments,
    IReadOnlyList<VersionDelPlanDto> ScheduleVersions,
    MarcasDelEstadoDto Marks,
    IReadOnlyList<NoAplicadoDto> NotApplied,
    string? InformativeRating,
    string? OfficialRating,
    string? CollectionStage)
{
    /// <summary>K6b: en un crédito en UVR, la UVR del día y los saldos en UVR.</summary>
    public CreditoEnUvrDto? Uvr { get; init; }
}

/// <summary>Lo de un crédito en UVR a una fecha: la UVR del día (publicada o proyectada), el capital y lo que cuesta cancelar en UVR.</summary>
public sealed record CreditoEnUvrDto(DateOnly UvrDate, decimal UvrValue, bool Projected, DateOnly LastPublished, decimal PrincipalUvr, decimal ToPayOffUvr,
    IReadOnlyDictionary<string, decimal> BalancesUvr, string Legend);

// --------------------------------------------------------------------------------------- liquidación (FR-068) --

public sealed record CuotaDeLaLiquidacionDto(int Number, DateOnly DueDate, IReadOnlyDictionary<string, decimal> Balances);

/// <summary>Un tramo de la explicación: días, base, tasa del día y si se topó en la usura o se suspendió.</summary>
public sealed record TramoDeLaExplicacionDto(string Concept, int? Installment, DateOnly From, DateOnly To, int Days, decimal Base, decimal? EffectiveAnnual,
    decimal DailyRate, decimal Amount, bool CappedByUsury, bool Suspended);

/// <summary><c>LoanSettlementDto</c> (§8.1): lo que cuesta cancelar a D con lo sabido hasta R, su huella y hasta cuándo vale si se proyectó.</summary>
public sealed record LiquidacionDto(
    Guid LoanPublicId,
    string Number,
    DateOnly Date,
    DateTime? RecordedAsOf,
    string RulesVersion,
    string Fingerprint,
    decimal ToPayOff,
    IReadOnlyDictionary<string, decimal> ByConcept,
    IReadOnlyDictionary<string, decimal> Credits,
    IReadOnlyList<CuotaDeLaLiquidacionDto> ByInstallment,
    int DaysPastDue,
    bool Suspended,
    bool UsuryCapped,
    IReadOnlyList<TramoDeLaExplicacionDto> Explanation,
    IReadOnlyList<string> ExplanationText,
    DateOnly? ValidUntil,
    IReadOnlyList<string> Warnings)
{
    /// <summary>K6b: en un crédito en UVR, la UVR del día y los saldos en UVR.</summary>
    public CreditoEnUvrDto? Uvr { get; init; }
}

// ------------------------------------------------------------------------------------------- §16.4 corridas --

public sealed record AvanceDeCorridaDto(int Done, int Total);

public sealed record QuienPidioLaCorridaDto(string Kind, string? Name);

/// <summary>Una corrida en la lista, sin datos del deudor.</summary>
public sealed record CorridaEnListaDto(
    Guid PublicId,
    string Kind,
    DateOnly? Date,
    string? Period,
    string Status,
    AvanceDeCorridaDto Progress,
    QuienPidioLaCorridaDto RequestedBy,
    DateTime? StartedAt,
    DateTime? FinishedAt,
    int Errors);

public sealed record ErrorDeCorridaDto(Guid? LoanPublicId, string? LoanNumber, string Step, string Code, string Message, int Attempts, DateTime LastAt,
    bool Resolved);

/// <summary>Una corrida con sus errores paginados.</summary>
public sealed record CorridaDto(
    CorridaEnListaDto Run,
    int? CurrentStep,
    string ExecutionOrigin,
    string? Reason,
    int ProcessedLoans,
    int FailedLoans,
    int SkippedLoans,
    int BatchCount,
    int PartCount,
    int RetryCount,
    string? TotalsJson,
    string? ResultSha256,
    PaginaDeCarteraDto<ErrorDeCorridaDto> Errors);

/// <summary>La paginación que devuelve la API (<c>PagedResult</c>).</summary>
public sealed record PaginaDeCarteraDto<T>(IReadOnlyList<T> Items, int Page, int PageSize, long TotalCount);

/// <summary>Lo que responde ordenar o reintentar (202).</summary>
public sealed record CorridaPedidaDto(Guid ProcessRunPublicId, string Status);

public sealed record OrdenDeCorridaRequest(string Kind = "DailyCycle", DateOnly? Date = null);

// ----------------------------------------------------------------------------------------- §16.5 integridad --

public sealed record VerificacionDelLibroRequest(IReadOnlyList<Guid>? LoanPublicIds = null, int? SampleSize = null, DateOnly? UpTo = null);

public sealed record DiferenciaDelLibroDto(Guid LoanPublicId, string Number, DateOnly Date, string Concept, int? Installment, decimal Ledger,
    decimal Reconstruction);

public sealed record VerificacionDelLibroDto(int Checked, DateOnly? UpTo, IReadOnlyList<DiferenciaDelLibroDto> Mismatches, long DurationMs);

// ------------------------------------------------------------------------------- cambio de plazo (2026-11-24) --

/// <summary>Una cuota del plan nuevo en la simulación del cambio de plazo.</summary>
public sealed record CuotaDelCambioDePlazoDto(int Number, DateOnly DueDate, decimal Principal, decimal Interest, decimal Insurance, decimal Administration,
    decimal Total, decimal ClosingPrincipal);

/// <summary>La simulación del cambio de plazo: el plazo y la cuota de hoy, los nuevos, el plan nuevo, la usura y los avisos.</summary>
public sealed record SimulacionDeCambioDePlazoDto(
    Guid LoanPublicId,
    string LoanNumber,
    DateOnly ValueDate,
    int CurrentInstallments,
    decimal CurrentInstallmentAmount,
    DateOnly CurrentFirstDueDate,
    DateOnly CurrentLastDueDate,
    int NewInstallments,
    decimal NewInstallmentAmount,
    DateOnly NewFirstDueDate,
    DateOnly NewLastDueDate,
    decimal Principal,
    decimal NewTotalInterest,
    string UsuryVerdict,
    decimal EffectiveRateWithCharges,
    decimal? Usury,
    IReadOnlyList<CuotaDelCambioDePlazoDto> Schedule,
    IReadOnlyList<string> Warnings);

/// <summary>El cuerpo del cambio de plazo: las cuotas nuevas, el primer vencimiento (opcional) y el motivo.</summary>
public sealed record CambioDePlazoRequest(int Installments, DateOnly? FirstDueDate, string Reason);

/// <summary>2026-12-01: un crédito de la carga inicial que se puede anular (vigente y sin movimientos).</summary>
public sealed record CreditoAnulableDeLaCargaDto(Guid LoanPublicId, string Number, Guid DebtorPublicId, string DebtorName, string DebtorDocument,
    string CreditLineCode, string CreditLineName, DateOnly OpenedOn, decimal Principal, decimal OpeningBalance);

/// <summary>2026-12-01: la anulación de créditos de la carga: cuáles y por cuánto.</summary>
public sealed record AnulacionDeLaCargaRequest(IReadOnlyList<Guid> LoanPublicIds, string Reason);

/// <summary>2026-12-01: lo que quedó anulado.</summary>
public sealed record AnulacionDeLaCargaDto(int Voided, decimal OpeningBalance, IReadOnlyList<string> Numbers);

/// <summary>El cambio de plazo registrado.</summary>
public sealed record CambioDePlazoRegistradoDto(
    Guid OperationPublicId,
    string OperationNumber,
    int ScheduleVersion,
    int TermsVersion,
    int InstallmentsBefore,
    int InstallmentsAfter,
    decimal InstallmentAmountBefore,
    decimal InstallmentAmountAfter,
    DateOnly FirstDueDate,
    IReadOnlyList<string> Warnings);
