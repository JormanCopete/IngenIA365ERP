using Microsoft.Playwright;

namespace IngenIA365ERP.Navegador.Tests.Infraestructura;

/// <summary>
/// El sitio para el catálogo del kit (feature 036, T323): el mismo sitio publicado de los recorridos, pero arrancado fuera de
/// producción («Staging»), que es donde existe <c>/dev/kit</c>. El catálogo no pide sesión ni habla con la API, así que aquí no hay
/// contenedores ni puerta común: la API apunta a un puerto donde nadie escucha y cualquier llamada que se escapara fallaría a la
/// vista. Arranca en unos segundos si el sitio ya está publicado.
/// </summary>
public sealed class SitioDelCatalogo : IAsyncLifetime
{
    /// <summary>Un puerto reservado donde no escucha nadie: el catálogo no debe llamar a la API.</summary>
    private const string SinApi = "http://127.0.0.1:9";

    public SitioWeb Sitio { get; private set; } = null!;

    public IPlaywright Playwright { get; private set; } = null!;

    public IBrowser Navegador { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Sitio = await SitioWeb.PrepararAsync();
        await Sitio.ArrancarAsync(SinApi, ambiente: "Staging");
        NavegadorDePruebas.Instalar();
        Playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        Navegador = await NavegadorDePruebas.AbrirAsync(Playwright);
        Assertions.SetDefaultExpectTimeout(NavegadorDePruebas.EsperaPorDefectoMs);
    }

    public async Task DisposeAsync()
    {
        if (Navegador is not null) await Navegador.DisposeAsync();
        Playwright?.Dispose();
        if (Sitio is not null) await Sitio.DisposeAsync();
    }

    /// <summary>
    /// El idioma del navegador del catálogo: inglés, no es-CO como en los recorridos. La aplicación fija es-CO sea cual sea el idioma
    /// (T300), y con un idioma distinto Blazor abortaba el arranque si no cargaba todos los datos de idioma: así queda vigilado, y las
    /// capturas del catálogo muestran el formato colombiano en un navegador en inglés.
    /// </summary>
    public const string Idioma = "en-US";

    /// <summary>Una pestaña con las reglas de los recorridos (1366×768, animaciones apagadas), con el navegador en inglés.</summary>
    public async Task<IPage> PaginaNuevaAsync()
    {
        var contexto = await Navegador.NewContextAsync(NavegadorDePruebas.OpcionesDeContexto(Sitio.Direccion, Idioma));
        contexto.SetDefaultTimeout(NavegadorDePruebas.EsperaPorDefectoMs);
        await contexto.AddInitScriptAsync(NavegadorDePruebas.GuionInicial);
        return await contexto.NewPageAsync();
    }
}

[CollectionDefinition(Nombre)]
public sealed class ColeccionDelCatalogo : ICollectionFixture<SitioDelCatalogo>
{
    public const string Nombre = "Catálogo del kit";
}
