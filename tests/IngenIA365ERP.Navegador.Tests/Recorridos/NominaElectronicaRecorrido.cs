using IngenIA365ERP.API.IntegrationTests.Payroll;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Nómina electrónica (feature 010, US6) por la pantalla: el mes pagado llega con datos por corregir, se completa la habilitación, se genera
/// y se revisa. La transmisión sigue apagada todo el recorrido: nada sale hacia Conecta.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class NominaElectronicaRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : RecorridoDeDecimales(producto, salida, "nomina-electronica")
{
    [Fact]
    public async Task Habilitar_generar_y_revisar_sin_transmitir()
    {
        var nomina = await NominaE2E.PrepararAsync(Producto.Api);
        // La página abre en el mes anterior.
        var hoy = DateTime.Today;
        string documento;
        using (var http = Producto.Api.CreateClient())
        {
            (_, _, documento) = await NominaElectronicaTests.MesPagadoAsync(http, nomina.TokenAdmin, new DateTime(hoy.Year, hoy.Month, 1).AddMonths(-1), "NELNAV");
        }
        await EntrarAsync(await UnaVez.PorProductoAsync(Producto, "nomina:administrador", async () =>
        {
            using var http = Producto.Api.CreateClient();
            return await Ingreso.ConSegundoFactorAsync(http, nomina.TokenAdmin, NominaE2E.CorreoAdmin, NominaE2E.ClaveAdmin);
        }));

        await IrAsync("/nomina/nomina-electronica");
        await ListaAsync();
        var fila = Contenido.Locator("tr", new() { HasText = documento }).First;
        await Expect(fila).ToContainTextAsync("Con datos por corregir");
        await Expect(fila).ToContainTextAsync("Falta el municipio");
        await FotoAsync("1-por-corregir");

        await PestanaAsync("Habilitación");
        await Expect(Contenido).ToContainTextAsync("La transmisión está apagada");
        foreach (var (rotulo, valor) in new[]
                 {
                     ("Prefijo de nómina", "NOM"), ("Prefijo de notas de ajuste", "NAJ"), ("Municipio de trabajo (código DANE)", "76001"), ("Dirección de trabajo", "Carrera 1 2-3"),
                 })
        {
            await CamposDelKit.Entrada(Contenido, rotulo).FillAsync(valor);
            await TeclaAsync("Tab");
        }
        await BotonAsync(Contenido, "Guardar");
        await ListaAsync();
        await Expect(Contenido.Locator("button", new() { HasText = "Encender la transmisión" })).ToBeDisabledAsync();
        await FotoAsync("2-habilitacion");

        await PestanaAsync("Documentos del mes");
        await Expect(fila).ToContainTextAsync("Por generar");
        await BotonAsync(Contenido, "Generar el mes");
        await ListaAsync();
        await Expect(fila).ToContainTextAsync("Generado, sin transmitir");
        await Expect(Contenido.Locator("button", new() { HasText = "Transmitir los generados" })).ToBeDisabledAsync();

        await fila.Locator("td").First.ClickAsync();
        await ListaAsync();
        await Expect(Contenido.Locator("h2", new() { HasText = "Elena" })).ToBeVisibleAsync();
        await FotoAsync("3-generado");

        SinErrores();
    }

    private Task PestanaAsync(string texto) => Contenido.Locator("[role=tab]", new() { HasText = texto }).First.ClickAsync();

    /// <summary>Para mirarla, no para comparar: queda en TestResults, que no se versiona.</summary>
    private async Task FotoAsync(string nombre) =>
        await Pagina.ScreenshotAsync(new() { Path = Path.Combine(SitioWeb.RaizDelRepositorio(), "TestResults", "capturas", "nomina-electronica", nombre + ".png"), FullPage = true });
}
