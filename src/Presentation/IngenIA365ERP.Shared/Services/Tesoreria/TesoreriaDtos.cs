namespace IngenIA365ERP.Shared.Services.Tesoreria;

// Feature 015, US10 y US11 (T0147, T0162; contracts/api.md §9, §10): lo que las cuentas bancarias propias, el fondo de liquidez, la bandeja de órdenes, los lotes, los
// archivos de pago y los resultados devuelven y reciben. Espejo de los DTO de Application/Treasury; los enums viajan como número. (nuevo)

public sealed record CuentaBancariaPropiaDto(Guid PublicId, string Code, string Name, Guid BankPublicId, string BankName, string? BankTransferCode,
    string AccountNumber, int AccountType, Guid BranchPublicId, string BranchName, int Purposes, bool IsGmfExempt, Guid? BankThirdPartyPersonPublicId,
    int Status, DateOnly ValidFrom, DateOnly? ValidTo, Guid? LinkedChartAccountPublicId, string? LinkedChartAccountCode, decimal? LastStatementBalance,
    DateOnly? LastStatementDate);

public sealed record SaldosDeCuentaDto(Guid PublicId, string Code, DateOnly Date, decimal BookBalance, decimal? StatementBalance, DateOnly? StatementDate,
    decimal ApprovedNotSent, decimal ChecksInTransit, decimal RemittancesInTransit, decimal ProjectedAvailable, decimal ChecksNotInBooks = 0m,
    IReadOnlyList<ChequeEnTransitoDto>? Checks = null, IReadOnlyList<RemesaEnTransitoDto>? Remittances = null);

/// <summary>Segunda ronda del 2026-10-27 (D-i): un cheque y una remesa en tránsito en el disponible proyectado.</summary>
public sealed record ChequeEnTransitoDto(Guid IssuedCheckPublicId, long CheckNumber, decimal Amount, DateOnly IssuedOn, DateOnly? ExpectedOn, bool InBooks);

public sealed record RemesaEnTransitoDto(Guid RemittancePublicId, string Number, decimal Amount, DateOnly DispatchDate, DateOnly? ExpectedOn);

public sealed record CuentaContableBancariaDto(Guid ChartAccountPublicId, string Code, string Name, Guid? BankPublicId, string? BankAccountNumber);

public sealed record ElementoDeAlcanceDto(Guid PublicId, string Code, string Name);

public sealed record AlcanceDeTesoreriaDto(Guid UserPublicId, string Name, bool HasAll, IReadOnlyList<ElementoDeAlcanceDto> BankAccounts);

public sealed record UsoDelFondoDto(Guid PublicId, string Number, Guid BankAccountPublicId, string BankAccountCode, int Cause, decimal Amount, string Reason,
    Guid SupportAttachmentPublicId, Guid? SupervisorNoticeAttachmentPublicId, int Status, Guid? ApprovalRequestPublicId, DateTime RequestedAt, DateTime? DecidedAt,
    string? DecisionReason, Guid? UsedByDocumentPublicId);

public sealed record OrdenDePagoDto(Guid PublicId, string Number, int Origin, string OriginOrderNumber, string OrderKind, int Form, Guid BeneficiaryPersonPublicId,
    string BeneficiaryName, string BeneficiaryTaxId, string? DestinationBankCode, string? DestinationAccountNumberMasked, decimal GrossAmount, decimal NetAmount,
    DateOnly PayDate, string Concept, int Status, IReadOnlyList<string> PendingReasons, int Flags, bool PaidByLendingFile, bool VoidRequested, bool GmfExempt,
    string? GmfExemptionReason, decimal? GmfEstimate, Guid? ReplacesOrderPublicId, string? BatchNumber, DateTime ReceivedAt,
    Guid? ScheduledBankAccountPublicId = null, string? ScheduledBankAccountCode = null, string? ConsolidatedIntoNumber = null,
    string? DestinationBankName = null, string? DestinationAccountType = null);

/// <summary>D-a (FR-229): la cuenta registrada del beneficiario con la que Tesorería completa el destino, y el motivo. (nuevo)</summary>
public sealed record CompletarDestinoRequest(Guid PersonBankAccountPublicId, string Reason);

/// <summary>2026-11-15: la fecha programada de pago nueva de una orden que no está en un lote, y el motivo. (nuevo)</summary>
public sealed record ReprogramarOrdenRequest(DateOnly PayDate, string Reason, Guid? BankAccountPublicId = null);

/// <summary>2026-11-15: las órdenes de una misma persona que se pagan juntas en un solo giro, y el motivo. (nuevo)</summary>
public sealed record AgruparOrdenesRequest(IReadOnlyList<Guid> OrderPublicIds, string Reason);

/// <summary>D-a (FR-229): el motivo de pasar a cheque una orden sin cuenta destino. (nuevo)</summary>
public sealed record MotivoDeOrdenRequest(string Reason);

public sealed record ItemDeLoteDto(Guid PublicId, Guid OrderPublicId, string OrderNumber, string BeneficiaryName, string BeneficiaryTaxId, int Form, decimal Amount,
    decimal GmfEstimate, int Flags, bool RequiresReview, string? ReviewedByName, DateTime? ReviewedAt, int Status);

public sealed record OrdenPendienteDto(Guid OrderPublicId, string OrderNumber, string Reason);

public sealed record ResumenDeArchivoDto(Guid PublicId, int Version, string FileName, string Sha256, int LineCount, decimal Total, DateTime GeneratedAt,
    DateTime? DownloadedAt, DateTime? SentAt, DateTime? VoidedAt, DateTime? RejectedByBankAt);

public sealed record LoteDePagoDto(Guid PublicId, string Number, Guid BankAccountPublicId, string BankAccountCode, int Form, string? FormatCode, DateOnly PayDate,
    int OrderCount, decimal Total, decimal GmfEstimate, int Status, Guid? ApprovalRequestPublicId, string PreparedByName, DateTime PreparedAt, DateTime? SentAt,
    string? UploadedAtBankBy, string? AuthorizedAtBankBy, string? Note, IReadOnlyList<ItemDeLoteDto> Items, IReadOnlyList<OrdenPendienteDto> Pending,
    IReadOnlyList<ResumenDeArchivoDto> Files, bool SignaturesRequired = true, string? SignaturesNotice = null);

public sealed record LineaDeVistaPreviaDto(int LineNumber, string OrderNumber, string BeneficiaryTaxId, string BeneficiaryName, string? BankCode,
    string? AccountNumberMasked, decimal Amount, string? Text);

public sealed record VistaPreviaDeLoteDto(Guid BatchPublicId, string Number, int Form, string? FormatCode, string? FileName, int LineCount, decimal Total,
    decimal GmfEstimate, IReadOnlyList<LineaDeVistaPreviaDto> Lines, IReadOnlyList<string> Warnings);

public sealed record ArchivoDePagoDto(Guid PublicId, Guid BatchPublicId, string BatchNumber, int Version, string FormatCode, string FileName, string Sha256,
    long SizeBytes, int LineCount, decimal Total, DateTime GeneratedAt, string GeneratedByName, DateTime? DownloadedAt, DateTime? SentAt, string? UploadedAtBankBy,
    string? AuthorizedAtBankBy, DateTime? VoidedAt, string? VoidReason, DateTime? RejectedByBankAt);

public sealed record EnlaceDeArchivoDto(bool Direct, string? Url, DateTimeOffset? ExpiresAt);

/// <summary>Feature 034: un hito del recorrido de un pago (cuándo, en qué etapa, qué pasó, quién y el detalle; <c>Problem</c> marca devoluciones y rechazos). (nuevo)</summary>
public sealed record HitoDelPagoDto(DateTime At, string Stage, string Title, string? Who, string? Detail, bool Problem = false);

/// <summary>
/// Feature 034: el recorrido de una orden de pago de principio a fin, con su etapa, su estado y qué sigue. <c>Reversible</c> (D-04): el pago confirmado es de los
/// que Tesorería reversa. (nuevo)
/// </summary>
public sealed record RecorridoDelPagoDto(Guid OrderPublicId, string OrderNumber, string Beneficiary, decimal NetAmount, string Stage, string Status, string? NextStep,
    IReadOnlyList<HitoDelPagoDto> Milestones, bool Reversible = false);

// ------------------------------------------------------------------------------------------------------------- cuerpos --

public sealed record CrearCuentaBancariaRequest(string Code, string Name, Guid BankPublicId, string AccountNumber, int AccountType, Guid BranchPublicId,
    int Purposes, bool IsGmfExempt, Guid? BankThirdPartyPersonPublicId, Guid? ChartAccountPublicId, DateOnly? ValidFrom);

public sealed record ActualizarCuentaBancariaRequest(string Name, Guid BranchPublicId, int Purposes, bool IsGmfExempt, Guid? BankThirdPartyPersonPublicId,
    Guid? ChartAccountPublicId);

public sealed record FijarAlcanceDeTesoreriaRequest(IReadOnlyList<Guid> BankAccountPublicIds);

public sealed record PedirUsoDelFondoRequest(Guid BankAccountPublicId, int Cause, decimal Amount, string Reason, Guid SupportAttachmentPublicId,
    Guid? SupervisorNoticeAttachmentPublicId);

public sealed record MotivoRequest(string? Reason);

public sealed record CrearLoteRequest(Guid BankAccountPublicId, int Form, DateOnly PayDate, IReadOnlyList<Guid> OrderPublicIds, Guid? BankFileFormatPublicId,
    Guid? LiquidityFundUsePublicId, string? Note);

public sealed record ItemsDeLoteRequest(IReadOnlyList<Guid> Add, IReadOnlyList<Guid> Remove);

public sealed record EnvioAlBancoRequest(string UploadedAtBankBy, string AuthorizedAtBankBy);

/// <summary>Feature 034 (flujo simple): el lote tras «Pagar ahora» o «Confirmar pagado», su etapa, qué sigue y, si no llegó tan lejos, por qué.</summary>
public sealed record LoteAvanzadoDto(LoteDePagoDto Batch, string Stage, string NextStep, string? Pending);

/// <summary>Feature 034 (flujo simple): la fecha y la referencia del pago, la constancia (adjunta al lote) y, por el portal, quién digitó y quién autorizó.</summary>
public sealed record ConfirmarPagadoRequest(DateOnly OccurredOn, string? TreasuryReference, Guid? SupportAttachmentPublicId, string? UploadedAtBankBy,
    string? AuthorizedAtBankBy);
