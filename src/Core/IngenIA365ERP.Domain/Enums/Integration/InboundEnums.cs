namespace IngenIA365ERP.Domain.Enums.Integration;

// Feature 033 (spec FR-002, FR-020, FR-030; plan §3.1): las integraciones de entrada.

/// <summary>Quién es el cliente de integración.</summary>
public enum InboundClientKind : short
{
    /// <summary>Un sistema externo: entra con <c>client_id</c> y secreto por <c>/api/integraciones/v1/token</c>.</summary>
    External = 1,

    /// <summary>El canal digital de la cooperativa (021): entra por su API de servicio, sin secreto.</summary>
    Channel = 2,
}

public enum InboundClientStatus : short
{
    Active = 1,

    /// <summary>Pausado: su token deja de servir en la siguiente petición y no se emiten tokens nuevos.</summary>
    Paused = 2,
}

/// <summary>Lo que el cliente puede hacer (máscara de bits; el token lleva los nombres en <c>scope</c>).</summary>
[Flags]
public enum InboundScopes
{
    None = 0,

    /// <summary><c>pagos:registrar</c>.</summary>
    RegisterPayments = 1,

    /// <summary><c>transacciones:consultar</c>.</summary>
    QueryTransactions = 2,

    All = RegisterPayments | QueryTransactions,
}

/// <summary>Si se avisa al sistema externo cuando el cargo que nace de la transacción queda pagado (FR-030).</summary>
public enum InboundNoticePolicy : short
{
    /// <summary>Nunca (el defecto: el que avisa el pago suele ser el mismo sistema que activaría el servicio).</summary>
    Never = 0,
    Always = 1,

    /// <summary>Según <c>notificarSistemaExterno</c> de la petición; ausente, no.</summary>
    PerRequest = 2,
}

public enum InboundTransactionKind : short
{
    /// <summary>«Facturación»: un pago de un servicio de vehículo que se factura por Comercial (Transporte).</summary>
    ServicePayment = 1,

    /// <summary>«Recaudo» (I5, decisión del dueño del 2026-12-03): un pago que entra por Recaudo a un concepto vario, sin factura.</summary>
    Collection = 2,
}

/// <summary>Los tipos de registro que un cliente puede mandar (máscara). El externo, de fábrica, sólo facturación; el canal, los dos.</summary>
[Flags]
public enum InboundKinds
{
    None = 0,
    Invoicing = 1,
    Collection = 2,
    All = Invoicing | Collection,
}

/// <summary>El estado de una transacción recibida (FR-020). Ningún estado se borra; cada cambio es un evento.</summary>
public enum InboundTransactionStatus : short
{
    Received = 1,
    Processing = 2,

    /// <summary>Falla transitoria: se vuelve a intentar en <c>NextAttemptAt</c>.</summary>
    Retrying = 3,

    /// <summary>Un dato no cuadra (vehículo, servicio, valor): espera que una persona lo corrija. Nunca se rechaza (D-03).</summary>
    InReview = 4,

    /// <summary>Facturada y pagada.</summary>
    Invoiced = 5,

    /// <summary>Se agotaron los intentos: espera un reintento manual.</summary>
    Stopped = 6,

    /// <summary>Un registro de recaudo con su recibo emitido.</summary>
    Applied = 7,
}

/// <summary>El aviso al sistema externo del cargo que nació de la transacción.</summary>
public enum InboundNoticeStatus : short
{
    Pending = 0,
    Notified = 1,
    NotNotified = 2,
    Rejected = 3,
}

/// <summary>Los tipos de evento del registro de una transacción (FR-050).</summary>
public enum InboundEventType : short
{
    Received = 1,
    Validation = 2,
    AttemptStarted = 3,
    AttemptFinished = 4,
    StatusChanged = 5,
    Correction = 6,
    Reprocess = 7,
    WebhookAttempt = 8,
    Notice = 9,
    DuplicateReceived = 10,
}

/// <summary>Los eventos que se mandan por webhook (máscara).</summary>
[Flags]
public enum InboundWebhookEvents
{
    None = 0,
    Invoiced = 1,
    InReview = 2,
    Stopped = 4,
    Notified = 8,
    All = Invoiced | InReview | Stopped | Notified,
}

public enum InboundWebhookStatus : short
{
    Pending = 0,
    Delivered = 1,
    Failed = 2,
}
