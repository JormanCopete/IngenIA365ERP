using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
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
}
