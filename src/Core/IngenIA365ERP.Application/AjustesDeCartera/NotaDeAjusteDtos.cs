using IngenIA365ERP.Domain.Enums.Adjustments;

namespace IngenIA365ERP.Application.AjustesDeCartera;

// 2026-12-04 (feature 035, pedido del dueño): lo que entra y sale de /api/lending/adjustments. Los enums entran por nombre o número; los de salida van como
// texto (el nombre del enum) para que la pantalla no los duplique. (nuevos)

/// <summary>El encabezado de la nota: fecha valor, oficina, motivo, justificación y soporte.</summary>
public sealed record AdjustmentNoteHeaderInput(
    DateOnly ValueDate,
    Guid BranchPublicId,
    Guid? ReasonPublicId,
    string Description,
    Guid? SupportAttachmentPublicId = null);

/// <summary>
/// Una fila de la grilla (o del plano, ya con la persona resuelta). El producto se dice por su <c>PublicId</c> o por su número; la cuenta contable por su
/// <c>PublicId</c> o su código; el concepto por su <c>PublicId</c> o su código. Una factura va por su número en <see cref="ProductNumber"/>.
/// 2026-12-09 (entrega E): <see cref="CrossDocumentType"/> es el tipo del documento cruce de una línea contable (el código de Contabilidad); vacío = <c>OT</c>.
/// </summary>
public sealed record AdjustmentLineInput(
    Guid PersonPublicId,
    AdjustmentLineKind Kind,
    AdjustmentOperation Operation,
    decimal Amount,
    Guid? ProductPublicId = null,
    string? ProductNumber = null,
    Guid? MiscConceptPublicId = null,
    string? MiscConceptCode = null,
    int? LoanModality = null,
    int? AccountModality = null,
    Guid? AccountPublicId = null,
    string? AccountCode = null,
    Guid? ThirdPartyPersonPublicId = null,
    Guid? CostCenterPublicId = null,
    Guid? AccountBranchPublicId = null,
    string? CrossDocument = null,
    string? Detail = null,
    string? CrossDocumentType = null);

/// <summary>Una línea de la nota como la ve la pantalla, con lo que produjo si ya se aplicó.</summary>
/// <remarks>
/// 2026-12-11: una línea contable trae las reglas de su cuenta como están hoy (<see cref="AccountRules"/>). La pantalla las tomaba de la lista de cuentas
/// que leyó al abrir; una cuenta habilitada para Ajustes después no estaba en ella, la línea quedaba sin reglas y desaparecía el centro de costo que
/// la cuenta exigía, así que la revisión rechazaba la nota sin forma de corregirla.
/// </remarks>
public sealed record AdjustmentNoteLineDto(
    int Ordinal,
    Guid PersonPublicId,
    string PersonDocument,
    string PersonName,
    string Kind,
    string Operation,
    string Side,
    decimal Amount,
    Guid? ProductPublicId,
    string? ProductNumber,
    Guid? MiscConceptPublicId,
    string? MiscConceptCode,
    string? MiscConceptName,
    int? LoanModality,
    int? AccountModality,
    Guid? AccountPublicId,
    string? AccountCode,
    string? AccountName,
    Guid? ThirdPartyPersonPublicId,
    string? ThirdPartyName,
    Guid? CostCenterPublicId,
    string? CostCenterName,
    Guid? AccountBranchPublicId,
    string? AccountBranchName,
    string? CrossDocument,
    string? Detail,
    Guid? ReceiptPublicId,
    string? ReceiptNumber,
    Guid? CreditBalancePublicId,
    string? CrossDocumentType = null,
    CuentaDeAjusteDto? AccountRules = null);

/// <summary>Lo que la persona puede hacer con la nota ahora (lo decide el servidor).</summary>
public sealed record AccionesDeLaNotaDto(
    bool CanEdit,
    bool CanReview,
    bool CanSubmit,
    bool CanApprove,
    bool CanWithdraw,
    bool CanVoid,
    bool CanDiscard);

/// <summary>La nota completa.</summary>
public sealed record AdjustmentNoteDto(
    Guid PublicId,
    string Number,
    string Status,
    DateOnly ValueDate,
    Guid BranchPublicId,
    string BranchName,
    Guid? ReasonPublicId,
    string? ReasonCode,
    string? ReasonName,
    string Description,
    Guid? SupportAttachmentPublicId,
    decimal TotalAmount,
    int LineCount,
    string? ContentSha256,
    DateTime? ReviewedAt,
    Guid? ApprovalRequestPublicId,
    string? RejectionReason,
    string PreparedBy,
    DateTime CreatedAt,
    string? ApprovedByName,
    string? ApprovalMethod,
    DateTime? AppliedAt,
    Guid? AccountingDocumentPublicId,
    string? VoucherNumber,
    string? VoidReason,
    DateOnly? VoidDate,
    DateTime? VoidedAt,
    Guid? VoidAccountingDocumentPublicId,
    IReadOnlyList<AdjustmentNoteLineDto> Lines,
    AccionesDeLaNotaDto Actions);

/// <summary>Una nota en la lista.</summary>
public sealed record AdjustmentNoteListItemDto(
    Guid PublicId,
    string Number,
    string Status,
    DateOnly ValueDate,
    string BranchName,
    string? ReasonName,
    string Description,
    decimal TotalAmount,
    int LineCount,
    string PreparedBy,
    DateTime CreatedAt,
    DateTime? AppliedAt,
    string? VoucherNumber);

/// <summary>Un problema de la revisión: la línea (nula si es del encabezado o de la persona), el campo, el código y el mensaje; los avisos no bloquean.</summary>
public sealed record ProblemaDeLaNotaDto(int? Line, string Field, string Code, string Message, bool Blocking = true);

/// <summary>El cuadre de una persona: lo que la nota le carga (débitos) y le abona (créditos). La nota cuadra si cada persona cuadra.</summary>
public sealed record CuadreDePersonaDto(Guid PersonPublicId, string Document, string Name, decimal Debits, decimal Credits, decimal Difference);

/// <summary>Una línea del comprobante que la nota va a contabilizar (las cuentas elegidas y el puente por persona).</summary>
public sealed record LineaDeComprobanteDto(string AccountCode, string AccountName, decimal Debit, decimal Credit, string? ThirdParty, string? CrossDocument,
    string? Detail, bool IsBridge);

/// <summary>Un recibo sin caja que la nota va a emitir: uno por persona con créditos, cuentas, facturas o conceptos.</summary>
public sealed record ReciboPrevistoDto(Guid PersonPublicId, string PersonName, decimal Amount, int Parts);

/// <summary>
/// La revisión de la nota (FR-006): los problemas (bloqueantes y avisos), el cuadre por persona, los recibos y el comprobante previstos, y la huella si no hay
/// nada que bloquee. <see cref="Simulated"/> dice si los contratos de Cartera, Captaciones y Recaudo aceptaron la nota en una simulación que no deja nada.
/// </summary>
public sealed record RevisionDeLaNotaDto(
    bool CanSubmit,
    IReadOnlyList<ProblemaDeLaNotaDto> Problems,
    IReadOnlyList<CuadreDePersonaDto> Persons,
    IReadOnlyList<ReciboPrevistoDto> Receipts,
    IReadOnlyList<LineaDeComprobanteDto> Voucher,
    string? VoucherTypeCode,
    decimal TotalDebits,
    decimal TotalCredits,
    int LineCount,
    string? ContentSha256,
    bool Simulated);

/// <summary>Un motivo de ajuste.</summary>
public sealed record AdjustmentReasonDto(
    Guid PublicId,
    string Code,
    string Name,
    string? Description,
    Guid? ProposedAccountPublicId,
    string? ProposedAccountCode,
    string? ProposedAccountName,
    bool RequiresSupport,
    bool IsActive);

/// <summary>Lo que se escribe de un motivo.</summary>
public sealed record AdjustmentReasonInput(
    string Code,
    string Name,
    string? Description,
    Guid? ProposedAccountPublicId,
    bool RequiresSupport,
    bool IsActive = true);

/// <summary>Un producto de la persona para la grilla: crédito, cuenta, factura, saldo a favor o anticipo, con su saldo.</summary>
public sealed record ProductoDeLaPersonaDto(string Kind, Guid? PublicId, string Number, string Description, decimal Balance, Guid? MiscConceptPublicId = null)
{
    /// <summary>2026-12-08 (entrega D): de un crédito, lo exigible hoy, lo vencido, los días de mora y la cuota del ciclo, para la ventana de estado de cuenta. (nuevo)</summary>
    public decimal? DueToday { get; init; }

    public decimal? PastDue { get; init; }

    public int? DaysPastDue { get; init; }

    public decimal? CycleInstallment { get; init; }

    /// <summary>
    /// 2026-12-09 (entrega E): de una cuenta de aportes o ahorro, lo pendiente de sus cuotas exigibles a hoy (el contrato de cuentas), para sugerir la
    /// modalidad «Cuotas»; nulo si no tiene cuotas. (nuevo)
    /// </summary>
    public decimal? PendingInstallments { get; init; }
}

/// <summary>Lo que la grilla ofrece para una persona: sus productos y su saldo a favor.</summary>
public sealed record OpcionesDeLaPersonaDto(Guid PersonPublicId, string Document, string Name, IReadOnlyList<ProductoDeLaPersonaDto> Products);

/// <summary>Una cuenta contable que la nota puede usar (de movimiento, activa y habilitada para Ajustes).</summary>
/// <remarks>2026-12-08 (entrega D): también la naturaleza y si exige sucursal o base, para el buscador de cuentas de la grilla.</remarks>
public sealed record CuentaDeAjusteDto(Guid PublicId, string Code, string Name, bool RequiresThirdParty, bool RequiresCrossDocument, bool RequiresCostCenter,
    string Nature = "", bool RequiresBranch = false, bool RequiresTaxBase = false);
