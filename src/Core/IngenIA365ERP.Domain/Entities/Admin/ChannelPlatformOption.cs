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
/// Un enlace o una página de la plataforma en la zona pública o en la personal de Cuenta365 (feature 039, FR-018, FR-078). La zona
/// pública la lee gente sin ingresar: todo lo que se escriba aquí es público. Maps to [dbo].[ADM_ChannelPlatformOptions].
/// </summary>
public class ChannelPlatformOption : AuditableEntity
{
    public ChannelOptionZone Zone { get; set; }

    /// <summary><see cref="ChannelOptionKind.Link"/> o <see cref="ChannelOptionKind.Page"/>.</summary>
    public ChannelOptionKind Kind { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Icon { get; set; } = string.Empty;

    public string? Url { get; set; }

    public string? Content { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}
