using System.Text;
using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// 2026-12-16: dos listas que su pantalla recarga por referencia y que no se volvían a pintar. El soporte recién subido aparece sin cerrar la ventana
/// (<c>AttachmentList</c>), y «Actualizar» en el inicio no deja los pendientes bajo «Cargando…» (<c>PendientesDelTablero</c>). Sin capturas.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class ListasQueSePintanSolasRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "listas-que-se-pintan-solas")
{
    [Fact]
    public async Task El_soporte_recien_subido_aparece_sin_cerrar_la_ventana()
    {
        var coop = await PilotoContable.DeLosSoportesAsync(Producto);
        using var http = Producto.Api.CreateClient();
        var borrador = await ContabilidadE2E.BorradorAsync(http, coop.Token, DateOnly.FromDateTime(DateTime.Today), "Con soportes",
            [ContabilidadE2E.Linea(coop.Cuentas[0], null, 1000, 0), ContabilidadE2E.Linea(coop.Cuentas[2], null, 0, 1000)], admiteErrores: true);
        await EntrarAsync(coop.Administrador);
        await IrAsync($"/contabilidad/comprobantes/{borrador}");

        await Pagina.Locator(".erp-content .ventana-pie button", new() { HasText = "Soportes" }).ClickAsync();
        var soportes = await DialogoAbiertoAsync("Soportes");
        var lista = soportes.Locator(".attachment-list");
        await Expect(lista).ToContainTextAsync("Sin soportes.");
        foreach (var nombre in new[] { "acta.txt", "factura.txt" })
        {
            await soportes.Locator("input[type=file]").First.SetInputFilesAsync(new FilePayload
            {
                Name = nombre, MimeType = "text/plain", Buffer = Encoding.UTF8.GetBytes($"Contenido de {nombre}"),
            });
            await Expect(lista.Locator("tbody tr", new() { HasText = nombre })).ToContainTextAsync("Disponible");
            await Expect(lista.Locator(".zona-cargable")).ToHaveAttributeAsync("aria-busy", "false");
        }
        await Expect(lista.Locator("tbody tr")).ToHaveCountAsync(2);
        SinErrores();
    }

    [Fact]
    public async Task Actualizar_en_el_inicio_no_deja_los_pendientes_cargando()
    {
        var coop = await PilotoContable.DeLosSoportesAsync(Producto);
        await EntrarAsync(coop.Administrador);
        await IrAsync("/");
        var zona = Pagina.Locator(".tablero-pendientes .zona-cargable");
        await Expect(zona).ToHaveAttributeAsync("aria-busy", "false");

        var respuesta = await Pagina.RunAndWaitForResponseAsync(
            () => Pagina.Locator(".tablero-acciones button", new() { HasText = "Actualizar" }).ClickAsync(), r => r.Url.EndsWith("/api/dashboard/pending"));
        await respuesta.FinishedAsync();

        // Antes, el indicador se encendía justo al terminar: se espera a que «Actualizar» acabe y se mira.
        await Pagina.WaitForTimeoutAsync(1000);
        await Expect(zona).ToHaveAttributeAsync("aria-busy", "false", new() { Timeout = 1000 });
        SinErrores();
    }
}
