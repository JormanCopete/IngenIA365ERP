using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// 2026-12-16: en Mi caja, con una caja cerrada hoy, «Actualizar» trae lo nuevo y no deja «Mis cajas cerradas de hoy» en «Consultando sus cajas
/// cerradas…», en la versión de hoy y en la del kit. Con la respuesta de las cajas cerradas simulada. Sin capturas.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class MisCajasCerradasRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : RecorridoDeMiCaja(producto, salida, "mis-cajas-cerradas")
{
    [Theory]
    [InlineData("[]")]
    [InlineData("[\"sesiones-de-caja\"]")]
    public async Task Actualizar_no_deja_las_cajas_cerradas_consultando(string ventanas)
    {
        var coop = await PilotoDeCartera.DeLasSesionesAsync(Producto);
        await VentanasDelUsuarioAsync(coop.Token, ventanas);
        try
        {
            await EntrarEnMiCajaAsync();
            var contado = 120000m;
            await ResponderAsync("GET", "/mine/closed", () => (200, new object[]
            {
                new { sessionPublicId = Guid.NewGuid(), cashBoxCode = "CAJA9", collectionPointCode = "P1", businessDate = "2026-12-01", status = 3, closedAt = DateTime.UtcNow,
                    totalCounted = contado, totalDifference = 0m, canCorrect = true, canRequestReopening = false },
            }));
            await IrAsync("/recaudo/sesiones");
            await ListaAsync();
            var cerradas = Contenido.Locator("section[aria-label='Mis cajas cerradas de hoy']");
            await Expect(cerradas.Locator("tbody tr")).ToContainTextAsync("120.000");
            await Expect(cerradas.Locator(".kit-tabla-titulo")).ToHaveCountAsync(ventanas == "[]" ? 0 : 1);

            contado = 130000m;
            var respuesta = await Pagina.RunAndWaitForResponseAsync(() => Contenido.Locator("button", new() { HasText = "Actualizar" }).First.ClickAsync(),
                r => r.Url.EndsWith("/mine/closed"));
            await respuesta.FinishedAsync();

            await Expect(cerradas.Locator("tbody tr")).ToContainTextAsync("130.000");
            // Antes, el indicador se encendía justo al terminar: se espera a que «Actualizar» acabe y se mira.
            await Pagina.WaitForTimeoutAsync(1000);
            await Expect(cerradas.Locator(".zona-cargable").First).ToHaveAttributeAsync("aria-busy", "false", new() { Timeout = 1000 });
            SinErrores();
        }
        finally
        {
            await VentanasDelUsuarioAsync(coop.Token, "[]");
        }
    }
}
