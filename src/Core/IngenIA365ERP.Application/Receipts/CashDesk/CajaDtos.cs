using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Domain.Enums.Receipts;

namespace IngenIA365ERP.Application.Receipts.CashDesk;

// Feature 015, US3 (T0113–T0119; contracts/api.md §4): lo que cruzan las rutas de la caja y el recibo. Toda referencia por PublicId. (nuevo)

/// <summary>
/// Un concepto vario de ingreso que la caja ofrece. 2026-11-16 (decisión del dueño): cómo se elige su tercero (<see cref="ThirdPartyMode"/>), el tercero fijo con
/// su nombre y el valor que la caja propone.
/// </summary>
public sealed record ConceptoVarioPagableDto(Guid MiscConceptPublicId, string Code, string Name, bool RequiresThirdParty, bool RequiresCrossDocument,
    bool RequiresInvoice, decimal? MaxAmount, MiscConceptThirdPartyMode ThirdPartyMode = MiscConceptThirdPartyMode.Payer, Guid? DefaultThirdPartyPublicId = null,
    string? DefaultThirdPartyName = null, decimal? SuggestedAmount = null, bool CollectedForThirdParty = false, bool IsAdvance = false,
    MiscConceptCrossDocumentMode CrossDocumentMode = MiscConceptCrossDocumentMode.None,
    IReadOnlyList<Setup.TerceroPermitidoDto>? AllowedThirdParties = null,
    IReadOnlyList<Receipts.Common.OpcionDeDescuentoDeConceptoDto>? DiscountOptions = null);

/// <summary>
/// Lo que una persona puede pagar: sus obligaciones, sus cuentas, lo exigible de aportes y ahorros, y los conceptos varios (FR-037). 2026-11-16 (pedido del dueño):
/// con las reglas de la caja vigentes —la prelación por clase (<see cref="PriorityClasses"/>; vacía = libre), si con algo exigible sólo se paga lo exigible
/// (<see cref="OverdueOnlyDue"/>) y si sin nada exigible se paga al menos una cuota (<see cref="MinimumOneInstallment"/>)— para que la pantalla las aplique antes
/// de que el servidor las rechace. 2026-11-26 (pedido del dueño): <see cref="OverdueAllowsAdvance"/> (<c>Caja.ConMoraPermiteAnticipar</c>), con mora el mismo
/// recibo paga lo vencido y además anticipa o abona.
/// </summary>
public sealed record LoQuePuedePagarDto(
    Guid PersonPublicId,
    string PersonName,
    string? TaxId,
    bool IsAssociate,
    ListadoDeObligacionesDto? Obligations,
    CuentasDePersonaDto? Accounts,
    ExigiblesDeCuentasDto? DueInstallments,
    IReadOnlyList<ConceptoVarioPagableDto> MiscConcepts,
    IReadOnlyList<string> Notices,
    IReadOnlyList<string>? PriorityClasses = null,
    bool OverdueOnlyDue = true,
    bool MinimumOneInstallment = true,
    bool PreselectDueOnSelect = false,
    IReadOnlyList<CreditBalances.AnticipoDisponibleDto>? Advances = null,
    bool OverdueAllowsAdvance = false,
    CreditBalances.SaldoAFavorDisponibleDto? CreditBalance = null);

/// <summary>
/// Lo que el cajero elige pagar. Feature 015, R1 (T0363; FR-046): con <c>Target = PendingApplication</c>, <see cref="PendingTarget"/> dice a qué módulo irá (<c>Loan</c>
/// o <c>Account</c>) y <see cref="LoadObligationPublicId"/>/<see cref="ProductReference"/> señalan lo de la carga; con <c>CommercialReceivable</c> (fase 30)
/// <see cref="InvoicePublicId"/> y <see cref="CrossDocument"/> son la factura.
/// </summary>
public sealed record ItemPedidoDto(
    ApplicationTarget Target,
    decimal Amount,
    Guid? ProductPublicId = null,
    Guid? BeneficiaryPersonPublicId = null,
    ModalidadDePago? LoanModality = null,
    ModalidadDeConsignacion? AccountModality = null,
    EleccionDeAbono? Choice = null,
    int? InstallmentNumber = null,
    IReadOnlyList<Guid>? InstallmentPublicIds = null,
    bool AdvanceNoticeAccepted = false,
    Guid? MiscConceptPublicId = null,
    string? CrossDocument = null,
    Guid? InvoicePublicId = null,
    Guid? ItemId = null,
    ApplicationTarget? PendingTarget = null,
    Guid? LoadObligationPublicId = null,
    string? ProductReference = null,
    bool ApplyAdvanceDiscount = false,
    string? DiscountOptionCode = null);

/// <summary>Una alternativa del abono extraordinario (reducir plazo o cuota) con su nuevo plan.</summary>
public sealed record AlternativaDeAbonoDto(EleccionDeAbono? Choice, decimal AppliedAmount, PlanResumidoDto? NewPlan);

/// <summary>Un ítem de la operación con su última simulación (lo que guarda <c>ItemsJson</c>).</summary>
public sealed record ItemDeCajaDto(
    Guid ItemId,
    ApplicationTarget Target,
    decimal Amount,
    Guid? ProductPublicId,
    string? ProductNumber,
    Guid BeneficiaryPersonPublicId,
    ModalidadDePago? LoanModality,
    ModalidadDeConsignacion? AccountModality,
    EleccionDeAbono? Choice,
    int? InstallmentNumber,
    IReadOnlyList<Guid>? InstallmentPublicIds,
    bool AdvanceNoticeAccepted,
    Guid? MiscConceptPublicId,
    string? CrossDocument,
    Guid? InvoicePublicId,
    string? SimulationId,
    decimal? SimulatedApplied,
    decimal? SimulatedSurplus,
    bool AdvanceWithoutPrincipal,
    bool RequiresSourceOfFunds,
    IReadOnlyList<AlternativaDeAbonoDto> Alternatives,
    IReadOnlyList<string> Notices,
    ApplicationTarget? PendingTarget = null,
    Guid? LoadObligationPublicId = null,
    string? ProductReference = null)
{
    /// <summary>2026-11-17 (pedido del dueño): qué paga de cada rubro o período y cómo queda el producto (<see cref="DesgloseDelPago"/>); nulo sin simulación.</summary>
    public DesgloseDelPagoDto? Breakdown { get; init; }

    /// <summary>
    /// 2026-11-26 (pedido del dueño): el descuento de intereses por pago anticipado que la cooperativa asume en este ítem (<see cref="DescuentoPorPagoAnticipado"/>):
    /// el asociado paga <see cref="Amount"/> menos esto y Cartera recibe <see cref="Amount"/> completo. Cero sin descuento. (nuevo)
    /// </summary>
    public decimal AdvanceDiscount { get; init; }

    /// <summary>2026-11-26: la fracción del interés de la cuota con que se calculó el descuento; nula sin descuento. (nuevo)</summary>
    public decimal? AdvanceDiscountFraction { get; init; }

    /// <summary>
    /// 2026-12-01 (pedido del dueño, <c>Caja.RedondeoAlPeso</c>): el ítem que pone la caja con los centavos que le faltan a lo que se paga de un crédito para
    /// llegar al peso siguiente; entra al mismo crédito como valor libre. Lo arma el servidor en cada paso de ítems (los que llegan con su id se descartan y se
    /// vuelven a calcular) y las reglas de la caja no lo miran. (nuevo)
    /// </summary>
    public bool IsRounding { get; init; }

    /// <summary>
    /// Feature 032 (2026-12-03, pedido del dueño): el descuento de la opción del concepto vario (<see cref="ConceptDiscountOptionCode"/>) que asume el fondo: la
    /// persona paga <see cref="Amount"/> menos esto y el concepto recibe <see cref="Amount"/> completo. Cero sin descuento. (nuevo)
    /// </summary>
    public decimal ConceptDiscount { get; init; }

    /// <summary>Feature 032: el código de la opción de descuento del concepto; nulo sin descuento. (nuevo)</summary>
    public string? ConceptDiscountOptionCode { get; init; }

    /// <summary>Feature 032: el porcentaje de la opción (fracción), nulo si es un valor fijo. (nuevo)</summary>
    public decimal? ConceptDiscountFraction { get; init; }

    /// <summary>2026-11-26: lo que el asociado paga por el ítem en medios: el valor menos los descuentos (feature 032: también el del concepto). (nuevo)</summary>
    public decimal AmountToPay => Amount - AdvanceDiscount - ConceptDiscount;
}

/// <summary>Un medio de la operación. Feature 022 (T033): <see cref="Last4"/>, los cuatro últimos dígitos de una tarjeta (opcional).</summary>
public sealed record MedioDeCajaDto(
    Guid PaymentMeansPublicId,
    decimal Amount,
    string? Reference = null,
    Guid? CardTerminalPublicId = null,
    string? TerminalBatch = null,
    string? ApprovalCode = null,
    string? VoucherNumber = null,
    Guid? MeansId = null,
    ChequeDeCajaDto? Check = null,
    Guid? OwnBankAccountPublicId = null,
    string? Last4 = null);

/// <summary>
/// Feature 015, US15 (T0217; FR-083): los datos del cheque que se recibe como medio: banco librado, número, cuenta, girador (una persona o sólo su nombre), fecha y si es
/// de la misma plaza (el plazo de presentación). (nuevo)
/// </summary>
public sealed record ChequeDeCajaDto(Guid DraweeBankPublicId, string CheckNumber, string AccountNumber, DateOnly IssueDate, bool SamePlace = true,
    Guid? DrawerPersonPublicId = null, string? DrawerName = null);

/// <summary>Una porción: lo que un medio cubre de un ítem.</summary>
public sealed record PorcionDeCajaDto(Guid ItemId, Guid MeansId, decimal Amount);

/// <summary>La operación de caja.</summary>
public sealed record CashOperationDto(
    Guid PublicId,
    CashOperationState Status,
    Guid SessionPublicId,
    Guid PayerPersonPublicId,
    Guid? BeneficiaryPersonPublicId,
    Guid? DeliveredByPersonPublicId,
    DateOnly ValueDate,
    IReadOnlyList<ItemDeCajaDto> Items,
    IReadOnlyList<MedioDeCajaDto> Means,
    IReadOnlyList<PorcionDeCajaDto> Imputation,
    bool ImputationFixed,
    decimal TotalItems,
    decimal TotalMeans,
    decimal Change,
    bool SourceOfFundsDeclared,
    Guid? ReceiptPublicId,
    string? ReceiptNumber)
{
    /// <summary>2026-12-20 (pedido del dueño): las observaciones del recibo («Observaciones (F8)»), hasta 500 caracteres; nulas sin observaciones. (nuevo)</summary>
    public string? Notes { get; init; }
}

/// <summary>
/// Una aplicación del recibo. <see cref="ModuleVoucherPublicId"/> es la operación que devolvió el módulo (FR-044: «el comprobante y el número que devolvió cada
/// módulo»; con él se llega a la operación de Cartera para reversarla), nula con el pagador tercero enmascarado (FR-177). Se agregó en la corrida e2e del 2026-10-26.
/// </summary>
public sealed record AplicacionDelReciboDto(Guid PublicId, int Ordinal, ApplicationTarget Target, string? ProductNumber, decimal Amount, int? LoanModality,
    int? AccountModality, int? Choice, bool AdvanceNoticeAccepted, string? MiscConceptCode, string? ModuleVoucherNumber, DateOnly? FinalityUntil,
    ApplicationState Status, Guid? ModuleVoucherPublicId = null)
{
    /// <summary>2026-11-26 (pedido del dueño): el descuento por pago anticipado que asumió la cooperativa; nulo sin descuento. (nuevo)</summary>
    public decimal? AdvanceDiscount { get; init; }

    /// <summary>Feature 032 (2026-12-03): el descuento de la opción del concepto vario que asumió el fondo; nulo sin descuento. (nuevo)</summary>
    public decimal? ConceptDiscount { get; init; }

    /// <summary>Feature 032: el código de la opción de descuento del concepto. (nuevo)</summary>
    public string? ConceptDiscountOptionCode { get; init; }

    /// <summary>
    /// 2026-12-20 (pedido del dueño): el nombre del producto —la línea de crédito, la de ahorro o aportes, o el concepto vario—; nulo si no se conoce (recibos
    /// anteriores sin respuesta de Cartera). (nuevo)
    /// </summary>
    public string? ProductName { get; init; }
}

/// <summary>Un medio del recibo.</summary>
/// <remarks>2026-11-30 (pedido del dueño): lleva el nombre del medio, que es lo que se muestra; el código queda para cruzar.</remarks>
public sealed record MedioDelReciboDto(Guid PublicId, string MeansCode, decimal Amount, string? Reference, ReceiptMeansState Status, string? MeansName = null);

/// <summary>El recibo; con pagador tercero y <see cref="Masked"/>, sin productos ni saldos del beneficiario.</summary>
public sealed record ReceiptDto(
    Guid PublicId,
    string Number,
    ReceiptState Status,
    ReceiptChannel Channel,
    DateOnly ValueDate,
    DateTime RegisteredAt,
    Guid PayerPersonPublicId,
    string PayerName,
    Guid? DeliveredByPersonPublicId,
    bool PayerIsThirdParty,
    bool Masked,
    decimal TotalApplied,
    decimal TotalMeans,
    decimal ChangeGiven,
    string VerificationCode,
    IReadOnlyList<AplicacionDelReciboDto> Applications,
    IReadOnlyList<MedioDelReciboDto> Means)
{
    /// <summary>2026-12-20 (pedido del dueño): las observaciones del recibo; nulas sin observaciones. (nuevo)</summary>
    public string? Notes { get; init; }
}
