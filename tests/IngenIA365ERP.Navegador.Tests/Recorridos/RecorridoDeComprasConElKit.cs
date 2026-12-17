using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>Feature 036 (T431): lo común de los recorridos de Compras con el kit: el interruptor, los campos del kit y sus listas desplegables.</summary>
public abstract class RecorridoDeComprasConElKit(ProductoCompleto producto, ITestOutputHelper salida, string nombre) : RecorridoDeCompras(producto, salida, nombre)
{
    /// <summary>Enciende la ventana «compras» para el administrador mientras dura el recorrido y la apaga al terminar, pase o falle.</summary>
    protected async Task ConElKitAsync(PilotoComercial coop, Func<Task> recorrer)
    {
        await VentanasDelUsuarioAsync(coop, "[\"compras\"]");
        try { await recorrer(); }
        finally { await VentanasDelUsuarioAsync(coop, "[]"); }
    }

    protected Task CursorEnEtiquetaAsync(string etiqueta, string paso) => CursorDentroDeAsync(".kit-campo", etiqueta, paso);

    /// <summary>El campo del kit con ese rótulo exacto.</summary>
    protected static ILocator CampoDelKit(ILocator zona, string rotulo) =>
        zona.Locator(".kit-campo").Filter(new() { Has = zona.Page.Locator("label", new() { HasTextRegex = new Regex($"^\\s*{Regex.Escape(rotulo)}\\s*\\*?\\s*$") }) }).First;

    protected static ILocator Entrada(ILocator zona, string rotulo) => CampoDelKit(zona, rotulo).Locator("input:not([type=hidden]), textarea").First;

    /// <summary>Las partes de la factura van una debajo de otra: ninguna queda encima de la siguiente (el texto se leería igual y la captura se aceptaría).</summary>
    protected async Task NadaEncimadoAsync(string paso)
    {
        var encimadas = await Pagina.EvaluateAsync<string[]>("""
            () => {
              const partes = [...document.querySelectorAll('.ventana-desplazable > .zona-cargable > *')].filter(e => e.offsetHeight > 0);
              const fondo = e => Math.max(e.getBoundingClientRect().bottom, ...[...e.querySelectorAll('table, .info-card, p')].map(x => x.getBoundingClientRect().bottom));
              return partes.slice(1).filter((e, i) => e.getBoundingClientRect().top < fondo(partes[i]) - 1).map(e => e.innerText.trim().slice(0, 40));
            }
            """);
        encimadas.Should().BeEmpty($"{paso}: ninguna parte de la ventana tapa a otra");
    }

    protected ILocator ListaAbierta => Pagina.Locator(".e-ddl.e-popup-open");

    protected Task ElegirAsync(ILocator zona, string rotulo, string opcion) => ElegirEnAsync(CampoDelKit(zona, rotulo), opcion);

    protected async Task ElegirEnAsync(ILocator campo, string opcion)
    {
        // Dentro de las líneas es un select (CampoListaDeLinea); fuera de ellas, la lista de Syncfusion.
        if (await campo.Locator("select").CountAsync() > 0)
        {
            var texto = await campo.Locator("option", new() { HasText = opcion }).First.TextContentAsync();
            await campo.Locator("select").SelectOptionAsync(new SelectOptionValue { Label = texto!.Trim() });
            return;
        }
        await campo.Locator(".e-ddl").ClickAsync();
        await ListaAbierta.Locator("li", new() { HasText = opcion }).First.ClickAsync();
        await Expect(ListaAbierta).ToHaveCountAsync(0);
    }

    protected async Task EscribirEnAsync(ILocator campo, string texto)
    {
        await SeleccionarAsync(campo);
        await DigitarAsync(texto, $"«{texto}»");
    }

    protected async Task PegarAsync(ILocator campo, string texto)
    {
        await SeleccionarAsync(campo);
        await Pagina.EvaluateAsync("t => navigator.clipboard.writeText(t)", texto);
        await TeclaAsync("Control+V");
        await Expect(campo).ToHaveValueAsync(texto);
    }

    protected async Task SeleccionarAsync(ILocator campo)
    {
        await campo.FocusAsync();
        // Al tomar el cursor el campo se selecciona un instante después (teclado.js): antes de eso se perdería la primera tecla.
        await Task.Delay(100);
        await TeclaAsync("Control+A");
    }
}
