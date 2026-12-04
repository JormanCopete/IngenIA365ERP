namespace IngenIA365ERP.Domain.Approvals;

/// <summary>
/// Qué se aprueba (feature 012, T33; decisiones-transversales §2.5; data-model §21). Son constantes de texto, no un
/// enum: se guardan tal cual en <c>COR_ApprovalPolicies.Subject</c> y <c>COR_ApprovalRequests.Subject</c> y la API
/// las recibe por nombre. Otro valor es <c>Validation.Invalid</c>. La tabla de sujetos de data-model §21 es la única
/// fuente de qué política rige cada uno.
/// </summary>
public static class ApprovalSubjects
{
    /// <summary>Confirmar un documento de inventario (la política del tipo; el nivel 1 forzado por monto máximo).</summary>
    public const string DocumentConfirmation = "DocumentConfirmation";

    /// <summary>Un descuento de línea sobre el tope (regla fija de un nivel si no hay política).</summary>
    public const string DiscountOverCap = "DiscountOverCap";

    /// <summary>El crédito provisional de una venta (regla fija de un nivel si no hay política; T32).</summary>
    public const string ProvisionalCredit = "ProvisionalCredit";

    /// <summary>La resolución de un faltante o sobrante de traslado.</summary>
    public const string TransferDiscrepancy = "TransferDiscrepancy";

    /// <summary>Una excepción del cruce a tres vías de compras (I5).</summary>
    public const string PurchaseMatchException = "PurchaseMatchException";

    /// <summary>
    /// Feature 014, US4 (T111; api.md §1.6 de la 014; FR-051, US4-5): un retiro o un traslado de una cuenta de captación que supera la atribución con monto
    /// <c>Lending.Accounts.Withdraw</c> del usuario que actúa. Regla fija de un nivel; lo aprueba un presente con segundo factor. (nuevo)
    /// </summary>
    public const string AccountWithdrawal = "AccountWithdrawal";

    /// <summary>
    /// Feature 014, US4 (T111; api.md §1.6 de la 014; FR-059): una consignación en efectivo que supera la atribución con monto
    /// <c>Lending.Accounts.Deposit</c> del usuario que actúa (control de efectivo). Regla fija de un nivel. (nuevo)
    /// </summary>
    public const string AccountCashDeposit = "AccountCashDeposit";

    /// <summary>
    /// Feature 015, US12 (T0061; FR-013, FR-032; api.md §1.4): una diferencia de arqueo sobre la tolerancia del medio. Regla fija de un nivel con
    /// <c>Receipts.Count.ApproveDifference</c> (con monto); lo aprueba un presente con segundo factor, otra persona. (nuevo)
    /// </summary>
    public const string CashCountDifference = "CashCountDifference";

    /// <summary>Feature 015 (T0061; FR-030): la reclasificación entre medios de un pago ya confirmado. Regla fija de un nivel con <c>Receipts.Session.Reclassify</c>. (nuevo)</summary>
    public const string CashMeansReclassification = "CashMeansReclassification";

    /// <summary>Feature 015 (T0061; FR-047, FR-192): un recibo de caja con fecha valor anterior. Regla fija de un nivel con <c>Receipts.Receipt.Backdate</c> (con monto). (nuevo)</summary>
    public const string ReceiptBackdate = "ReceiptBackdate";

    /// <summary>Feature 015 (T0061; FR-033): el ajuste de una sesión de caja cerrada. Regla fija de un nivel con <c>Receipts.Session.Adjust</c>. (nuevo)</summary>
    public const string CashSessionAdjustment = "CashSessionAdjustment";

    /// <summary>Feature 015 (T0061; FR-057): la anulación de un recibo. Regla fija de un nivel con <c>Receipts.Voiding.Approve</c> (con monto). (nuevo)</summary>
    public const string ReceiptVoiding = "ReceiptVoiding";

    /// <summary>
    /// Feature 015 (T0061; FR-013, FR-110; US12-3): la aprobación diferida de un lote de pago de Tesorería, por niveles sucesivos hasta cubrir el monto.
    /// Sin política, regla fija de un nivel con <c>Treasury.Batches.Approve</c> (con monto). (nuevo)
    /// </summary>
    public const string PaymentBatchApproval = "PaymentBatchApproval";

    /// <summary>Feature 015 (T0061; FR-207): un uso del fondo de liquidez. Regla fija de un nivel con <c>Treasury.LiquidityFund.Approve</c> (con monto). (nuevo)</summary>
    public const string LiquidityFundUse = "LiquidityFundUse";

    /// <summary>
    /// Feature 015, US6 (T0195; FR-072; nuevo, DT §2.7): la clasificación de un abono o de una partida por identificar a un concepto (rendimiento, reintegro, giro
    /// devuelto). Regla fija de un nivel con <c>Receipts.BankItems.Classify</c>; lo aprueba otra persona, presente.
    /// </summary>
    public const string BankItemClassification = "BankItemClassification";

    /// <summary>
    /// Feature 015, US6 (T0195; FR-073; nuevo, DT §2.7): llevar a ingreso una partida vencida, una decisión registrada que nunca es automática. Regla fija de un nivel
    /// con <c>Receipts.UnidentifiedItems.MoveToIncome</c>.
    /// </summary>
    public const string UnidentifiedItemToIncome = "UnidentifiedItemToIncome";

    /// <summary>
    /// Feature 015, R1 (fase 26; FR-055, FR-061; nuevo, DT §2.7): el egreso vario de caja y la anulación de un egreso de caja. Regla fija de un nivel con
    /// <c>Receipts.Disbursements.Approve</c> (con monto); lo aprueba otra persona, presente.
    /// </summary>
    public const string CashDisbursementApproval = "CashDisbursementApproval";

    /// <summary>
    /// Feature 015, T1 (fase 33; FR-104; nuevo, DT §2.7): un traslado entre cuentas propias, con aprobación diferida por niveles hasta cubrir el monto. Sin política, regla
    /// fija de un nivel con <c>Treasury.Transfers.Approve</c> (con monto).
    /// </summary>
    public const string TreasuryTransfer = "TreasuryTransfer";

    /// <summary>
    /// Feature 015, T1 (fase 34; FR-208; nuevo, DT §2.7): el alta o el retiro de un firmante o de un token de una cuenta propia, con su acta. Regla fija de un nivel con
    /// <c>Treasury.Signers.Approve</c>; lo aprueba otra persona.
    /// </summary>
    public const string BankAccountAuthorityChange = "BankAccountAuthorityChange";

    /// <summary>
    /// Decisión del dueño del 2026-11-12: vender a crédito a un deudor con más mora que la tolerancia de Cartera cuando la política
    /// <c>Cupo.PoliticaDeMoraParaVender</c> es «Aprobacion». Regla fija de un nivel con <c>Inventory.Sales.AuthorizeCreditInArrears</c>; lo aprueba un
    /// supervisor presente con su segundo factor, otra persona que quien cobra. (nuevo)
    /// </summary>
    public const string CreditInArrears = "CreditInArrears";

    /// <summary>
    /// 2026-11-16 (pedido del dueño; feature 024, fase 3): poner en firme (o reprocesar) un proceso de causación de Cartera. Regla fija de un nivel con
    /// <c>Lending.AccrualProcesses.Confirm</c>; lo aprueba otra persona, presente con su passkey o su TOTP, en el equipo de quien lo pide. (nuevo)
    /// </summary>
    public const string LendingAccrualProcess = "LendingAccrualProcess";

    /// <summary>
    /// 2026-12-04 (pedido del dueño; feature 035): aplicar una nota de ajuste de cartera. Regla fija de un nivel con <c>Lending.Adjustments.Approve</c> y el
    /// monto máximo del permiso (<c>SEC_PermissionAmountLimits</c>); la aprueba otra persona salvo <c>Ajustes.UnaPersonaHaceTodo</c>. (nuevo)
    /// </summary>
    public const string AdjustmentNote = "AdjustmentNote";

    /// <summary>
    /// Los cinco de data-model §21, en su orden, los dos de captaciones de la feature 014, los de Recaudo y Tesorería de la 015 (doce, con los dos de T1),
    /// la venta a crédito con mora y el proceso de causación de Cartera (feature 024).
    /// </summary>
    public static readonly IReadOnlyList<string> Todos =
        [DocumentConfirmation, DiscountOverCap, ProvisionalCredit, TransferDiscrepancy, PurchaseMatchException, AccountWithdrawal, AccountCashDeposit,
            CashCountDifference, CashMeansReclassification, ReceiptBackdate, CashSessionAdjustment, ReceiptVoiding, PaymentBatchApproval, LiquidityFundUse,
            BankItemClassification, UnidentifiedItemToIncome, CashDisbursementApproval, TreasuryTransfer, BankAccountAuthorityChange, CreditInArrears,
            LendingAccrualProcess, AdjustmentNote];

    /// <summary>Si el texto es uno de los sujetos, escrito exacto (distingue mayúsculas).</summary>
    public static bool EsValido(string? sujeto) => sujeto is not null && Todos.Contains(sujeto, StringComparer.Ordinal);
}

/// <summary>
/// De qué es una solicitud (<c>COR_ApprovalRequests.SourceType</c>; data-model §21). Cada historia registra un
/// <c>IFuenteDeAprobacion</c> por el suyo. (nuevo)
/// </summary>
public static class ApprovalSourceTypes
{
    public const string InventoryDocument = "InventoryDocument";
    public const string DocumentLineDiscount = "DocumentLineDiscount";
    public const string DocumentPayment = "DocumentPayment";
    public const string TransferDiscrepancy = "TransferDiscrepancy";
    public const string PurchaseMatchLine = "PurchaseMatchLine";

    /// <summary>Feature 014, US4 (T111): un retiro, un traslado o una consignación en efectivo de una cuenta de captación sobre la atribución. (nuevo)</summary>
    public const string MemberAccountOperation = "MemberAccountOperation";

    /// <summary>Feature 015 (T0061): una operación de Recaudo con aprobador presente (arqueo, reclasificación, fecha valor, ajuste, anulación). (nuevo)</summary>
    public const string ReceiptsOperation = "ReceiptsOperation";

    /// <summary>Feature 015 (T0061): un documento de Tesorería con aprobación diferida (lote de pago, uso del fondo de liquidez). (nuevo)</summary>
    public const string TreasuryDocument = "TreasuryDocument";

    /// <summary>
    /// Decisión del dueño del 2026-11-12: la autorización de vender a crédito a un deudor con mora (sujeto <see cref="ApprovalSubjects.CreditInArrears"/>).
    /// Se pide antes de cobrar, desde el panel de pago; su <c>SourcePublicId</c> es propio de la solicitud y su huella fija persona, valor, línea, fecha y
    /// días de mora. (nuevo)
    /// </summary>
    public const string SaleCreditInArrears = "SaleCreditInArrears";

    /// <summary>
    /// 2026-11-16 (pedido del dueño; feature 024, fase 3): un proceso de causación de Cartera (<c>LND_AccrualProcesses</c>) que se pone en firme o se
    /// reprocesa; su huella es la del borrador calculado. (nuevo)
    /// </summary>
    public const string LendingAccrualProcess = "LendingAccrualProcess";

    /// <summary>2026-12-04 (feature 035): una nota de ajuste de cartera (<c>AJU_AdjustmentNotes</c>); su huella es la de la revisión. (nuevo)</summary>
    public const string AdjustmentNote = "AdjustmentNote";
}
