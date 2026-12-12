using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Navegador.Tests.Infraestructura;

/// <summary>
/// La puerta común de los recorridos: un solo origen para el navegador, con <c>/api</c> y <c>/hubs</c> hacia la API y lo demás
/// hacia el sitio web. Es lo que en los ambientes hace el ingress. Hace falta porque el cliente publicado trae
/// <c>ApiBaseUrl = "/"</c> (la API cuelga de su mismo origen) y porque la lista de orígenes permitidos de la API es fija.
/// </summary>
public sealed class PuertaDeEnlace : IAsyncDisposable
{
    private readonly WebApplication _app;

    private PuertaDeEnlace(WebApplication app, string direccion) => (_app, Direccion) = (app, direccion);

    public string Direccion { get; }

    public static async Task<PuertaDeEnlace> ArrancarAsync(string api, string sitio)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        builder.Services.AddHttpForwarder();
        var app = builder.Build();
        app.UseWebSockets();
        app.MapForwarder("/api/{**resto}", api);
        app.MapForwarder("/hubs/{**resto}", api);
        app.MapForwarder("/{**resto}", sitio);
        await app.StartAsync();
        return new PuertaDeEnlace(app, app.Urls.First().TrimEnd('/'));
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
