using System.Text.Json;
using IngenIA365ERP.Shared.Services.Inventario;

namespace IngenIA365ERP.Shared.Services.Ventas;

// Espejos de las ventas de oficina (feature 012, I3, T633; contracts/api.md §18.1–§18.3): la consulta de documentos de venta, su
// detalle, los borradores de factura y de nota. (nuevos)

public sealed record PagoResumidoDto(string MeansCode, int MeansClass, decimal Amount, string? MeansName = null);

public sealed record ResumenDeVentaDto(
    Guid DocumentPublicId,
    int Class,
    string DocumentTypeCode,
    string Prefix,
    long? Number,
    int Status,
    DateOnly OperationDate,
    string? PointOfSaleCode,
    string? CashRegisterCode,
    string CounterpartyName,
    string? SalespersonName,
    decimal Total,
    decimal AmountDue,
    IReadOnlyList<PagoResumidoDto> Payments,
    int? PostingMode,
    string? ElectronicStatus,
    bool PendingDelivery,
    bool PendingValidation,
    Guid? CounterpartyPersonPublicId = null,
    DateOnly? ValidUntil = null,
    int UseCount = 0,
    string? InvoicingState = null,
    string? CreatedByName = null,
    string? AnnulledByNote = null,
    bool DianPrintable = false,
    DateTime? ConfirmedAt = null)
{
    public string Numero => Number is { } n ? $"{Prefix}{n}" : "(borrador)";
}

/// <summary>2026-11-12: un documento que nació de una cotización (la venta o el pedido en que se cargó), con su estado.</summary>
public sealed record UsoDeDocumentoDto(Guid DocumentPublicId, int Class, string? DisplayNumber, int Status, DateOnly OperationDate);

/// <summary>
/// 2026-11-12: lo que respondió «Cargar cotización» (<c>POST /sales/quotes/{id}/to-invoice</c> o <c>/to-pos</c>): el borrador de la venta (nuevo
/// o el mismo), su clase, la cotización, si estaba vencida a la fecha de la venta y por eso se repreció a los precios del día, cuántas líneas
/// se agregaron, si el cliente de la venta cambió al de la cotización y los avisos para la persona.
/// </summary>
public sealed record CotizacionCargadaDto(
    Guid DraftPublicId,
    int DraftClass,
    Guid QuotePublicId,
    string? QuoteNumber,
    DateOnly? ValidUntil,
    bool Expired,
    bool Repriced,
    int LinesAdded,
    bool CustomerChanged,
    IReadOnlyList<string> Warnings);

/// <summary>El cuerpo de «Cargar cotización»: el borrador al que se agregan las líneas o, sin él, el tipo y la bodega (factura) o la sesión (POS).</summary>
public sealed record CargarCotizacionRequest(Guid? DraftPublicId, Guid? DocumentTypePublicId = null, Guid? WarehousePublicId = null, Guid? CashSessionPublicId = null);

/// <summary>El cuerpo de «Enviar al cliente»: otro correo; sin él, el del cliente.</summary>
public sealed record EnviarCotizacionRequest(string? Email);

/// <summary>Un concepto de corrección de la DIAN (catálogo embebido): código, nombre y si anula.</summary>
public sealed record ConceptoDeCorreccionDto(string Code, string Name, bool IsVoiding);

public sealed record CompradorDto(Guid PersonPublicId, bool IsFinalConsumer, string Name, string? IdType, string? IdNumber, string? Address, string? Email);

public sealed record AprobacionDeVentaDto(Guid ApprovalRequestPublicId, string Status);

/// <summary>Un descuento de la línea. I6 (T900): con <c>source = Promotion</c>, la promoción que lo dio (FR-055).</summary>
public sealed record DescuentoDeLineaDeVentaDto(int Source, decimal? Percent, decimal Amount, bool FromDocumentDiscount, bool IsPriceOverride, AprobacionDeVentaDto? Approval,
    Guid? PromotionPublicId = null, string? PromotionName = null)
{
    public bool EsPromocion => Source == TextosDeVentas.DescuentoDePromocion;
}

public sealed record ImpuestoDeVentaDto(string TaxRateCode, int Kind, decimal? Rate, decimal? AmountPerUnit, decimal Base, decimal Amount, int Treatment);

public sealed record LineaDeVentaDto(
    Guid LinePublicId,
    int LineNumber,
    ReferenciaDeInventarioDto Product,
    UnidadDeLineaDto Unit,
    decimal Factor,
    decimal Quantity,
    decimal QuantityBase,
    decimal RoundingQuantity,
    decimal ListPrice,
    decimal UnitPrice,
    bool IncludesTaxes,
    ReferenciaDeInventarioDto? PriceList,
    IReadOnlyList<DescuentoDeLineaDeVentaDto> Discounts,
    IReadOnlyList<ImpuestoDeVentaDto> Taxes,
    decimal Subtotal,
    decimal Total,
    bool BelowCost,
    Guid? OriginLinePublicId = null,
    decimal? Pending = null,
    bool PriceEnteredAtSale = false,
    string? ItemReference = null,
    bool MovesStock = false);

public sealed record TotalesDeVentaDto(decimal Subtotal, decimal DiscountTotal, decimal TaxTotal, decimal WithholdingTotal, decimal Total, decimal AmountDue);

/// <summary>2026-12-04: los totales de un borrador sin guardarlo (<c>POST …/quotes/calculate</c>) y lo de cada línea, por su posición (1, 2, …).</summary>
public sealed record CalculoDeVentaDto(TotalesDeVentaDto Totals, IReadOnlyList<CalculoDeLineaDeVentaDto> Lines);

public sealed record CalculoDeLineaDeVentaDto(int LineNumber, decimal ListPrice, decimal UnitPrice, decimal Subtotal, decimal Total,
    IReadOnlyList<CalculoDePromocionDto> Promotions);

public sealed record CalculoDePromocionDto(string? Name, decimal Amount);

public sealed record PagoDelDocumentoDto(
    Guid DocumentPaymentPublicId,
    int LineNumber,
    int Direction,
    decimal Amount,
    decimal? Tendered,
    decimal Change,
    string MeansCode,
    int MeansClass,
    string? NetworkCode,
    string? AcquirerCode,
    Guid? BankPublicId,
    string? Reference,
    string? AuthorizationCode,
    string? Last4,
    string? BatchNumber,
    Guid? CashSessionPublicId,
    bool PendingValidation,
    int? CreditOrigin,
    int? VoucherRedemptionStatus,
    Guid? OwnBankAccountPublicId = null,
    string? OwnBankAccountLabel = null,
    ChequeDelPagoDto? Check = null,
    string? MeansName = null);

/// <summary>Feature 022 (T044; FR-048): los datos del cheque guardados en el pago.</summary>
public sealed record ChequeDelPagoDto(Guid? BankPublicId, string? BankName, string? Number, string? AccountNumber, DateOnly? IssueDate, bool SamePlace,
    string? DrawerName);

public sealed record MensajeDeVentaDto(Guid MessagePublicId, string Type, string Destination, string DeliveryStatus, long? BatchNumber);

public sealed record VinculosDeVentaDto(
    DocumentoReferidoDeInventarioDto? Origin,
    DocumentoReferidoDeInventarioDto? Voids,
    DocumentoReferidoDeInventarioDto? VoidedBy,
    IReadOnlyList<DocumentoReferidoDeInventarioDto> Notes,
    DocumentoReferidoDeInventarioDto? ReplacementOf,
    DocumentoReferidoDeInventarioDto? ReplacedBy);

public sealed record HallazgoDeVentaDto(string Code, string Message, int? LineNumber);

public sealed record DocumentoDeVentaDto(
    Guid DocumentPublicId,
    int Class,
    ReferenciaDeInventarioDto DocumentType,
    string Prefix,
    long? Number,
    int Status,
    DateOnly OperationDate,
    DateTime? ConfirmedAt,
    ReferenciaDeInventarioDto? Warehouse,
    ReferenciaDeInventarioDto Branch,
    ReferenciaDeInventarioDto? PointOfSale,
    ReferenciaDeInventarioDto? CashRegister,
    Guid? CashSessionPublicId,
    ReferenciaDeInventarioDto? SalesChannel,
    int? PostingMode,
    CompradorDto? Counterparty,
    ReferenciaDeInventarioDto? Salesperson,
    IReadOnlyList<LineaDeVentaDto> Lines,
    IReadOnlyList<ImpuestoDeVentaDto> Withholdings,
    TotalesDeVentaDto Totals,
    IReadOnlyList<PagoDelDocumentoDto> Payments,
    IReadOnlyList<MensajeDeVentaDto> Messages,
    JsonElement? Electronic,
    VinculosDeVentaDto Links,
    UsuarioDeInventarioDto CreatedBy,
    UsuarioDeInventarioDto? ConfirmedBy,
    IReadOnlyList<HallazgoDeVentaDto> Issues,
    byte[]? RowVersion,
    DateOnly? ValidUntil = null,
    string? CorrectionConceptCode = null,
    IReadOnlyList<DocumentoReferidoDeInventarioDto>? Origins = null,
    IReadOnlyList<UsoDeDocumentoDto>? Uses = null,
    bool CanVoid = false,
    decimal? DocumentDiscountRate = null,
    string? Reason = null,
    bool ReturnsGoods = false,
    bool IsFullReversal = false)
{
    public string Numero => Number is { } n ? $"{Prefix}{n}" : "(borrador)";

    /// <summary>
    /// 2026-11-13: el descuento al total en porcentaje (0–100) para el campo «Descuento al total (%)», desde la fracción que guarda el
    /// servidor (<c>DocumentDiscountRate</c>); nulo sin descuento al total. Cuatro decimales: la fracción viene a seis.
    /// </summary>
    public decimal? DescuentoAlTotalPorcentaje => DocumentDiscountRate is { } tasa && tasa > 0m ? Math.Round(tasa * 100m, 4, MidpointRounding.AwayFromZero) : null;

    /// <summary>El bloque <c>electronic</c> tipado (I4, T758): nulo si el documento no es electrónico.</summary>
    public ElectronicoDeLaVentaDto? Electronico => ElectronicoDeLaVentaDto.Desde(Electronic);
}

/// <summary>
/// El bloque <c>electronic</c> de la venta y del cobro (feature 012, I4, T758; api.md §18.2, §20.2): el documento electrónico, su estado
/// (<c>ElectronicDocumentStatus</c>), el código único y el QR, la contingencia, si ya se entrega y si quedó pendiente de entrega, y los
/// mensajes traducidos. (nuevo)
/// </summary>
public sealed record ElectronicoDeLaVentaDto(
    Guid ElectronicDocumentPublicId,
    int Kind,
    int Status,
    string? UniqueCode,
    string? QrContent,
    int? ContingencyType,
    long WaitedMs,
    bool Deliverable,
    bool PendingDelivery,
    IReadOnlyList<IngenIA365ERP.Shared.Services.FacturacionElectronica.MensajeDelCanalDto>? Messages,
    // Feature 023: el estado visible y los reintentos (opcionales: un servidor anterior no los manda).
    string? DisplayStatus = null,
    int TransientFailures = 0,
    int? AttemptLimit = null,
    DateTime? NextAttemptAt = null,
    DateTime? DeadAt = null)
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    /// <summary>Lee el bloque tal como llega en <c>electronic</c>; nulo si no viene o no se entiende.</summary>
    public static ElectronicoDeLaVentaDto? Desde(JsonElement? bloque)
    {
        if (bloque is not { ValueKind: JsonValueKind.Object } json) return null;
        try { return json.Deserialize<ElectronicoDeLaVentaDto>(Opciones); }
        catch (JsonException) { return null; }
    }
}

/// <summary><c>POST …/invoice-instead</c> (§18.3.1, I4): a nombre de quién va la factura, el motivo y lo que la persona vio a pagar. (nuevo)</summary>
public sealed record FacturaEnLugarRequest(Guid BuyerPersonPublicId, string Reason, decimal ExpectedAmountDue);

/// <summary>La nota de ajuste de anulación total y la factura que la reemplaza, hechas en una transacción. (nuevo)</summary>
public sealed record FacturaEnLugarDelDocumentoEquivalenteDto(Guid AdjustmentNotePublicId, string? AdjustmentNoteNumber, Guid InvoicePublicId,
    string? InvoiceNumber, IReadOnlyList<JsonElement>? Messages);

/// <summary>Los filtros de <c>GET /sales/documents</c> (§18.1); <see cref="Class"/> y <see cref="Status"/> son números del dominio.</summary>
public sealed class FiltroDeVentas
{
    public int? Class { get; set; }
    public Guid? DocumentType { get; set; }
    public int? Status { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public Guid? PointOfSale { get; set; }
    public Guid? CashRegister { get; set; }
    public Guid? CashSession { get; set; }
    public Guid? Person { get; set; }
    public Guid? Salesperson { get; set; }
    public long? Number { get; set; }
    public bool? PendingDelivery { get; set; }
    public bool? PendingValidation { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;

    /// <summary>2026-11-12: las cotizaciones confirmadas vigentes («Valid») o vencidas («Expired») a hoy.</summary>
    public string? Validity { get; set; }

    /// <summary>2026-11-12: las remisiones confirmadas por su estado de facturación: «Pending», «Partial», «Invoiced» u «Open» (las dos primeras).</summary>
    public string? Invoicing { get; set; }

    /// <summary>2026-11-18: el cliente por documento o nombre («contiene»).</summary>
    public string? Customer { get; set; }

    /// <summary>2026-11-18: quien hizo el documento, por su usuario («contiene»).</summary>
    public string? CreatedBy { get; set; }

    /// <summary>2026-11-24: los documentos con algún pago de este medio (PublicId).</summary>
    public Guid? PaymentMeans { get; set; }

    /// <summary>2026-11-24: el total del documento desde y hasta.</summary>
    public decimal? MinTotal { get; set; }

    public decimal? MaxTotal { get; set; }

    /// <summary>El estado ante la DIAN por su nombre («Pending», «Validated», «Rejected»…).</summary>
    public string? ElectronicStatus { get; set; }

    /// <summary>2026-12-01 (POS): varias clases a la vez (se suman a <see cref="Class"/> si viene).</summary>
    public IReadOnlyList<int>? Classes { get; set; }

    /// <summary>2026-12-01 (POS): sólo los documentos que hizo el usuario de la sesión.</summary>
    public bool? Mine { get; set; }

    /// <summary>2026-12-01 (POS): un solo documento por su PublicId (la última venta de la caja).</summary>
    public Guid? Document { get; set; }
}

public sealed record LineaDeVentaRequest(Guid ProductPublicId, Guid UnitPublicId, decimal Quantity, decimal? UnitPrice = null, DescuentoRequest? Discount = null,
    string? Notes = null, Guid? LinePublicId = null, int? LineNumber = null, Guid? OriginLinePublicId = null, string? LotCode = null, string? SerialNumber = null,
    string? ItemReference = null);

/// <summary>
/// El borrador de una factura o comprobante de oficina (<c>SalesDraftInput</c>, §18.2), con sus pagos. I6 (§18.4): el mismo cuerpo sirve a
/// cotizaciones (<see cref="ValidUntil"/>), pedidos, remisiones y notas débito (<see cref="CorrectionConceptCode"/>, y la factura en
/// <see cref="OriginPublicIds"/>).
/// </summary>
public sealed record BorradorDeVentaRequest(
    Guid DocumentTypePublicId,
    Guid WarehousePublicId,
    IReadOnlyList<LineaDeVentaRequest> Lines,
    IReadOnlyList<PagoRequest> Payments,
    DateOnly? OperationDate = null,
    Guid? CounterpartyPersonPublicId = null,
    Guid? SalespersonPublicId = null,
    Guid? CostCenterPublicId = null,
    string? ExternalReference = null,
    DateOnly? DueDate = null,
    string? Notes = null,
    DescuentoRequest? DocumentDiscount = null,
    IReadOnlyList<Guid>? OriginPublicIds = null,
    byte[]? RowVersion = null,
    DateOnly? ValidUntil = null,
    string? CorrectionConceptCode = null);

/// <summary><c>POST /quotes/{id}/to-order</c>: el tipo del pedido (sin él, el primero activo). (nuevo)</summary>
public sealed record ConvertirEnPedidoRequest(Guid? DocumentTypePublicId);

public sealed record LineaDeNotaRequest(Guid OriginLinePublicId, decimal? Quantity = null, decimal? Amount = null);

/// <summary>El borrador de una nota de venta (<c>CreditNoteDraftInput</c>, §18.3): origen, motivo, devolución y reintegros.</summary>
public sealed record BorradorDeNotaRequest(
    Guid OriginDocumentPublicId,
    string Reason,
    bool TotalVoid,
    bool WithReturn,
    IReadOnlyList<LineaDeNotaRequest> Lines,
    IReadOnlyList<PagoRequest> Refunds,
    Guid? DocumentTypePublicId = null,
    DateOnly? OperationDate = null,
    string? CorrectionConceptCode = null,
    Guid? ReturnWarehousePublicId = null,
    byte[]? RowVersion = null);

public sealed record ConfirmarVentaRequest(decimal? ExpectedAmountDue, byte[]? RowVersion);

public sealed record AnularVentaRequest(string Reason, DateOnly? OperationDate, Guid? CashSessionPublicId);

// ------------------------------------------------------------------------------------------ el crédito (US6) --
// Espejos del crédito provisional (feature 012, I3, T658; contracts/api.md §23.1, §23.2). (nuevos)

/// <summary>El cuerpo de <c>POST /sales/credit-evaluations</c>: una consulta, sin clave de operación.</summary>
public sealed record EvaluacionDeCreditoRequest(Guid PersonPublicId, Guid PaymentMeansPublicId, decimal Amount, DateOnly? OperationDate = null,
    Guid? PointOfSalePublicId = null, Guid? DocumentTypePublicId = null, string? CreditLineCode = null);

/// <summary>
/// El cuerpo de <c>POST /sales/credit-arrears-approvals</c> (decisión del dueño del 2026-11-12): pedir que un supervisor presente apruebe la venta a
/// crédito con mora. Con clave de operación. (nuevo)
/// </summary>
public sealed record AprobacionDeMoraRequest(Guid PersonPublicId, Guid PaymentMeansPublicId, decimal Amount, DateOnly? OperationDate = null,
    string? CreditLineCode = null, Guid? PointOfSalePublicId = null, Guid? DocumentTypePublicId = null);

/// <summary>La solicitud de aprobación de la venta con mora: su estado, la huella para decidir en persona y los días que aprueba. (nuevo)</summary>
public sealed record AprobacionDeMoraDto(Guid ApprovalRequestPublicId, string Status, string ContentSha256, int DaysPastDue, string? CreditLineCode,
    string PermissionCode);

public sealed record MotivoDelCreditoDto(string Code, string Message);

public sealed record PersonaDelCreditoDto(Guid PublicId, string Name, bool IsAssociate, bool? AssociateActive, bool IsCustomer, bool Eligible,
    IReadOnlyList<MotivoDelCreditoDto> Reasons);

public sealed record NivelDelCreditoDto(int Order, string PermissionCode, decimal Threshold);

public sealed record AprobacionDelCreditoDto(IReadOnlyList<NivelDelCreditoDto> Levels, decimal? ApproverMaxAmount);

public sealed record CondicionesDelCreditoDto(short? MaxInstallments, short? TermDays, short? PeriodicityDays, string? SuggestedLineCode, short? MaxTermDays,
    short? DefaultInstallments);

/// <summary>La evaluación (§23.1). <c>Origin</c> es <c>CreditOrigin</c> como número; <c>Lending</c> sólo cuando Cartera respondió.</summary>
public sealed record EvaluacionDeCreditoDto(bool LendingEnabled, int Origin, PersonaDelCreditoDto Person, bool RequiresApproval,
    AprobacionDelCreditoDto? Approval, CondicionesDelCreditoDto CreditDefaults, EstadoEnCarteraDto? Lending);

/// <summary>
/// Lo que respondió Cartera de la persona (feature 012, IC; §23.1): estado, cupo disponible, líneas que admite, si deja vender y por qué no. Nunca
/// saldos ni cuotas (FR-062).
/// </summary>
public sealed record EstadoEnCarteraDto(string Status, decimal? AvailableQuota, IReadOnlyList<LineaDeCarteraDto> Lines, string? EvidenceId,
    bool AllowsSale = true, string? BlockReason = null)
{
    /// <summary>Decisión del dueño del 2026-11-12: los días de mora (nulo sin mora).</summary>
    public int? DaysPastDue { get; init; }

    /// <summary>Lo que exige la mora: <c>None</c>, <c>Confirm</c> (confirmar que se vio), <c>Approve</c> (supervisor presente) o <c>Blocked</c>.</summary>
    public string ArrearsAction { get; init; } = AccionesDeMora.Ninguna;

    /// <summary>Los días que se toleran sin más trámite.</summary>
    public int? ArrearsToleranceDays { get; init; }

    /// <summary>La línea con que se evaluó la mora.</summary>
    public string? EvaluatedLineCode { get; init; }
}

/// <summary>Los valores de <see cref="EstadoEnCarteraDto.ArrearsAction"/> como llegan de la API (<c>AccionesPorMora</c>). (nuevo)</summary>
public static class AccionesDeMora
{
    public const string Ninguna = "None";
    public const string Confirmar = "Confirm";
    public const string Aprobar = "Approve";
    public const string Bloqueada = "Blocked";
}

/// <summary>Una línea de crédito que Cartera admite para la venta.</summary>
public sealed record LineaDeCarteraDto(string Code, string Name, int? MaxTermMonths, int? MaxInstallments);

public sealed record AprobacionDelPagoDto(Guid ApprovalRequestPublicId, string Status, string? ApprovedByName, int? Level, DateTime? DecidedAt);

public sealed record PagoACreditoDto(Guid DocumentPaymentPublicId, string MeansCode, int MeansClass, decimal Amount, short? Installments, short? TermDays,
    short? PeriodicityDays, DateOnly? FirstDueDate, DateOnly? FinalDueDate, string? SuggestedLineCode, bool PendingValidation, int? CreditOrigin,
    AprobacionDelPagoDto? Approval)
{
    /// <summary>Feature 013 (T0600): el número reservado en Cartera al confirmar; nulo si no hubo reserva.</summary>
    public string? ReservedLoanNumber { get; init; }

    /// <summary>2026-11-30 (pedido del dueño): el nombre del medio, que es lo que se muestra; nulo, el código.</summary>
    public string? MeansName { get; init; }

    /// <summary>Feature 013 (T0600): la última respuesta de Cartera para el pago; nula mientras no llegue.</summary>
    public RespuestaDeCarteraDto? LendingObligation { get; init; }
}

/// <summary>La última respuesta de Cartera a un pago de crédito: número y estado de la obligación o el motivo del rechazo; nunca saldos ni cuotas.</summary>
public sealed record RespuestaDeCarteraDto(string MessageType, string Outcome, Guid? ObligationPublicId, string? ObligationNumber, string? ValidationStatus,
    string? ReasonCode, string? Reason, bool Retryable, DateTime ReceivedAt);

public sealed record ValidacionDeCarteraDto(string Status, DateTime? EvaluatedAt, string? Reason);

public sealed record MensajeACarteraDto(Guid MessagePublicId, string Type, string DeliveryStatus, bool DestinationAvailable, ValidacionDeCarteraDto Validation);

/// <summary>La pestaña «Crédito» de una venta (§23.2): nunca trae saldos de Cartera.</summary>
public sealed record CreditoDeLaVentaDto(IReadOnlyList<PagoACreditoDto> Payments, string? AccountsReceivableRecordedBy,
    IReadOnlyList<MensajeACarteraDto> LendingMessages);
