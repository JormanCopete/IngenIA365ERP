using System.Text.Json;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Services.Interfaz;

/// <summary>
/// Feature 036 (T400): si una ventana del piloto se abre con su versión nueva (hecha con el kit) o con la de hoy. Está encendida para
/// alguien si la enciende la cooperativa (parámetro <c>Interfaz.VentanasNuevas</c>, que llega con la política de la cooperativa) o si la
/// encendió él en sus preferencias (<c>ui.ventanas-nuevas</c>, por cooperativa). Todo lo demás es apagado: sin fila, sin respuesta, un
/// cliente o una API vieja, un código que no existe. Regresar es apagar; no hace falta desplegar ni tocar datos.
///
/// <para>
/// La lista del usuario se pide una vez por cooperativa (<see cref="RenovadorDeSesion.GeneracionDeLaCooperativa"/>); si la petición
/// falla vale apagado y se vuelve a pedir la próxima vez.
/// </para>
/// </summary>
public sealed class InterruptorDeVentanas
{
    private static readonly IReadOnlySet<string> Ninguna = new HashSet<string>(StringComparer.Ordinal);

    private readonly RenovadorDeSesion _sesion;
    private readonly Func<CancellationToken, Task<IReadOnlyList<string>?>> _leerDelUsuario;
    private IReadOnlySet<string>? _delUsuario;
    private int _generacion;

    public InterruptorDeVentanas(RenovadorDeSesion sesion, PreferenciasClient preferencias)
        : this(sesion, async ct =>
        {
            var leidas = await preferencias.LeerDelServidorAsync(ct);
            return leidas.IsSuccess ? leidas.Value?.VentanasNuevas ?? [] : null;
        })
    {
    }

    /// <param name="leerDelUsuario">Trae la lista guardada del usuario; nula si no se pudo leer. Lo usan las pruebas.</param>
    public InterruptorDeVentanas(RenovadorDeSesion sesion, Func<CancellationToken, Task<IReadOnlyList<string>?>> leerDelUsuario)
    {
        _sesion = sesion;
        _leerDelUsuario = leerDelUsuario;
    }

    /// <summary>Si <paramref name="ventana"/> (un código de <see cref="VentanasNuevas"/>) se abre con la versión nueva.</summary>
    public async Task<bool> EncendidaAsync(string ventana, CancellationToken ct = default)
    {
        if (!VentanasNuevas.EsCodigo(ventana)) return false;
        await _sesion.CargarPoliticaDeLaCooperativaAsync(ct);
        return Resolver(ventana, _sesion.VentanasNuevasDeLaCooperativa, await DelUsuarioAsync(ct));
    }

    /// <summary>Las que enciende la cooperativa activa (las casillas de Preferencias las muestran marcadas y sin poder cambiarlas).</summary>
    public async Task<IReadOnlySet<string>> DeLaCooperativaAsync(CancellationToken ct = default)
    {
        await _sesion.CargarPoliticaDeLaCooperativaAsync(ct);
        return _sesion.VentanasNuevasDeLaCooperativa;
    }

    /// <summary>Las que el usuario encendió en la cooperativa activa.</summary>
    public async Task<IReadOnlySet<string>> DelUsuarioAsync(CancellationToken ct = default)
    {
        if (_delUsuario is { } guardadas && _generacion == _sesion.GeneracionDeLaCooperativa) return guardadas;
        IReadOnlyList<string>? leidas;
        try
        {
            leidas = await _leerDelUsuario(ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or InvalidOperationException)
        {
            leidas = null;
        }
        if (leidas is null) return Ninguna;
        Recordar(leidas);
        return _delUsuario!;
    }

    /// <summary>Lo que el usuario acaba de guardar en sus preferencias: vale desde ya, sin volver a pedirlo.</summary>
    public void Recordar(IEnumerable<string> delUsuario)
    {
        _delUsuario = new HashSet<string>(delUsuario.Where(VentanasNuevas.EsCodigo), StringComparer.Ordinal);
        _generacion = _sesion.GeneracionDeLaCooperativa;
    }

    /// <summary>La regla, sin red: encendida si es del catálogo y la enciende la cooperativa o el usuario.</summary>
    public static bool Resolver(string ventana, IReadOnlySet<string> deLaCooperativa, IReadOnlySet<string> delUsuario) =>
        VentanasNuevas.EsCodigo(ventana) && (deLaCooperativa.Contains(ventana) || delUsuario.Contains(ventana));
}
