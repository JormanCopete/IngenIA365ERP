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
    protected static readonly string Hoy = DateTime.Today.ToString("yyyy-MM-dd");

    protected const string Buscador = "input[id^='buscador-persona']";

    /// <summary>Todo lo que se corrige en un borrador.</summary>
    protected static readonly string[] Todo =
        ["Condiciones", "Linea", "Oficina", "Destino", "FormaDePago", "Seguros", "Capacidad", "Codeudores", "PreferenciaDeAbono", "Recogidas", "Documentos", "Garantias"];

    /// <summary>Lo que la pantalla mandó, en orden, con su clave de operación.</summary>
    protected readonly List<(string Metodo, string Ruta, JsonNode Cuerpo, string Clave)> Enviados = [];

    protected ILocator Contenido => Pagina.Locator(".erp-content");
    protected ILocator Titulo => Contenido.Locator("h1, h3").First;

    /// <summary>
    /// Feature 036 (T441): el mismo recorrido corre con la versión de hoy y con la del kit: las mismas teclas llevan al mismo sitio y se manda lo mismo.
    /// Cambia cómo se lee una lista o un campo, no lo que se hace. Las capturas de la del kit terminan en «-kit».
    /// </summary>
    protected bool ConElKit { get; private set; }

    /// <summary>Recorre la ventana en esa versión para ese usuario y deja el interruptor apagado al terminar, pase o falle.</summary>
    protected async Task EnLaVersionAsync(bool conElKit, Func<PilotoDeCartera, Task> recorrer)
    {
        ConElKit = conElKit;
        var coop = await PilotoDeCartera.DeLaCajaAsync(Producto);
        await VentanasDelUsuarioAsync(coop.Token, conElKit ? "[\"solicitud-de-credito\"]" : "[]");
        try { await recorrer(coop); }
        finally { if (conElKit) await VentanasDelUsuarioAsync(coop.Token, "[]"); }
    }

    protected async Task FotoAsync(string nombreDeLaFoto, params ILocator[] mascaras)
    {
        // Cuántos avisos emergentes quedan a la vista depende de cuánto tardó lo anterior: en las capturas nuevas se espera a que se vayan.
        if (ConElKit) await Assertions.Expect(Pagina.Locator(".e-toast-message")).ToHaveCountAsync(0);
        await CapturaAsync(ConElKit ? nombreDeLaFoto + "-kit" : nombreDeLaFoto, mascaras);
    }

    protected Task FotoDeAsync(ILocator elemento, string nombreDeLaFoto, params ILocator[] mascaras) =>
        CapturaDeAsync(elemento, ConElKit ? nombreDeLaFoto + "-kit" : nombreDeLaFoto, mascaras);

    /// <summary>La solicitud tal como la lee la pantalla: el borrador de verdad con el estado que pide el recorrido.</summary>
    protected JsonObject Solicitud { get; private set; } = null!;

    protected Guid Id { get; private set; }

    protected string Expediente => $"/cartera/solicitudes/{Id}";

    /// <summary>Crea el borrador por la API y contesta su lectura con él.</summary>
    protected async Task BorradorAsync(PilotoDeCartera coop)
    {
        using var http = Producto.Api.CreateClient();
        var creada = await CarteraE2E.ExitoAsync(http, coop.Token, HttpMethod.Post, OriginacionE2E.Solicitudes,
            OriginacionE2E.Solicitud(coop.Caja.Escenario.Originacion, coop.PersonaParaSolicitar!.Value, 2_000_000m));
        Id = creada.GetProperty("publicId").GetGuid();
        var leida = await CarteraE2E.GetAsync(http, coop.Token, $"{OriginacionE2E.Solicitudes}/{Id}");
        Solicitud = JsonNode.Parse(leida.GetRawText())!.AsObject();
        await EntrarAsync(coop.Administrador);
        await ResponderAsync("GET", $"/applications/{Id}", () => (200, Solicitud));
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
                Enviados.Add((metodo, new Uri(ruta.Request.Url).AbsolutePath, JsonNode.Parse(ruta.Request.PostData ?? "{}")!,
                    ruta.Request.Headers.GetValueOrDefault("idempotency-key") ?? ""));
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

    /// <summary>El campo con ese rótulo: en la versión de hoy el rótulo lo envuelve; en la del kit, el marco.</summary>
    protected ILocator Marco(ILocator zona, string etiqueta) => ConElKit
        ? zona.Locator(".kit-campo").Filter(new() { Has = Pagina.Locator("label", new() { HasTextRegex = new Regex("^\\s*" + Regex.Escape(etiqueta)) }) }).First
        : zona.Locator("label", new() { HasTextRegex = new Regex("^\\s*" + Regex.Escape(etiqueta)) }).First;

    protected ILocator Campo(ILocator zona, string etiqueta) => Entrada(Marco(zona, etiqueta));

    /// <summary>Lo que se digita o se elige dentro de un marco, una celda o un renglón.</summary>
    protected static ILocator Entrada(ILocator marco) => marco.Locator("input:not([type=checkbox]):not([type=hidden]), select, textarea").First;

    /// <summary>Elige en una lista: en la de hoy por su valor, en la del kit por lo que se lee.</summary>
    protected async Task ElegirAsync(ILocator marco, string valor, string texto)
    {
        if (!ConElKit) { await marco.Locator("select").First.SelectOptionAsync(valor); return; }
        await marco.Locator(".e-ddl").First.ClickAsync();
        var abierta = Pagina.Locator(".e-ddl.e-popup-open");
        await abierta.Locator("li", new() { HasTextRegex = new Regex("^\\s*" + Regex.Escape(texto)) }).First.ClickAsync();
        await Assertions.Expect(abierta).ToHaveCountAsync(0);
    }

    /// <summary>El control con ese nombre accesible (los que van dentro de una tabla no tienen rótulo a la vista).</summary>
    protected ILocator Marcado(ILocator zona, string nombre) => ConElKit
        ? zona.Locator(".kit-campo").Filter(new() { Has = Pagina.Locator($"[aria-label='{nombre}']") })
        : zona.Locator("td").Filter(new() { Has = Pagina.Locator($"[aria-label='{nombre}']") });

    /// <summary>Elige en la lista con ese nombre accesible.</summary>
    protected async Task ElegirPorNombreAsync(ILocator zona, string nombre, string valor, string texto)
    {
        if (ConElKit) await ElegirAsync(Marcado(zona, nombre), valor, texto);
        else await zona.Locator($"select[aria-label='{nombre}']").SelectOptionAsync(valor);
    }

    /// <summary>Escribe en un campo y sale de él, que es cuando los dos lo dan por escrito.</summary>
    protected static async Task EscribirAsync(ILocator campo, string texto)
    {
        await campo.FillAsync(texto);
        await campo.BlurAsync();
    }

    /// <summary>Pone una fecha: la de hoy se escribe año-mes-día; la del kit, día/mes/año.</summary>
    protected Task FechaAsync(ILocator campo, DateTime fecha) => EscribirAsync(campo, fecha.ToString(ConElKit ? "dd'/'MM'/'yyyy" : "yyyy-MM-dd"));

    /// <summary>El cursor quedó en el campo con ese rótulo.</summary>
    protected Task CursorEnCampoAsync(string etiqueta, string paso) => CursorDentroDeAsync(ConElKit ? ".kit-campo" : "label, .kit-campo", etiqueta, paso);

    /// <summary>El renglón de una tabla que empieza por ese texto, sin los que despliega.</summary>
    protected static ILocator Renglon(ILocator zona, string texto) => zona.Locator("table tbody tr", new() { HasText = texto }).First;

    /// <summary>La zona cuyo título empieza así.</summary>
    protected ILocator Zona(string titulo) => Contenido.Locator(".info-card", new()
    {
        Has = Pagina.Locator("h4", new() { HasTextRegex = new Regex("^" + Regex.Escape(titulo)) }),
    }).First;

    /// <summary>Lo que cambia con el día o la corrida.</summary>
    protected ILocator[] LoQueCambia =>
        [.. Fechas(Contenido), RenglonesConFecha(Contenido), Contenido.Locator(".kpi-value").Filter(new() { HasTextRegex = new Regex(@"\d{2}/\d{2}/\d{4}") })];

    /// <summary>«Qué sigue», en el expediente.</summary>
    protected ILocator QueSigue => Contenido.Locator(".que-sigue");

    protected Task EnrutamientoAsync(Func<object> ruta) => ResponderAsync("GET", $"/applications/{Id}/routing", () => (200, ruta()));

    protected Task RequisitosAsync(Func<object> requisitos) => ResponderAsync("GET", $"/applications/{Id}/disbursement-requirements", () => (200, requisitos()));

    protected static string? Dato(JsonNode cuerpo, string campo) => cuerpo[campo]?.ToString();

    protected static decimal Cifra(JsonNode cuerpo, string campo) => decimal.Parse(Dato(cuerpo, campo)!, System.Globalization.CultureInfo.InvariantCulture);

    protected static object Requisitos(bool listo, string[] exige, string? pendiente = null, string? faltante = null) => new
    {
        required = exige, ready = listo,
        pending = pendiente is null ? Array.Empty<object>() : [new { kind = "PromissoryNote", reason = pendiente }],
        shortfalls = faltante is null ? Array.Empty<string>() : [faltante],
    };

    protected static object Ruta(bool decide, string? nota, bool colegiado = false) => new
    {
        matrixVersion = 3, effectiveLevelCode = colegiado ? "COM" : "GER", effectiveLevelName = colegiado ? "Comité de crédito" : "Gerencia",
        effectiveLevelKind = colegiado ? 2 : 1, reasons = new[] { new { kind = 1, levelCode = "GER", detail = "hasta 10 millones" } },
        consolidatedAmount = 5_000_000m, relatedParty = false, nonExceptionable = colegiado ? new[] { 4 } : [], contentSha256 = "huella-vista",
        canDecide = decide, decisionNote = nota,
    };
}
