using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.API.IntegrationTests.Asistente;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Feature 041 (A1): el panel del asistente en el producto completo, con el modelo simulado. Se pregunta, la conversación sigue al cambiar de
/// pantalla, y el informe que está a la vista se explica leyéndolo de nuevo por su ruta. Sin capturas de referencia.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class AsistenteRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "asistente")
{
    [Fact]
    public async Task Pregunta_sigue_al_cambiar_de_pantalla_y_explica_el_informe()
    {
        const string sufijo = "pilotoasistente";
        var coop = await ContabilidadE2E.CooperativaAisladaAsync(Producto.Api, sufijo, DateTime.Today.Year);
        using (var http = Producto.Api.CreateClient())
        {
            await AsistenteE2E.AceptarYHabilitarAsync(Producto.Api, http, coop.TenantPublicId);
            await AsistenteE2E.EncenderAsync(http, coop.TokenAdmin);
            await EntrarAsync(await Ingreso.ConSegundoFactorAsync(http, coop.TokenAdmin, $"admin.{sufijo}@coop.contabilidad.test", $"Conta-{sufijo}-2026!"));
        }

        await Pagina.Locator("button[title^='Pregunte cómo se hace algo']").ClickAsync();
        var panel = Pagina.Locator("aside.asistente-abierto");
        await Expect(panel.Locator("button", new() { HasText = "¿Qué hago en esta pantalla?" })).ToBeVisibleAsync();
        await FotoAsync("abierto");

        await panel.Locator("textarea").FillAsync("¿cómo registro un comprobante contable?");
        await panel.Locator("textarea").PressAsync("Enter");
        await Expect(panel.Locator(".asistente-calificacion")).ToHaveCountAsync(1);
        await Expect(panel.Locator(".asistente-fuentes a").First).ToHaveAttributeAsync("href", new System.Text.RegularExpressions.Regex("^/manual/"));
        await FotoAsync("respuesta");

        // Por dentro de la aplicación, como un clic en el menú: recargar la página empieza de cero.
        await Pagina.EvaluateAsync("Blazor.navigateTo('/contabilidad/informes')");
        await ListaAsync();
        await Pagina.Locator("button", new() { HasText = "Consultar" }).First.ClickAsync();
        await ListaAsync();
        await Expect(panel.Locator(".asistente-calificacion")).ToHaveCountAsync(1);
        await panel.Locator("button", new() { HasText = "Explíqueme este informe" }).ClickAsync();
        await Expect(panel.Locator(".asistente-calificacion")).ToHaveCountAsync(2);
        await Expect(panel.Locator(".asistente-mensaje").Last).ToContainTextAsync("DATOS DEL INFORME");
        await FotoAsync("informe");

        await IrAsync("/admin/asistente");
        await ListaAsync();
        await FotoAsync("de-la-empresa");
        SinErrores();
    }

    private async Task FotoAsync(string nombre)
    {
        var carpeta = Path.Combine(SitioWeb.RaizDelRepositorio(), "TestResults", "capturas", "asistente");
        Directory.CreateDirectory(carpeta);
        await Pagina.ScreenshotAsync(new() { Path = Path.Combine(carpeta, nombre + ".png") });
    }
}
