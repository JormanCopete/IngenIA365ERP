using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace IngenIA365ERP.Navegador.Tests.Infraestructura;

/// <summary>
/// Feature 036 (ola 4): lo que una pantalla le escribe a la API, en orden: la ruta, el cuerpo y la clave de operación. En una ventana que cobra no
/// basta con que la captura sea igual: partirla o cambiarle el dibujo no puede cambiar lo que manda. <see cref="Guardar"/> lo deja en
/// <c>TestResults/peticiones/</c> sin lo que cambia entre corridas, para comparar el antes y el después.
/// </summary>
public sealed partial class Escrituras
{
    public sealed record Escritura(string Metodo, string Ruta, JsonNode? Cuerpo, string Clave);

    private readonly List<Escritura> _todas = [];

    public Escrituras(IPage pagina) => pagina.Request += (_, r) =>
    {
        if (r.Method is "GET" or "HEAD" or "OPTIONS" || !r.Url.Contains("/api/", StringComparison.Ordinal)) return;
        var ruta = new Uri(r.Url).PathAndQuery;
        if (ruta.Contains("/identity/", StringComparison.Ordinal) || ruta.Contains("/auth", StringComparison.Ordinal)) return;
        var cuerpo = r.PostData is { Length: > 0 } texto ? Leido(texto) : null;
        lock (_todas) _todas.Add(new Escritura(r.Method, ruta, cuerpo, r.Headers.GetValueOrDefault("idempotency-key") ?? ""));
    };

    private static JsonNode? Leido(string texto)
    {
        try { return JsonNode.Parse(texto); }
        catch (JsonException) { return JsonValue.Create(texto); }
    }

    public IReadOnlyList<Escritura> Todas { get { lock (_todas) return [.. _todas]; } }

    /// <summary>Las de una ruta que termina así.</summary>
    public IReadOnlyList<Escritura> De(string finDeLaRuta) => [.. Todas.Where(e => e.Ruta.EndsWith(finDeLaRuta, StringComparison.Ordinal))];

    public IReadOnlyList<Escritura> De(string metodo, Regex ruta) => [.. Todas.Where(e => e.Metodo == metodo && ruta.IsMatch(e.Ruta))];

    /// <summary>
    /// Escribe lo mandado, una línea por petición distinta: los identificadores salen numerados por orden de aparición y las fechas, la versión de la
    /// fila y la clave, por su nombre. El borrador que se guarda solo sale una vez aunque la corrida lo haya guardado más.
    /// </summary>
    public void Guardar(string nombre)
    {
        var ids = new Dictionary<string, string>();
        var lineas = new List<string>();
        foreach (var e in Todas)
        {
            var texto = $"{e.Metodo} {e.Ruta} {(e.Clave.Length > 0 ? "con clave" : "SIN clave")} {e.Cuerpo?.ToJsonString()}";
            texto = VersionDeLaFila().Replace(texto, "\"rowVersion\":\"(versión)\"");
            texto = Identificador().Replace(texto, m => ids.TryGetValue(m.Value, out var n) ? n : ids[m.Value] = $"(id {ids.Count + 1})");
            texto = Fecha().Replace(texto, "(fecha)");
            if (!lineas.Contains(texto)) lineas.Add(texto);
        }
        var carpeta = Path.Combine(SitioWeb.RaizDelRepositorio(), "TestResults", "peticiones");
        Directory.CreateDirectory(carpeta);
        File.WriteAllLines(Path.Combine(carpeta, nombre + ".txt"), lineas);
    }

    [GeneratedRegex("\"rowVersion\":\"[^\"]*\"")]
    private static partial Regex VersionDeLaFila();

    [GeneratedRegex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}")]
    private static partial Regex Identificador();

    [GeneratedRegex(@"\d{4}-\d{2}-\d{2}")]
    private static partial Regex Fecha();
}
