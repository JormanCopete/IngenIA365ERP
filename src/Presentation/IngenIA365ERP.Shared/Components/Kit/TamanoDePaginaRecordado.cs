using System.Globalization;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Kit;

/// <summary>
/// Feature 036 (etapa 3, T310): el tamaño de página que la persona eligió en una tabla, uno solo para todas, recordado en este
/// navegador por usuario (la clave lleva su identificador). Se guarda en el navegador y no en el servidor a propósito: las preferencias
/// del servidor sólo admiten las claves de su lista, y agregar una sería cambiar la API, que esta feature no toca.
/// </summary>
public static class TamanoDePaginaRecordado
{
    /// <summary>La clave en el almacenamiento del navegador para ese usuario.</summary>
    public static string ClaveDe(string? usuario) => $"erp-kit-tamano-de-pagina:{(string.IsNullOrWhiteSpace(usuario) ? "anonimo" : usuario)}";

    /// <summary>Lo guardado para ese usuario si es uno de los tamaños que se ofrecen; si no, el de siempre.</summary>
    public static int Interpretar(string? guardado) =>
        int.TryParse(guardado, NumberStyles.None, CultureInfo.InvariantCulture, out var tamano) && MedidasDelKit.TamanosDePagina.Contains(tamano)
            ? tamano
            : MedidasDelKit.TamanoDePagina;

    /// <summary>De quién es lo recordado: el identificador del usuario de la sesión, o nulo sin sesión.</summary>
    public static async Task<string?> UsuarioDeAsync(Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState>? sesion)
    {
        if (sesion is null) return null;
        var usuario = (await sesion).User;
        return usuario.FindFirst("sub")?.Value ?? usuario.Identity?.Name;
    }

    public static async Task<int> LeerAsync(IJSRuntime js, string? usuario)
    {
        try
        {
            return Interpretar(await js.InvokeAsync<string?>("localStorage.getItem", ClaveDe(usuario)));
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
            // Sin navegador (prerenderizado) o sin almacenamiento: se usa el de siempre y se dice en la consola.
            Console.Error.WriteLine($"[Kit] no se pudo leer el tamaño de página recordado: {ex.GetType().Name}: {ex.Message}");
            return MedidasDelKit.TamanoDePagina;
        }
    }

    public static async Task GuardarAsync(IJSRuntime js, string? usuario, int tamano)
    {
        try
        {
            await js.InvokeVoidAsync("localStorage.setItem", ClaveDe(usuario), tamano.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
            Console.Error.WriteLine($"[Kit] no se pudo recordar el tamaño de página: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
