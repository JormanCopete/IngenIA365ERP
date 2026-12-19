namespace IngenIA365ERP.Domain.Enums.Receipts;

// Feature 015, US2 (T0089; data-model §2, §4.4, §19.2, §20): las enumeraciones de la sesión de caja, el arqueo y la bóveda. Se guardan como int y un valor
// nunca se renumera. Las que data-model §20 no numera son (nuevo) y quedan en DT §2.7.

/// <summary>
/// El estado de una sesión de caja (data-model §19.2). Un <see cref="Closed"/> se corrige con un ajuste; desde el 2026-12-04, con
/// <c>Caja.CorreccionDelCuadre</c>, su cajero corrige su arqueo o pide reabrirla y, aprobada la solicitud, vuelve a <see cref="Open"/>.
/// </summary>
public enum CashSessionState
{
    Open = 1,
    Closing = 2,
    ClosedWithDifferencePending = 3,
    Closed = 4,
    ForgottenOpen = 5,
}

/// <summary>La clase de un movimiento de caja (data-model §2.4).</summary>
public enum CashMovementKindR
{
    Opening = 1,
    SupplyFromVault = 2,
    WithdrawToVault = 3,
    TransferBetweenBoxes = 4,
    MeansReclassification = 5,
    Custody = 6,
    CustodyRelease = 7,

    /// <summary>Feature 015, R1 (T0369; R-14) (nuevo): un egreso de caja entregado; en el arqueo es una salida del medio efectivo. No es una fila de <c>RCD_CashMovements</c>.</summary>
    CashDisbursement = 8,

    /// <summary>Feature 015, R1 (T0369) (nuevo): el dinero de un egreso anulado que vuelve a la caja, en la sesión donde se anula; en el arqueo es una entrada.</summary>
    CashDisbursementReturn = 9,

    /// <summary>
    /// 2026-11-23, caja única (<c>Caja.SesionUnica</c>) (nuevo): lo que recibió la caja vinculada del punto de venta, que entra a la sesión de Recaudo al
    /// cerrar para arquear todo junto. En el arqueo es una entrada de su medio; sólo el efectivo emite hecho contable (<c>Caja</c> ←
    /// <c>PuenteDelPuntoDeVenta</c>), porque el punto de venta lo retira a la caja fuerte al cerrar; los demás medios siguen en las cuentas de Comercial.
    /// </summary>
    FromPointOfSale = 10,

    /// <summary>
    /// 2026-12-01, <c>Caja.EntregaConConfirmacion</c> (nuevo): la entrega de efectivo a otra caja de la oficina que espera que quien recibe la cuente. Sale de
    /// lo esperado de quien entrega al registrarla y no entra a la otra caja hasta su <see cref="DeliveryReceived"/>. No emite hecho contable.
    /// </summary>
    DeliveryToBox = 11,

    /// <summary>
    /// 2026-12-01 (nuevo): la recepción de una <see cref="DeliveryToBox"/> en la caja que recibe, por lo que su cajero contó (cero = devuelta). Entra a lo
    /// esperado de quien recibe; la diferencia con lo entregado vuelve a lo esperado de quien entregó. Emite <c>Caja</c> ← <c>Caja</c> por lo recibido.
    /// </summary>
    DeliveryReceived = 12,

    /// <summary>
    /// 2026-12-01, <c>Caja.PuntoDeVentaEntregaALaCajaPrincipal</c> (nuevo): lo que la caja principal recibió, contado, de un retiro a la caja fuerte de una caja
    /// del punto de venta que no está en la caja única. En el arqueo es una entrada del efectivo; emite <c>Caja</c> por lo recibido contra
    /// <c>PuenteDelPuntoDeVenta</c> por lo retirado, y la diferencia al cajero del punto de venta, al gasto o a sobrantes.
    /// </summary>
    FromPointOfSaleDelivery = 13,

    /// <summary>
    /// 2026-12-05 (pedido del dueño, opción B): el traspaso inverso de la caja única. Una nota crédito del punto de venta devuelve efectivo que ya pasó a
    /// Recaudo (<c>Caja.PuntoDeVentaEnRecaudo</c> en «Concentrar»): sale de la sesión de Recaudo lo que le falta a la caja unida del punto de venta, que lo
    /// recibe como un ingreso del sistema. En el arqueo es una salida del efectivo; emite <c>PuenteDelPuntoDeVenta</c> ← <c>Caja</c>, el espejo de
    /// <see cref="FromPointOfSale"/>. Enlazado al documento del punto de venta (<c>PosMovementDocumentPublicId</c>, único). (nuevo)
    /// </summary>
    ToPointOfSale = 14,
}

/// <summary>Qué se hace con una diferencia de arqueo (data-model §2.3): nada, cuenta por cobrar al cajero, gasto o sobrante.</summary>
public enum CountTreatment
{
    None = 0,
    CashierReceivable = 1,
    Expense = 2,
    Surplus = 3,
}

/// <summary>La clase de un arqueo: el del cierre, el sorpresivo o el diferido de una sesión olvidada (data-model §2.3). (nuevo)</summary>
public enum CashCountKind
{
    Closing = 1,
    Surprise = 2,
    Deferred = 3,

    /// <summary>
    /// 2026-12-04, <c>Caja.CorreccionDelCuadre</c> (nuevo): el arqueo con que el cajero corrige su arqueo de cierre mientras el día sigue abierto. Reemplaza
    /// al anterior (que queda con <c>ReplacedAt</c>) y en la contabilidad sólo entra la diferencia.
    /// </summary>
    Correction = 4,
}

/// <summary>El estado del día de un punto (data-model §2.1). (nuevo)</summary>
public enum CollectionPointDayStatus
{
    Open = 1,
    Closed = 2,
}

/// <summary>La clase de un ajuste de una sesión cerrada (data-model §2.5). (nuevo)</summary>
public enum SessionAdjustmentKind
{
    CountCorrection = 1,
    MeansCorrection = 2,

    /// <summary>2026-12-04 (nuevo): lo que cambia en la contabilidad cuando el cajero corrige su arqueo (sólo la diferencia con el anterior).</summary>
    CashierCountCorrection = 3,

    /// <summary>2026-12-04 (nuevo): el reverso del efecto del arqueo de cierre al reabrir la caja con una solicitud aprobada.</summary>
    ReopeningReversal = 4,
}

/// <summary>El estado del cuadre diario de una oficina (data-model §2.8). (nuevo)</summary>
public enum DailySquareStatus
{
    Squared = 1,
    Difference = 2,
    Explained = 3,
}

/// <summary>El estado de una cuenta por cobrar a un cajero (data-model §4.4). (nuevo)</summary>
public enum CashierReceivableState
{
    Open = 1,
    Collected = 2,
    WrittenOff = 3,

    /// <summary>2026-12-04 (nuevo): anulada porque el cajero corrigió su arqueo o la caja se reabrió; no se cobra.</summary>
    Cancelled = 4,
}

/// <summary>El estado de un sobrante de caja (data-model §4.4). (nuevo)</summary>
public enum CashSurplusState
{
    Liability = 1,
    MovedToIncome = 2,
    Returned = 3,

    /// <summary>2026-12-04 (nuevo): anulado porque el cajero corrigió su arqueo o la caja se reabrió.</summary>
    Cancelled = 4,
}

/// <summary>2026-12-04, <c>Caja.CorreccionDelCuadre</c>: el estado de una solicitud para reabrir una caja cerrada. (nuevo)</summary>
public enum CashSessionReopenRequestState
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    Withdrawn = 4,
}

/// <summary>La clase de un movimiento de bóveda (data-model §2.6); <see cref="RetainedCounterfeit"/> es el billete falso retenido con acta. (nuevo)</summary>
public enum VaultMovementKind
{
    SupplyToBox = 1,
    ReceiveFromBox = 2,
    RemittanceOut = 3,
    RemittanceIn = 4,
    Count = 5,
    RetainedCounterfeit = 6,

    /// <summary>El saldo de la bóveda al corte que trae la puesta en marcha (<c>recaudo.bovedas-al-corte</c>, US13): sin hecho contable. (nuevo)</summary>
    OpeningBalance = 7,

    /// <summary>
    /// 2026-12-19, <c>Caja.RechazoDeEntregasDelPuntoDeVenta</c>: el retiro de una caja del punto de venta que la caja principal (o un supervisor) rechazó
    /// porque el dinero ya estaba en la caja fuerte; entra contado por billetes, contra el puente del punto de venta. (nuevo)
    /// </summary>
    ReceiveFromPointOfSale = 8,
}

/// <summary>
/// 2026-12-19, <c>Caja.RechazoDeEntregasDelPuntoDeVenta</c>: dónde quedó el dinero de una entrega del punto de venta que la caja principal no recibió. (nuevo)
/// </summary>
public enum PosDeliveryRejectionOutcome
{
    /// <summary>Quedó en el cajón del cajero: entra como ingreso a la siguiente sesión de esa caja del punto de venta al abrirla.</summary>
    BackToRegister = 1,

    /// <summary>Está en la caja fuerte: entra a ella contado por billetes.</summary>
    Vault = 2,

    /// <summary>Nadie lo tiene: queda a cargo del cajero del punto de venta como faltante.</summary>
    ChargedToCashier = 3,
}
