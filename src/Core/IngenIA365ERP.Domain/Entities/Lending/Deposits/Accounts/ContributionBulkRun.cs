using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;

namespace IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;

/// <summary>
/// <c>LND_ContributionBulkRuns</c> (2026-12-01, pedido del dueño): una corrida masiva de aportes. Dos clases (<see cref="ContributionBulkRunKind"/>):
/// <list type="bullet">
/// <item><b>Actualización de la cuota</b>: a las cuentas de aportes de una línea que cumplen los filtros (o las del plano) les pone un valor, les sube o baja
/// un porcentaje, las devuelve a la cuota de la línea o les cambia sólo el canal de pago, desde el mes <see cref="EffectiveFrom"/>. La cuota ya generada del
/// mes en curso no cambia. Si el mes todavía no empieza, queda programada y la aplica el paso de captaciones del primer día de ese mes; se puede deshacer
/// mientras ninguna de sus cuentas haya generado cuota con el valor nuevo.</item>
/// <item><b>Apertura</b>: abre una cuenta de aportes de la línea a cada asociado elegido (los que no tienen una viva, o los del plano), con la cuota, la
/// fecha del primer descuento y el canal de la corrida (o de su fila). Confirmada, la pantalla la avanza por tandas.</item>
/// </list>
/// Guarda los datos, de dónde salen las cuentas (filtros o plano, en <see cref="FiltersJson"/>), la huella de la última vista previa, los conteos y quién la
/// preparó, la confirmó, la canceló o la deshizo. Sus líneas (<see cref="ContributionBulkRunLine"/>) guardan cada cuenta con su antes y su después. (nuevo)
/// </summary>
public class ContributionBulkRun : AuditableEntity
{
    public const string CodigoNoBorrador = "Lending.ContributionBulk.NotDraft";
    public const string CodigoEstadoInvalido = "Lending.ContributionBulk.InvalidStatus";
    public const int LargoDelMotivo = 500;

    /// <summary>Numerador de Cartera (<c>APM-000001</c>); único.</summary>
    public string Number { get; init; } = string.Empty;

    public ContributionBulkRunKind Kind { get; init; }

    public ContributionBulkRunStatus Status { get; private set; } = ContributionBulkRunStatus.Draft;

    /// <summary>La línea de aportes.</summary>
    public int CreditLineId { get; set; }

    public ContributionBulkSource Source { get; set; } = ContributionBulkSource.Filters;

    /// <summary>Los filtros o las filas del plano (JSON).</summary>
    public string FiltersJson { get; set; } = "{}";

    // ------------------------------------------------------------------------------------------- actualización de la cuota --

    /// <summary>Qué se le hace a la cuota (sólo en la actualización).</summary>
    public ContributionInstallmentAction? Action { get; set; }

    /// <summary>Actualización: el valor que se pone. Apertura: la cuota propia de las cuentas nuevas (nula = la de la línea).</summary>
    public decimal? Amount { get; set; }

    /// <summary>El porcentaje que sube (positivo) o baja (negativo) la cuota propia, en puntos (5 = 5 %).</summary>
    public decimal? Percent { get; set; }

    /// <summary>Actualización: el canal nuevo (nulo = no cambia). Apertura: el canal de las cuentas nuevas (nulo = sin canal fijo).</summary>
    public RepaymentChannel? RepaymentChannel { get; set; }

    /// <summary>El primer día del mes desde el que rige la actualización.</summary>
    public DateOnly? EffectiveFrom { get; set; }

    // ------------------------------------------------------------------------------------------------------- apertura --

    /// <summary>La fecha del primer descuento de las cuentas nuevas (la fila del plano la puede cambiar).</summary>
    public DateOnly? FirstDueDate { get; set; }

    /// <summary>La oficina de la cuenta nueva cuando el asociado no tiene una en su ficha (<c>COR_Branches</c>).</summary>
    public int? OfficeId { get; set; }

    // ------------------------------------------------------------------------------------------------------- estado --

    /// <summary>El motivo con que se confirmó (queda en cada cuenta y en la auditoría).</summary>
    public string? Reason { get; private set; }

    /// <summary>La huella de la última vista previa: confirmar exige que no haya cambiado.</summary>
    public string? PreviewSha256 { get; private set; }

    public DateTime? PreviewedAt { get; private set; }

    public int TotalLines { get; private set; }

    public int IncludedCount { get; private set; }

    public int SkippedCount { get; private set; }

    public int AppliedCount { get; private set; }

    public int FailedCount { get; private set; }

    public int UndoneCount { get; private set; }

    /// <summary>Quien armó el borrador (<c>SEC_Users</c>).</summary>
    public int PreparedByUserId { get; init; }

    public int? ConfirmedByUserId { get; private set; }

    public DateTime? ConfirmedAt { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    public string? DiscardReason { get; private set; }

    public int? DiscardedByUserId { get; private set; }

    public DateTime? DiscardedAt { get; private set; }

    public string? UndoReason { get; private set; }

    public int? UndoneByUserId { get; private set; }

    public DateTime? UndoneAt { get; private set; }

    // ------------------------------------------------------------------------------------------------ comportamiento --

    public bool EsBorrador => Status == ContributionBulkRunStatus.Draft;

    /// <summary>Nulo si es un borrador; si no, <see cref="CodigoNoBorrador"/>.</summary>
    public ProblemaDeCartera? ExigirBorrador() => EsBorrador
        ? null
        : ProblemaDeCartera.Con(CodigoNoBorrador, "La corrida ya no es un borrador: no se cambia, no se recalcula ni se confirma.", "status", Status.ToString());

    private ProblemaDeCartera? Exigir(params ContributionBulkRunStatus[] desde) => desde.Contains(Status)
        ? null
        : new ProblemaDeCartera(CodigoEstadoInvalido, $"La corrida está en «{Status}» y no admite esta operación.",
            new Dictionary<string, object?> { ["status"] = Status.ToString() });

    /// <summary>Sella el resultado de la vista previa del borrador.</summary>
    public void SellarVistaPrevia(string huella, int lineas, int incluidas, DateTime ahora)
    {
        ReglaDeCarteraException.SiHay(ExigirBorrador());
        ArgumentException.ThrowIfNullOrWhiteSpace(huella);
        PreviewSha256 = huella;
        PreviewedAt = ahora;
        Recontar(lineas, incluidas, lineas - incluidas, 0, 0, 0);
    }

    /// <summary>Los conteos, desde las líneas.</summary>
    public void Recontar(int total, int incluidas, int omitidas, int aplicadas, int fallidas, int deshechas)
    {
        TotalLines = total;
        IncludedCount = incluidas;
        SkippedCount = omitidas;
        AppliedCount = aplicadas;
        FailedCount = fallidas;
        UndoneCount = deshechas;
    }

    /// <summary>
    /// <c>Draft</c> → confirmada con el motivo: la actualización de un mes que todavía no empieza queda <c>Scheduled</c>; la apertura, <c>Running</c>; la
    /// actualización del mes en curso sigue en <c>Draft</c> hasta que <see cref="Completar"/> la cierra en la misma transacción.
    /// </summary>
    public void Confirmar(int usuario, string motivo, bool programada, DateTime ahora)
    {
        ReglaDeCarteraException.SiHay(ExigirBorrador());
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        Reason = Recortar(motivo);
        ConfirmedByUserId = usuario;
        ConfirmedAt = ahora;
        if (Kind == ContributionBulkRunKind.AccountOpening) Status = ContributionBulkRunStatus.Running;
        else if (programada) Status = ContributionBulkRunStatus.Scheduled;
    }

    /// <summary>→ <c>Completed</c>: aplicada (desde el borrador recién confirmado, la programada que llegó o la apertura que terminó).</summary>
    public void Completar(DateTime ahora)
    {
        if (Status == ContributionBulkRunStatus.Draft && ConfirmedAt is null)
            ReglaDeCarteraException.SiHay(new ProblemaDeCartera(CodigoEstadoInvalido, "La corrida no está confirmada."));
        ReglaDeCarteraException.SiHay(Exigir(ContributionBulkRunStatus.Draft, ContributionBulkRunStatus.Scheduled, ContributionBulkRunStatus.Running));
        Status = ContributionBulkRunStatus.Completed;
        CompletedAt = ahora;
    }

    /// <summary><c>Draft</c> o <c>Scheduled</c> → <c>Discarded</c>; la programada se cancela con motivo.</summary>
    public void Descartar(int usuario, string? motivo, DateTime ahora)
    {
        ReglaDeCarteraException.SiHay(Exigir(ContributionBulkRunStatus.Draft, ContributionBulkRunStatus.Scheduled));
        if (Status == ContributionBulkRunStatus.Scheduled) ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        Status = ContributionBulkRunStatus.Discarded;
        DiscardReason = string.IsNullOrWhiteSpace(motivo) ? null : Recortar(motivo);
        DiscardedByUserId = usuario;
        DiscardedAt = ahora;
    }

    /// <summary><c>Completed</c> → <c>Undone</c>: sólo una actualización de la cuota, con motivo.</summary>
    public void Deshacer(int usuario, string motivo, DateTime ahora)
    {
        ReglaDeCarteraException.SiHay(Exigir(ContributionBulkRunStatus.Completed));
        if (Kind != ContributionBulkRunKind.InstallmentUpdate)
            ReglaDeCarteraException.SiHay(new ProblemaDeCartera(CodigoEstadoInvalido, "Una apertura masiva no se deshace: cada cuenta se cancela por su ruta."));
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        Status = ContributionBulkRunStatus.Undone;
        UndoReason = Recortar(motivo);
        UndoneByUserId = usuario;
        UndoneAt = ahora;
    }

    private static string Recortar(string texto)
    {
        var t = texto.Trim();
        return t.Length > LargoDelMotivo ? t[..LargoDelMotivo] : t;
    }
}

/// <summary>
/// <c>LND_ContributionBulkRunLines</c> (2026-12-01): una cuenta (o un asociado, en la apertura) de una corrida masiva de aportes, con lo que tenía antes y lo
/// que tendrá después. La cuota propia nula = la cuenta sigue la de la línea; <see cref="EffectiveBefore"/> y <see cref="EffectiveAfter"/> son la cuota que
/// rige (propia o de la línea), para mostrar. (nuevo)
/// </summary>
public class ContributionBulkRunLine : AuditableEntity
{
    public const int LargoDelMotivo = 60;
    public const int LargoDelDetalle = 500;

    public int RunId { get; init; }

    public ContributionBulkLineStatus Status { get; private set; } = ContributionBulkLineStatus.Included;

    /// <summary>La fila del plano (nula con filtros).</summary>
    public int? SourceRow { get; init; }

    /// <summary>El titular (<c>COR_People</c>).</summary>
    public int PersonId { get; init; }

    /// <summary>La cuenta: la que se actualiza o la que se abrió.</summary>
    public int? MemberAccountId { get; set; }

    /// <summary>El número de la cuenta (el de la que se abrió, una vez abierta).</summary>
    public string? AccountNumber { get; set; }

    /// <summary>La oficina de la cuenta (<c>COR_Branches</c>).</summary>
    public int? BranchId { get; init; }

    public decimal? BeforeAmount { get; init; }

    public RepaymentChannel? BeforeChannel { get; init; }

    public decimal? EffectiveBefore { get; init; }

    public decimal? AfterAmount { get; init; }

    public RepaymentChannel? AfterChannel { get; init; }

    public decimal? EffectiveAfter { get; init; }

    /// <summary>Apertura: el número elegido de la cuenta (con varias cuentas de aportes por asociado).</summary>
    public string? RequestedNumber { get; init; }

    /// <summary>Apertura: la fecha del primer descuento de la cuenta nueva.</summary>
    public DateOnly? FirstDueDate { get; init; }

    public string? Reason { get; private set; }

    public string? ReasonDetail { get; private set; }

    public DateTime? AppliedAt { get; private set; }

    /// <summary>
    /// Actualización: el último período con cuota generada de la cuenta al aplicarse (<c>LND_MemberAccountControls.LastInstallmentPeriod</c>). Si la cuenta
    /// genera otro después, ya cobró con el valor nuevo y la corrida no se deshace.
    /// </summary>
    public string? LastPeriodAtApply { get; private set; }

    /// <summary><c>Included</c> → <c>Applied</c>; en la apertura, con la cuenta que se abrió.</summary>
    public void Aplicar(DateTime ahora, string? ultimoPeriodo = null, int? cuentaAbierta = null, string? numero = null, string? aviso = null)
    {
        Exigir(ContributionBulkLineStatus.Included);
        Status = ContributionBulkLineStatus.Applied;
        AppliedAt = ahora;
        LastPeriodAtApply = ultimoPeriodo;
        if (cuentaAbierta is { } c) MemberAccountId = c;
        if (numero is not null) AccountNumber = numero;
        if (aviso is not null) ReasonDetail = Corto(aviso, LargoDelDetalle);
    }

    /// <summary><c>Included</c> → <c>Skipped</c>: en la vista previa, o al aplicar si la cuenta cambió o se cerró desde ella.</summary>
    public void Omitir(string motivo, string? detalle)
    {
        Exigir(ContributionBulkLineStatus.Included);
        Status = ContributionBulkLineStatus.Skipped;
        Reason = Corto(motivo, LargoDelMotivo);
        ReasonDetail = detalle is null ? null : Corto(detalle, LargoDelDetalle);
    }

    /// <summary>Una nota sobre la línea aplicada (por ejemplo, que la cuenta abierta quedó en apertura).</summary>
    public void Avisar(string aviso) => ReasonDetail = Corto(aviso, LargoDelDetalle);

    /// <summary><c>Included</c> → <c>Failed</c>, con el error.</summary>
    public void Fallar(string codigo, string mensaje)
    {
        Exigir(ContributionBulkLineStatus.Included);
        Status = ContributionBulkLineStatus.Failed;
        Reason = Corto(codigo, LargoDelMotivo);
        ReasonDetail = Corto(mensaje, LargoDelDetalle);
    }

    /// <summary><c>Applied</c> → <c>Undone</c>.</summary>
    public void Deshacer()
    {
        Exigir(ContributionBulkLineStatus.Applied);
        Status = ContributionBulkLineStatus.Undone;
    }

    /// <summary><c>Applied</c> que no se pudo deshacer: sigue aplicada y dice por qué.</summary>
    public void NoSeDeshizo(string motivo, string detalle)
    {
        Exigir(ContributionBulkLineStatus.Applied);
        Reason = Corto(motivo, LargoDelMotivo);
        ReasonDetail = Corto(detalle, LargoDelDetalle);
    }

    private void Exigir(ContributionBulkLineStatus estado)
    {
        if (Status != estado)
            ReglaDeCarteraException.SiHay(new ProblemaDeCartera(ContributionBulkRun.CodigoEstadoInvalido,
                $"La cuenta de la corrida está en «{Status}» y no admite esta operación."));
    }

    private static string Corto(string texto, int largo) => texto.Length > largo ? texto[..largo] : texto;
}
