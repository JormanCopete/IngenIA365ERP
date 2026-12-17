using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Recorrido 3 — Estado de cuenta de la persona (<c>/cartera/estado-de-cuenta</c>): buscar a la persona, ver su resumen y abrir
/// cada ventana de detalle de un crédito (cuotas, anticipadas, extras, plan, movimientos, simulación y el crédito por dentro).
/// La persona del piloto tiene un crédito recién desembolsado; aportes y ahorros salen en cero. Anota sus tiempos
/// (<see cref="Tiempos"/>) para compararlos con los de la versión con el kit (<see cref="EstadoDeCuentaConElKitRecorrido"/>, T421).
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class EstadoDeCuentaRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "estado-de-cuenta")
{
    private const string Buscador = "input[id^='buscador-persona']";

    [Fact]
    public async Task Buscar_a_la_persona_y_abrir_cada_detalle()
    {
        var coop = await PilotoDeCartera.DeLaCajaAsync(Producto);
        var documento = coop.DocumentoDeConsulta!;
        await EntrarAsync(coop.Administrador);
        await IrAsync("/cartera/estado-de-cuenta");

        var cabecera = Pagina.Locator(".erp-content .cabecera-de-persona");
        var productos = Pagina.Locator(".erp-content table.data-grid tbody tr");
        var opciones = Pagina.Locator(".lista-de-busqueda [role=option]");
        await CapturaAsync("sin-persona");
        var tiempos = new Tiempos("estado-de-cuenta");

        // ---- Documento completo + Enter elige a la persona de una ----
        await PonerCursorAsync(Buscador);
        await tiempos.MedirAsync("documento", () => DigitarAsync(documento, "documento de la persona"), documento.Length);
        await Expect(opciones).ToHaveCountAsync(1);
        await tiempos.MedirAsync("Enter elige a la persona", async () =>
        {
            await TeclaAsync("Enter");
            await Expect(cabecera.Locator("h4")).ToHaveTextAsync("Consulta Desembolso");
        });
        await ListaAsync();
        await Expect(cabecera).ToContainTextAsync($"Documento {documento}");
        await Expect(Kpi("Saldo de créditos")).ToHaveTextAsync("3.000.000");
        await Expect(Kpi("Total para cancelar")).ToHaveTextAsync("3.000.000");
        await Expect(Kpi("Aportes")).ToHaveTextAsync("0");
        await Expect(Kpi("Ahorros")).ToHaveTextAsync("0");
        await Expect(productos).ToHaveCountAsync(1);
        await Expect(productos.First).ToContainTextAsync("Crédito");
        await Expect(productos.First).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("fila-seleccionada"), new() { Timeout = 10_000 });
        await CapturaAsync("resumen", [cabecera.Locator(".texto-apoyo"), .. Fechas(Pagina.Locator(".erp-content"))]);

        // ---- El texto que cierra el estado de cuenta y los tres archivos de arriba ----
        // 2026-12-17 (pedido del dueño): el texto admite 500 caracteres con su cuenta; PDF, Word y Excel salen del servidor.
        var texto = Pagina.Locator(".erp-content textarea");
        await texto.FillAsync("Póngase al día antes del 30.");
        await Expect(Pagina.Locator(".erp-content")).ToContainTextAsync("28 de 500 caracteres");
        (await texto.GetAttributeAsync("maxlength")).Should().Be("500");
        foreach (var (boton, extension) in new[] { ("PDF", ".pdf"), ("Word", ".docx"), ("Excel", ".xlsx") })
        {
            var descarga = await Pagina.RunAndWaitForDownloadAsync(() =>
                Pagina.Locator(".page-header").GetByRole(AriaRole.Button, new() { Name = boton }).ClickAsync());
            descarga.SuggestedFilename.Should().StartWith($"estado-de-cuenta-{documento}-").And.EndWith(extension);
        }
        await ListaAsync();

        // ---- Esc cierra el diálogo aunque el cursor no esté adentro ----
        // 036 (hallazgo de la etapa 1): el diálogo atiende Esc sólo con el cursor adentro, y lo toma un instante después de abrir; antes de
        // eso Esc no hacía nada. Se saca el cursor del diálogo abierto y Esc igual lo cierra.
        await TeclaAsync("F3");
        await DialogoAbiertoAsync("F3 (cuotas pendientes), para Esc con el cursor afuera");
        await Pagina.EvaluateAsync("() => document.activeElement.blur()");
        await CerrarConEscAsync("Esc con el cursor fuera del diálogo");

        // ---- Cada ventana de detalle se abre con su tecla y se cierra con Esc ----
        foreach (var (tecla, titulo, captura) in new[]
                 {
                     ("F3", "Cuotas pendientes", "cuotas-pendientes"),
                     ("F4", "Cuotas anticipadas", "cuotas-anticipadas"),
                     ("F6", "Cuotas extras", "cuotas-extras"),
                     ("F7", "Plan de pagos", "plan-de-pagos"),
                     ("F8", "Movimientos", "movimientos"),
                     ("Control+Alt+s", "Simular cuánto paga para cancelar", "simular-cancelacion"),
                 })
        {
            await tiempos.MedirAsync($"{tecla} abre", async () =>
            {
                await TeclaAsync(tecla);
                await Expect(Dialogo.Locator(".e-dlg-header")).ToContainTextAsync(titulo);
            });
            var dialogo = await DialogoAbiertoAsync($"{tecla} ({titulo})");
            (await dialogo.Locator(".e-dlg-header").InnerTextAsync()).Should().StartWith(titulo);
            // Las cifras de cada cuota dependen del día del desembolso (hoy): se tapa el cuerpo de la tabla y se deja su forma.
            await CapturaDeAsync(dialogo, captura,
                [dialogo.Locator("tbody, tfoot"), dialogo.Locator("p, .texto-apoyo").Filter(new() { HasText = "desde" }), .. Fechas(dialogo)]);
            await CerrarConEscAsync($"Esc en «{titulo}»");
        }

        // El plan trae las 36 cuotas del crédito.
        await TeclaAsync("F7");
        var plan = await DialogoAbiertoAsync("F7 (plan de pagos)");
        await Expect(plan.Locator("tbody tr")).ToHaveCountAsync(36);
        await CerrarConEscAsync("Esc en el plan de pagos");

        // ---- F9 abre el crédito por dentro, en una ventana sobre el estado de cuenta ----
        await TeclaAsync("F9");
        var credito = await DialogoAbiertoAsync("F9 (abrir el producto)");
        await Expect(credito.Locator(".e-dlg-content")).ToContainTextAsync("Deudor: Consulta Desembolso");
        await Expect(credito.Locator(".e-dlg-content")).ToContainTextAsync("3.000.000,00 COP");
        await CapturaDeAsync(credito, "credito-por-dentro", Fechas(credito));
        await CerrarConEscAsync("Esc en el crédito");
        (await Pagina.TitleAsync()).Should().StartWith("Estado de cuenta");

        // ---- F2 vuelve al buscador; ↑ ↓ recorren la lista y Enter elige ----
        // F2 apenas cerrado el crédito con Esc, sin esperar a que el diálogo termine de cerrarse.
        await tiempos.MedirAsync("F2", async () =>
        {
            await TeclaAsync("F2");
            await CursorEnAsync(Buscador, "F2");
        });
        // El buscador busca 200 ms después de la última tecla y cada respuesta vuelve a pintar la lista con la primera elegida: las
        // flechas van después de la respuesta de lo escrito completo.
        var busqueda = Pagina.WaitForResponseAsync(r => r.Url.Contains("/api/core/people/search?q=desem"));
        await tiempos.MedirAsync("apellido", () => DigitarAsync("desem", "apellido de las personas del piloto"), "desem".Length);
        await busqueda;
        await Expect(opciones).ToHaveCountAsync(2);
        await ElegidaAsync(0, "al buscar queda elegida la primera");
        // 036 (hallazgo de la etapa 1): el diálogo que se cerraba le quitaba el cursor al buscador unos 400 ms después de Esc, y cuando
        // llegaban los resultados el cursor ya no estaba ahí. Ahora sigue en el buscador y las flechas funcionan sin volver a él.
        await CursorEnAsync(Buscador, "al llegar los resultados");
        await tiempos.MedirAsync("↓ en la lista", async () =>
        {
            await TeclaAsync("ArrowDown");
            await ElegidaAsync(1, "↓ baja a la segunda");
        });
        await TeclaAsync("ArrowDown");
        await ElegidaAsync(1, "↓ en la última se queda en la última");
        await TeclaAsync("ArrowUp");
        await ElegidaAsync(0, "↑ sube a la primera");
        var primera = (await opciones.First.InnerTextAsync()).Trim();
        await TeclaAsync("Enter");
        await Expect(cabecera).ToContainTextAsync($"Documento {primera.Split(' ', '\n')[0]}");
        // El texto es de la persona que se estaba viendo: al buscar de nuevo se borra.
        await Expect(texto).ToHaveValueAsync("");
        tiempos.Guardar(Salida);

        SinErrores();
    }

    private ILocator Kpi(string rotulo) =>
        Pagina.Locator(".erp-content .kpi-card").Filter(new() { Has = Pagina.Locator(".kpi-label", new() { HasTextRegex = new System.Text.RegularExpressions.Regex($"^{System.Text.RegularExpressions.Regex.Escape(rotulo)}$") }) }).Locator(".kpi-value");

    /// <summary>Comprueba cuál opción de la lista del buscador quedó elegida (después de que la pantalla se asiente).</summary>
    private async Task ElegidaAsync(int esperada, string paso)
    {
        await Pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
        const string Guion = "() => [...document.querySelectorAll('.lista-de-busqueda [role=option]')].findIndex(e => e.getAttribute('aria-selected') === 'true')";
        try
        {
            await Pagina.WaitForFunctionAsync($"n => ({Guion})() === n", esperada, new() { Timeout = 5_000 });
        }
        catch (TimeoutException)
        {
            throw new Xunit.Sdk.XunitException($"{paso}: debía quedar elegida la opción {esperada} y quedó la {await Pagina.EvaluateAsync<int>(Guion)}.");
        }
    }
}
