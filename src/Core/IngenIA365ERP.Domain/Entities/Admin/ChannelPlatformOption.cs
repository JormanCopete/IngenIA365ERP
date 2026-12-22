using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Channel;

namespace IngenIA365ERP.Domain.Entities.Admin;

/// <summary>
/// Si la plataforma puso una opción de Cuenta365 a disposición de una empresa (feature 039, FR-014). Sin fila rige el catálogo. La decide
/// sólo el maestro, con motivo. Maps to [dbo].[ADM_ChannelOptionAvailability].
/// </summary>
public class ChannelOptionAvailability : AuditableEntity
{
    /// <summary>El <c>PublicId</c> de la cooperativa (como <see cref="TenantModule.TenantId"/>).</summary>
    public Guid TenantId { get; private set; }

    /// <summary>Un código de <c>CatalogoDeOpciones</c>.</summary>
    public string OptionCode { get; private set; } = string.Empty;

    public bool IsAvailable { get; private set; }

    public DateTime ChangedAt { get; private set; }

    public string ChangedBy { get; private set; } = string.Empty;

    public string Reason { get; private set; } = string.Empty;

    private ChannelOptionAvailability() { }

    public static ChannelOptionAvailability Nueva(Guid tenantId, string codigo) => new() { TenantId = tenantId, OptionCode = codigo };

    public void Cambiar(bool disponible, DateTime cuando, string quien, string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo)) throw new ArgumentException("El cambio de disponibilidad lleva motivo.", nameof(motivo));
        IsAvailable = disponible;
        ChangedAt = cuando;
        ChangedBy = quien.Length <= 150 ? quien : quien[..150];
        Reason = motivo.Trim();
    }
}

/// <summary>
/// Un enlace, una página o una función de la plataforma en la zona pública o en la personal de Cuenta365 (feature 039, FR-018, FR-078). La
/// zona pública la lee gente sin ingresar: todo lo que se escriba aquí es público. Maps to [dbo].[ADM_ChannelPlatformOptions].
/// </summary>
public class ChannelPlatformOption : AuditableEntity
{
    public ChannelOptionZone Zone { get; set; }

    public ChannelOptionKind Kind { get; set; }

    /// <summary>Un código de <c>OpcionesDeLaPlataforma</c> cuando es una función (<see cref="ChannelOptionKind.System"/>); nulo en enlaces y páginas.</summary>
    public string? Code { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Icon { get; set; } = string.Empty;

    public string? Url { get; set; }

    public string? Content { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Una versión publicada de un texto legal de la plataforma (feature 039, M2; research R13): la acepta quien se registra gratis o usa «Mis
/// finanzas», porque de esos datos responde la plataforma y no una empresa. No se edita ni se borra: se publica otra versión y la constancia
/// de la persona guarda la que aceptó. Maps to [dbo].[ADM_ChannelPlatformLegalTexts].
/// </summary>
public class ChannelPlatformLegalText : AuditableEntity
{
    /// <summary><see cref="LegalTextKind.Terms"/> o <see cref="LegalTextKind.DataPolicy"/>.</summary>
    public LegalTextKind Kind { get; private set; }

    public int Version { get; private set; }

    /// <summary>El contenido en Markdown.</summary>
    public string Content { get; private set; } = string.Empty;

    public DateTime PublishedAt { get; private set; }

    public string PublishedBy { get; private set; } = string.Empty;

    private ChannelPlatformLegalText() { }

    public static ChannelPlatformLegalText Publicar(LegalTextKind tipo, int version, string contenido, DateTime cuando, string quien) => new()
    {
        Kind = tipo, Version = version, Content = contenido.Trim(), PublishedAt = cuando, PublishedBy = quien.Length <= 150 ? quien : quien[..150], CreatedBy = quien,
    };
}
