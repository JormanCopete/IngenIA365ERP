using IngenIA365ERP.Shared.Components.Shared;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// A dónde va el cursor de la grilla de líneas después de pintar, y los identificadores de sus filas y celdas. Pieza de <see cref="EstadoDeLasLineas"/>
/// (feature 036, T435).
/// </summary>
public sealed class FocoDeLasLineas(IPantallaDeLineas pantalla, IJSRuntime js)
{
    private readonly string _prefijo = "cmp-" + Guid.NewGuid().ToString("N")[..6];
    private int? _enfocar;
    private string? _avanzarDesde, _enfocarCelda;

    /// <summary>Los buscadores de cuenta y de tercero de cada línea, por su clave; los pone la pantalla al dibujarlos.</summary>
    public Dictionary<Guid, BuscadorDeCuenta> Cuentas { get; } = [];

    /// <inheritdoc cref="Cuentas"/>
    public Dictionary<Guid, PersonSearchPicker> Terceros { get; } = [];

    public string Fila(int i) => $"{_prefijo}-fila-{i}";
    public string Celda(int i, string campo) => $"{_prefijo}-{i}-{campo}";

    /// <summary>A la cuenta de la línea, o a su primer campo si ya la tiene.</summary>
    public void ALaCuenta(int i) => _enfocar = i;

    /// <summary>Al primer campo de la línea.</summary>
    public void ALaLinea(int i) => _enfocarCelda = Fila(i);

    public void AlCampo(int i, string campo) => _enfocarCelda = Celda(i, campo);

    /// <summary>Al campo que sigue al elegido.</summary>
    public void DespuesDe(int i, string campo) => _avanzarDesde = $"#{Celda(i, campo)}";

    /// <summary>Al campo que sigue a la lista desplegable de la celda, sea la de hoy o la del kit.</summary>
    public void DespuesDeLaLista(int i, string campo) => _avanzarDesde = $"#{Celda(i, campo)} select, #{Celda(i, campo)} .kit-campo";

    public void Olvidar(IEnumerable<Guid> claves)
    {
        foreach (var k in claves) { Cuentas.Remove(k); Terceros.Remove(k); }
    }

    /// <summary>Después de pintar: pone el cursor donde se pidió. <paramref name="activa"/> es la línea activa, o nula si no hay.</summary>
    public async Task AplicarAsync(int? activa)
    {
        var lineas = pantalla.Lineas;
        try
        {
            if (_enfocar is { } i && i < lineas.Count && Cuentas.TryGetValue(lineas[i].Clave, out var b))
            {
                _enfocar = null;
                if (lineas[i].Cuenta is null) await b.EnfocarAsync();
                else await js.InvokeAsync<bool>("ingeniaTeclado.enfocarPrimero", "#" + Fila(i));
            }
            if (_avanzarDesde is { } desde)
            {
                _avanzarDesde = null;
                await js.InvokeAsync<bool>("ingeniaTeclado.enfocarDespuesDe", desde);
            }
            if (_enfocarCelda is { } celda)
            {
                _enfocarCelda = null;
                // Una celda deshabilitada (la cuenta no exige ese campo) no tiene dónde enfocar: va al primer campo de su línea.
                if (!await js.InvokeAsync<bool>("ingeniaTeclado.enfocarPrimero", "#" + celda) && !celda.Contains("-fila-") && activa is { } linea)
                    await js.InvokeAsync<bool>("ingeniaTeclado.enfocarPrimero", "#" + Fila(linea));
            }
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or ObjectDisposedException or InvalidOperationException)
        {
            // La fila ya no está o el circuito se cerró: el foco no aplica y no es un error de la ventana.
        }
    }

    /// <summary>Abre la lista de la celda (F2 en el campo).</summary>
    public async Task DesplegarAsync(int i, string campo)
    {
        try { await js.InvokeAsync<bool>("ingeniaTeclado.desplegar", $"#{Celda(i, campo)} select, #{Celda(i, campo)} .kit-campo .e-ddl"); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException)
        {
            // Sin teclado.js la lista se abre con el mouse.
        }
    }
}
