using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Inventory;

namespace IngenIA365ERP.Application.Inventory.Purchasing;

// Los DTO de compras (feature 012, US9; contracts/api.md §14). Sólo PublicId hacia afuera (Principio VI). (nuevos)

/// <summary>Un evento RADIAN de la factura (§14.8). <see cref="Status"/> y <see cref="EventCode"/> salen como número.</summary>
public sealed record RadianEventDto(
    SupplierInvoiceEventCode EventCode,
    SupplierInvoiceEventStatus Status,
    DateOnly? Date,
    string? Source,
    string? Cude,
    UsuarioDto? RegisteredBy,
    DateTime? RegisteredAt,
    string? Notes,
    Guid? ElectronicDocumentPublicId);

/// <summary><c>supplierInvoice</c> del detalle de una factura o nota del proveedor (§14.4).</summary>
public sealed record SupplierInvoiceInfoDto(
    string Prefix,
    string Number,
    string? Cufe,
    DateOnly IssueDate,
    DateOnly? DueDate,
    string PaymentForm,
    bool IsElectronic,
    bool IsDebitNote,
    bool IsReleased);

/// <summary>Por línea de una recepción: lo que falta por facturar y lo devuelto (se calculan de los vínculos, §14.2).</summary>
public sealed record ReceiptLineBalanceDto(Guid LinePublicId, int LineNumber, decimal Received, decimal Invoiced, decimal Returned, decimal PendingToInvoice, decimal Returnable);

/// <summary>
/// El detalle de un documento de compras: el genérico (<see cref="InventoryDocumentDto"/>) más lo propio de la clase —el
/// documento del proveedor y sus eventos RADIAN, o los saldos por línea de una recepción— y, en una factura cruzada contra una
/// orden, su cruce a tres vías (<see cref="Match"/>, api.md §14.9, T797; nulo si no se cruzó).
/// </summary>
public sealed record PurchaseDocumentDto(
    InventoryDocumentDto Document,
    SupplierInvoiceInfoDto? SupplierInvoice,
    IReadOnlyList<RadianEventDto> RadianEvents,
    IReadOnlyList<ReceiptLineBalanceDto> LineBalances,
    string? OperationMunicipalityDaneCode,
    IReadOnlyList<AjusteDeCostoDeAnulacionDto>? CostAdjustments = null,
    PurchasePlanInfoDto? Plan = null,
    IReadOnlyList<PurchasePendingLineDto>? PendingLines = null,
    IReadOnlyList<Consultas.PurchaseMatchLineDto>? Match = null);

/// <summary>
/// Lo propio de una solicitud o una orden en su detalle (I5, T787, T792; api.md §14.9): para cuándo se necesita (<c>neededBy</c>) o la
/// entrega esperada (<c>expectedDate</c>), las condiciones de pago de la orden (sus notas) y el cierre de su saldo. (nuevo)
/// </summary>
public sealed record PurchasePlanInfoDto(
    DateOnly? NeededBy,
    DateOnly? ExpectedDate,
    string? PaymentTerms,
    DateTime? BalanceClosedAt,
    UsuarioDto? BalanceClosedBy,
    string? BalanceClosedReason);

/// <summary>
/// Por línea de una solicitud (<see cref="PendingToOrder"/>) o de una orden (<see cref="PendingToReceive"/>), en unidad base: lo pedido,
/// lo que ya consumieron sus vínculos vigentes y lo que queda. Se calculan, nunca se guardan (T788). (nuevo)
/// </summary>
public sealed record PurchasePendingLineDto(Guid LinePublicId, int LineNumber, decimal Quantity, decimal Consumed, decimal? PendingToOrder, decimal? PendingToReceive);

/// <summary>Una fila de la lista de facturas del proveedor (§14.4): el resumen genérico más el documento y los eventos.</summary>
public sealed record SupplierInvoiceSummaryDto(
    DocumentSummaryDto Document,
    SupplierInvoiceInfoDto? Supplier,
    SupplierInvoiceEventStatus? Receipt030,
    SupplierInvoiceEventStatus? GoodsReceived032);

/// <summary>Una fila de la lista de recepciones (§14.2): el resumen genérico más lo que falta facturar y lo devuelto.</summary>
public sealed record PurchaseReceiptSummaryDto(DocumentSummaryDto Document, decimal PendingToInvoice, decimal Returned);

/// <summary>Un documento que creó la compra directa. (nuevo)</summary>
public sealed record DocumentoCreadoDto(Guid PublicId, string? DisplayNumber, DocumentStatus Status);

/// <summary>La factura que creó la compra directa, con el número del proveedor. (nuevo)</summary>
public sealed record FacturaCreadaDto(Guid PublicId, string? DisplayNumber, DocumentStatus Status, string SupplierNumber);

/// <summary><c>DirectPurchaseResultDto</c> (§14.3): <see cref="Status"/> es <c>Confirmed</c> o <c>PendingApproval</c>.</summary>
public sealed record DirectPurchaseResultDto(
    DocumentStatus Status,
    DocumentoCreadoDto Receipt,
    FacturaCreadaDto SupplierInvoice,
    AprobacionPedidaDto? Approval,
    DocumentTotalsDto Totals,
    IReadOnlyList<DocumentTaxLineDto> TaxLines,
    IReadOnlyList<RadianEventDto> RadianEvents,
    IReadOnlyList<MensajeEmitidoDto>? Messages,
    IReadOnlyList<AvisoDto> Warnings);

/// <summary>La factura de la compra directa: su tipo y el documento del proveedor (§14.3).</summary>
public sealed record DirectPurchaseInvoiceRequest(Guid DocumentTypePublicId, SupplierDocumentRequest? Supplier);

/// <summary>
/// 2026-11-14 (compra directa desde el XML): lo que la pantalla leyó del XML del proveedor, para controlar contra lo que calcula el ERP. El
/// XML no se guarda (E10) y nunca es la fuente de los impuestos: <see cref="TaxInclusive"/> (lo que dan las líneas con sus impuestos),
/// <see cref="TaxTotal"/> (los impuestos de las líneas), el descuento y los cargos de la cabecera (no se reparten a las líneas), la nota
/// aclaratoria de quien compra y, por línea, lo que hace falta para recordar la equivalencia y avisar al supervisor. (nuevo)
/// </summary>
public sealed record DirectPurchaseXmlRequest(
    decimal TaxInclusive,
    decimal TaxTotal,
    decimal HeaderDiscount,
    decimal HeaderCharges,
    string? ClarificationNote,
    IReadOnlyList<DirectPurchaseXmlLineRequest>? Lines);

/// <summary>
/// Una línea del XML con el producto que quedó: el código del proveedor, la unidad del XML, si se recuerda la equivalencia y si el producto no
/// tiene la unidad en que factura el proveedor (<see cref="UnitNotInProduct"/>: pide la nota aclaratoria y avisa al supervisor). (nuevo)
/// <see cref="Description"/> (2026-12-11): la descripción del XML; sin código del proveedor, la equivalencia se recuerda por ella.
/// </summary>
public sealed record DirectPurchaseXmlLineRequest(
    Guid ProductPublicId,
    Guid UnitPublicId,
    string? SupplierItemCode,
    string? XmlUnitCode,
    bool Remember,
    bool UnitNotInProduct,
    string? Description = null);

/// <summary>El cuerpo de registrar un evento RADIAN hecho por fuera (§14.8); <see cref="Correct"/> corrige uno ya registrado. (nuevo)</summary>
public sealed record RegistrarEventoRadianRequest(SupplierInvoiceEventCode EventCode, DateOnly Date, string Source, string? Cude = null, string? Notes = null, bool Correct = false);

/// <summary>
/// Lo que el XML de la factura del proveedor deja prellenar (§14.4, <c>POST /prefill</c>). (nuevo) <see cref="Warnings"/> (2026-11-13): lo
/// que la persona debe revisar antes de guardar (un descuento o un cargo a nivel de la factura, o un valor a pagar distinto del de las líneas).
/// </summary>
public sealed record SupplierInvoicePrefillDto(
    PrefillSupplierDto Supplier,
    string? Prefix,
    string Number,
    string? Cufe,
    DateOnly IssueDate,
    DateOnly? DueDate,
    string PaymentForm,
    IReadOnlyList<PrefillLineDto> Lines,
    PrefillTotalsDto Totals,
    IReadOnlyList<string>? Warnings = null)
{
    /// <summary>2026-11-14: si la factura ya está registrada (mismo proveedor y número, o mismo CUFE), el porqué; nulo si no.</summary>
    public string? AlreadyRegistered { get; init; }
}

/// <summary>El proveedor del XML y, si ya existe, su persona.</summary>
public sealed record PrefillSupplierDto(string DocumentNumber, string Name, Guid? PersonPublicId);

/// <summary>Una línea del XML con el producto sugerido (por código de barras o código del proveedor).</summary>
public sealed record PrefillLineDto(
    string? SupplierItemCode,
    string Description,
    decimal Quantity,
    string? UnitCode,
    decimal UnitPrice,
    decimal Discount,
    IReadOnlyList<PrefillTaxDto> Taxes,
    Guid? SuggestedProductPublicId)
{
    /// <summary>2026-11-14: el código de barras que trae la línea.</summary>
    public string? Barcode { get; init; }

    /// <summary>2026-11-14: la unidad (de medida) en que viene la línea para el producto sugerido.</summary>
    public Guid? SuggestedUnitPublicId { get; init; }

    /// <summary>2026-11-14: la clase del producto sugerido (un servicio no va a la recepción).</summary>
    public ProductKind? SuggestedProductKind { get; init; }

    /// <summary>2026-11-14: cómo se encontró (<c>FormasDeEmparejar</c>); <c>Referencia</c> y <c>CodigoInterno</c> se confirman en pantalla.</summary>
    public string? MatchedBy { get; init; }

    /// <summary>2026-11-14: falso si el producto sugerido no tiene la unidad en que factura el proveedor.</summary>
    public bool UnitMatched { get; init; } = true;
}

/// <summary>Un impuesto de una línea del XML.</summary>
public sealed record PrefillTaxDto(string Code, decimal? Rate, decimal Amount);

/// <summary>
/// Los totales del XML. 2026-11-13: <see cref="HeaderDiscount"/> y <see cref="HeaderCharges"/> son los descuentos y cargos de la cabecera
/// (no se reparten a las líneas); <see cref="FromLines"/>, lo que dan las líneas como las calcula el ERP (cantidad × precio − descuento +
/// impuestos); <see cref="Difference"/>, el valor a pagar del XML menos ese.
/// </summary>
public sealed record PrefillTotalsDto(decimal LineExtension, decimal TaxExclusive, decimal TaxInclusive, decimal Payable,
    decimal HeaderDiscount = 0m, decimal HeaderCharges = 0m, decimal FromLines = 0m, decimal Difference = 0m);
