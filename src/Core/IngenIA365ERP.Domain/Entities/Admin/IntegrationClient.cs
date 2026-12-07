using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Integration;

namespace IngenIA365ERP.Domain.Entities.Admin;

/// <summary>
/// La identidad de un cliente de integración de entrada (<c>ADM_IntegrationClients</c>; feature 033, FR-002 a FR-005). Vive en la base
/// administrativa por la misma razón que las personas: <c>/api/integraciones/v1/token</c> la valida <b>antes</b> de saber la cooperativa.
/// Aquí sólo está lo que la autenticación necesita; lo de negocio (servicios, medio de pago, aviso, webhook) está en la base de la
/// cooperativa (<c>COR_InboundClients</c>, mismo <see cref="BaseEntity.PublicId"/>). Maps to [dbo].[ADM_IntegrationClients].
/// </summary>
public class IntegrationClient : AuditableEntity
{
    /// <summary>El identificador público del cliente (<c>cli_…</c>). Único en la plataforma.</summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>El <c>PublicId</c> de la cooperativa.</summary>
    public Guid TenantId { get; set; }

    public string Name { get; set; } = string.Empty;
    public InboundClientKind Kind { get; set; }
    public InboundClientStatus Status { get; set; } = InboundClientStatus.Active;
    public InboundScopes Scopes { get; set; } = InboundScopes.All;

    /// <summary>Direcciones o redes (CIDR) desde donde se admite al cliente, separadas por coma. Nulo: cualquiera.</summary>
    public string? AllowedIps { get; set; }

    /// <summary>Peticiones por minuto que se le admiten.</summary>
    public int RateLimitPerMinute { get; set; } = 120;

    /// <summary>
    /// Sube al pausar, reactivar, rotar o retirar un secreto: el token lleva la versión con que se emitió, y uno de una versión anterior
    /// deja de servir en la siguiente petición (FR-005).
    /// </summary>
    public int SecurityVersion { get; set; } = 1;

    public ICollection<IntegrationClientSecret> Secrets { get; init; } = [];
}

/// <summary>
/// Un secreto de un cliente de integración (<c>ADM_IntegrationClientSecrets</c>; FR-004). Se guarda sólo su huella: el secreto se muestra
/// una vez al crearlo. Hasta dos vivos a la vez, para rotar sin cortar. Maps to [dbo].[ADM_IntegrationClientSecrets].
/// </summary>
public class IntegrationClientSecret : AuditableEntity
{
    public int ClientId { get; set; }
    public IntegrationClient? Client { get; set; }

    /// <summary>SHA-256 de la sal y el secreto, en hexadecimal.</summary>
    [NoAuditar]
    public string Hash { get; set; } = string.Empty;

    [NoAuditar]
    public string Salt { get; set; } = string.Empty;

    /// <summary>Los primeros caracteres del secreto, para reconocerlo en la pantalla sin revelarlo.</summary>
    public string Prefix { get; set; } = string.Empty;

    /// <summary>Si se fija, deja de servir en esa fecha (la rotación da 30 días al viejo).</summary>
    public DateTime? ExpiresAt { get; set; }

    public DateTime? RevokedAt { get; set; }
    public string? RevokedBy { get; set; }
    public DateTime? LastUsedAt { get; set; }

    public bool VigenteEn(DateTime ahora) => RevokedAt is null && !IsDeleted && (ExpiresAt is null || ExpiresAt > ahora);
}
