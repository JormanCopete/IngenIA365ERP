using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace IngenIA365ERP.Navegador.Tests.Infraestructura;

/// <summary>Cómo se encuentran y se llenan los campos del kit desde un recorrido, por su rótulo (feature 036).</summary>
public static class CamposDelKit
{
    /// <summary>El campo del kit cuyo rótulo es ése (con su asterisco, si es obligatorio) o, con <paramref name="empieza"/>, empieza por él.</summary>
    public static ILocator Campo(ILocator zona, string rotulo, bool empieza = false) => zona.Locator(".kit-campo").Filter(new()
    {
        Has = zona.Page.Locator("label", new() { HasTextRegex = new Regex($"^\\s*{Regex.Escape(rotulo)}{(empieza ? "" : "\\s*\\*?\\s*$")}") }),
    }).First;

    public static ILocator Entrada(ILocator zona, string rotulo, bool empieza = false) => Campo(zona, rotulo, empieza).Locator("input:not([type=hidden]), textarea").First;

    /// <summary>Abre la lista de Syncfusion del campo y elige la opción.</summary>
    public static async Task ElegirAsync(ILocator zona, string rotulo, string opcion)
    {
        var abierta = zona.Page.Locator(".e-ddl.e-popup-open");
        await Campo(zona, rotulo).Locator(".e-input-group-icon.e-ddl-icon, .e-ddl-icon").First.ClickAsync();
        await abierta.Locator("li", new() { HasText = opcion }).First.ClickAsync();
        await Assertions.Expect(abierta).ToHaveCountAsync(0);
    }
}
