using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Receipts;

namespace IngenIA365ERP.Domain.Entities.Receipts.Configuration;

// Feature 015, US1 (T0070; FR-023, FR-026, FR-027, FR-179, FR-184, FR-186, FR-198; data-model §1.5–§1.10): los catálogos de Recaudo. (nuevo)

/// <summary>
/// <c>RCD_PaymentMeansCollectionPoints</c> (data-model §1.5): un medio del catálogo común de la plataforma (<c>COR_PaymentMeans</c>) que se ofrece en un
/// punto, con su vigencia. Retirar cierra la vigencia; no se borra (un medio con pagos no se borra, FR-024). (nuevo)
/// </summary>
public class PaymentMeansCollectionPoint : AuditableEntity
{
    public int PaymentMeansId { get; set; }

    public int CollectionPointId { get; set; }

    public DateOnly ValidFrom { get; set; }

    public DateOnly? ValidTo { get; set; }

    public bool VigenteEn(DateOnly fecha) => VigenciaDeRecaudo.Incluye(ValidFrom, ValidTo, fecha);
}

/// <summary>
/// <c>RCD_DocumentTypes</c> (data-model §1.6; FR-026): un tipo de documento de Recaudo con su clase, su código (la clave de su numeración
/// <c>RCD:{código}:{prefijo}</c> en <c>COR_Sequences</c>) y si usa el prefijo del punto. La semilla deja uno por clase de R0. (nuevo)
/// </summary>
public class ReceiptDocumentType : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public ReceiptDocumentKind Kind { get; set; }

    public bool UsesPointPrefix { get; set; }

    public ReceiptsCatalogStatus Status { get; set; } = ReceiptsCatalogStatus.Active;
}

/// <summary>
/// <c>RCD_MiscConcepts</c> (data-model §1.7; FR-027, FR-179): un concepto de ingreso o egreso no ligado a un producto. Los del sistema
/// (<see cref="IsSystem"/>: giro devuelto, sobrantes, reintegros, rendimientos) vienen sembrados y no se inactivan; uno gravado exige la factura de
/// Comercial como documento cruce (<see cref="RequiresInvoice"/>). Los egresos varios nacen apagados (R1, FR-055). (nuevo)
/// </summary>
public class MiscConcept : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public MiscConceptDirection Direction { get; set; } = MiscConceptDirection.Income;

    public bool RequiresThirdParty { get; set; }

    public bool RequiresCrossDocument { get; set; }

    /// <summary>No se cobra sin la factura electrónica de Comercial como documento cruce (FR-179).</summary>
    public bool RequiresInvoice { get; set; }

    public bool RequiresApproval { get; set; }

    /// <summary>El valor máximo que admite (Monto, opcional).</summary>
    public decimal? MaxAmount { get; set; }

    /// <summary>Sembrado por el sistema: no se inactiva.</summary>
    public bool IsSystem { get; set; }

    public ReceiptsCatalogStatus Status { get; set; } = ReceiptsCatalogStatus.Active;

    /// <summary>
    /// 2026-11-16 (decisión del dueño): cómo se elige el tercero del concepto en el recibo —quien paga (defecto), el tercero fijo
    /// (<see cref="DefaultThirdPartyPersonId"/>) o el que elige el cajero—. El tercero contable del concepto es el beneficiario del ítem.
    /// </summary>
    public MiscConceptThirdPartyMode ThirdPartyMode { get; set; } = MiscConceptThirdPartyMode.Payer;

    /// <summary>2026-11-16: el tercero fijo del concepto (<c>COR_People</c>), obligatorio con <see cref="MiscConceptThirdPartyMode.FixedThirdParty"/>.</summary>
    public int? DefaultThirdPartyPersonId { get; set; }

    /// <summary>2026-11-16: el valor que la caja propone al agregar el concepto (Monto, opcional; no pasa de <see cref="MaxAmount"/>).</summary>
    public decimal? SuggestedAmount { get; set; }

    /// <summary>
    /// 2026-11-23 (pedido del dueño, el «solidario»): lo que se recibe con el concepto es de un tercero —el tercero fijo— y se le paga después. El
    /// documento cruce se propone por período (<c>{código}-{aaaamm}</c>), el informe «Recaudo para terceros» dice quién pagó y cuánto, y se liquida al
    /// tercero desde Tesorería con una orden de pago.
    /// </summary>
    public bool CollectedForThirdParty { get; set; }

    /// <summary>
    /// 2026-11-23 (pedido del dueño, la administración que se paga antes de causarse): lo recibido queda como anticipo del asociado en este concepto
    /// (<c>RCD_PayerCreditBalances</c> con el concepto) y se cruza después en la caja con el medio <see cref="AdvanceMeansId"/>.
    /// </summary>
    public bool IsAdvance { get; set; }

    /// <summary>2026-11-23: el medio de pago (clase «otro», sin arqueo) con que la caja cruza el anticipo; su cuenta es la del anticipo en la matriz.</summary>
    public int? AdvanceMeansId { get; set; }

    /// <summary>
    /// 2026-11-23 (cruce automático, decisión 8a del dueño): la línea de Cartera cuyas obligaciones cubre el anticipo. Cuando Cartera crea una obligación de esa
    /// línea (<c>ObligacionCreada</c>), Recaudo le cruza solo el anticipo del deudor. Nula: el anticipo se cruza a mano en la caja.
    /// </summary>
    public string? AdvanceCreditLineCode { get; set; }

    /// <summary>
    /// 2026-12-01 (pedido del dueño): cómo lleva el documento cruce (<see cref="MiscConceptCrossDocumentMode"/>). <see cref="RequiresCrossDocument"/> se mantiene
    /// en línea con él (verdadero salvo «ninguno») para quien lo lee. Los existentes: «obligatorio» si lo exigían, «por período» si eran recaudo para terceros.
    /// </summary>
    public MiscConceptCrossDocumentMode CrossDocumentMode { get; set; } = MiscConceptCrossDocumentMode.None;

    /// <summary>
    /// 2026-12-10 (pedido del dueño, egresos de caja simples): la tarifa de IVA que trae el valor de un egreso vario (0,19 es el 19 %). El cajero digita el total
    /// y la caja separa la base, que va a la cuenta del concepto, y el IVA, que va a la regla <c>IvaDeEgresoVario</c> del concepto. Nula: todo va al concepto.
    /// </summary>
    public decimal? VatRate { get; set; }

    /// <summary>
    /// 2026-12-10 (pedido del dueño): el egreso de este concepto se legaliza después en Contabilidad. Su cuenta es una cuenta en tránsito (con tercero y documento
    /// cruce) y el egreso aparece en «Egresos por legalizar» hasta que un comprobante lo salde con el mismo tercero y el mismo cruce.
    /// </summary>
    public bool SettledInAccounting { get; set; }

    /// <summary>El documento cruce del período para <paramref name="fechaValor"/>: <c>{código}-{aaaamm}</c>. (nuevo)</summary>
    public string CruceDelPeriodo(DateOnly fechaValor) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Code}-{fechaValor:yyyyMM}");

    /// <summary>
    /// 2026-12-07: el documento cruce de un ítem al registrarlo: el digitado o, si queda vacío, el del período (<c>ByPeriod</c>). En <c>ByReceipt</c> queda nulo:
    /// lo completa el número del recibo o del egreso al confirmarlo (<see cref="CruceAlConfirmar"/>). (nuevo)
    /// </summary>
    public string? CruceDelItem(string? digitado, DateOnly fechaValor) =>
        !string.IsNullOrWhiteSpace(digitado) ? digitado.Trim()
        : CrossDocumentMode == MiscConceptCrossDocumentMode.ByPeriod ? CruceDelPeriodo(fechaValor)
        : null;

    /// <summary>2026-12-07: el documento cruce lo completa el número del recibo o del egreso si queda vacío (<c>ByReceipt</c>): no se exige al registrar. (nuevo)</summary>
    public bool CruceLoCompletaElDocumento => CrossDocumentMode == MiscConceptCrossDocumentMode.ByReceipt;

    /// <summary>2026-12-07: el cruce de un ítem al confirmarlo: el que trae o, en <c>ByReceipt</c>, <paramref name="numeroDelDocumento"/>. (nuevo)</summary>
    public string? CruceAlConfirmar(string? cruceDelItem, string numeroDelDocumento) =>
        !string.IsNullOrWhiteSpace(cruceDelItem) ? cruceDelItem.Trim() : CruceLoCompletaElDocumento ? numeroDelDocumento : null;
}

/// <summary>
/// <c>RCD_MiscConceptThirdParties</c> (2026-12-01, pedido del dueño: el SOAT se causa a nombre de una de varias aseguradoras): los terceros entre los que el cajero
/// elige en un concepto «el que elija el cajero». Sin filas, cualquier persona (como antes). Uno puede ser el propuesto. (nuevo)
/// </summary>
public class MiscConceptThirdParty : AuditableEntity
{
    public int MiscConceptId { get; set; }

    /// <summary>La persona (<c>COR_People</c>).</summary>
    public int PersonId { get; set; }

    /// <summary>El que la caja propone al agregar el concepto.</summary>
    public bool IsDefault { get; set; }
}

/// <summary>
/// <c>RCD_MiscConceptDiscountOptions</c> (feature 032, 2026-12-03, pedido del dueño: las tarifas de descuento del SOAT también en la caja): una opción de
/// descuento de un concepto vario de ingreso —porcentaje (<see cref="Fraction"/>) o valor fijo (<see cref="Amount"/>), no los dos— con vigencia. La persona paga el
/// valor menos el descuento; el concepto recibe el valor completo y el descuento lo asume el fondo cuya cuenta lleva el rol «Descuento de concepto vario» de la
/// matriz de Recaudo. Una tarifa nueva del mismo código desde una fecha cierra la anterior la víspera. (nuevo)
/// </summary>
public class MiscConceptDiscountOption : AuditableEntity
{
    public int MiscConceptId { get; set; }

    /// <summary>El código de la opción (hasta 10, en mayúsculas); se repite sólo en vigencias que no se cruzan.</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>La parte del valor que se descuenta (el 50 % es 0,5); cero si la opción usa <see cref="Amount"/>.</summary>
    public decimal Fraction { get; set; }

    /// <summary>El descuento en pesos, fijo (a lo sumo el valor); nulo si es un porcentaje.</summary>
    public decimal? Amount { get; set; }

    /// <summary>Sólo si el titular del recibo es asociado.</summary>
    public bool OnlyAssociates { get; set; } = true;

    public DateOnly ValidFrom { get; set; }

    public DateOnly? ValidTo { get; set; }

    public ReceiptsCatalogStatus Status { get; set; } = ReceiptsCatalogStatus.Active;

    public bool VigenteEn(DateOnly fecha) => Status == ReceiptsCatalogStatus.Active && VigenciaDeRecaudo.Incluye(ValidFrom, ValidTo, fecha);

    /// <summary>El descuento sobre <paramref name="valor"/>: el fijo (a lo sumo el valor) o el valor por el porcentaje, al peso.</summary>
    public decimal Descuento(decimal valor) => Amount is > 0m and var fijo
        ? Math.Min(Math.Round(fijo, 0, MidpointRounding.AwayFromZero), Math.Max(valor, 0m))
        : Math.Round(Math.Max(valor, 0m) * Fraction, 0, MidpointRounding.AwayFromZero);
}

/// <summary>
/// <c>RCD_ContingencyBooks</c> (data-model §1.8; FR-186): un talonario prenumerado de un punto para cuando la caja no puede operar. Los rangos de un punto no
/// se cruzan; los números usados se ven por <c>RCD_Receipts.ContingencyNumber</c>. (nuevo)
/// </summary>
public class ContingencyBook : AuditableEntity
{
    public int CollectionPointId { get; set; }

    public int FromNumber { get; set; }

    public int ToNumber { get; set; }

    /// <summary>Quien lo registró (nombre del actor).</summary>
    public string RegisteredBy { get; set; } = string.Empty;

    public ContingencyBookState Status { get; set; } = ContingencyBookState.Active;

    public bool Incluye(int numero) => numero >= FromNumber && numero <= ToNumber;
}

/// <summary>
/// <c>RCD_SupervisorDelegations</c> (data-model §1.9; FR-184): el supervisor de un punto delega en un suplente, con vigencia y motivo, aprobar diferencias y
/// cerrar el día. La segregación sigue siendo por persona. Terminarla cierra la vigencia. (nuevo)
/// </summary>
public class SupervisorDelegation : AuditableEntity
{
    public int CollectionPointId { get; set; }

    /// <summary><c>SEC_Users.Id</c> del supervisor.</summary>
    public int SupervisorUserId { get; set; }

    /// <summary><c>SEC_Users.Id</c> del suplente.</summary>
    public int DelegateUserId { get; set; }

    public DateOnly ValidFrom { get; set; }

    public DateOnly? ValidTo { get; set; }

    public string Reason { get; set; } = string.Empty;

    public bool VigenteEn(DateOnly fecha) => VigenciaDeRecaudo.Incluye(ValidFrom, ValidTo, fecha);
}

/// <summary>
/// <c>RCD_ChannelModalityRules</c> (data-model §1.10; FR-198, D38): con qué modalidad se aplica lo que entra por un canal no interactivo a un crédito
/// (<see cref="LoanModality"/>, el número de <c>ModalidadDePago</c> del contrato de obligaciones) o a una cuenta (<see cref="AccountModality"/>, el de
/// <c>ModalidadDeConsignacion</c>). Gana la de menor <see cref="Priority"/> vigente. La semilla: créditos <c>CycleInstallment</c>; cuentas
/// <c>Installments</c> si hay exigibles, si no <c>Free</c>. (nuevo)
/// </summary>
public class ChannelModalityRule : AuditableEntity
{
    public ReceiptChannel Channel { get; set; }

    public ApplicationTarget Target { get; set; }

    /// <summary>El número de <c>ModalidadDePago</c> (créditos).</summary>
    public int? LoanModality { get; set; }

    /// <summary>El número de <c>ModalidadDeConsignacion</c> (cuentas).</summary>
    public int? AccountModality { get; set; }

    /// <summary>Con cuentas: la modalidad sólo rige si la persona tiene cuotas exigibles (si no, la siguiente regla).</summary>
    public bool OnlyWhenInstallmentsDue { get; set; }

    public int Priority { get; set; }

    public DateOnly ValidFrom { get; set; }

    public DateOnly? ValidTo { get; set; }

    public bool VigenteEn(DateOnly fecha) => VigenciaDeRecaudo.Incluye(ValidFrom, ValidTo, fecha);
}
