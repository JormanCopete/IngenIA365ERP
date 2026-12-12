using IngenIA365ERP.API.IntegrationTests.Identity;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace IngenIA365ERP.Navegador.Tests.Infraestructura;

/// <summary>
/// El producto completo para un navegador de pruebas (feature 036, etapa 1), una vez por corrida:
/// <list type="number">
/// <item>la API con sus contenedores, la de las pruebas de integración (<see cref="CentralIdentityApiFixture"/>), pero
/// escuchando en un puerto de verdad (Kestrel): el navegador no puede hablarle a un servidor en memoria;</item>
/// <item>el sitio web publicado (<see cref="SitioWeb"/>), que sirve la aplicación WebAssembly tal como sale a producción;</item>
/// <item>una puerta común (<see cref="PuertaDeEnlace"/>) que pone a los dos en el mismo origen, como el ingress: el
/// cliente publicado llama a la API en <c>/api</c> de su propio origen;</item>
/// <item>el navegador (Chromium de Playwright).</item>
/// </list>
/// </summary>
public sealed class ProductoCompleto : IAsyncLifetime
{
    /// <summary>La API y la siembra, las mismas de las pruebas de integración.</summary>
    public ApiConPuerto Api { get; } = new();

    public SitioWeb Sitio { get; private set; } = null!;

    public PuertaDeEnlace Puerta { get; private set; } = null!;

    public IPlaywright Playwright { get; private set; } = null!;

    public IBrowser Navegador { get; private set; } = null!;

    /// <summary>El origen que abre el navegador (<c>http://127.0.0.1:puerto</c>).</summary>
    public string Origen => Puerta.Direccion;

    public async Task InitializeAsync()
    {
        // El sitio se publica (si hace falta) mientras arrancan los contenedores: son las dos esperas largas.
        var sitio = SitioWeb.PrepararAsync();
        await Api.InitializeAsync();
        Sitio = await sitio;
        await Sitio.ArrancarAsync(Api.Direccion);
        Puerta = await PuertaDeEnlace.ArrancarAsync(Api.Direccion, Sitio.Direccion);

        NavegadorDePruebas.Instalar();
        Playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        Navegador = await NavegadorDePruebas.AbrirAsync(Playwright);
        // Las comprobaciones que esperan (Expect) usan la misma paciencia que el resto del recorrido.
        Assertions.SetDefaultExpectTimeout(NavegadorDePruebas.EsperaPorDefectoMs);
    }

    public async Task DisposeAsync()
    {
        if (Navegador is not null) await Navegador.DisposeAsync();
        Playwright?.Dispose();
        if (Puerta is not null) await Puerta.DisposeAsync();
        if (Sitio is not null) await Sitio.DisposeAsync();
        await Api.DisposeAsync();
    }

    /// <summary>Una pestaña nueva con las reglas comunes de los recorridos (tamaño, región, animaciones apagadas).</summary>
    public async Task<IPage> PaginaNuevaAsync()
    {
        var contexto = await Navegador.NewContextAsync(NavegadorDePruebas.OpcionesDeContexto(Origen));
        contexto.SetDefaultTimeout(NavegadorDePruebas.EsperaPorDefectoMs);
        await contexto.AddInitScriptAsync(NavegadorDePruebas.GuionInicial);
        return await contexto.NewPageAsync();
    }
}

/// <summary>
/// La fixture de las pruebas de integración con la API en un puerto real. Lo único que cambia es cómo arranca el host
/// (<c>UseKestrel</c> de .NET 10); los contenedores, la configuración, el maestro y los ayudantes de siembra son los mismos.
/// </summary>
public sealed class ApiConPuerto : CentralIdentityApiFixture
{
    protected override void ArrancarHost(WebApplicationFactory<Program> fabrica)
    {
        fabrica.UseKestrel(0);
        fabrica.StartServer();
    }

    /// <summary>La dirección en la que quedó escuchando (<c>http://127.0.0.1:puerto</c>).</summary>
    public string Direccion
    {
        get
        {
            var direcciones = Factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses
                ?? throw new InvalidOperationException("La API no publicó su dirección: ¿arrancó con Kestrel?");
            var direccion = direcciones.FirstOrDefault(d => d.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("La API no escucha por http.");
            return direccion.Replace("[::]", "127.0.0.1").Replace("0.0.0.0", "127.0.0.1").Replace("localhost", "127.0.0.1").TrimEnd('/');
        }
    }
}

[CollectionDefinition(Nombre)]
public sealed class ColeccionDeNavegador : ICollectionFixture<ProductoCompleto>
{
    /// <summary>Todos los recorridos comparten un producto levantado: van en esta colección, uno tras otro.</summary>
    public const string Nombre = "Navegador";
}
