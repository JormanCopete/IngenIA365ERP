using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace IngenIA365ERP.Navegador.Tests.Infraestructura;

/// <summary>Quien entra: su correo, su clave y el secreto de su segundo factor (todo creado en la corrida, nada real).</summary>
public sealed record Usuario(string Correo, string Clave, string SecretoTotp)
{
    /// <summary>El código de seis dígitos que vale ahora, con el mismo algoritmo del servidor.</summary>
    public string CodigoTotp() => new OtpNet.Totp(OtpNet.Base32Encoding.ToBytes(SecretoTotp)).ComputeTotp();
}

/// <summary>
/// El ingreso por la pantalla, como lo hace una persona: correo y clave, el código del segundo factor y, si la cuenta tiene
/// varias cooperativas, la elección. La sesión vive en la pestaña (sessionStorage) y el refresh rota, así que cada recorrido
/// entra por su cuenta en vez de compartir una sesión guardada.
/// </summary>
public static class Sesion
{
    private static readonly Regex Desafio = new("/security/mfa-challenge", RegexOptions.Compiled);
    private static readonly Regex FueraDelIngreso = new("^(?!.*/(security/login|login|security/mfa-challenge|security/select-tenant)).*$", RegexOptions.Compiled);

    public static async Task EntrarAsync(IPage pagina, Usuario usuario)
    {
        await pagina.GotoAsync("/security/login");
        // El botón dice «Cargando…» hasta que la página es interactiva: antes de eso el formulario no hace nada.
        var continuar = pagina.GetByRole(AriaRole.Button, new() { Name = "Continuar" });
        await continuar.WaitForAsync();
        await pagina.Locator("input[autocomplete='username']").FillAsync(usuario.Correo);
        await pagina.Locator("input[type='password']").FillAsync(usuario.Clave);
        await continuar.ClickAsync();

        await pagina.WaitForURLAsync(Desafio);
        var codigo = pagina.Locator("form input").First;
        await codigo.WaitForAsync();
        await codigo.FillAsync(usuario.CodigoTotp());
        await pagina.Locator("form button[type='submit']").First.ClickAsync();

        await pagina.WaitForURLAsync(FueraDelIngreso);
        await PantallaListaAsync(pagina);
    }

    /// <summary>Va a una ruta de la aplicación ya con sesión y espera a que la pantalla termine de cargar.</summary>
    public static async Task IrAsync(IPage pagina, string ruta)
    {
        await pagina.GotoAsync(ruta);
        await PantallaListaAsync(pagina);
    }

    /// <summary>
    /// Espera a que no quede nada cargando: sin peticiones en vuelo y sin indicadores de carga a la vista. Nunca un tiempo fijo.
    /// </summary>
    public static async Task PantallaListaAsync(IPage pagina)
    {
        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await SinIndicadoresAsync(pagina);
    }

    /// <summary>Ninguna zona espera datos: .zona-cargable.esta-cargando es el IndicadorDeCarga de la aplicación mientras espera.</summary>
    public static async Task SinIndicadoresAsync(IPage pagina)
    {
        try
        {
            await pagina.WaitForFunctionAsync("() => !document.querySelector('.zona-cargable.esta-cargando')");
        }
        catch (TimeoutException)
        {
            var zonas = await pagina.EvaluateAsync<string[]>(
                "() => [...document.querySelectorAll('.zona-cargable.esta-cargando')].map(z => (z.offsetParent ? 'a la vista' : 'oculta') + ' en «' + (z.parentElement?.className ?? '') + '»: ' + z.textContent.trim().replace(/\\s+/g, ' ').slice(0, 160))");
            throw new Xunit.Sdk.XunitException("Una zona se quedó cargando:\n" + string.Join("\n", zonas));
        }
    }
}
