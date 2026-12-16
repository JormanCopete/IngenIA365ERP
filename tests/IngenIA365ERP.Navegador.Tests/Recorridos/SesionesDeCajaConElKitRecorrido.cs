using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Feature 036 (T426): Sesiones de caja y cierre con el interruptor encendido, sobre la versión hecha con el kit y contra el servidor de la prueba:
/// arquea billete por billete, cierra la caja de verdad y la vuelve a abrir con su base, con las mismas teclas de
/// <see cref="SesionesDeCajaRecorrido"/>. Al terminar la caja queda abierta con 500.000, como estaba, y el interruptor apagado.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class SesionesDeCajaConElKitRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "sesiones-de-caja-kit")
{
    [Fact]
    public async Task Con_el_kit_arquear_cerrar_y_volver_a_abrir()
    {
        var coop = await PilotoDeCartera.DeLasSesionesAsync(Producto);
        await VentanasDelUsuarioAsync(coop.Token, "[\"sesiones-de-caja\"]");
        try
        {
            await RecorrerAsync(coop);
        }
        finally
        {
            await VentanasDelUsuarioAsync(coop.Token, "[]");
        }
    }

    private async Task RecorrerAsync(PilotoDeCartera coop)
    {
        await EntrarAsync(coop.Administrador);
        await IrAsync("/recaudo/sesiones");

        var contenido = Pagina.Locator(".erp-content");
        var abierta = contenido.Locator("section.caja-abierta");
        var efectivo = contenido.Locator("section.caja-medio").First;
        var cantidades = contenido.Locator(".conteo-por-billetes input[data-valor]");
        var diaDelArqueo = contenido.Locator(".zona-cargable > p.texto-apoyo").First;
        var tiempos = new Tiempos("sesiones-de-caja-kit");

        // ---- La caja abierta ----
        await Expect(contenido.Locator("h1")).ToHaveTextAsync("Mi caja");
        await ListaAsync();
        await Expect(abierta.Locator("h4")).ToContainTextAsync("Su caja abierta:");
        await Expect(abierta.Locator(".caja-resumen")).ToContainTextAsync(new Regex(@"Base\s*500\.000"));
        await Expect(abierta.Locator(".caja-esperado tbody tr")).ToHaveCountAsync(2);
        await CapturaAsync("mi-caja-abierta", abierta.Locator(".caja-resumen"));

        // ---- El arqueo, paso 1: contar ----
        await abierta.GetByRole(AriaRole.Button, new() { Name = "Arquear y cerrar" }).ClickAsync();
        await Pagina.WaitForURLAsync(new Regex("/recaudo/sesiones/[0-9a-f-]{36}/cierre$"));
        await ListaAsync();
        await Expect(contenido.Locator("ol.caja-pasos li.activo")).ToHaveTextAsync("1. Cuente");
        await Expect(efectivo.Locator("p").Last).ToContainTextAsync("Esperado 500.000 · contado 0 · diferencia -500.000");
        (await Pagina.EvaluateAsync<bool>("() => !!document.activeElement.closest('.caja-arqueo')")).Should()
            .BeFalse("el arqueo abre sin cursor en el conteo (decisión del dueño)");
        await CapturaAsync("arqueo-paso-1", diaDelArqueo);

        // El guion de teclado: billete por billete, Enter baja de una cantidad a la siguiente.
        await tiempos.MedirAsync("contar por billetes", async () =>
        {
            await efectivo.Locator(".kit-interruptor-rotulo", new() { HasText = "Contar billete por billete" }).ClickAsync();
            await Expect(cantidades).ToHaveCountAsync(11);
        });
        await CursorDentroDeAsync("tr", "Billete de 100.000", "al encender «Contar billete por billete»");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("tr", "Billete de 50.000", "Enter en los de 100.000");
        await DigitarAsync("10", "cantidad de billetes de 50.000");
        string[] siguientes =
        [
            "Billete de 20.000", "Billete de 10.000", "Billete de 5.000", "Billete de 2.000",
            "Moneda de 1.000", "Moneda de 500", "Moneda de 200", "Moneda de 100", "Moneda de 50",
        ];
        var anterior = "Billete de 50.000";
        foreach (var valor in siguientes)
        {
            await tiempos.MedirAsync($"Enter en «{anterior}»", async () =>
            {
                await TeclaAsync("Enter");
                await CursorDentroDeAsync("tr", valor, $"Enter en «{anterior}»");
            });
            anterior = valor;
        }
        await TeclaAsync("Enter");
        await CursorDentroDeAsync(".kit-campo", "Total contado", "Enter en la última moneda");
        await TeclaAsync("Enter");
        await CursorEnBotonAsync("Siguiente: revisar", "Enter en el total del otro medio");
        await Expect(efectivo.Locator("tfoot th").Last).ToHaveTextAsync("500.000");
        await Expect(efectivo.Locator("p").Last).ToContainTextAsync("Esperado 500.000 · contado 500.000 · diferencia 0");
        await CapturaAsync("arqueo-paso-1-billetes", diaDelArqueo);

        // ---- El arqueo, paso 2: revisar y cerrar ----
        await tiempos.MedirAsync("«Siguiente: revisar»", async () =>
        {
            await TeclaAsync("Enter");
            await Expect(contenido.Locator("ol.caja-pasos li.activo")).ToHaveTextAsync("2. Revise y cierre");
        });
        await Expect(contenido).ToContainTextAsync("La caja cuadra.");
        await ListaAsync();
        (await Teclado.FocoAsync(Pagina)).Should().Be("(ninguno)", "al llegar al paso 2 sin motivo que escribir, el cursor no queda en ningún control");
        await CapturaAsync("arqueo-paso-2", diaDelArqueo);
        await TeclaAsync("Tab");
        await CursorEnBotonAsync("Volver a contar", "Tab al llegar al paso 2");
        await TeclaAsync("Tab");
        await CursorEnBotonAsync("Cerrar la caja", "segundo Tab");
        await TeclaAsync("Enter");
        await AvisoAsync("Caja cerrada.");
        await Expect(contenido).ToContainTextAsync("La caja quedó cerrada");
        await Expect(diaDelArqueo).ToHaveTextAsync(new Regex(@"· Cerrada$"));
        await ListaAsync();
        await CapturaAsync("caja-cerrada", diaDelArqueo);

        // ---- Volver a abrir, con el teclado ----
        await contenido.GetByRole(AriaRole.Button, new() { Name = "Listo" }).ClickAsync();
        await Pagina.WaitForURLAsync(new Regex("/recaudo/sesiones$"));
        await ListaAsync();
        await Expect(contenido.GetByRole(AriaRole.Button, new() { Name = "Abrir la caja" })).ToBeVisibleAsync();
        await CursorDentroDeAsync(".kit-campo", "Caja", "al volver a abrir la caja");
        await CapturaAsync("apertura");

        await TeclaAsync("Enter");
        await CursorDentroDeAsync(".kit-campo", "Contar billete por billete", "Enter en la caja");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync(".kit-campo", "Base", "Enter en la forma de contar");
        await tiempos.MedirAsync("base", () => DigitarValorAsync("500000", "base"), 6);
        await TeclaAsync("Enter");
        await CursorEnBotonAsync("Abrir la caja", "Enter en la base");
        (await contenido.Locator(".caja-apertura input[data-valor]").First.InputValueAsync()).Should().Be("500000");
        await TeclaAsync("Enter");
        await AvisoAsync("Caja abierta.");
        await Expect(abierta.Locator("h4")).ToContainTextAsync("Su caja abierta:");
        await Expect(abierta.Locator(".caja-resumen")).ToContainTextAsync(new Regex(@"Base\s*500\.000"));

        SinErrores();
        tiempos.Guardar(Salida);
    }
}
