using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IngenIA365ERP.API.IntegrationTests.Lending;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Lo común de los recorridos de la solicitud de crédito que el de la etapa 1 no abre (T440): un borrador de verdad, creado por la API, que cada
/// recorrido lee en el estado que necesita, y las escrituras contestadas por la prueba, con lo que la pantalla mandó.
/// </summary>
public abstract class RecorridoDeSolicitud(ProductoCompleto producto, ITestOutputHelper salida, string nombre) : Recorrido(producto, salida, nombre)
{
    protected const string Buscador = "input[id^='buscador-persona']";

    /// <summary>Todo lo que se corrige en un borrador.</summary>
    protected static readonly string[] Todo =
        ["Condiciones", "Linea", "Oficina", "Destino", "FormaDePago", "Seguros", "Capacidad", "Codeudores", "PreferenciaDeAbono", "Recogidas", "Documentos", "Garantias"];

    /// <summary>Lo que la pantalla mandó, en orden, con su clave de operación.</summary>
    protected readonly List<(string Metodo, string Ruta, JsonNode Cuerpo, string Clave)> Enviados = [];

    protected ILocator Contenido => Pagina.Locator(".erp-content");

    /// <summary>La solicitud tal como la lee la pantalla: el borrador de verdad con el estado que pide el recorrido.</summary>
    protected JsonObject Solicitud { get; private set; } = null!;

    protected Guid Id { get; private set; }

    protected string Expediente => $"/cartera/solicitudes/{Id}";

    /// <summary>Crea el borrador por la API y contesta su lectura con él.</summary>
    protected async Task<PilotoDeCartera> BorradorAsync()
    {
        var coop = await PilotoDeCartera.DeLaCajaAsync(Producto);
        using var http = Producto.Api.CreateClient();
        var creada = await CarteraE2E.ExitoAsync(http, coop.Token, HttpMethod.Post, OriginacionE2E.Solicitudes,
            OriginacionE2E.Solicitud(coop.Caja.Escenario.Originacion, coop.PersonaParaSolicitar!.Value, 2_000_000m));
        Id = creada.GetProperty("publicId").GetGuid();
        var leida = await CarteraE2E.GetAsync(http, coop.Token, $"{OriginacionE2E.Solicitudes}/{Id}");
        Solicitud = JsonNode.Parse(leida.GetRawText())!.AsObject();
        await EntrarAsync(coop.Administrador);
        await ResponderAsync("GET", $"/applications/{Id}", () => (200, Solicitud));
        return coop;
    }

    /// <summary>Cambia datos de la solicitud que lee la pantalla.</summary>
    protected void Con(object cambios)
    {
        foreach (var (clave, valor) in JsonSerializer.SerializeToNode(cambios)!.AsObject().ToList()) Solicitud[clave] = valor?.DeepClone();
    }

    /// <summary>Contesta por el servidor una ruta de Cartera o de adjuntos y anota lo que la pantalla mandó.</summary>
    protected Task ResponderAsync(string metodo, string finDeLaRuta, Func<(int Estado, object? Cuerpo)> respuesta) =>
        Pagina.RouteAsync(new Regex("/api/(lending|attachments).*" + Regex.Escape(finDeLaRuta) + @"(\?.*)?$"), async ruta =>
        {
            if (ruta.Request.Method != metodo) { await ruta.FallbackAsync(); return; }
            if (metodo != "GET")
                Enviados.Add((metodo, new Uri(ruta.Request.Url).AbsolutePath, JsonNode.Parse(ruta.Request.PostData!)!, ruta.Request.Headers["idempotency-key"]));
            var (estado, cuerpo) = respuesta();
            await ruta.FulfillAsync(new() { Status = estado, ContentType = "application/json", Body = JsonSerializer.Serialize(cuerpo) });
        });

    /// <summary>Un rechazo del servidor, con los datos que lo explican.</summary>
    protected static (int, object?) Rechazo(int estado, string codigo, string mensaje, object? datos = null) => (estado, new { code = codigo, message = mensaje, data = datos });

    protected (string Metodo, string Ruta, JsonNode Cuerpo, string Clave) Ultimo(string finDeLaRuta) =>
        Enviados.Last(e => e.Ruta.EndsWith(finDeLaRuta, StringComparison.Ordinal));

    /// <summary>Por su texto y no por su nombre accesible, que en los botones con ícono incluye el carácter del ícono.</summary>
    protected static ILocator Boton(ILocator zona, string texto) =>
        zona.Locator("button", new() { HasTextRegex = new Regex($@"^\s*{Regex.Escape(texto)}\s*$") });

    protected static ILocator Campo(ILocator zona, string etiqueta) =>
        zona.Locator("label", new() { HasText = etiqueta }).Locator("input:not([type=checkbox]), select, textarea").First;

    /// <summary>La zona cuyo título empieza así.</summary>
    protected ILocator Zona(string titulo) => Contenido.Locator(".info-card", new()
    {
        Has = Pagina.Locator("h4", new() { HasTextRegex = new Regex("^" + Regex.Escape(titulo)) }),
    }).First;

    /// <summary>Lo que cambia con el día o la corrida.</summary>
    protected ILocator[] LoQueCambia =>
        [.. Fechas(Contenido), RenglonesConFecha(Contenido), Contenido.Locator(".kpi-value").Filter(new() { HasTextRegex = new Regex(@"\d{2}/\d{2}/\d{4}") })];
}
