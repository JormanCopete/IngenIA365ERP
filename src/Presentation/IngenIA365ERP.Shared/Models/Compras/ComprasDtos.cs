using IngenIA365ERP.Shared.Services.Inventario;

namespace IngenIA365ERP.Shared.Models.Compras;

// Los DTO espejo de compras (feature 012, US9, T352; contracts/api.md §14). Los enums llegan como número (EnumPorNombreONumero)
// y se mandan por nombre o número; sólo PublicId (Principio VI). (nuevos)

/// <summary>Las clases de compras (<c>DocumentClass</c>): las de I1 y, desde I5, solicitud, orden y costos adicionales.</summary>
public static class ClasesDeCompra
{
    public const int Solicitud = 1;
    public const int Orden = 2;
    public const int CostosAdicionales = 8;
    public const int Recepcion = 3;
    public const int Factura = 4;
    public const int Nota = 5;
    public const int DocumentoSoporte = 6;
    public const int NotaDeAjusteDeSoporte = 7;
    public const int Devolucion = 9;
    public const int Anulacion = 34;
}

/// <summary>Los eventos RADIAN (<c>SupplierInvoiceEventCode</c>) y sus estados (<c>SupplierInvoiceEventStatus</c>).</summary>
public static class EventosRadian
{
    public const int Acuse030 = 30;
    public const int ReciboDelBien032 = 32;

    public static string Evento(int codigo) => codigo == Acuse030 ? "Acuse de recibo (030)" : codigo == ReciboDelBien032 ? "Recibo del bien (032)" : codigo.ToString();

    public static string Estado(int? estado) => estado switch
    {
        0 => "Pendiente",
        1 => "Registrado por fuera",
        2 => "Emitido",
        3 => "Rechazado",
        4 => "No aplica",
        _ => "",
    };
}

/// <summary>El documento del proveedor en una factura o nota (<c>supplier</c>, §14.4–§14.5).</summary>
public sealed record DocumentoDelProveedorRequest(string? Prefix, string Number, string? Cufe, DateOnly IssueDate, DateOnly? DueDate, string? PaymentForm, bool IsElectronic);

/// <summary>
/// Una línea del borrador de compras (<c>SaveInventoryDraftLine</c> con los campos de compras).
/// <para>2026-11-13: el descuento va en <c>DiscountPercent</c> —<b>fracción</b>, de 0 a 1 (0,05 = 5 %)— <b>o</b> en <c>DiscountAmount</c>
/// (pesos), nunca los dos (<c>Inventory.Discount.PercentAndAmount</c>).</para>
/// </summary>
public sealed record LineaDeCompraRequest(
    Guid? LinePublicId,
    Guid ProductPublicId,
    Guid UnitPublicId,
    decimal Quantity,
    decimal? UnitPrice = null,
    decimal? DiscountPercent = null,
    decimal? DiscountAmount = null,
    Guid? LocationPublicId = null,
    string? Notes = null,
    Guid? ReceiptLinePublicId = null,
    Guid? InvoiceLinePublicId = null,
    decimal? Amount = null,
    bool? AffectsCost = null,
    Guid? OrderLinePublicId = null,
    Guid? RequestLinePublicId = null,
    string? LotCode = null,
    string? SerialNumber = null,
    DateOnly? ExpiryDate = null,
    Guid? PriorInvoiceLinePublicId = null);

/// <summary>El borrador de un documento de compras (§14.2, §14.4–§14.6): el del ciclo común más lo propio de compras.</summary>
public sealed record BorradorDeCompraRequest(
    Guid DocumentTypePublicId,
    DateOnly? OperationDate,
    Guid? WarehousePublicId,
    Guid? SupplierPersonPublicId,
    string? ExternalReference,
    string? Reason,
    string? Notes,
    byte[]? RowVersion,
    IReadOnlyList<LineaDeCompraRequest> Lines,
    string? OperationMunicipalityDaneCode = null,
    DocumentoDelProveedorRequest? Supplier = null,
    Guid? SupplierInvoicePublicId = null,
    string? NoteKind = null,
    Guid? CostCenterPublicId = null,
    string? CorrectionConceptCode = null,
    DateOnly? NeededBy = null,
    Guid? RequestedByPersonPublicId = null,
    DateOnly? ExpectedDate = null,
    string? PaymentTerms = null,
    IReadOnlyList<Guid>? ReceiptPublicIds = null,
    decimal? Amount = null,
    string? Method = null,
    IReadOnlyList<RepartoManualRequest>? ManualAllocations = null);

/// <summary>La factura de la compra directa: su tipo y el documento del proveedor (§14.3).</summary>
public sealed record FacturaDeCompraDirectaRequest(Guid DocumentTypePublicId, DocumentoDelProveedorRequest Supplier);

/// <summary>El cuerpo de <c>POST /purchases/direct</c> (§14.3).</summary>
/// <summary>2026-11-13: <paramref name="AcknowledgeWithoutVat"/>, quien compra aceptó que va sin IVA (el proveedor no es responsable de IVA).</summary>
/// <summary>2026-11-14: <paramref name="Xml"/>, lo leído del XML del proveedor para controlar; <paramref name="ServiceLines"/>, los servicios que van sólo a la factura.</summary>
public sealed record CompraDirectaRequest(BorradorDeCompraRequest Receipt, FacturaDeCompraDirectaRequest Invoice, bool? AcknowledgeWithoutVat = null,
    XmlDeCompraRequest? Xml = null, IReadOnlyList<LineaDeCompraRequest>? ServiceLines = null);

/// <summary>
/// 2026-11-14: lo que la compra directa leyó del XML del proveedor, para que el servidor lo compare con lo que calcula (el XML es control, no
/// fuente): lo que dan las líneas con sus impuestos, los impuestos, el descuento y los cargos de la cabecera, la nota aclaratoria y las líneas.
/// </summary>
public sealed record XmlDeCompraRequest(decimal TaxInclusive, decimal TaxTotal, decimal HeaderDiscount, decimal HeaderCharges, string? ClarificationNote,
    IReadOnlyList<LineaXmlDeCompraRequest>? Lines);

/// <summary>
/// 2026-11-14: una línea del XML con su producto: para recordar la equivalencia y avisar al supervisor si el producto no tiene la unidad.
/// 2026-12-11: <see cref="Description"/>, la descripción del XML; sin código del proveedor, la equivalencia se recuerda por ella.
/// </summary>
public sealed record LineaXmlDeCompraRequest(Guid ProductPublicId, Guid UnitPublicId, string? SupplierItemCode, string? XmlUnitCode, bool Remember, bool UnitNotInProduct,
    string? Description = null);

/// <summary>
/// 2026-12-11 (decisión del dueño): «Recibir y confirmar» de la factura del proveedor: el borrador de la factura como se guardaría (nuevo o
/// <see cref="InvoicePublicId"/>), la bodega y el tipo con que se recibe la mercancía que no tiene recepción, la aceptación del proveedor sin IVA
/// y lo leído del XML.
/// </summary>
public sealed record RecibirYConfirmarFacturaRequest(Guid? InvoicePublicId, BorradorDeCompraRequest Invoice, Guid ReceiptTypePublicId, Guid WarehousePublicId,
    bool? AcknowledgeWithoutVat = null, XmlDeCompraRequest? Xml = null);

/// <summary>Un evento RADIAN de la factura (§14.8).</summary>
public sealed record EventoRadianDto(int EventCode, int Status, DateOnly? Date, string? Source, string? Cude, UsuarioDeInventarioDto? RegisteredBy,
    DateTime? RegisteredAt, string? Notes, Guid? ElectronicDocumentPublicId);

/// <summary>Registrar (o, con <see cref="Correct"/>, corregir) un evento emitido por fuera (§14.8).</summary>
public sealed record RegistrarEventoRadianRequest(int EventCode, DateOnly Date, string Source, string? Cude, string? Notes, bool Correct = false);

/// <summary>El documento del proveedor de una factura o nota (<c>supplierInvoice</c> del detalle).</summary>
public sealed record InfoDelProveedorDto(string Prefix, string Number, string? Cufe, DateOnly IssueDate, DateOnly? DueDate, string PaymentForm,
    bool IsElectronic, bool IsDebitNote, bool IsReleased);

/// <summary>Por línea de una recepción: recibido, facturado, devuelto, por facturar y devolvible.</summary>
public sealed record SaldoDeLineaDeRecepcionDto(Guid LinePublicId, int LineNumber, decimal Received, decimal Invoiced, decimal Returned,
    decimal PendingToInvoice, decimal Returnable);

/// <summary>El detalle de un documento de compras (§14.2, §14.4).</summary>
public sealed record DocumentoDeCompraDto(
    DocumentoDeInventarioDto Document,
    InfoDelProveedorDto? SupplierInvoice,
    IReadOnlyList<EventoRadianDto> RadianEvents,
    IReadOnlyList<SaldoDeLineaDeRecepcionDto> LineBalances,
    string? OperationMunicipalityDaneCode,
    IReadOnlyList<AjusteDeCostoDeAnulacionDto>? CostAdjustments = null,
    PlanDeCompraDto? Plan = null,
    IReadOnlyList<PendienteDeLineaDeCompraDto>? PendingLines = null,
    IReadOnlyList<LineaDelCruceDto>? Match = null);

/// <summary>Una fila de la lista de recepciones: con lo que falta facturar y lo devuelto.</summary>
public sealed record ResumenDeRecepcionDto(ResumenDeDocumentoDto Document, decimal PendingToInvoice, decimal Returned);

/// <summary>Una fila de la lista de facturas o notas del proveedor, con su documento y el estado de los eventos.</summary>
public sealed record ResumenDeFacturaDeProveedorDto(ResumenDeDocumentoDto Document, InfoDelProveedorDto? Supplier, int? Receipt030, int? GoodsReceived032);

/// <summary>Un documento que creó la compra directa.</summary>
public sealed record DocumentoCreadoDto(Guid PublicId, string? DisplayNumber, int Status);

/// <summary>La factura que creó la compra directa, con el número del proveedor.</summary>
public sealed record FacturaCreadaDto(Guid PublicId, string? DisplayNumber, int Status, string SupplierNumber);

/// <summary><c>DirectPurchaseResultDto</c> (§14.3): <see cref="Status"/> 2 confirmada o 1 en aprobación.</summary>
public sealed record ResultadoDeCompraDirectaDto(
    int Status,
    DocumentoCreadoDto Receipt,
    FacturaCreadaDto SupplierInvoice,
    AprobacionPedidaDeInventarioDto? Approval,
    TotalesDeDocumentoDto Totals,
    IReadOnlyList<RenglonDeImpuestoDto> TaxLines,
    IReadOnlyList<EventoRadianDto> RadianEvents,
    IReadOnlyList<AvisoDeInventarioDto> Warnings);

/// <summary>Lo que el XML de la factura deja prellenar (§14.4, <c>POST /prefill</c>).</summary>
public sealed record PrellenadoDeFacturaDto(
    ProveedorDelXmlDto Supplier,
    string? Prefix,
    string Number,
    string? Cufe,
    DateOnly IssueDate,
    DateOnly? DueDate,
    string PaymentForm,
    IReadOnlyList<LineaDelXmlDto> Lines,
    TotalesDelXmlDto Totals,
    IReadOnlyList<string>? Warnings = null)
{
    /// <summary>2026-11-14: si la factura ya está registrada (mismo proveedor y número, o mismo CUFE), el porqué.</summary>
    public string? AlreadyRegistered { get; init; }
}

public sealed record ProveedorDelXmlDto(string DocumentNumber, string Name, Guid? PersonPublicId);

public sealed record LineaDelXmlDto(string? SupplierItemCode, string Description, decimal Quantity, string? UnitCode, decimal UnitPrice, decimal Discount,
    IReadOnlyList<ImpuestoDelXmlDto> Taxes, Guid? SuggestedProductPublicId)
{
    /// <summary>2026-11-14: el código de barras de la línea.</summary>
    public string? Barcode { get; init; }

    /// <summary>2026-11-14: la unidad (de medida) en que viene la línea para el producto sugerido.</summary>
    public Guid? SuggestedUnitPublicId { get; init; }

    /// <summary>2026-11-14: la clase del producto sugerido (2 = servicio).</summary>
    public int? SuggestedProductKind { get; init; }

    /// <summary>2026-11-14: cómo se encontró: Equivalencia, CodigoDeBarras, Referencia o CodigoInterno (estos dos se confirman).</summary>
    public string? MatchedBy { get; init; }

    /// <summary>2026-11-14: falso si el producto sugerido no tiene la unidad en que factura el proveedor.</summary>
    public bool UnitMatched { get; init; } = true;
}

public sealed record ImpuestoDelXmlDto(string Code, decimal? Rate, decimal Amount);

/// <summary>
/// Los totales del XML. 2026-11-13: los descuentos y cargos de la cabecera, lo que dan las líneas (cantidad × precio − descuento + impuestos)
/// y la diferencia del valor a pagar con eso.
/// </summary>
public sealed record TotalesDelXmlDto(decimal LineExtension, decimal TaxExclusive, decimal TaxInclusive, decimal Payable,
    decimal HeaderDiscount = 0m, decimal HeaderCharges = 0m, decimal FromLines = 0m, decimal Difference = 0m);

/// <summary>Los filtros de las listas de compras (§14.2, §14.4).</summary>
public sealed class FiltroDeCompras
{
    public Guid? SupplierPersonPublicId { get; set; }
    public int? Status { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public Guid? WarehousePublicId { get; set; }
    public string? PaymentForm { get; set; }
    public bool? RadianPending { get; set; }
    public string? Number { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

/// <summary>Un borrador de documento soporte creado por la generación semanal (I4, §14.7): el proveedor y las recepciones que agrupa.</summary>
public sealed record DocumentoSoporteSemanalDto(Guid SupportDocumentPublicId, Guid SupplierPersonPublicId, IReadOnlyList<Guid> ReceiptPublicIds);

/// <summary>El cuerpo de <c>POST /support-documents/weekly</c>: hasta qué día (nulo = hoy).</summary>
public sealed record GenerarSemanalRequest(DateOnly? UpTo);

// ------------------------------------------------------------- la nota que pide una devolución (revisión comercial del 2026-11-12) --

/// <summary>Una línea propuesta para la nota: la de la factura (o del soporte), la cantidad en su unidad, el precio neto y el valor. (nuevo)</summary>
public sealed record LineaDeNotaPorDevolucionDto(Guid InvoiceLinePublicId, int InvoiceLineNumber, string ProductCode, string ProductName, decimal Quantity,
    decimal UnitNetPrice, decimal Amount);

/// <summary>Una nota que ya lleva la referencia de la devolución. <c>Class</c> y <c>Status</c> como números. (nuevo)</summary>
public sealed record NotaDeLaDevolucionDto(Guid PublicId, int Class, string? DisplayNumber, int Status);

/// <summary>Lo que pide una factura (clase 4) o un documento soporte (clase 6) que cubrió lo devuelto. (nuevo)</summary>
public sealed record NotaPorFacturaDto(Guid InvoicePublicId, int Class, string? DisplayNumber, string? SupplierDocument,
    IReadOnlyList<LineaDeNotaPorDevolucionDto> Lines, decimal Amount, IReadOnlyList<NotaDeLaDevolucionDto> Notes, bool Covered)
{
    /// <summary>Feature 039: es una factura anterior al ERP; <see cref="InvoicePublicId"/> y las líneas son las de ella.</summary>
    public bool IsPriorInvoice { get; init; }

    /// <summary>Feature 039: el IVA, la retención y el total que el proveedor debe acreditar; nulos en una factura del ERP.</summary>
    public decimal? TaxAmount { get; init; }
    public decimal? WithholdingAmount { get; init; }
    public decimal? AmountDue { get; init; }
}

/// <summary>
/// <c>GET /purchases/returns/{id}/credit-proposal</c>: si la devolución pide la nota crédito del proveedor o la nota de ajuste del documento soporte, la
/// referencia que lleva la nota y lo que pide cada factura. (nuevo)
/// </summary>
public sealed record NotaPorDevolucionDto(Guid ReturnPublicId, string? ReturnNumber, string Reference, bool SupplierCreditNoteRequired,
    bool SupportDocumentAdjustmentNoteRequired, IReadOnlyList<NotaPorFacturaDto> Invoices);

/// <summary>2026-12-10: el cuerpo de <c>POST /purchases/calculate</c>: el borrador como se guardaría y, si ya existe, cuál.</summary>
public sealed record CalculoDeCompraRequest(Guid? DocumentPublicId, BorradorDeCompraRequest Draft);

/// <summary>2026-12-10: lo que daría guardar la compra: los totales, los impuestos y retenciones y lo que hoy impediría confirmarla.</summary>
public sealed record CalculoDeCompraDto(TotalesDeDocumentoDto Totals, IReadOnlyList<RenglonDeImpuestoDto> TaxLines, IReadOnlyList<AvisoDeInventarioDto> Warnings);

/// <summary>2026-12-10: confirmar una recepción o una factura del proveedor, con lo mismo que pide la compra directa.</summary>
public sealed record ConfirmacionDeCompraRequest(byte[]? RowVersion, bool? AcknowledgeWithoutVat, XmlDeCompraRequest? Xml);
