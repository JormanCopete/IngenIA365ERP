namespace IngenIA365ERP.Domain.Enums.Lending;

// Crédito, libro, operaciones y numeración de Cartera (feature 013, T0201; decisiones-transversales §2.7; data-model §9.1 y
// parte 1 §10, C65). Se guardan por su número; un valor nunca se renumera (EnumeracionesDeCarteraTests).

/// <summary>Concepto de saldo de un crédito (M). <c>Advance</c> y <c>CreditBalance</c> son pasivos con el deudor.</summary>
public enum LoanConcept
{
    Principal = 1,
    CurrentInterest = 2,
    DefaultInterest = 3,
    CurrentInterestInSuspense = 4,
    DefaultInterestInSuspense = 5,
    Insurance = 6,
    CollectionFee = 7,
    OtherCharge = 8,
    Advance = 9,
    CreditBalance = 10,

    /// <summary>
    /// 2026-11-16 (pedido del dueño; feature 024, fase 2): la cuota de <b>administración</b> de la línea (<c>InsuranceKind.Administration</c>), en su
    /// propio concepto: se causa como el seguro (al vencer o diaria, su <c>AccrualTiming</c>), tiene su rubro en la prelación y es ingreso de la
    /// cooperativa (<c>AdministracionCausada</c>: cargo por cobrar contra ingreso). Los créditos desembolsados antes la llevan como seguro. (nuevo)
    /// </summary>
    Administration = 11,

    // 2026-11-16 (pedido del dueño; feature 024, fase 4): lo <b>reconocido al inicio del ciclo y todavía no causado</b> de la cuota del período, por rubro y
    // por cómo se reconoció (Causacion.InicioDelCiclo.Reconocimiento, sellado en el concepto). No es deuda ni entra en los saldos de la reconstrucción
    // (EstadoDelCredito.Reconocidos): contablemente es parte de la cuenta por cobrar del rubro, contra el ingreso diferido (los tres primeros) o contra lo
    // mismo que su causación (los «Direct»). Lo escribe sólo RegistroDeCartera y lo reproduce la reconstrucción (ConceptosReconocidos). (nuevo)

    /// <summary>Interés corriente reconocido contra ingreso diferido, por causar.</summary>
    RecognizedInterest = 12,

    /// <summary>Seguro reconocido contra ingreso diferido, por causar.</summary>
    RecognizedInsurance = 13,

    /// <summary>Administración reconocida contra ingreso diferido, por causar.</summary>
    RecognizedAdministration = 14,

    /// <summary>Interés corriente reconocido directo al ingreso, por causar.</summary>
    RecognizedInterestDirect = 15,

    /// <summary>Seguro reconocido directo (contra el seguro por pagar), por causar.</summary>
    RecognizedInsuranceDirect = 16,

    /// <summary>Administración reconocida directo al ingreso, por causar.</summary>
    RecognizedAdministrationDirect = 17,

    /// <summary>
    /// 2026-12-14 (pedido del dueño): interés corriente en suspenso reconocido en cuentas de orden, por causar. El proceso del período reconoce también el de
    /// los créditos con la causación suspendida, pero en orden (nunca al ingreso: la norma no lo admite); la causación en suspenso de cada día lo consume. (nuevo)
    /// </summary>
    RecognizedInterestInSuspense = 18,
}

/// <summary>Clase de una fila del libro (<c>LND_LoanTransactions</c>, M).</summary>
public enum LoanTransactionKind
{
    Disbursement = 1,
    OpeningBalance = 2,
    Accrual = 3,
    AccrualAdjustment = 4,
    SuspenseReclassification = 5,
    PaymentAllocation = 6,
    PaymentReallocation = 7,
    AdvanceReceived = 8,
    AdvanceApplied = 9,
    CreditBalanceRecognized = 10,
    CreditBalanceSettled = 11,
    Charge = 12,
    Waiver = 13,
    CommercialAdjustment = 14,
    WriteOff = 15,
    Recovery = 16,

    /// <summary>
    /// K3 (T0874; data-model §9.1, §5.1): la capitalización de una novedad. En el crédito que capitaliza, <c>−</c> el interés de cada concepto y
    /// cuota que pasa a capital y <c>+Principal</c> sin cuota por el total (el plan nuevo lo reparte); en una novación o refinanciación, el
    /// <c>−</c> va en el crédito anterior y el <c>+Principal</c> en el enlazado. (nuevo)
    /// </summary>
    Capitalization = 17,

    /// <summary>
    /// K3 (T0874): el saldo que el crédito anterior de una novación o refinanciación traslada al enlazado: <c>−</c> cada concepto y cuota que
    /// queda, para que el anterior termine en cero. (nuevo)
    /// </summary>
    TransferToLinkedLoan = 18,

    /// <summary>
    /// K3 (T0874): lo que recibe el crédito enlazado de una novación o refinanciación: <c>+Principal</c> sin cuota por el capital trasladado y
    /// <c>+</c> los demás conceptos en su primera cuota (anticipo y saldo a favor, sin cuota). (nuevo)
    /// </summary>
    TransferFromLinkedLoan = 19,

    /// <summary>
    /// K6b (T1054, T1056; FR-024, D18, pregunta E12): la <b>corrección monetaria</b> de un crédito en UVR. Cada día valor, lo que cambió el valor en
    /// pesos de lo que se debe en UVR (capital y demás conceptos de la cuota) por el cambio de la UVR del día, sin contar lo que causó ni lo que
    /// movieron las operaciones: <c>U(saldo en UVR × UVR del día) − U(saldo en UVR de la víspera × UVR de la víspera) − lo causado − lo movido</c>.
    /// La escribe la causación diaria y la lleva a Contabilidad el hecho <c>CorreccionMonetariaUvrCausada</c>. (nuevo)
    /// </summary>
    MonetaryCorrection = 20,

    /// <summary>
    /// 2026-11-16 (pedido del dueño; <c>Pagos.InteresesAlPagarAntesDelVencimiento</c> = «CuotaCompleta»): el interés de la cuota en curso que la
    /// causación diaria todavía no había causado y que se cobra al <b>cancelar</b> el crédito antes de su vencimiento. La escribe el pago que cancela,
    /// en su fecha valor y antes de sus líneas (<c>+</c> en la corriente de esa cuota, o en su suspenso), y la lleva a Contabilidad el acompañante
    /// <c>AjusteDeCausacionPorFechaValor</c> del <c>PagoAplicado</c>: es causación (<c>LibroTeorico.EsDeCausacion</c>). Sólo fuera del tope legal del
    /// prepago sin penalidad y nunca en vivienda. (nuevo)
    /// </summary>
    UnaccruedInstallmentInterest = 21,

    /// <summary>
    /// 2026-11-16 (pedido del dueño; feature 024, fase 4): el <b>reconocimiento al inicio del ciclo</b> de la cuota del período: <c>+</c> lo que la cuota va a
    /// causar desde ese día hasta su vencimiento, en el concepto reconocido de su rubro (<c>RecognizedInterest</c>… o su variante <c>…Direct</c>). Lo
    /// escribe el ciclo diario (concepto en «Automatica») o el proceso de causación <c>PeriodRecognition</c> (en «Manual»), y es la entrada determinística
    /// de la reconstrucción (<c>EntradaDeReconstruccion.Reconocimientos</c>). Lo lleva el hecho <c>CuotaReconocida</c>. No es causación: la causación del
    /// día lo consume (filas <see cref="Accrual"/> negativas en el concepto reconocido). (nuevo)
    /// </summary>
    PeriodRecognition = 22,

    /// <summary>
    /// 2026-11-16 (feature 024, fase 4): lo reconocido que no se llegó a causar y se devuelve (<c>−</c> en el concepto reconocido) el día que se cierra el
    /// reconocimiento: al vencer la cuota o, si antes, el día que una operación cancela el crédito (entonces la escribe esa operación). Es causación
    /// (<c>LibroTeorico.EsDeCausacion</c>). (nuevo)
    /// </summary>
    RecognitionRelease = 23,

    /// <summary>
    /// 2026-11-24 (feature 025, fase 3, HU1; D1): el <b>interés del período al corte</b> de un crédito cargado: lo que la primera cuota posterior al corte
    /// dejó por fuera (del vencimiento anterior al corte), <c>+</c> en el interés corriente de la <b>primera cuota sin vencer</b> a la fecha de firma, sin
    /// mora. Lo escribe sólo <c>RegistroDeCartera</c> (el proceso de causación <c>CutoverRecalculation</c>) y es entrada de la reconstrucción
    /// (<c>EntradaDeReconstruccion.AjustesDelCorte</c>). Lo lleva el hecho <c>InteresDelCorte</c>. Es causación (<c>LibroTeorico.EsDeCausacion</c>). (nuevo)
    /// </summary>
    CutoverInterestAdjustment = 24,
}

/// <summary>Clase de una operación (<c>LND_LoanOperations</c>, M, FR-048, FR-142).</summary>
public enum LoanOperationKind
{
    Disbursement = 1,
    OpeningBalance = 2,
    Payment = 3,
    PaymentReversal = 4,
    DisbursementReversal = 5,
    RateReset = 6,
    TermsChange = 7,
    Charge = 8,
    Waiver = 9,
    CommercialAdjustment = 10,
    WriteOff = 11,
    PreferenceChange = 12,
    CreditBalanceResolution = 13,
    ProvisionalCollection = 14,

    /// <summary>
    /// 2026-11-29 (pedido del dueño): los <b>ciclos pagados al corte</b> de un crédito migrado y ya activado —cuotas que el deudor pagó por
    /// adelantado en el sistema anterior: el saldo cargado ya las descuenta, pero el plan migrado quedó con la siguiente cuota pendiente en el mes del
    /// ciclo pagado—. Corre el plan migrado tantos períodos como ciclos pagados (el interés arranca en el inicio del período corrido) y, si la
    /// activación sumó el interés del período completo, lo reversa con un ajuste del corte negativo. Lo escribe la plantilla
    /// <c>lending.prepaid-cycles-at-cutoff</c>. (nuevo)
    /// </summary>
    PrepaidCyclesAtCutoff = 15,

    /// <summary>
    /// 2026-12-02 (pedido del dueño, COOFLOPAL): la <b>corrección de un crédito de la carga</b> ya activado, cuando el plano traía otra cosa: el primer
    /// vencimiento (las cuotas pendientes se corren a él) y el interés corriente que se cargó (se quita como saldo inicial, sin hecho contable, igual que
    /// la anulación de la carga). La tasa en cero va en una versión de condiciones <c>CutoverCorrection</c>. Lo escribe la plantilla
    /// <c>lending.migrated-load-corrections</c>. (nuevo)
    /// </summary>
    MigratedLoadCorrection = 16,
}

/// <summary>Estado del crédito (spec, Key Entities; data-model §8.1).</summary>
public enum LoanStatus
{
    PendingDisbursement = 1,
    Active = 2,
    PaidOff = 3,
    WrittenOff = 4,
    Voided = 5,
    Novated = 6,
}

/// <summary>Por qué camino nació el crédito.</summary>
public enum LoanOrigin
{
    Origination = 1,
    Commercial = 2,
    Migration = 3,

    /// <summary>2026-11-25 (feature 026): la obligación nace de una corrida de cargos masivos, sin solicitud ni giro. (nuevo)</summary>
    BulkCharge = 4,
}

/// <summary>Estado de la obligación de una venta que Cartera responde a Comercial (estados de <c>ObligacionCreada</c>, T18).</summary>
public enum SaleObligationStatus
{
    Validated = 1,
    ValidationFailed = 2,
    Migrated = 3,
    CancelledBeforeCutoff = 4,
}

/// <summary>Vínculo de un crédito con su origen (<c>LND_Loans.OriginLinkKind</c>): reemplazo de Comercial (K1), novación y refinanciación (K3).</summary>
public enum LoanLinkKind
{
    Replacement = 1,
    Novation = 2,
    Refinancing = 3,
}

/// <summary>
/// Causa de una versión de condiciones (<c>LND_LoanTermsVersions.Cause</c>). 5 a 10 nacen con K3. El traslado de pagaduría y el
/// cambio de forma de pago no son versión de condiciones: son un vínculo nuevo en <c>LND_LoanPayrollLinks</c> (C44).
/// </summary>
public enum TermsVersionCause
{
    Origination = 1,
    CommercialSale = 2,
    Migration = 3,
    RateReset = 4,
    Restructuring = 5,
    Modification = 6,
    Extension = 7,
    PaymentDateChange = 8,
    RateChange = 9,
    Novation = 10,

    /// <summary>2026-11-24 (pedido del dueño): el cambio de plazo de un crédito sin pagos ni causación; no es modificación ni reestructuración. (nuevo)</summary>
    TermCorrection = 11,
    /// <summary>
    /// 2026-11-24 (feature 025, fase 3, HU3; D2): la corrección de la tasa de un crédito cargado a su mensual vencida redonda, con vigencia desde el
    /// corte (la escribe el proceso de causación <c>CutoverRecalculation</c>). (nuevo)
    /// </summary>
    CutoverCorrection = 12,

    /// <summary>2026-11-25 (feature 026): las condiciones de una obligación nacida de una corrida de cargos masivos. (nuevo)</summary>
    BulkCharge = 13,

    /// <summary>
    /// 2026-12-11 (decisión del dueño): la corrección de la <b>tasa de mora fija</b> de un crédito vivo con vigencia desde una fecha valor (la escribe la
    /// corrida <c>DefaultRateCorrection</c>). Copia la versión vigente con <c>DefaultRateKind = Fixed</c> y la tasa nueva; la reconstrucción la aplica
    /// <b>día por día</b> desde su <c>EffectiveValueDate</c> (<c>CondicionesDeCredito.CorreccionesDeMora</c>), así los días anteriores no cambian. (nuevo)
    /// </summary>
    DefaultRateCorrection = 14,
}

/// <summary>Forma de un tramo de desembolso; <c>InKind</c> es la venta de Comercial y nunca emite orden de giro.</summary>
public enum DisbursementForm
{
    Transfer = 1,
    Check = 2,
    ThirdPartyPayment = 3,
    InKind = 4,

    /// <summary>2026-11-25 (feature 026): el cargo masivo; no gira dinero ni emite orden: la contrapartida la pone la matriz contable. (nuevo)</summary>
    Charge = 5,
}

/// <summary>Estado de una orden de giro (FR-045; data-model §8.4).</summary>
public enum DisbursementOrderStatus
{
    Issued = 1,
    Disbursed = 2,
    Rejected = 3,
    CheckNotCashed = 4,
    Voided = 5,
}

/// <summary>Estado de una reserva de número de Comercial (PM-10, T22).</summary>
public enum LoanNumberReservationStatus
{
    Reserved = 1,
    Used = 2,
    Released = 3,
    Expired = 4,
}

/// <summary>
/// Qué numera una fila de <c>LND_NumberSequences</c> (C48). <c>PayrollDeductionFile</c> es de K2 y <c>RegulatoryFile</c> de K5; K3 (T0878, T0884) suma la
/// novedad y la condonación (columna entera: sin migración).
/// </summary>
public enum LendingNumberKind
{
    Loan = 1,
    Operation = 2,
    Application = 3,
    DisbursementOrder = 4,
    DisbursementFile = 5,
    SessionMinutes = 6,
    IssuedDocument = 7,
    PayrollDeductionFile = 8,
    RegulatoryFile = 9,
    LoanNovelty = 10,
    Waiver = 11,

    /// <summary>K3 (US14, T0906): el lote de castigo (columna entera: sin migración).</summary>
    WriteOffBatch = 12,

    /// <summary>K3 (US14, T0912): la evaluación de cartera (columna entera: sin migración).</summary>
    PortfolioEvaluation = 13,

    /// <summary>K4 (US12, T0946): el acuerdo de pago (columna entera: sin migración).</summary>
    PaymentAgreement = 14,

    /// <summary>K4 (US12, T0947): el proceso de cobro jurídico (columna entera: sin migración).</summary>
    LegalProcess = 15,

    // Feature 014 (T014; data-model §1.3 con los valores de research E03: 10 a 15 ya eran de la 013).

    /// <summary>El número de una cuenta de captación o de aportes, por línea (<c>ScopeKey</c> = código de la línea).</summary>
    MemberAccount = 16,

    /// <summary>El comprobante de una operación de cuenta (<c>ScopeKey</c> = nombre de <c>MemberAccountOperationKind</c>).</summary>
    MemberAccountOperation = 17,

    /// <summary>El radicado del retiro del asociado.</summary>
    MembershipWithdrawal = 18,

    /// <summary>Una distribución de la asamblea (revalorización, excedentes, amortización).</summary>
    AssemblyDistribution = 19,

    /// <summary>Un caso de fallecimiento del titular.</summary>
    DeceasedHolderCase = 20,

    /// <summary>2026-11-16 (pedido del dueño; feature 024, fase 3): el proceso de causación (<c>PCA-</c>; columna entera: sin migración).</summary>
    AccrualProcess = 21,

    /// <summary>2026-11-25 (pedido del dueño; feature 026): la corrida de cargos masivos (<c>CGM-</c>; columna entera: sin migración).</summary>
    BulkChargeRun = 22,

    /// <summary>2026-12-01 (pedido del dueño): la corrida masiva de aportes (<c>APM-</c>; columna entera: sin migración).</summary>
    ContributionBulkRun = 23,

    /// <summary>2026-12-04 (feature 035): la nota de ajuste de cartera (<c>AJ-</c>; columna entera: sin migración).</summary>
    AdjustmentNote = 24,
}
