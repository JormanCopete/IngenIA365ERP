using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// La prueba de que el producto completo levanta para un navegador (feature 036, T015): API, sitio web y puerta común, una
/// cooperativa recién creada y su administrador entrando por la pantalla con segundo factor.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class ArranqueTests(ProductoCompleto producto, ITestOutputHelper salida)
{
    [Fact]
    public async Task El_administrador_entra_por_la_pantalla_con_segundo_factor()
    {
        var cooperativa = await ContabilidadE2E.CooperativaAisladaAsync(producto.Api, "arranque", DateTime.Today.Year);
        using var http = producto.Api.CreateClient();
        var usuario = await Ingreso.ConSegundoFactorAsync(http, cooperativa.TokenAdmin, "admin.arranque@coop.contabilidad.test", "Conta-arranque-2026!");

        var pagina = await producto.PaginaNuevaAsync();
        var errores = new List<string>();
        pagina.Console += (_, m) => { if (m.Type == "error") errores.Add(m.Text); };
        await Sesion.EntrarAsync(pagina, usuario);

        salida.WriteLine($"Origen {producto.Origen} · quedó en {pagina.Url}");
        pagina.Url.Should().NotContain("/security/");
        (await pagina.Locator("nav, .nav-menu, .sidebar").First.IsVisibleAsync()).Should().BeTrue("tras entrar se ve el menú");
        errores.Should().BeEmpty("la consola del navegador no debe traer errores");
        await pagina.Context.CloseAsync();
    }

    [Fact]
    public async Task Una_ruta_que_no_existe_muestra_pagina_no_encontrada()
    {
        // 036 (hallazgo de la etapa 3): Routes.razor ponía <Pages.NotFound /> en el fragmento NotFound, que .NET 10 ya no usa, y
        // el compilador lo tomaba como una etiqueta HTML (RZ10012): al navegar a una ruta que no existe la página quedaba en blanco.
        var pagina = await producto.PaginaNuevaAsync();
        var errores = new List<string>();
        pagina.Console += (_, m) => { if (m.Type == "error" && !m.Text.StartsWith("Failed to load resource", StringComparison.Ordinal)) errores.Add(m.Text); };
        var titulo = pagina.GetByRole(AriaRole.Heading, new() { Name = "Página no encontrada" });

        // Dentro de la aplicación: desde la pantalla de ingreso, ya interactiva.
        await pagina.GotoAsync("/security/login");
        await pagina.GetByRole(AriaRole.Button, new() { Name = "Continuar" }).WaitForAsync();
        await pagina.EvaluateAsync("() => Blazor.navigateTo('/ruta-que-no-existe-036')");
        await Assertions.Expect(titulo).ToBeVisibleAsync();

        // Cargando la dirección de una vez: la pinta el servidor y la aplicación, al despertar, la conserva.
        await pagina.GotoAsync("/otra-ruta-que-no-existe-036");
        await Sesion.PantallaListaAsync(pagina);
        await pagina.WaitForTimeoutAsync(2_000);
        await Assertions.Expect(titulo).ToBeVisibleAsync();
        salida.WriteLine($"Quedó en {pagina.Url}");
        errores.Should().BeEmpty("la consola del navegador no debe traer errores");
        await pagina.Context.CloseAsync();
    }
}
