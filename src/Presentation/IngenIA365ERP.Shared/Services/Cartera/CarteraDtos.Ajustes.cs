namespace IngenIA365ERP.Shared.Services.Cartera;

// 2026-12-04 (feature 035, pedido del dueño): lo que la pantalla de notas de ajuste de cartera lee y escribe en /api/lending/adjustments. Las clases y
// operaciones viajan por nombre (el servidor las acepta por nombre o número y las devuelve como texto). (nuevos)

public sealed record EncabezadoDeNotaDeAjusteRequest(DateOnly ValueDate, Guid BranchPublicId, Guid? ReasonPublicId, string Description,
    Guid? SupportAttachmentPublicId = null);

public sealed record LineaDeNotaDeAjusteRequest(
    Guid PersonPublicId,
    string Kind,
    string Operation,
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

public sealed record LineasDeNotaDeAjusteRequest(IReadOnlyList<LineaDeNotaDeAjusteRequest> Lines);

public sealed record HuellaDeNotaDeAjusteRequest(string ExpectedContentSha256, string? Reason = null);

public sealed record MotivoDeNotaDeAjusteRequest(string? Reason);

public sealed record LineaDeNotaDeAjusteDto(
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

public sealed record AccionesDeNotaDeAjusteDto(bool CanEdit, bool CanReview, bool CanSubmit, bool CanApprove, bool CanWithdraw, bool CanVoid, bool CanDiscard);

public sealed record NotaDeAjusteDto(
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
    IReadOnlyList<LineaDeNotaDeAjusteDto> Lines,
    AccionesDeNotaDeAjusteDto Actions);

public sealed record NotaDeAjusteEnListaDto(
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

public sealed record ProblemaDeNotaDeAjusteDto(int? Line, string Field, string Code, string Message, bool Blocking = true);

public sealed record CuadreDePersonaEnNotaDto(Guid PersonPublicId, string Document, string Name, decimal Debits, decimal Credits, decimal Difference);

public sealed record LineaDeComprobanteDeNotaDto(string AccountCode, string AccountName, decimal Debit, decimal Credit, string? ThirdParty, string? CrossDocument,
    string? Detail, bool IsBridge);

public sealed record ReciboPrevistoDeNotaDto(Guid PersonPublicId, string PersonName, decimal Amount, int Parts);

public sealed record RevisionDeNotaDeAjusteDto(
    bool CanSubmit,
    IReadOnlyList<ProblemaDeNotaDeAjusteDto> Problems,
    IReadOnlyList<CuadreDePersonaEnNotaDto> Persons,
    IReadOnlyList<ReciboPrevistoDeNotaDto> Receipts,
    IReadOnlyList<LineaDeComprobanteDeNotaDto> Voucher,
    string? VoucherTypeCode,
    decimal TotalDebits,
    decimal TotalCredits,
    int LineCount,
    string? ContentSha256,
    bool Simulated);

public sealed record MotivoDeAjusteDto(
    Guid PublicId,
    string Code,
    string Name,
    string? Description,
    Guid? ProposedAccountPublicId,
    string? ProposedAccountCode,
    string? ProposedAccountName,
    bool RequiresSupport,
    bool IsActive);

public sealed record MotivoDeAjusteRequest(string Code, string Name, string? Description, Guid? ProposedAccountPublicId, bool RequiresSupport, bool IsActive = true);

public sealed record ProductoDePersonaEnAjusteDto(string Kind, Guid? PublicId, string Number, string Description, decimal Balance, Guid? MiscConceptPublicId = null)
{
    public decimal? DueToday { get; init; }

    public decimal? PastDue { get; init; }

    public int? DaysPastDue { get; init; }

    public decimal? CycleInstallment { get; init; }

    /// <summary>2026-12-09 (entrega E): de una cuenta, lo pendiente de sus cuotas exigibles; nulo sin cuotas.</summary>
    public decimal? PendingInstallments { get; init; }
}

public sealed record OpcionesDePersonaEnAjusteDto(Guid PersonPublicId, string Document, string Name, IReadOnlyList<ProductoDePersonaEnAjusteDto> Products);

public sealed record CuentaDeAjusteDto(Guid PublicId, string Code, string Name, bool RequiresThirdParty, bool RequiresCrossDocument, bool RequiresCostCenter,
    string Nature = "", bool RequiresBranch = false, bool RequiresTaxBase = false);

public sealed record ColumnaDeGuiaDto(string Sheet, string Name, bool Required, string Type, string Rules, string Example);

public sealed record GuiaDePlantillaDto(string Key, string Name, IReadOnlyList<string> Steps, IReadOnlyList<ColumnaDeGuiaDto> Columns);

/// <summary>Los textos de las notas de ajuste: estados, clases y operaciones como los lee la persona, y qué operaciones admite cada clase.</summary>
public static class TextosDeNotasDeAjuste
{
    public const string Borrador = "Draft";
    public const string PorAprobar = "PendingApproval";
    public const string Aplicada = "Applied";
    public const string Anulada = "Voided";
    public const string Descartada = "Discarded";

    public static string Estado(string? estado) => estado switch
    {
        Borrador => "Borrador",
        PorAprobar => "Por aprobar",
        Aplicada => "Aplicada",
        Anulada => "Anulada",
        Descartada => "Descartada",
        _ => estado ?? string.Empty,
    };

    /// <summary>Las clases de línea, en el orden de la grilla.</summary>
    public static readonly IReadOnlyList<(string Valor, string Texto)> Clases =
    [
        ("Loan", "Crédito"),
        ("Account", "Cuenta de aportes o ahorro"),
        ("CreditBalance", "Saldo a favor"),
        ("Advance", "Anticipo de un concepto"),
        ("Invoice", "Factura a crédito"),
        ("MiscConcept", "Concepto vario"),
        ("LedgerAccount", "Cuenta contable"),
    ];

    public static string Clase(string? clase) => Clases.FirstOrDefault(c => c.Valor == clase).Texto ?? clase ?? string.Empty;

    /// <summary>Las operaciones que admite cada clase (las mismas que exige el servidor).</summary>
    public static IReadOnlyList<(string Valor, string Texto)> Operaciones(string? clase) => clase switch
    {
        "Loan" or "Invoice" or "MiscConcept" => [("Pay", "Abonar")],
        // 2026-12-10: la cuenta también se baja (si «Ajustes.BajarCuentas» lo deja; lo dice el servidor al revisar).
        "Account" => [("Pay", "Consignar"), ("Withdraw", "Bajar")],
        "CreditBalance" or "Advance" => [("Create", "Crear"), ("Use", "Usar")],
        "LedgerAccount" => [("Debit", "Débito"), ("Credit", "Crédito")],
        _ => [],
    };

    public static string Operacion(string? clase, string? operacion) =>
        Operaciones(clase).FirstOrDefault(o => o.Valor == operacion).Texto ?? operacion ?? string.Empty;

    /// <summary>Las modalidades de abono a un crédito (las del contrato de obligaciones; vacío = valor libre).</summary>
    public static readonly IReadOnlyList<(int Valor, string Texto)> ModalidadesDeCredito =
    [
        (7, "Valor libre"), (2, "Lo vencido"), (3, "La cuota del ciclo"), (4, "Anticipo"), (5, "Abono a capital"), (1, "Cancelación total"),
    ];

    /// <summary>Las modalidades de consignación a una cuenta (vacío = libre).</summary>
    public static readonly IReadOnlyList<(int Valor, string Texto)> ModalidadesDeCuenta = [(1, "Libre"), (2, "Cuotas")];

    /// <summary>Las clases que llevan un producto de la persona (crédito, cuenta, factura) y las que llevan un concepto.</summary>
    public static bool LlevaProducto(string? clase) => clase is "Loan" or "Account" or "Invoice";

    public static bool LlevaConcepto(string? clase) => clase is "MiscConcept" or "Advance";

    public static bool EsContable(string? clase) => clase == "LedgerAccount";

    /// <summary>¿La línea va al débito? La cuenta contable al débito, lo que se usa de un saldo a favor o un anticipo y la cuenta que se baja; lo demás va al
    /// crédito. Cada persona cuadra: sus débitos igualan sus créditos (la misma regla que el servidor, <c>ContenidoDeLaNota.Lado</c>), salvo con «Ajustes.CrucesEntrePersonas».</summary>
    public static bool VaAlDebito(string? clase, string? operacion) => clase == "LedgerAccount" ? operacion == "Debit" : operacion is "Use" or "Withdraw";

    /// <summary>2026-12-10: ¿la línea baja una cuenta de aportes o de ahorro?</summary>
    public static bool EsBaja(string? clase, string? operacion) => clase == "Account" && operacion == "Withdraw";

    /// <summary>
    /// 2026-12-09 (entrega E): la operación que corresponde a la columna donde se digita el valor, como en el comprobante: al débito, la cuenta contable
    /// «Débito», el saldo a favor o el anticipo que se usa y la cuenta que se baja (2026-12-10); al crédito, la cuenta contable «Crédito», lo que se abona o consigna y el saldo que se crea. Nulo
    /// si la clase no admite ese lado (un crédito no va al débito).
    /// </summary>
    public static string? OperacionAlDebito(string? clase) => clase switch
    {
        "LedgerAccount" => "Debit",
        "CreditBalance" or "Advance" => "Use",
        "Account" => "Withdraw",
        _ => null,
    };

    /// <inheritdoc cref="OperacionAlDebito"/>
    public static string? OperacionAlCredito(string? clase) => clase switch
    {
        "LedgerAccount" => "Credit",
        "CreditBalance" or "Advance" => "Create",
        "Loan" or "Account" or "Invoice" or "MiscConcept" => "Pay",
        _ => null,
    };

    /// <summary>El tipo del documento cruce cuando la línea no dice otro (el mismo que pone el servidor al contabilizar).</summary>
    public const string CruceSinTipo = "OT";

    public const int CancelacionTotal = 1;
    public const int LoVencido = 2;
    public const int CuotaDelCiclo = 3;
    public const int Cuotas = 2;

    /// <summary>
    /// 2026-12-09 (entrega E; pedido del dueño: «sugerir la modalidad más adecuada sin restringir lo que decida»): la modalidad que conviene al abonar
    /// <paramref name="valor"/> al crédito: si alcanza la cancelación, «Cancelación total»; si cabe en lo vencido, «Lo vencido»; sin vencido y por la cuota del
    /// ciclo, «La cuota del ciclo»; si no, nula = «Valor libre». La pantalla la pone mientras la persona no haya elegido otra.
    /// </summary>
    public static int? ModalidadDeCreditoSugerida(decimal? valor, ProductoDePersonaEnAjusteDto? credito)
    {
        if (valor is not > 0m || credito is null) return null;
        if (credito.Balance > 0m && valor >= credito.Balance) return CancelacionTotal;
        if (credito.PastDue is > 0m && valor <= credito.PastDue) return LoVencido;
        if (credito.PastDue is not > 0m && credito.CycleInstallment is > 0m && valor == credito.CycleInstallment) return CuotaDelCiclo;
        return null;
    }

    /// <summary>
    /// 2026-12-09 (entrega E): la modalidad que conviene al consignar <paramref name="valor"/> a la cuenta: «Cuotas» si tiene cuotas exigibles y el valor cabe en
    /// ellas; si no, nula = «Libre».
    /// </summary>
    public static int? ModalidadDeCuentaSugerida(decimal? valor, ProductoDePersonaEnAjusteDto? cuenta) =>
        valor is > 0m && cuenta?.PendingInstallments is > 0m && valor <= cuenta.PendingInstallments ? Cuotas : null;

    public static string ModalidadDeCredito(int? modalidad) =>
        ModalidadesDeCredito.FirstOrDefault(m => m.Valor == (modalidad ?? 7)).Texto ?? "Valor libre";

    public static string ModalidadDeCuenta(int? modalidad) => modalidad == Cuotas ? "Cuotas" : "Libre";
}
