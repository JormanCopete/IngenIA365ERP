using System.Text.Json;
using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Adjustments;

namespace IngenIA365ERP.Domain.Entities.Adjustments;

/// <summary>
/// <c>AJU_AdjustmentNotes</c> (2026-12-04, feature 035, pedido del dueño): una nota de ajuste de cartera. Es un documento con encabezado (fecha valor, oficina,
/// motivo, detalle, soporte) y líneas (<see cref="AdjustmentNoteLine"/>) que mueven créditos, cuentas, saldos a favor, anticipos, facturas y conceptos varios
/// contra cuentas contables, como un comprobante. No se aplica sin una revisión con todas las reglas (su huella), ni sin aprobación. Aplicarla crea un recibo sin
/// caja por persona (canal <c>Adjustment</c>), los movimientos de saldo a favor y un comprobante del módulo <c>AJU</c> con las cuentas y el puente; anularla los
/// reversa. Nada se edita después de aplicada (Principio XI). (nuevo)
/// </summary>
public class AdjustmentNote : AuditableEntity
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>El número de la nota (<c>AJ-000001</c>), único; se asigna al crear el borrador: el plano lo cita en su columna «nota».</summary>
    public string Number { get; init; } = string.Empty;

    public AdjustmentNoteStatus Status { get; private set; } = AdjustmentNoteStatus.Draft;

    /// <summary>La fecha valor de todas las operaciones y la del comprobante.</summary>
    public DateOnly ValueDate { get; set; }

    /// <summary>La oficina de los recibos y la sucursal propuesta de las líneas contables (<c>COR_Branches</c>).</summary>
    public int BranchId { get; set; }

    /// <summary>El motivo (<c>AJU_AdjustmentReasons</c>), opcional.</summary>
    public int? ReasonId { get; set; }

    /// <summary>La justificación: va al comprobante, a los recibos y a la auditoría.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>El soporte (un adjunto <c>Available</c>), obligatorio desde <c>Ajustes.SoporteDesdeMonto</c> o si el motivo lo exige.</summary>
    public Guid? SupportAttachmentPublicId { get; set; }

    /// <summary>Quien armó el borrador (<c>SEC_Users</c>).</summary>
    public int PreparedByUserId { get; init; }

    /// <summary>
    /// Quienes armaron, cambiaron o revisaron el borrador (<c>SEC_Users.Id</c>; JSON sin repetir y en orden; 2026-12-05, revisión de la 035). Enviar los pasa al
    /// motor como participantes de la solicitud: ninguno la aprueba, salvo <c>Ajustes.UnaPersonaHaceTodo</c>. Se conserva entre envíos (un rechazo no la borra).
    /// </summary>
    public string ParticipantUserIdsJson { get; private set; } = "[]";

    /// <summary>La huella de la última revisión sin bloqueos: enviar, aprobar y aplicar exigen que no haya cambiado.</summary>
    public string? ContentSha256 { get; private set; }

    public DateTime? ReviewedAt { get; private set; }

    /// <summary>Lo que la nota mueve: la suma de lo que cargan las líneas al puente (igual a lo que le abonan).</summary>
    public decimal TotalAmount { get; private set; }

    public int LineCount { get; private set; }

    /// <summary>La solicitud del motor de aprobaciones (<c>COR_ApprovalRequests</c>).</summary>
    public Guid? ApprovalRequestPublicId { get; private set; }

    public int? RequestedByUserId { get; private set; }

    public DateTime? RequestedAt { get; private set; }

    /// <summary>El motivo del último rechazo (vuelve a borrador).</summary>
    public string? RejectionReason { get; private set; }

    public int? ApprovedByUserId { get; private set; }

    public string? ApprovedByName { get; private set; }

    /// <summary>Cómo se aprobó: con la sesión propia o con el aprobador presente (passkey o TOTP).</summary>
    public string? ApprovalMethod { get; private set; }

    public DateTime? AppliedAt { get; private set; }

    /// <summary>El comprobante de la nota en Contabilidad (cuentas y puente); nulo si la nota no tiene líneas contables.</summary>
    public Guid? AccountingDocumentPublicId { get; private set; }

    public string? VoucherNumber { get; private set; }

    public string? VoidReason { get; private set; }

    public int? VoidedByUserId { get; private set; }

    public DateTime? VoidedAt { get; private set; }

    /// <summary>La fecha de la anulación (la de los reversos).</summary>
    public DateOnly? VoidDate { get; private set; }

    /// <summary>El reverso del comprobante de la nota.</summary>
    public Guid? VoidAccountingDocumentPublicId { get; private set; }

    // ------------------------------------------------------------------------------------------------ comportamiento --

    public bool EsBorrador => Status == AdjustmentNoteStatus.Draft;

    /// <summary>Los participantes del borrador (<see cref="ParticipantUserIdsJson"/>).</summary>
    public IReadOnlyList<int> Participantes() =>
        string.IsNullOrWhiteSpace(ParticipantUserIdsJson) ? [] : JsonSerializer.Deserialize<List<int>>(ParticipantUserIdsJson, Json) ?? [];

    /// <summary>Anota a quien armó, cambió o revisó el borrador (sin usuario, nada).</summary>
    public void Anotar(int? usuario)
    {
        if (usuario is not { } u) return;
        var actuales = Participantes();
        if (actuales.Contains(u)) return;
        ParticipantUserIdsJson = JsonSerializer.Serialize(actuales.Append(u).Distinct().OrderBy(x => x), Json);
    }

    /// <summary>Un cambio en el borrador invalida la revisión: hay que revisar de nuevo.</summary>
    public void Cambiada()
    {
        ContentSha256 = null;
        ReviewedAt = null;
    }

    /// <summary>Sella la revisión sin bloqueos.</summary>
    public void SellarRevision(string huella, decimal total, int lineas, DateTime ahora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(huella);
        ContentSha256 = huella;
        ReviewedAt = ahora;
        TotalAmount = total;
        LineCount = lineas;
    }

    /// <summary>Totales de la revisión que bloquea (sin huella).</summary>
    public void Totalizar(decimal total, int lineas)
    {
        TotalAmount = total;
        LineCount = lineas;
    }

    public void PedirAprobacion(Guid solicitud, int usuario, DateTime ahora)
    {
        Status = AdjustmentNoteStatus.PendingApproval;
        ApprovalRequestPublicId = solicitud;
        RequestedByUserId = usuario;
        RequestedAt = ahora;
        RejectionReason = null;
    }

    /// <summary>Rechazada o retirada: vuelve a borrador con el motivo; la revisión sigue valiendo.</summary>
    public void DevolverABorrador(string? motivo)
    {
        Status = AdjustmentNoteStatus.Draft;
        RejectionReason = motivo;
        ApprovalRequestPublicId = null;
    }

    public void Aplicar(int aprobador, string nombre, string metodo, Guid? comprobante, string? numero, DateTime ahora)
    {
        Status = AdjustmentNoteStatus.Applied;
        ApprovedByUserId = aprobador;
        ApprovedByName = nombre;
        ApprovalMethod = metodo;
        AccountingDocumentPublicId = comprobante;
        VoucherNumber = numero;
        AppliedAt = ahora;
    }

    public void Anular(string motivo, int usuario, DateOnly fecha, Guid? reverso, DateTime ahora)
    {
        Status = AdjustmentNoteStatus.Voided;
        VoidReason = motivo;
        VoidedByUserId = usuario;
        VoidDate = fecha;
        VoidAccountingDocumentPublicId = reverso;
        VoidedAt = ahora;
    }

    public void Descartar(string motivo, int usuario, DateTime ahora)
    {
        Status = AdjustmentNoteStatus.Discarded;
        VoidReason = motivo;
        VoidedByUserId = usuario;
        VoidedAt = ahora;
    }
}
