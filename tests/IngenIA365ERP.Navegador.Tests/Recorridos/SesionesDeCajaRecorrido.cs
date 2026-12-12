using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Recorrido 4 — Sesiones de caja y cierre (<c>/recaudo/sesiones</c> y <c>/recaudo/sesiones/{id}/cierre</c>): ver la caja abierta,
/// arquearla en dos pasos contando billete por billete, cerrarla y volver a abrirla con su base. La siembra deja la caja abierta
/// con 500.000 de base y el recorrido la deja igual: se puede repetir sobre el mismo producto.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class SesionesDeCajaRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "sesiones-de-caja")
{
    private const string Cantidades = ".erp-content input[type=number]";

    [Fact]
    public async Task Arquear_cerrar_y_volver_a_abrir()
    {
        var coop = await PilotoDeCartera.DeLasSesionesAsync(Producto);
        await EntrarAsync(coop.Administrador);
        await IrAsync("/recaudo/sesiones");

        var contenido = Pagina.Locator(".erp-content");
        var abierta = contenido.Locator("section.caja-abierta");
        var efectivo = contenido.Locator("section.caja-medio").First;
        var diaDelArqueo = contenido.Locator(".zona-cargable > p.texto-apoyo").First;

        // ---- La caja abierta ----
        await Expect(abierta.Locator("h4")).ToContainTextAsync("Su caja abierta:");
        await Expect(abierta.Locator(".caja-resumen")).ToContainTextAsync(new Regex(@"Base\s*500\.000"));
        await Expect(abierta.Locator("table.caja-esperado tbody tr")).ToHaveCountAsync(2);
        // El resumen trae el día y la hora de apertura; la hora cambia de ancho y corre lo que sigue: va tapado entero.
        await CapturaAsync("mi-caja-abierta", abierta.Locator(".caja-resumen"));

        // ---- El arqueo, paso 1: contar ----
        await abierta.GetByRole(AriaRole.Link, new() { Name = "Arquear y cerrar" }).ClickAsync();
        await Pagina.WaitForURLAsync(new Regex("/recaudo/sesiones/[0-9a-f-]{36}/cierre$"));
        await ListaAsync();
        await Expect(contenido.Locator("ol.caja-pasos li.activo")).ToHaveTextAsync("1. Cuente");
        await Expect(efectivo.Locator("p").Last).ToContainTextAsync("Esperado 500.000 · contado 0 · diferencia -500.000");
        await CapturaAsync("arqueo-paso-1", diaDelArqueo);

        // El guion de teclado: billete por billete, Enter baja de una cantidad a la siguiente.
        await efectivo.Locator("label", new() { HasText = "Billete por billete" }).ClickAsync();
        await Expect(Pagina.Locator(Cantidades)).ToHaveCountAsync(11);
        await PonerCursorAsync(Cantidades);
        await CursorDentroDeAsync("tr", "Billete de 100.000", "inicio del conteo");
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
            await TeclaAsync("Enter");
            await CursorDentroDeAsync("tr", valor, $"Enter en «{anterior}»");
            anterior = valor;
        }
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Total contado", "Enter en la última moneda");
        await TeclaAsync("Enter");
        await CursorEnBotonAsync("Siguiente: revisar", "Enter en el total del otro medio");
        await Expect(efectivo.Locator("p").Last).ToContainTextAsync("Esperado 500.000 · contado 500.000 · diferencia 0");
        await CapturaAsync("arqueo-paso-1-billetes", diaDelArqueo);

        // ---- El arqueo, paso 2: revisar y cerrar ----
        await TeclaAsync("Enter");
        await Expect(contenido.Locator("ol.caja-pasos li.activo")).ToHaveTextAsync("2. Revise y cierre");
        await Expect(contenido).ToContainTextAsync("La caja cuadra.");
        await ListaAsync();
        await CapturaAsync("arqueo-paso-2", diaDelArqueo);
        // Al llegar al paso 2 el cursor no queda en ningún control: se llega al botón con Tab.
        await TeclaAsync("Tab");
        await CursorEnBotonAsync("Volver a contar", "Tab al llegar al paso 2");
        await TeclaAsync("Tab");
        await CursorEnBotonAsync("Cerrar la caja", "segundo Tab");
        await TeclaAsync("Enter");
        await AvisoAsync("Caja cerrada.");
        await Expect(contenido).ToContainTextAsync("La caja quedó cerrada");
        await ListaAsync();
        await CapturaAsync("caja-cerrada", diaDelArqueo);

        // ---- Volver a abrir, con el teclado ----
        await contenido.GetByRole(AriaRole.Link, new() { Name = "Listo" }).ClickAsync();
        await Pagina.WaitForURLAsync(new Regex("/recaudo/sesiones$"));
        await ListaAsync();
        await Expect(contenido.GetByRole(AriaRole.Button, new() { Name = "Abrir la caja" })).ToBeVisibleAsync();
        await CapturaAsync("apertura");

        await PonerCursorAsync(".erp-content select");
        await CursorDentroDeAsync("label", "Caja *", "inicio de la apertura");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Un solo valor", "Enter en la caja");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Base", "Enter en la forma de contar");
        await DigitarValorAsync("500000", "base");
        await TeclaAsync("Enter");
        await CursorEnBotonAsync("Abrir la caja", "Enter en la base");
        (await contenido.Locator("input[data-valor]").First.InputValueAsync()).Should().Be("500.000", "al salir del campo el valor queda con sus puntos");
        await TeclaAsync("Enter");
        await AvisoAsync("Caja abierta.");
        await Expect(abierta.Locator("h4")).ToContainTextAsync("Su caja abierta:");
        await Expect(abierta.Locator("table.caja-esperado tbody tr").First).ToContainTextAsync("500");

        SinErrores();
    }
}
