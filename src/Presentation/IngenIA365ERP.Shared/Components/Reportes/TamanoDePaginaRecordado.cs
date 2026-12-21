using System.Globalization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Reportes;

/// <summary>
/// 2026-12-21 (libro auxiliar con miles de movimientos): las líneas por página de las tablas de informe (10, 20, 50 o 100; 20 de
/// entrada) y el tamaño que la persona eligió, recordado en este navegador por usuario. Es la misma clave que usan las tablas del kit
/// de la 036 en develop, para que el tamaño elegido siga valiendo cuando lleguen. En release va aquí, sin el kit.
/// </summary>
public static class TamanoDePaginaRecordado
{
    /// <summary>El tamaño de página mientras la persona no elija otro.</summary>
    public const int PorDefecto = 20;

    /// <summary>Los tamaños que se ofrecen.</summary>
    public static readonly IReadOnlyList<int> Tamanos = [10, 20, 50, 100];

    /// <summary>La clave en el almacenamiento del navegador para ese usuario.</summary>
    public static string ClaveDe(string? usuario) => $"erp-kit-tamano-de-pagina:{(string.IsNullOrWhiteSpace(usuario) ? "anonimo" : usuario)}";

    /// <summary>Lo guardado si es uno de los tamaños que se ofrecen; si no, el de siempre.</summary>
    public static int Interpretar(string? guardado) =>
        int.TryParse(guardado, NumberStyles.None, CultureInfo.InvariantCulture, out var tamano) && Tamanos.Contains(tamano) ? tamano : PorDefecto;

    /// <summary>Cuántas páginas salen de <paramref name="total"/> filas con <paramref name="tamano"/> por página (al menos una).</summary>
    public static int PaginasDe(int total, int tamano) => Math.Max(1, (total + Math.Max(1, tamano) - 1) / Math.Max(1, tamano));

    /// <summary>De quién es lo recordado: el identificador del usuario de la sesión, o nulo sin sesión.</summary>
    public static async Task<string?> UsuarioDeAsync(Task<AuthenticationState>? sesion)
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
            Console.Error.WriteLine($"[Informes] no se pudo leer el tamaño de página recordado: {ex.GetType().Name}: {ex.Message}");
            return PorDefecto;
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
            Console.Error.WriteLine($"[Informes] no se pudo recordar el tamaño de página: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
