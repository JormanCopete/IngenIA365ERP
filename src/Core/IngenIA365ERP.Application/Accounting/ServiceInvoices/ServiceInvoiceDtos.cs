using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

// Feature 039 (frente D): lo que entra y sale de las facturas de servicios. Los enums viajan por nombre (texto) en las respuestas.

/// <summary>La factura como la digita la persona o la propone el XML. La misma entrada sirve para guardar, ver el asiento y proponer las retenciones. (nuevo)</summary>
public sealed record ServiceInvoiceInput
{
    public ServiceInvoiceKind Kind { get; init; } = ServiceInvoiceKind.Invoice;
    public ServiceInvoiceSource Source { get; init; } = ServiceInvoiceSource.Manual;
    public Guid? SupplierPublicId { get; init; }
    public string? Prefix { get; init; }
    public string? Number { get; init; }
    public string? Cufe { get; init; }
    public DateOnly IssueDate { get; init; }
    public DateOnly PostingDate { get; init; }
    public DateOnly? DueDate { get; init; }
    public bool IsCredit { get; init; }

    /// <summary>El XML dice que el emisor es autorretenedor (O-15) aunque su ficha no lo diga.</summary>
    public bool SupplierIsSelfWithholder { get; init; }

    /// <summary>Nula = la propuesta (la del usuario o la principal).</summary>
    public Guid? BranchPublicId { get; init; }
    public string? MunicipalityDaneCode { get; init; }
    public string? Description { get; init; }
    public bool GroupEntryLines { get; init; }
    public decimal HeaderDiscount { get; init; }
    public decimal HeaderCharge { get; init; }
    public decimal Prepaid { get; init; }

    /// <summary>El valor de la factura antes del anticipo y las retenciones; nulo = el que dan las líneas.</summary>
    public decimal? Total { get; init; }

    public string? DiscountAccountCode { get; init; }
    public string? ChargeAccountCode { get; init; }
    public string? PrepaidAccountCode { get; init; }

    /// <summary>En una nota, la factura que corrige.</summary>
    public Guid? CorrectsPublicId { get; init; }

    /// <summary>En una nota de ajuste al documento soporte, el motivo según la DIAN.</summary>
    public string? CorrectionConceptCode { get; init; }

    /// <summary>Documento soporte acumulado de la semana de la fecha de emisión: uno nuevo se suma al borrador abierto de esa semana.</summary>
    public bool IsWeekly { get; init; }

    public IReadOnlyList<ServiceInvoiceLineInput> Lines { get; init; } = [];
    public IReadOnlyList<ServiceInvoiceWithholdingInput> Withholdings { get; init; } = [];
}

/// <summary>Una línea: lo que cobró el proveedor, a qué cuenta y centro va y sus impuestos. (nuevo)</summary>
public sealed record ServiceInvoiceLineInput
{
    public string Description { get; init; } = string.Empty;
    public decimal Quantity { get; init; } = 1m;
    public decimal UnitPrice { get; init; }
    public decimal Discount { get; init; }

    /// <summary>El valor sin impuestos; nulo = cantidad × precio − descuento.</summary>
    public decimal? NetAmount { get; init; }
    public string? AccountCode { get; init; }
    public Guid? CostCenterPublicId { get; init; }
    public Guid? WithholdingConceptPublicId { get; init; }

    /// <summary>En un documento soporte semanal, el día de la operación; nulo = la fecha de emisión.</summary>
    public DateOnly? ServiceDate { get; init; }
    public IReadOnlyList<ServiceInvoiceTaxInput> Taxes { get; init; } = [];
}

/// <summary>
/// Un impuesto de la línea. <see cref="Treatment"/> nulo = lo que diga la configuración (el IVA) o mayor valor del gasto (los demás).
/// <see cref="Amount"/> nulo = base × tarifa. (nuevo)
/// </summary>
public sealed record ServiceInvoiceTaxInput
{
    /// <summary>El código DIAN del impuesto: 01 IVA, 04 impuesto al consumo.</summary>
    public string DianTaxCode { get; init; } = string.Empty;

    /// <summary>Como fracción: 0,19.</summary>
    public decimal? Rate { get; init; }
    public decimal? Amount { get; init; }
    public ServiceTaxTreatment? Treatment { get; init; }
    public string? AccountCode { get; init; }
}

/// <summary>Una retención que se le practica al proveedor. (nuevo)</summary>
public sealed record ServiceInvoiceWithholdingInput
{
    /// <summary>ReteFuente, ReteIva o ReteIca.</summary>
    public Domain.Enums.Core.TaxKind Kind { get; init; }
    public string? TaxRateCode { get; init; }
    public string Name { get; init; } = string.Empty;
    public decimal Base { get; init; }
    public decimal? Rate { get; init; }
    public decimal Amount { get; init; }
    public string? AccountCode { get; init; }
}

// ------------------------------------------------------------------------------------------------ respuestas --

/// <summary>Algo que falta o no cuadra: con <see cref="Blocks"/> no se puede confirmar. La línea 0 es la cabecera. (nuevo)</summary>
public sealed record ServiceInvoiceIssueDto(int Line, string? Field, string Code, string Message, bool Blocks);

public sealed record ServiceInvoiceEntryLineDto(string Role, string AccountCode, string AccountName, string? CostCenterName, decimal Debit, decimal Credit,
    string Detail, decimal? TaxBase);

/// <summary>El asiento que quedaría y los totales, con lo que falta para confirmar. (nuevo)</summary>
public sealed record ServiceInvoiceEntryDto(
    decimal Subtotal, decimal TaxTotal, decimal Total, decimal RoundingDifference, decimal WithholdingTotal, decimal AmountDue,
    decimal TotalDebit, decimal TotalCredit, bool PostsOnConfirm,
    IReadOnlyList<ServiceInvoiceEntryLineDto> Lines, IReadOnlyList<ServiceInvoiceIssueDto> Issues)
{
    public bool CanConfirm => Issues.All(i => !i.Blocks);
}

public sealed record ServiceInvoiceSavedDto(Guid PublicId, ServiceInvoiceEntryDto Entry)
{
    /// <summary>Se sumó al borrador semanal que ya estaba abierto: la pantalla tiene que volver a leerlo.</summary>
    public bool AddedToWeekly { get; init; }
}

public sealed record ServiceInvoiceConfirmedDto(Guid PublicId, string DisplayNumber, Guid? VoucherPublicId, string? Voucher, bool Posted)
{
    /// <summary>Lo que quedó pendiente y conviene saber (el comprobante espera a quien contabiliza, el documento electrónico va en cola).</summary>
    public IReadOnlyList<string> Notices { get; init; } = [];
}

public sealed record ServiceInvoiceRowDto(
    Guid PublicId, string Kind, string Status, string DisplayNumber, Guid SupplierPublicId, string SupplierTaxId, string SupplierName,
    DateOnly IssueDate, DateOnly? DueDate, bool IsCredit, decimal Total, decimal WithholdingTotal, decimal AmountDue, string? Voucher, bool Posted, string Description)
{
    /// <summary>El estado del documento electrónico (soporte y nota de ajuste); nulo si no se emite.</summary>
    public string? ElectronicStatus { get; init; }
}

public sealed record ServiceInvoiceAccountDto(string Code, string Name, bool RequiresCostCenter);

public sealed record ServiceInvoiceTaxDto(string DianTaxCode, string Name, decimal? Rate, decimal Base, decimal Amount, string Treatment, ServiceInvoiceAccountDto? Account);

public sealed record ServiceInvoiceLineDto(int LineNumber, string Description, decimal Quantity, decimal UnitPrice, decimal Discount, decimal NetAmount,
    ServiceInvoiceAccountDto? Account, Guid? CostCenterPublicId, string? CostCenterName, Guid? WithholdingConceptPublicId, IReadOnlyList<ServiceInvoiceTaxDto> Taxes)
{
    public DateOnly? ServiceDate { get; init; }
}

public sealed record ServiceInvoiceWithholdingDto(string Kind, string? TaxRateCode, string Name, decimal Base, decimal? Rate, decimal Amount, ServiceInvoiceAccountDto? Account);

public sealed record ServiceInvoiceRelatedDto(Guid PublicId, string Kind, string DisplayNumber, string Status, decimal Total);

public sealed record ServiceInvoiceDetailDto
{
    public required Guid PublicId { get; init; }
    public required string Kind { get; init; }
    public required string Status { get; init; }
    public required string Source { get; init; }
    public required Guid SupplierPublicId { get; init; }
    public required string SupplierTaxId { get; init; }
    public required string SupplierName { get; init; }
    public required string Prefix { get; init; }
    public string? Number { get; init; }
    public required string DisplayNumber { get; init; }
    public string? Cufe { get; init; }
    public required DateOnly IssueDate { get; init; }
    public required DateOnly PostingDate { get; init; }
    public DateOnly? DueDate { get; init; }
    public bool IsCredit { get; init; }
    public bool SupplierIsSelfWithholder { get; init; }
    public Guid? BranchPublicId { get; init; }
    public string? BranchName { get; init; }
    public string? MunicipalityDaneCode { get; init; }
    public required string Description { get; init; }
    public bool GroupEntryLines { get; init; }
    public decimal Subtotal { get; init; }
    public decimal TaxTotal { get; init; }
    public decimal HeaderDiscount { get; init; }
    public decimal HeaderCharge { get; init; }
    public decimal Prepaid { get; init; }
    public decimal? DeclaredTotal { get; init; }
    public decimal Total { get; init; }
    public decimal RoundingDifference { get; init; }
    public decimal WithholdingTotal { get; init; }
    public decimal AmountDue { get; init; }

    /// <summary>Lo que falta por pagar según el libro; nulo si todavía no está contabilizada.</summary>
    public decimal? Pending { get; init; }
    public ServiceInvoiceAccountDto? DiscountAccount { get; init; }
    public ServiceInvoiceAccountDto? ChargeAccount { get; init; }
    public ServiceInvoiceAccountDto? PrepaidAccount { get; init; }
    public required string RegisteredBy { get; init; }
    public string? ConfirmedBy { get; init; }
    public DateTime? ConfirmedAt { get; init; }
    public string? VoidedBy { get; init; }
    public DateTime? VoidedAt { get; init; }
    public string? VoidReason { get; init; }
    public Guid? VoucherPublicId { get; init; }
    public string? Voucher { get; init; }
    public bool Posted { get; init; }
    public ServiceInvoiceRelatedDto? Corrects { get; init; }
    public string? CorrectionConceptCode { get; init; }
    public DateOnly? PeriodFrom { get; init; }
    public DateOnly? PeriodTo { get; init; }

    /// <summary>Es el reemplazo de un documento rechazado: se confirma desde Documentos electrónicos.</summary>
    public bool IsReplacement { get; init; }
    public ServiceInvoiceElectronicDto? Electronic { get; init; }
    public IReadOnlyList<ServiceInvoiceRadianEventDto> RadianEvents { get; init; } = [];
    public IReadOnlyList<ServiceInvoiceRelatedDto> Notes { get; init; } = [];
    public IReadOnlyList<ServiceInvoiceLineDto> Lines { get; init; } = [];
    public IReadOnlyList<ServiceInvoiceWithholdingDto> Withholdings { get; init; } = [];
}

/// <summary>El documento electrónico del soporte: su estado y su código único (CUDS). (nuevo)</summary>
public sealed record ServiceInvoiceElectronicDto(Guid PublicId, string Status, string? UniqueCode, string? LastMessage);

/// <summary>
/// Lo que la pantalla necesita saber del proveedor al elegirlo (feature 039, D2): si factura o hay que hacerle documento soporte, si es autorretenedor y
/// el borrador semanal que ya tiene abierto. (nuevo)
/// </summary>
public sealed record ServiceInvoiceSupplierDto(Guid PublicId, bool IsObligatedToInvoice, bool IsSelfWithholder, Guid? OpenWeeklyPublicId, DateOnly? OpenWeeklyFrom)
{
    /// <summary>Los valores fijados para sus líneas (D3); nulo si no se fijaron.</summary>
    public ServiceInvoiceDefaultsDto? Defaults { get; init; }
}

public sealed record ServiceInvoiceDefaultsDto(ServiceInvoiceAccountDto? Account, Guid? CostCenterPublicId, Guid? WithholdingConceptPublicId);

/// <summary>Un evento RADIAN de la factura (D3); código y estado salen como número, igual que en Compras. (nuevo)</summary>
public sealed record ServiceInvoiceRadianEventDto(Domain.Enums.Inventory.SupplierInvoiceEventCode EventCode, Domain.Enums.Inventory.SupplierInvoiceEventStatus Status, DateOnly? Date,
    string? Source, string? Cude, string? RegisteredBy, string? Notes, Guid? ElectronicDocumentPublicId);

public sealed record CorrectionConceptOptionDto(string Code, string Name);

/// <summary>El emisor leído del XML, con lo que hace falta para crear su persona si no existe. (nuevo)</summary>
public sealed record PrefilledSupplierDto(Guid? PublicId, string TaxId, string? CheckDigit, string? Name, bool IsCompany, string? Address, string? CityDaneCode, Guid? CityPublicId,
    string? Phone, string? Email, bool IsSelfWithholder, bool IsLargeContributor, bool IsVatWithholdingAgent, bool IsSimpleTaxRegime, bool ChargesVat);

/// <summary>Lo que se propone al leer el XML o el ZIP: la entrada lista para revisar, el emisor y los avisos. (nuevo)</summary>
public sealed record ServiceInvoicePrefillDto(ServiceInvoiceInput Input, PrefilledSupplierDto Supplier, IReadOnlyList<ServiceInvoiceAccountDto> Accounts,
    IReadOnlyList<string> Warnings, string? AlreadyRegistered, bool HasPdf);

public sealed record SuggestedLineDto(int Index, ServiceInvoiceAccountDto? Account, Guid? CostCenterPublicId, Guid? WithholdingConceptPublicId);

/// <summary>Las retenciones que se proponen y por qué no se propuso alguna. (nuevo)</summary>
public sealed record WithholdingProposalDto(IReadOnlyList<ServiceInvoiceWithholdingDto> Withholdings, IReadOnlyList<string> Notes);

public sealed record WithholdingConceptOptionDto(Guid PublicId, string Code, string Name);

/// <summary>Lo que la pantalla necesita saber antes de empezar. (nuevo)</summary>
public sealed record ServiceInvoiceSetupDto(DateOnly Today, bool AccountingStarted, bool PostsOnConfirm, string VatTreatment, decimal RoundingTolerance,
    IReadOnlyList<string> Missing, IReadOnlyList<WithholdingConceptOptionDto> WithholdingConcepts, Guid? DefaultWithholdingConceptPublicId)
{
    /// <summary>Por qué hoy no se puede emitir el documento soporte; vacío = listo.</summary>
    public IReadOnlyList<string> SupportMissing { get; init; } = [];
    public bool WeeklyByDefault { get; init; }
    public IReadOnlyList<CorrectionConceptOptionDto> CorrectionConcepts { get; init; } = [];
}
