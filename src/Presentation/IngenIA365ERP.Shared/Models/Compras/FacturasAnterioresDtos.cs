using IngenIA365ERP.Shared.Services.Inventario;

namespace IngenIA365ERP.Shared.Models.Compras;

// Feature 039: la factura anterior del proveedor (la que se registró en el sistema anterior), su devolución y su nota crédito.

/// <summary>Una línea de la factura anterior con lo devuelto, lo acreditado y lo que todavía se puede devolver, en la unidad de la factura. (nuevo)</summary>
public sealed record LineaDeFacturaAnteriorDto(Guid PublicId, int LineNumber, ReferenciaDeInventarioDto Product, UnidadDeLineaDto Unit, decimal Quantity,
    decimal UnitPrice, decimal GrossAmount, decimal DiscountAmount, decimal NetAmount, Guid? VatTaxRatePublicId, decimal? VatRate, decimal VatAmount,
    bool VatAddedToCost, Guid? WithholdingTaxRatePublicId, decimal? WithholdingRate, decimal WithholdingAmount, decimal Returned, decimal Credited, decimal Returnable);

/// <summary>La factura anterior; <see cref="Editable"/> mientras no tenga devoluciones ni notas vigentes. (nuevo)</summary>
public sealed record FacturaAnteriorDto(Guid PublicId, ContraparteDeInventarioDto Supplier, string Prefix, string Number, string DisplayNumber, DateOnly IssueDate,
    string? Cufe, string CrossDocumentNumber, string? Notes, decimal Subtotal, decimal DiscountTotal, decimal TaxTotal, decimal WithholdingTotal, decimal Total,
    decimal AmountDue, bool Editable, byte[]? RowVersion, IReadOnlyList<LineaDeFacturaAnteriorDto> Lines);

public sealed record ResumenDeFacturaAnteriorDto(Guid PublicId, ContraparteDeInventarioDto Supplier, string DisplayNumber, DateOnly IssueDate, decimal Total,
    decimal AmountDue, int LineCount, bool HasReturns);

public sealed record LineaDeFacturaAnteriorRequest(Guid? LinePublicId, Guid ProductPublicId, Guid UnitPublicId, decimal Quantity, decimal UnitPrice,
    decimal? DiscountPercent = null, decimal? DiscountAmount = null, Guid? VatTaxRatePublicId = null, bool VatAddedToCost = false,
    Guid? WithholdingTaxRatePublicId = null);

public sealed record FacturaAnteriorRequest(Guid SupplierPersonPublicId, string? Prefix, string Number, DateOnly IssueDate, string? Cufe,
    string? CrossDocumentNumber, string? Notes, IReadOnlyList<LineaDeFacturaAnteriorRequest> Lines, byte[]? RowVersion = null);

/// <summary>Una tarifa del catálogo tributario; <see cref="Rate"/> como fracción. (nuevo)</summary>
public sealed record TarifaDeFacturaAnteriorDto(Guid PublicId, string Code, string Name, decimal Rate);

public sealed record TarifasDeFacturaAnteriorDto(IReadOnlyList<TarifaDeFacturaAnteriorDto> VatRates, IReadOnlyList<TarifaDeFacturaAnteriorDto> WithholdingRates,
    bool VatAddedToCostByDefault);

/// <summary>Cómo va la nota de una devolución: «None», «Pending» o «Covered». (nuevo)</summary>
public sealed record EstadoDeLaNotaDeDevolucionDto(Guid ReturnPublicId, string Status)
{
    public const string Pendiente = "Pending";
    public const string Registrada = "Covered";
}

/// <summary>Lo que se lee del XML de la nota crédito del proveedor: su número, su CUDE y la factura que corrige, si se reconoce. (nuevo)</summary>
public sealed record PrellenadoDeNotaDto(ProveedorDelXmlDto Supplier, string? Prefix, string Number, string? Cude, DateOnly IssueDate, string? CorrectedInvoiceNumber,
    Guid? InvoicePublicId, Guid? PriorInvoicePublicId, IReadOnlyList<LineaDelXmlDto> Lines, TotalesDelXmlDto Totals, IReadOnlyList<string> Warnings,
    string? AlreadyRegistered);
