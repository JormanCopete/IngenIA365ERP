using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Channel;

namespace IngenIA365ERP.Domain.Entities.Channel;

/// <summary>
/// <c>CDG_ChannelOptions</c>: una opción de Cuenta365 como la quiere la empresa (feature 039, FR-014, FR-017). Del catálogo lleva
/// <see cref="Code"/>; un enlace o una página propia no lo tiene y se reconoce por su <c>PublicId</c>. Una opción del catálogo sin fila
/// toma lo que diga <c>CatalogoDeOpciones</c>. Que esté encendida no basta para que se vea: la plataforma debe tenerla disponible y sus
/// requisitos, cumplirse.
/// </summary>
public class ChannelOption : AuditableEntity
{
    /// <summary>El código del catálogo; nulo en enlaces y páginas.</summary>
    public string? Code { get; set; }

    public ChannelOptionKind Kind { get; set; } = ChannelOptionKind.System;

    /// <summary>El nombre que le puso la empresa; nulo = el del catálogo.</summary>
    public string? Name { get; set; }

    /// <summary>Uno de <c>IconosDeOpciones</c>; nulo = el del catálogo.</summary>
    public string? Icon { get; set; }

    /// <summary>Sólo en un enlace.</summary>
    public string? Url { get; set; }

    /// <summary>Sólo en una página: Markdown.</summary>
    public string? Content { get; set; }

    public int SortOrder { get; set; }

    /// <summary>Va en la barra de abajo de la app.</summary>
    public bool QuickAccess { get; set; }

    public bool IsEnabled { get; set; }
}
