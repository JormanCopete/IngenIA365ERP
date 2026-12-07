using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Integration;

namespace IngenIA365ERP.Domain.Entities.Integration.Inbound;

// Feature 033 (plan §3.1): las integraciones de entrada en la base de la cooperativa.

/// <summary>
/// La configuración de negocio de un cliente de integración (<c>COR_InboundClients</c>). Su <see cref="BaseEntity.PublicId"/> es el de la
/// identidad en la base administrativa (<c>ADM_IntegrationClients</c>): un cliente, dos filas, la misma llave pública.
/// </summary>
public class InboundClient : AuditableEntity
{
    /// <summary>Copia del <c>client_id</c> para mostrarlo y buscar por él sin ir a la base administrativa.</summary>
    public string ClientId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public InboundClientKind Kind { get; set; }

    public InboundNoticePolicy NoticePolicy { get; set; } = InboundNoticePolicy.Never;

    /// <summary>El medio de pago sin arqueo con que se registra lo recibido; su cuenta es la puente del cliente (D-02, research R2).</summary>
    public int? PaymentMeansId { get; set; }

    /// <summary>Qué tipos de registro admite (I5). El externo, de fábrica, sólo facturación.</summary>
    public InboundKinds AllowedKinds { get; set; } = InboundKinds.Invoicing;

    /// <summary>El medio de pago de los registros de recaudo (I5); nulo, el mismo de la facturación.</summary>
    public int? CollectionPaymentMeansId { get; set; }

    /// <summary>
    /// La persona (<c>SEC_Users.Id</c>) a cuyo nombre se crean y confirman las facturas que llegan por este cliente: Comercial exige quién
    /// registra y el proceso no tiene usuario (no se crean usuarios técnicos). Sin ella, lo de facturación queda en revisión. (decisión del dueño, I6)
    /// </summary>
    public int? ResponsibleUserId { get; set; }

    /// <summary>La URL https donde el integrador recibe los eventos. Nula: sin webhook.</summary>
    public string? WebhookUrl { get; set; }

    /// <summary>El secreto de firma del webhook, cifrado con DataProtection. Nunca se vuelve a mostrar.</summary>
    [NoAuditar]
    public string? WebhookSecretProtected { get; set; }

    public InboundWebhookEvents WebhookEvents { get; set; } = InboundWebhookEvents.All;

    public ICollection<InboundServiceMapping> ServiceMappings { get; init; } = [];
}

/// <summary>
/// Cómo llama el integrador a un servicio (<c>COR_InboundServiceMappings</c>): en facturación, a un servicio de Transporte; en recaudo (I5), a un
/// concepto vario de Recaudo. Única por cliente, tipo y código.
/// </summary>
public class InboundServiceMapping : AuditableEntity
{
    public int InboundClientId { get; set; }
    public InboundClient? InboundClient { get; set; }

    public InboundTransactionKind Kind { get; set; } = InboundTransactionKind.ServicePayment;

    /// <summary>El código del integrador, en mayúsculas.</summary>
    public string ExternalCode { get; set; } = string.Empty;

    /// <summary>El servicio de Transporte (facturación).</summary>
    public int? TransportServiceId { get; set; }

    /// <summary>El concepto vario de Recaudo (recaudo).</summary>
    public int? MiscConceptId { get; set; }
}

/// <summary>
/// Una transacción recibida de un integrador (<c>COR_InboundTransactions</c>; FR-010 a FR-025). El cuerpo se guarda tal como llegó, con su
/// huella, y no cambia: una corrección se guarda aparte (<see cref="CorrectionJson"/>) y deja evento. Única por cliente y
/// <see cref="ExternalTransactionId"/>.
/// </summary>
public class InboundTransaction : AuditableEntity
{
    public int InboundClientId { get; set; }
    public InboundClient? InboundClient { get; set; }

    /// <summary>El <c>transactionId</c> del integrador.</summary>
    public string ExternalTransactionId { get; set; } = string.Empty;

    public InboundTransactionKind Kind { get; set; } = InboundTransactionKind.ServicePayment;
    public InboundTransactionStatus Status { get; set; } = InboundTransactionStatus.Received;

    /// <summary>El código del motivo del estado (<c>Integracion.VehiculoNoExiste</c>…), si lo hay.</summary>
    public string? StatusReasonCode { get; set; }

    public string? StatusReason { get; set; }

    public string PayloadJson { get; set; } = string.Empty;
    public string PayloadSha256 { get; set; } = string.Empty;
    public DateTime ReceivedAt { get; set; }

    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }

    /// <summary>Hasta cuándo la tiene tomada un procesador (arrendamiento: dos réplicas no procesan la misma).</summary>
    public DateTime? LockedUntil { get; set; }

    public DateTime? FinishedAt { get; set; }

    /// <summary>Vehículo o servicio que una persona corrigió, en JSON. El cuerpo original no se toca.</summary>
    public string? CorrectionJson { get; set; }

    public Guid? SalesDocumentPublicId { get; set; }
    public string? SalesDocumentNumber { get; set; }
    public Guid? ServiceChargePublicId { get; set; }

    /// <summary>El recibo de Recaudo de un registro de recaudo (I5).</summary>
    public Guid? ReceiptPublicId { get; set; }

    public string? ReceiptNumber { get; set; }

    public InboundNoticeStatus NoticeStatus { get; set; } = InboundNoticeStatus.Pending;
    public string? NoticeReason { get; set; }

    public ICollection<InboundTransactionEvent> Events { get; init; } = [];
}

/// <summary>
/// Un hecho del registro de una transacción (<c>COR_InboundTransactionEvents</c>; FR-050): llegada, validación, intento, cambio de estado,
/// corrección, reproceso, webhook, aviso. Sólo se anexa. Nunca lleva secretos ni tokens.
/// </summary>
public class InboundTransactionEvent : AuditableEntityLong, IHechoInmutable
{
    public int TransactionId { get; init; }
    public InboundTransaction? Transaction { get; init; }

    public DateTime At { get; init; }
    public InboundEventType Type { get; init; }
    public InboundTransactionStatus? FromStatus { get; init; }
    public InboundTransactionStatus? ToStatus { get; init; }

    /// <summary>El resultado en una palabra (<c>Ok</c>, <c>Fallo</c>, <c>Transitorio</c>…).</summary>
    public string? Outcome { get; init; }

    public int? DurationMs { get; init; }
    public string? ErrorCode { get; init; }

    /// <summary>El detalle, en JSON saneado.</summary>
    public string? DetailJson { get; init; }

    /// <summary>La persona que actuó (corrección, reproceso), como texto; nulo si fue el proceso o el integrador.</summary>
    public string? Actor { get; init; }

    /// <summary>Si el integrador lo ve en la consulta.</summary>
    public bool IsPublic { get; init; }
}

/// <summary>Un evento por entregar al webhook del integrador (<c>COR_InboundWebhookDeliveries</c>; FR-042).</summary>
public class InboundWebhookDelivery : AuditableEntity
{
    public int TransactionId { get; set; }
    public InboundTransaction? Transaction { get; set; }

    /// <summary>El <c>X-Ingenia-Event-Id</c>: <see cref="BaseEntity.PublicId"/>.</summary>
    public string EventType { get; set; } = string.Empty;

    public InboundWebhookStatus Status { get; set; } = InboundWebhookStatus.Pending;
    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public DateTime? LockedUntil { get; set; }
    public int? LastHttpStatus { get; set; }
    public DateTime? DeliveredAt { get; set; }
}
