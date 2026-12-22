namespace IngenIA365ERP.Shared.Services.Contabilidad;

// Feature 039 (frente D): el espejo de los contratos de /api/accounting/service-invoices. En la entrada los enums van por número; en las
// respuestas del documento vienen por nombre.

/// <summary><c>ServiceInvoiceKind</c>: qué documento es. (nuevo)</summary>
public static class ClasesDeFacturaDeServicios
{
    public const int Factura = 1;
    public const int NotaCredito = 2;
    public const int DocumentoSoporte = 3;
    public const int NotaDeAjuste = 4;

    public static int Desde(string? nombre) => nombre switch { "CreditNote" => NotaCredito, "SupportDocument" => DocumentoSoporte, "SupportAdjustmentNote" => NotaDeAjuste, _ => Factura };

    public static string Texto(string? nombre) => Texto(Desde(nombre));

    public static string Texto(int clase) => clase switch
    {
        NotaCredito => "Nota crédito",
        DocumentoSoporte => "Documento soporte",
        NotaDeAjuste => "Nota de ajuste",
        _ => "Factura",
    };

    public static bool EsNota(int clase) => clase is NotaCredito or NotaDeAjuste;

    /// <summary>El número lo pone el proveedor; en los demás, la resolución de la cooperativa.</summary>
    public static bool NumeraElProveedor(int clase) => clase is Factura or NotaCredito;

    public static string Estado(string? estado) => estado switch
    {
        "Draft" => "Borrador",
        "Confirmed" => "Confirmada",
        "Voided" => "Anulada",
        "Discarded" => "Descartada",
        _ => estado ?? "",
    };
}

public sealed record FacturaDeServiciosRequest
{
    public int Kind { get; init; } = ClasesDeFacturaDeServicios.Factura;
    public int Source { get; init; } = 1;
    public Guid? SupplierPublicId { get; init; }
    public string? Prefix { get; init; }
    public string? Number { get; init; }
    public string? Cufe { get; init; }
    public DateOnly IssueDate { get; init; }
    public DateOnly PostingDate { get; init; }
    public DateOnly? DueDate { get; init; }
    public bool IsCredit { get; init; }
    public bool SupplierIsSelfWithholder { get; init; }
    public Guid? BranchPublicId { get; init; }
    public string? MunicipalityDaneCode { get; init; }
    public string? Description { get; init; }
    public bool GroupEntryLines { get; init; }
    public decimal HeaderDiscount { get; init; }
    public decimal HeaderCharge { get; init; }
    public decimal Prepaid { get; init; }
    public decimal? Total { get; init; }
    public string? DiscountAccountCode { get; init; }
    public string? ChargeAccountCode { get; init; }
    public string? PrepaidAccountCode { get; init; }
    public Guid? CorrectsPublicId { get; init; }
    public IReadOnlyList<LineaDeServicioRequest> Lines { get; init; } = [];
    public IReadOnlyList<RetencionDeServicioRequest> Withholdings { get; init; } = [];
}

public sealed record LineaDeServicioRequest
{
    public string Description { get; init; } = "";
    public decimal Quantity { get; init; } = 1m;
    public decimal UnitPrice { get; init; }
    public decimal Discount { get; init; }
    public decimal? NetAmount { get; init; }
    public string? AccountCode { get; init; }
    public Guid? CostCenterPublicId { get; init; }
    public Guid? WithholdingConceptPublicId { get; init; }
    public IReadOnlyList<ImpuestoDeServicioRequest> Taxes { get; init; } = [];
}

/// <param name="Rate">Como fracción: 0,19.</param>
/// <param name="Treatment">1 = mayor valor del gasto, 2 = descontable; nulo = lo que diga la configuración.</param>
public sealed record ImpuestoDeServicioRequest(string DianTaxCode, decimal? Rate, decimal? Amount, int? Treatment, string? AccountCode);

/// <param name="Kind">ReteFuente, ReteIva o ReteIca.</param>
public sealed record RetencionDeServicioRequest(string Kind, string? TaxRateCode, string Name, decimal Base, decimal? Rate, decimal Amount, string? AccountCode);

public sealed record FaltaDeFacturaDto(int Line, string? Field, string Code, string Message, bool Blocks);

public sealed record LineaDeAsientoDto(string Role, string AccountCode, string AccountName, string? CostCenterName, decimal Debit, decimal Credit, string Detail, decimal? TaxBase);

public sealed record AsientoDeFacturaDto(decimal Subtotal, decimal TaxTotal, decimal Total, decimal RoundingDifference, decimal WithholdingTotal, decimal AmountDue, decimal TotalDebit,
    decimal TotalCredit, bool PostsOnConfirm, IReadOnlyList<LineaDeAsientoDto> Lines, IReadOnlyList<FaltaDeFacturaDto> Issues, bool CanConfirm);

public sealed record FacturaGuardadaDto(Guid PublicId, AsientoDeFacturaDto Entry);

public sealed record FacturaConfirmadaDto(Guid PublicId, string DisplayNumber, Guid? VoucherPublicId, string? Voucher, bool Posted, IReadOnlyList<string>? Notices);

public sealed record FacturaDeServiciosResumenDto(Guid PublicId, string Kind, string Status, string DisplayNumber, Guid SupplierPublicId, string SupplierTaxId, string SupplierName,
    DateOnly IssueDate, DateOnly? DueDate, bool IsCredit, decimal Total, decimal WithholdingTotal, decimal AmountDue, string? Voucher, bool Posted, string Description);

public sealed record PaginaDeFacturasDeServiciosDto(IReadOnlyList<FacturaDeServiciosResumenDto> Items, int TotalCount, int PageNumber, int PageSize);

public sealed record CuentaDeFacturaDto(string Code, string Name, bool RequiresCostCenter)
{
    /// <summary>Como la entiende el buscador de cuentas.</summary>
    public CuentaBuscadaDto ParaElBuscador() => new(Guid.Empty, Code, Name, "", false, false, RequiresCostCenter, false, false);
}

public sealed record ImpuestoDeFacturaDto(string DianTaxCode, string Name, decimal? Rate, decimal Base, decimal Amount, string Treatment, CuentaDeFacturaDto? Account);

public sealed record LineaDeFacturaDeServiciosDto(int LineNumber, string Description, decimal Quantity, decimal UnitPrice, decimal Discount, decimal NetAmount, CuentaDeFacturaDto? Account,
    Guid? CostCenterPublicId, string? CostCenterName, Guid? WithholdingConceptPublicId, IReadOnlyList<ImpuestoDeFacturaDto> Taxes);

public sealed record RetencionDeFacturaDto(string Kind, string? TaxRateCode, string Name, decimal Base, decimal? Rate, decimal Amount, CuentaDeFacturaDto? Account);

public sealed record FacturaRelacionadaDto(Guid PublicId, string Kind, string DisplayNumber, string Status, decimal Total);

public sealed record FacturaDeServiciosDto
{
    public Guid PublicId { get; init; }
    public string Kind { get; init; } = "Invoice";
    public string Status { get; init; } = "Draft";
    public string Source { get; init; } = "Manual";
    public Guid SupplierPublicId { get; init; }
    public string SupplierTaxId { get; init; } = "";
    public string SupplierName { get; init; } = "";
    public string Prefix { get; init; } = "";
    public string? Number { get; init; }
    public string DisplayNumber { get; init; } = "";
    public string? Cufe { get; init; }
    public DateOnly IssueDate { get; init; }
    public DateOnly PostingDate { get; init; }
    public DateOnly? DueDate { get; init; }
    public bool IsCredit { get; init; }
    public bool SupplierIsSelfWithholder { get; init; }
    public Guid? BranchPublicId { get; init; }
    public string? BranchName { get; init; }
    public string? MunicipalityDaneCode { get; init; }
    public string Description { get; init; } = "";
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
    public decimal? Pending { get; init; }
    public CuentaDeFacturaDto? DiscountAccount { get; init; }
    public CuentaDeFacturaDto? ChargeAccount { get; init; }
    public CuentaDeFacturaDto? PrepaidAccount { get; init; }
    public string RegisteredBy { get; init; } = "";
    public string? ConfirmedBy { get; init; }
    public DateTime? ConfirmedAt { get; init; }
    public string? VoidedBy { get; init; }
    public DateTime? VoidedAt { get; init; }
    public string? VoidReason { get; init; }
    public Guid? VoucherPublicId { get; init; }
    public string? Voucher { get; init; }
    public bool Posted { get; init; }
    public FacturaRelacionadaDto? Corrects { get; init; }
    public IReadOnlyList<FacturaRelacionadaDto> Notes { get; init; } = [];
    public IReadOnlyList<LineaDeFacturaDeServiciosDto> Lines { get; init; } = [];
    public IReadOnlyList<RetencionDeFacturaDto> Withholdings { get; init; } = [];
}

public sealed record EmisorDelXmlDto(Guid? PublicId, string TaxId, string? CheckDigit, string? Name, bool IsCompany, string? Address, string? CityDaneCode, Guid? CityPublicId, string? Phone,
    string? Email, bool IsSelfWithholder, bool IsLargeContributor, bool IsVatWithholdingAgent, bool IsSimpleTaxRegime, bool ChargesVat);

public sealed record FacturaPrellenadaDto(FacturaDeServiciosRequest Input, EmisorDelXmlDto Supplier, IReadOnlyList<CuentaDeFacturaDto> Accounts, IReadOnlyList<string> Warnings,
    string? AlreadyRegistered, bool HasPdf);

public sealed record LineaSugeridaDto(int Index, CuentaDeFacturaDto? Account, Guid? CostCenterPublicId, Guid? WithholdingConceptPublicId);

public sealed record RetencionesPropuestasDto(IReadOnlyList<RetencionDeFacturaDto> Withholdings, IReadOnlyList<string> Notes);

public sealed record ConceptoDeRetencionDto(Guid PublicId, string Code, string Name);

public sealed record PreparacionDeFacturasDto(DateOnly Today, bool AccountingStarted, bool PostsOnConfirm, string VatTreatment, decimal RoundingTolerance, IReadOnlyList<string> Missing,
    IReadOnlyList<ConceptoDeRetencionDto> WithholdingConcepts, Guid? DefaultWithholdingConceptPublicId);

/// <summary>Los filtros de la lista. (nuevo)</summary>
public sealed record FiltroDeFacturasDeServicios(string? Texto, string? Estado, int? Clase, DateOnly? Desde, DateOnly? Hasta, bool SinContabilizar, int Pagina, int Tamano);
