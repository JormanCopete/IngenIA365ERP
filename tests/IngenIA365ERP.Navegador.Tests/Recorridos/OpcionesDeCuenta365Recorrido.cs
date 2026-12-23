using System.Text.RegularExpressions;
using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static IngenIA365ERP.Navegador.Tests.Infraestructura.CamposDelKit;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Feature 039 (T025, T026): las opciones de Cuenta365 con el producto entero. El administrador ordena el menú de sus asociados y agrega un
/// enlace; el maestro le quita una opción del plan y publica una página en la zona pública. Las imágenes quedan en <c>TestResults/capturas</c>
/// para mirarlas; no son capturas de referencia.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class OpcionesDeCuenta365Recorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "opciones-de-cuenta365")
{
    private const string Nombre = "opciones365";

    private ILocator Filas => Pagina.Locator(".erp-content tbody tr.clicable");

    [Fact]
    public async Task La_empresa_ordena_su_menu_y_agrega_un_enlace()
    {
        var coop = await ContabilidadE2E.CooperativaAisladaAsync(Producto.Api, Nombre, DateTime.Today.Year);
        using var http = Producto.Api.CreateClient();
        await EntrarAsync(await Ingreso.ConSegundoFactorAsync(http, coop.TokenAdmin, $"admin.{Nombre}@coop.contabilidad.test", $"Conta-{Nombre}-2026!"));
        await IrAsync("/canal/opciones");

        await Expect(Filas).ToHaveCountAsync(6);
        await Expect(Boton("Guardar")).ToBeDisabledAsync();
        await FotoAsync("empresa-de-entrada");

        // «Mis pagos» sube al primer lugar; la fila elegida se mueve con ella.
        await Filas.Nth(2).ClickAsync();
        await Boton("Subir").ClickAsync();
        await Boton("Subir").ClickAsync();
        await Expect(Filas.First).ToContainTextAsync("Mis pagos");
        await Expect(Boton("Subir")).ToBeDisabledAsync();

        // Un enlace sin https no pasa de la ficha.
        await Boton("Agregar enlace").ClickAsync();
        var ficha = await DialogoAbiertoAsync("abrir el enlace nuevo");
        await Entrada(ficha, "Nombre").FillAsync("Nuestra página");
        await Entrada(ficha, "Dirección").FillAsync("www.entidad.example");
        await ficha.GetByRole(AriaRole.Button, new() { Name = "Aceptar" }).ClickAsync();
        await Expect(ficha).ToContainTextAsync("Escriba la dirección completa y con https");
        await FotoAsync("empresa-enlace");
        await Entrada(ficha, "Dirección").FillAsync("https://www.entidad.example");
        await ficha.GetByRole(AriaRole.Button, new() { Name = "Aceptar" }).ClickAsync();
        await Expect(Filas).ToHaveCountAsync(7);
        await Expect(Pagina.Locator(".erp-content")).ToContainTextAsync("Hay cambios sin guardar");
        await FotoAsync("empresa-sin-guardar");

        await Boton("Guardar").ClickAsync();
        await AvisoAsync("Opciones guardadas.");
        await IrAsync("/canal/opciones");
        await Expect(Filas).ToHaveCountAsync(7);
        await Expect(Filas.First).ToContainTextAsync("Mis pagos");
        await Expect(Filas.Last).ToContainTextAsync("Nuestra página");
    }

    [Fact]
    public async Task El_maestro_decide_el_plan_y_publica_en_la_zona_publica()
    {
        await ContabilidadE2E.CooperativaAisladaAsync(Producto.Api, Nombre, DateTime.Today.Year);
        using var http = Producto.Api.CreateClient();
        await InventarioE2E.TokenMaestroAsync(Producto.Api, http);
        await EntrarAsync(new Usuario(CentralIdentityApiFixture.MasterEmail, CentralIdentityApiFixture.MasterPassword, Producto.Api.SecretoDelMaestro!));
        await IrAsync("/saas/cuenta365");

        await ElegirAsync(Pagina.Locator(".erp-content"), "Cooperativa", Nombre);
        await Expect(Filas).ToHaveCountAsync(6);
        await Filas.Filter(new() { HasText = "Solicitar un crédito" }).ClickAsync();
        await Boton("Quitar del plan").ClickAsync();
        var cambio = await DialogoAbiertoAsync("quitar del plan");
        await Entrada(cambio, "Motivo").FillAsync("No está en su plan");
        await cambio.GetByRole(AriaRole.Button, new() { Name = "Confirmar" }).ClickAsync();
        await AvisoAsync("salió del plan");
        await Expect(Filas.Filter(new() { HasText = "Solicitar un crédito" })).ToContainTextAsync("No está en su plan");
        await FotoAsync("maestro-plan");

        await Pagina.GetByRole(AriaRole.Tab, new() { Name = "Zonas pública y personal" }).ClickAsync();
        await Boton("Agregar página").ClickAsync();
        var pagina = await DialogoAbiertoAsync("página nueva");
        await Entrada(pagina, "Nombre").FillAsync("Quiénes somos");
        await Entrada(pagina, "Contenido").FillAsync("# Quiénes somos\n\nUna sola app para todas sus entidades.");
        await FotoAsync("maestro-pagina");
        await pagina.GetByRole(AriaRole.Button, new() { Name = "Guardar" }).ClickAsync();
        await AvisoAsync("quedó guardada");
        await Expect(Filas.Filter(new() { HasText = "Quiénes somos" })).ToContainTextAsync("Pública");
        await FotoAsync("maestro-zonas");
    }

    /// <summary>Por su texto completo y no por su nombre accesible: el símbolo del ícono entra en ese nombre y «Exact» no lo encuentra.</summary>
    private ILocator Boton(string texto) =>
        Pagina.Locator(".erp-content").GetByRole(AriaRole.Button).Filter(new() { HasTextRegex = new Regex($@"^\s*{Regex.Escape(texto)}\s*$") });

    private async Task FotoAsync(string nombre)
    {
        await ListaAsync();
        await Pagina.ScreenshotAsync(new() { Path = Path.Combine(SitioWeb.RaizDelRepositorio(), "TestResults", "capturas", "opciones-de-cuenta365", $"{nombre}.png") });
    }
}
