using IngenIA365ERP.Shared.Services.Asistente;

namespace IngenIA365ERP.Shared.Components.Asistente;

/// <summary>Un mensaje de la conversación en pantalla; la respuesta va cambiando mientras se escribe.</summary>
public sealed class MensajeEnElPanel
{
    public Guid? PublicId { get; set; }
    public bool DeLaPersona { get; init; }
    public string Texto { get; set; } = "";
    public bool Escribiendo { get; set; }
    public bool Dudosa { get; set; }
    public bool Cortada { get; set; }
    public bool? Util { get; set; }
    public IReadOnlyList<FuenteDeLaRespuesta> Fuentes { get; set; } = [];

    public static MensajeEnElPanel De(MensajeDeLaConversacion m) => new()
    {
        PublicId = m.PublicId, DeLaPersona = m.DeLaPersona, Texto = m.Texto ?? "El texto de este mensaje ya no se conserva.", Dudosa = m.Dudosa, Cortada = m.Cortada,
        Util = m.Util, Fuentes = m.Fuentes,
    };
}
