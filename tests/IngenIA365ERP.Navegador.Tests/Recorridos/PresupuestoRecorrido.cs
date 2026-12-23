using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Feature 042: la ventana nueva del presupuesto en el producto completo. Se digita y se guarda, el resumen y los informes leen lo guardado, un informe se
/// cambia sin salir, y la configuración abre. Sin capturas de referencia: el mes de hoy cambia lo que se ve.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class PresupuestoRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "presupuesto")
{
    [Fact]
    public async Task Se_digita_se_consulta_y_se_configura()
    {
        const string sufijo = "pilotopresupuesto";
        var anio = DateTime.Today.Year;
        var coop = await ContabilidadE2E.CooperativaAisladaAsync(Producto.Api, sufijo, anio);
        using (var http = Producto.Api.CreateClient())
        {
            await ContabilidadE2E.CrearAuxiliarAsync(http, coop.TokenAdmin, ContabilidadE2E.GastoAseo, "Aseo");
            await ContabilidadE2E.CrearAuxiliarAsync(http, coop.TokenAdmin, ContabilidadE2E.HonorariosPorPagar, "Honorarios");
            var aseo = await ContabilidadE2E.CuentaAsync(http, coop.TokenAdmin, ContabilidadE2E.GastoAseo);
            var alta = await ContabilidadE2E.EnviarAsync(http, coop.TokenAdmin, HttpMethod.Post, "/api/accounting/budgets",
                new { year = anio, lines = new[] { new { accountPublicId = aseo, amounts = Enumerable.Repeat(100_000m, 12) } } });
            Assert.True(alta.IsSuccessStatusCode, await alta.Content.ReadAsStringAsync());
            await ContabilidadE2E.ContabilizarAsync(http, coop.TokenAdmin, new DateOnly(anio, 1, 10), "Aseo",
                [ContabilidadE2E.Linea(ContabilidadE2E.GastoAseo, coop.SucursalPrincipal, 900_000m, 0m), ContabilidadE2E.Linea(ContabilidadE2E.HonorariosPorPagar, coop.SucursalPrincipal, 0m, 900_000m)]);
            await VentanasDelUsuarioAsync(coop.TokenAdmin, "[\"presupuesto\"]");
            await EntrarAsync(await Ingreso.ConSegundoFactorAsync(http, coop.TokenAdmin, $"admin.{sufijo}@coop.contabilidad.test", $"Conta-{sufijo}-2026!"));
        }

        await IrAsync("/contabilidad/presupuesto");
        await ListaAsync();
        await Expect(Pagina.Locator("body")).ToContainTextAsync("Cómo va el año");
        await FotoAsync("resumen");

        await PestanaAsync("Elaborar");
        var mes = Pagina.Locator("[data-linea] input").First;
        await mes.FillAsync("120000");
        await mes.BlurAsync();
        await Pagina.Locator("button:visible", new() { HasText = "Guardar 1 cambio" }).ClickAsync();
        await AvisoAsync("Presupuesto guardado");
        await FotoAsync("elaborar");

        await PestanaAsync("Escenarios");
        await Pagina.Locator("button:visible", new() { HasText = "Nuevo escenario" }).ClickAsync();
        var nuevo = await DialogoAbiertoAsync("«Nuevo escenario»");
        await nuevo.Locator("button", new() { HasText = "Crear" }).ClickAsync();
        await Pagina.Locator("button:visible", new() { HasText = "Poner las sugeridas" }).ClickAsync();
        var ipc = Pagina.Locator(".kit-campo", new() { HasText = "IPC %" }).Locator("input").First;
        await ipc.FillAsync("5.2");
        await ipc.BlurAsync();
        await FotoAsync("escenario");
        // Cambiar un dato enciende «Guardar», que está fuera del formulario.
        await Pagina.Locator("button:visible", new() { HasText = "Guardar" }).First.ClickAsync();
        await Expect(Pagina.Locator("button:visible", new() { HasText = "Todos los escenarios" })).ToBeEnabledAsync();
        await Pagina.Locator("button:visible", new() { HasText = "Todos los escenarios" }).ClickAsync();
        await FotoAsync("escenarios");

        await PestanaAsync("Informes");
        await Expect(Pagina.Locator("td.tono-aviso:visible, td.tono-alerta:visible, td.tono-ok:visible").First).ToBeVisibleAsync();
        await FotoAsync("ejecucion");
        await Pagina.Locator("button:visible", new() { HasText = "Columnas" }).ClickAsync();
        var columnas = await DialogoAbiertoAsync("«Columnas del informe»");
        await FotoAsync("columnas");
        await columnas.Locator("button", new() { HasText = "Las de siempre" }).ClickAsync();
        await ListaAsync();

        await IrAsync("/contabilidad/presupuesto?pestana=informes&vista=deviations");
        await ListaAsync();
        await Pagina.Locator("tr.clicable:visible").First.ClickAsync();
        var explicacion = await DialogoAbiertoAsync("la explicación");
        await explicacion.Locator("textarea").FillAsync("Contrato pagado por anticipado");
        await FotoAsync("explicacion");
        await explicacion.Locator("button", new() { HasText = "Guardar explicación" }).ClickAsync();
        await Expect(Pagina.Locator("body")).ToContainTextAsync("Contrato pagado por anticipado");
        await FotoAsync("desviaciones");

        await IrAsync("/contabilidad/presupuesto/configuracion");
        await ListaAsync();
        await Expect(Pagina.Locator("body")).ToContainTextAsync("Responsables por área");
        await FotoAsync("configuracion");
        SinErrores();
    }

    private async Task PestanaAsync(string titulo)
    {
        await Pagina.Locator(".e-tab .e-toolbar-item", new() { HasText = titulo }).First.ClickAsync();
        await ListaAsync();
    }

    private async Task FotoAsync(string nombre)
    {
        var carpeta = Path.Combine(SitioWeb.RaizDelRepositorio(), "TestResults", "capturas", "presupuesto");
        Directory.CreateDirectory(carpeta);
        await Pagina.ScreenshotAsync(new() { Path = Path.Combine(carpeta, nombre + ".png"), FullPage = true });
    }
}
