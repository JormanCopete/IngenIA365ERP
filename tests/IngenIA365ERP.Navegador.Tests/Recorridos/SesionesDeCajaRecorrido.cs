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
        var tiempos = new Tiempos("sesiones-de-caja");
        var diaDelArqueo = contenido.Locator(".zona-cargable > p.texto-apoyo").First;

        // ---- Cajas del día, mientras carga ----
        // 036 (hallazgo de la etapa 1): mientras llegaba la política de caja, «Cajas del día» decía «0 caja(s) · No hay cajas» con una abierta.
        // Con esa respuesta demorada, la pantalla no dice nada de las cajas hasta tenerlas, y entonces cuenta la abierta.
        await Pagina.RouteAsync("**/sessions/count-policy", async r => { await Task.Delay(3000); await r.ContinueAsync(); });
        await Pagina.GotoAsync("/recaudo/cajas", new() { WaitUntil = WaitUntilState.Commit });
        var vistos = await LoQueDiceCajasDelDiaAsync();
        await Pagina.UnrouteAsync("**/sessions/count-policy");
        vistos.Should().NotContain(v => v.Contains("0 caja(s)") || v.Contains("No hay cajas"), "mientras carga no dice que no hay cajas");
        vistos.Last().Should().StartWith("1 caja(s) · 1 abierta(s)");
        await ListaAsync();
        await IrAsync("/recaudo/sesiones");
        await ListaAsync();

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
        await tiempos.MedirAsync("contar por billetes", async () =>
        {
            await efectivo.Locator("label", new() { HasText = "Billete por billete" }).ClickAsync();
            await Expect(Pagina.Locator(Cantidades)).ToHaveCountAsync(11);
        });
        // Al elegirlo, el cursor queda en el primer billete (decisión del dueño, 2026-12-14; antes había que ponerlo ahí).
        await CursorDentroDeAsync("tr", "Billete de 100.000", "al elegir «Billete por billete»");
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
        await CursorDentroDeAsync("label", "Total contado", "Enter en la última moneda");
        await TeclaAsync("Enter");
        await CursorEnBotonAsync("Siguiente: revisar", "Enter en el total del otro medio");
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
        // No hay motivo que escribir: el cursor no queda en ningún botón, tampoco en «Cerrar la caja» (decisión del dueño, 2026-12-14).
        // Se llega al botón con Tab.
        (await Teclado.FocoAsync(Pagina)).Should().Be("(ninguno)", "al llegar al paso 2 sin motivo que escribir, el cursor no queda en ningún control");
        await CapturaAsync("arqueo-paso-2", diaDelArqueo);
        await TeclaAsync("Tab");
        await CursorEnBotonAsync("Volver a contar", "Tab al llegar al paso 2");
        await TeclaAsync("Tab");
        await CursorEnBotonAsync("Cerrar la caja", "segundo Tab");
        await TeclaAsync("Enter");
        await AvisoAsync("Caja cerrada.");
        await Expect(contenido).ToContainTextAsync("La caja quedó cerrada");
        // El encabezado dice cómo quedó la caja (036: antes seguía diciendo «Abierta»).
        await Expect(diaDelArqueo).ToHaveTextAsync(new Regex(@"· Cerrada$"));
        await ListaAsync();
        await CapturaAsync("caja-cerrada", diaDelArqueo);

        // ---- Volver a abrir, con el teclado ----
        await contenido.GetByRole(AriaRole.Link, new() { Name = "Listo" }).ClickAsync();
        await Pagina.WaitForURLAsync(new Regex("/recaudo/sesiones$"));
        await ListaAsync();
        await Expect(contenido.GetByRole(AriaRole.Button, new() { Name = "Abrir la caja" })).ToBeVisibleAsync();
        // Al volver a abrir, el cursor queda en el selector de la caja (decisión del dueño, 2026-12-14; antes había que ponerlo ahí).
        await CursorDentroDeAsync("label", "Caja *", "al volver a abrir la caja");
        await CapturaAsync("apertura");

        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Un solo valor", "Enter en la caja");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Base", "Enter en la forma de contar");
        await tiempos.MedirAsync("base", () => DigitarValorAsync("500000", "base"), 6);
        await TeclaAsync("Enter");
        await CursorEnBotonAsync("Abrir la caja", "Enter en la base");
        (await contenido.Locator("input[data-valor]").First.InputValueAsync()).Should().Be("500000", "el campo se puede editar: muestra el valor sin puntos de miles");
        await TeclaAsync("Enter");
        await AvisoAsync("Caja abierta.");
        await Expect(abierta.Locator("h4")).ToContainTextAsync("Su caja abierta:");
        await Expect(abierta.Locator("table.caja-esperado tbody tr").First).ToContainTextAsync("500");

        SinErrores();
        tiempos.Guardar(Salida);
    }

    /// <summary>Lo que «Cajas del día» dice de las cajas (la cuenta y si dice que no hay), cada vez que cambia, hasta que cuenta alguna.</summary>
    private async Task<string[]> LoQueDiceCajasDelDiaAsync() => await Pagina.EvaluateAsync<string[]>(@"() => new Promise(fin => {
        const vistos = [], t0 = performance.now();
        const mirar = () => {
            const txt = document.querySelector('.erp-content')?.innerText ?? '';
            const v = [txt.match(/\d+ caja\(s\)[^\n]*/)?.[0], txt.includes('No hay cajas') ? 'No hay cajas' : null].filter(x => x).join(' | ');
            if (v && vistos[vistos.length - 1] !== v) vistos.push(v);
            if (/[1-9]\d* caja\(s\)/.test(v) || performance.now() - t0 > 15000) fin(vistos); else setTimeout(mirar, 20);
        };
        mirar();
    })");
}
