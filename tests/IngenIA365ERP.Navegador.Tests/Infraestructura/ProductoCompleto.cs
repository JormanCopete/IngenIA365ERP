using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.Application.Channel.Common;
using IngenIA365ERP.ExternalChannels.Canal;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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

    /// <summary>
    /// Feature 021: con <c>CANAL_URL</c> el ERP habla con el canal digital de verdad (el servicio Go de <c>canal/api</c>) en vez del doble, con
    /// las llaves de desarrollo que deja <c>canal/scripts/llaves-dev.sh</c> fuera del repositorio.
    /// </summary>
    protected override void ConfigurarHost(IWebHostBuilder builder)
    {
        // Feature 041: el asistente con el modelo simulado; sólo aparece en la cooperativa que lo habilita.
        builder.UseSetting("Asistente:Proveedor", "Simulado");
        if (CanalDeLaCorrida.Url is not { } canal) return;
        // UseKestrel(puerto) no manda sobre la dirección por defecto (5000): el puerto va aquí.
        builder.UseUrls($"http://127.0.0.1:{CanalDeLaCorrida.PuertoDeLaApi}");
        builder.UseSetting("CanalServicio:UrlInterna", canal);
        builder.UseSetting("CanalServicio:LlavePrivadaErp", File.ReadAllText(Path.Combine(CanalDeLaCorrida.Llaves, "erp-privada.pem")));
        builder.UseSetting("CanalServicio:LlavesPublicas:dev1", File.ReadAllText(Path.Combine(CanalDeLaCorrida.Llaves, "canal-publica.pem")));
        builder.ConfigureTestServices(s => s.Replace(ServiceDescriptor.Singleton<ICanalSatelite, ClienteDelCanal>()));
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

/// <summary>
/// Dónde está el canal digital de la corrida (feature 021). Sin <c>CANAL_URL</c> no hay canal y todo queda como siempre. El canal y la API se
/// llaman entre sí, así que los dos puertos se fijan antes de arrancar: el de la API con <c>NAVEGADOR_API_PUERTO</c> (por defecto 5300).
/// </summary>
internal static class CanalDeLaCorrida
{
    public static string? Url { get; } = Environment.GetEnvironmentVariable("CANAL_URL") is { Length: > 0 } url ? url.TrimEnd('/') : null;

    public static int PuertoDeLaApi { get; } = int.TryParse(Environment.GetEnvironmentVariable("NAVEGADOR_API_PUERTO"), out var p) ? p : 5300;

    public static string Llaves { get; } = Environment.GetEnvironmentVariable("CANAL_LLAVES_DIR") is { Length: > 0 } carpeta
        ? carpeta
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ingenia365", "canal-dev");
}

[CollectionDefinition(Nombre)]
public sealed class ColeccionDeNavegador : ICollectionFixture<ProductoCompleto>
{
    /// <summary>Todos los recorridos comparten un producto levantado: van en esta colección, uno tras otro.</summary>
    public const string Nombre = "Navegador";
}
