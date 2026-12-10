using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Receipts;

namespace IngenIA365ERP.Application.Receipts.Setup;

// Feature 015, US1 (T0072; contracts/api.md §2): lo que la configuración de Recaudo devuelve. Sólo PublicId y códigos; los enums salen como número.

public sealed record CollectionPointDto(
    Guid PublicId,
    Guid BranchPublicId,
    string BranchName,
    string Code,
    string Name,
    ReceiptsCatalogStatus Status,
    DateOnly ValidFrom,
    DateOnly? ValidTo,
    string? DocumentPrefix,
    bool IsMainCashBoxVault,
    int CashBoxCount);

/// <remarks>2026-11-25: <see cref="CashierNames"/> son los cajeros vigentes y <see cref="OpenableByMe"/> si quien pregunta puede abrirla con
/// <c>Caja.SoloCajerosAsignados</c>; los llena sólo la lista de cajas.</remarks>
public sealed record CashBoxDto(
    Guid PublicId,
    Guid CollectionPointPublicId,
    string CollectionPointCode,
    string Code,
    string Name,
    CashBoxBaseMode BaseMode,
    decimal BaseAmount,
    decimal? CashWarnCap,
    decimal? CashBlockCap,
    decimal? DailyCashOutCap,
    bool IsMainCashBox,
    ReceiptsCatalogStatus Status,
    DateOnly ValidFrom,
    DateOnly? ValidTo,
    int ActiveCashiers,
    Guid? PosCashRegisterPublicId = null,
    IReadOnlyList<string>? CashierNames = null,
    bool? OpenableByMe = null);

public sealed record CashierDto(Guid UserPublicId, string UserName, Guid PersonPublicId, string PersonName, DateOnly ValidFrom, DateOnly? ValidTo);

public sealed record PointPaymentMeansDto(
    Guid PaymentMeansPublicId,
    string Code,
    string Name,
    PaymentMeansClass Class,
    CashCountMethod CountMethod,
    decimal ToleranceAmount,
    bool AllowsChange,
    bool RequiresReference,
    DateOnly ValidFrom,
    DateOnly? ValidTo,
    bool IsActive);

public sealed record ReceiptDocumentTypeDto(Guid PublicId, string Code, string Name, ReceiptDocumentKind Kind, bool UsesPointPrefix, ReceiptsCatalogStatus Status);

/// <summary>
/// Un concepto vario. 2026-11-16 (decisión del dueño): cómo se elige su tercero (<see cref="ThirdPartyMode"/>), el tercero fijo, el valor sugerido y la cuenta a
/// la que va según la matriz de Recaudo de Contabilidad (<see cref="AccountCode"/>, <see cref="AccountName"/>; informativa, nulas sin regla).
/// </summary>
public sealed record MiscConceptDto(
    Guid PublicId,
    string Code,
    string Name,
    MiscConceptDirection Direction,
    bool RequiresThirdParty,
    bool RequiresCrossDocument,
    bool RequiresInvoice,
    bool RequiresApproval,
    decimal? MaxAmount,
    bool IsSystem,
    ReceiptsCatalogStatus Status,
    MiscConceptThirdPartyMode ThirdPartyMode = MiscConceptThirdPartyMode.Payer,
    Guid? DefaultThirdPartyPublicId = null,
    string? DefaultThirdPartyName = null,
    decimal? SuggestedAmount = null,
    string? AccountCode = null,
    string? AccountName = null,
    bool CollectedForThirdParty = false,
    bool IsAdvance = false,
    Guid? AdvanceMeansPublicId = null,
    string? AdvanceMeansCode = null,
    string? AdvanceCreditLineCode = null,
    MiscConceptCrossDocumentMode CrossDocumentMode = MiscConceptCrossDocumentMode.None,
    Guid? AccountPublicId = null,
    bool AccountRuleSpecific = false,
    bool AccountRequiresThirdParty = false,
    bool AccountRequiresCrossDocument = false,
    bool AccountRequiresCostCenter = false,
    IReadOnlyList<TerceroPermitidoDto>? AllowedThirdParties = null,
    decimal? VatRate = null,
    bool SettledInAccounting = false,
    string? VatAccountCode = null,
    string? VatAccountName = null,
    Guid? VatAccountPublicId = null);

/// <summary>2026-12-01 (pedido del dueño): un tercero entre los que el cajero elige en un concepto vario (las aseguradoras del SOAT). (nuevo)</summary>
public sealed record TerceroPermitidoDto(Guid PersonPublicId, string Name, string? TaxId, bool IsDefault);

/// <summary>2026-12-01: un tercero permitido pedido al crear o editar un concepto. (nuevo)</summary>
public sealed record TerceroPermitidoRequest(Guid PersonPublicId, bool IsDefault = false);

public sealed record ContingencyBookDto(
    Guid PublicId,
    Guid CollectionPointPublicId,
    string CollectionPointCode,
    int FromNumber,
    int ToNumber,
    string RegisteredBy,
    ContingencyBookState Status,
    DateTime CreatedAt);

public sealed record SupervisorDelegationDto(
    Guid PublicId,
    Guid CollectionPointPublicId,
    string CollectionPointCode,
    Guid SupervisorUserPublicId,
    string SupervisorName,
    Guid DelegateUserPublicId,
    string DelegateName,
    DateOnly ValidFrom,
    DateOnly? ValidTo,
    string Reason);

public sealed record ChannelModalityRuleDto(
    Guid PublicId,
    ReceiptChannel Channel,
    ApplicationTarget Target,
    int? LoanModality,
    int? AccountModality,
    bool OnlyWhenInstallmentsDue,
    int Priority,
    DateOnly ValidFrom,
    DateOnly? ValidTo);

public sealed record VaultCustodianDto(Guid UserPublicId, string UserName, DateOnly ValidFrom, DateOnly? ValidTo);

public sealed record VaultDto(
    Guid PublicId,
    Guid BranchPublicId,
    string BranchName,
    VaultMode Mode,
    Guid? MainCashBoxPublicId,
    string? MainCashBoxCode,
    ReceiptsCatalogStatus Status,
    IReadOnlyList<VaultCustodianDto> Custodians);
