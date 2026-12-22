using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Core;

namespace IngenIA365ERP.Shared.Components.Personas;

/// <summary>
/// La autorización de datos de una persona que todavía no existe: leer la política vigente, tomar la decisión del titular y armar lo que viaja con el alta
/// (feature 012, T175). La comparten el diálogo de persona (<see cref="EstadoDelDialogoDePersona"/>) y la sección «Autorizaciones» del registro del
/// asociado (feature 039, <see cref="EstadoDeAutorizaciones"/>): salió del diálogo para no copiarla. (nuevo)
/// </summary>
public sealed class AutorizacionDeLaPersonaNueva(PersonasClient personas, INotificationService notification)
{
    /// <summary>La autorización general: viaja como <c>Accepted</c> con <c>allPurposes</c>.</summary>
    public const string AceptaTodas = "AcceptedAll";

    /// <summary>Sólo el tratamiento general de datos.</summary>
    public const string Acepta = "Accepted";

    public PoliticaDeDatosVigenteDto? Politica { get; private set; }

    /// <summary>La lectura terminó bien; sin <see cref="Politica"/>, la cooperativa no tiene una publicada.</summary>
    public bool Cargada { get; private set; }

    public bool Fallo { get; private set; }

    public string? Decision { get; set; }

    public async Task CargarAsync()
    {
        Politica = null;
        Cargada = false;
        Fallo = false;
        Decision = null;
        var r = await personas.PoliticaDeDatosVigenteAsync();
        if (!r.IsSuccess)
        {
            Fallo = true;
            await notification.ErrorAsync($"No se pudo leer la política de tratamiento de datos: {r.ErrorMessage}");
            return;
        }
        Politica = r.Value;
        Cargada = true;
    }

    /// <summary>La decisión sobre la versión que se le mostró al titular; nula sin política o sin decisión.</summary>
    public AutorizacionAlCrearDto? ConPolitica(string? canal) => Politica is { } p && Decision is { } decision
        ? new AutorizacionAlCrearDto(decision == AceptaTodas ? Acepta : decision, p.PolicyVersionPublicId, canal, decision == AceptaTodas)
        : null;

    /// <summary>Sin política publicada: el alta procede y el servidor deja la constancia «sin política vigente».</summary>
    public static AutorizacionAlCrearDto SinPolitica(string? canal) => new(Acepta, null, canal);
}
