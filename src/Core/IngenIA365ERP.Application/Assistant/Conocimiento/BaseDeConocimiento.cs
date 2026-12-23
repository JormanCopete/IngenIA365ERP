using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace IngenIA365ERP.Application.Assistant.Conocimiento;

/// <summary>Una guía del manual, o una receta marcada para el usuario final.</summary>
public sealed record GuiaDelAsistente(string Id, string Titulo, string Modulo, string? Ruta, string Resumen, string Texto, IReadOnlyList<string> Claves)
{
    public const string PrefijoDeReceta = "receta-";

    /// <summary>La página del manual que la muestra; nula en una receta, que no tiene página en la aplicación.</summary>
    public string? Pagina => Id.StartsWith(PrefijoDeReceta, StringComparison.Ordinal) ? null : $"/manual/{Id}";
}

/// <summary>Una opción del menú con los permisos que la abren (copia de <c>MapaDelMenu</c>).</summary>
public sealed record OpcionDelMenu(string Camino, string Ruta, IReadOnlyList<string> PermisosDelMenu, IReadOnlyList<string> PermisosDeAcceso)
{
    public string RutaSinConsulta => Ruta.Split('?')[0].TrimEnd('/').ToLowerInvariant();

    /// <summary>La misma regla que <c>MapaDelMenu.PuedeVer</c>.</summary>
    public bool PuedeVer(IReadOnlySet<string> permisos) =>
        PermisosDelMenu.All(permisos.Contains) && (PermisosDeAcceso.Count == 0 || PermisosDeAcceso.Any(permisos.Contains));
}

public sealed record ContenidoDelConocimiento(IReadOnlyList<GuiaDelAsistente> Guias, IReadOnlyList<OpcionDelMenu> Menu);

/// <summary>
/// Lo que el asistente sabe del sistema (feature 041, plan §3.3): el manual, el mapa del menú y las recetas marcadas, incrustados en la
/// versión (<c>conocimiento.g.json</c>, que genera <c>tools/scripts/generar-conocimiento.ps1</c>). La búsqueda es léxica y en memoria.
/// Singleton: nada de aquí es de una cooperativa.
/// </summary>
public sealed class BaseDeConocimiento
{
    public const string Recurso = "conocimiento.g.json";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, NewLine = "\n",
    };

    private readonly Dictionary<string, GuiaDelAsistente> _porId;
    private readonly List<(GuiaDelAsistente Guia, Dictionary<string, double> Peso)> _indice;
    private readonly Dictionary<string, double> _rareza;

    public BaseDeConocimiento(ContenidoDelConocimiento contenido)
    {
        Guias = contenido.Guias;
        Menu = contenido.Menu;
        _porId = Guias.ToDictionary(g => g.Id, StringComparer.OrdinalIgnoreCase);
        _indice = Guias.Select(g => (g, Pesar(g))).ToList();
        _rareza = _indice.SelectMany(x => x.Peso.Keys).GroupBy(p => p, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => Math.Log(1 + (double)Guias.Count / x.Count()), StringComparer.Ordinal);
    }

    public IReadOnlyList<GuiaDelAsistente> Guias { get; }
    public IReadOnlyList<OpcionDelMenu> Menu { get; }

    public static BaseDeConocimiento DelEnsamblado()
    {
        var ensamblado = typeof(BaseDeConocimiento).Assembly;
        var nombre = ensamblado.GetManifestResourceNames().Single(n => n.EndsWith("." + Recurso, StringComparison.Ordinal));
        using var flujo = ensamblado.GetManifestResourceStream(nombre)!;
        return new BaseDeConocimiento(JsonSerializer.Deserialize<ContenidoDelConocimiento>(flujo, Json)!);
    }

    public GuiaDelAsistente? Abrir(string? id) => id is null ? null : _porId.GetValueOrDefault(id.Trim());

    /// <summary>Las guías que mejor responden, de la mejor a la peor.</summary>
    public IReadOnlyList<GuiaDelAsistente> Buscar(string? consulta, int cuantas = 5)
    {
        var palabras = Palabras(consulta).Distinct(StringComparer.Ordinal).ToList();
        if (palabras.Count == 0) return [];
        return _indice
            .Select(x => (x.Guia, Puntos: palabras.Sum(p => x.Peso.GetValueOrDefault(p) * _rareza.GetValueOrDefault(p))))
            .Where(x => x.Puntos > 0).OrderByDescending(x => x.Puntos).ThenBy(x => x.Guia.Id, StringComparer.Ordinal)
            .Take(cuantas).Select(x => x.Guia).ToList();
    }

    /// <summary>La opción del menú que contiene la ruta: la exacta o la del prefijo más largo.</summary>
    public OpcionDelMenu? OpcionDe(string? ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta)) return null;
        var r = ruta.Split('?', '#')[0].TrimEnd('/').ToLowerInvariant();
        return Menu.Where(o => o.RutaSinConsulta == r || (o.RutaSinConsulta.Length > 0 && r.StartsWith(o.RutaSinConsulta + "/", StringComparison.Ordinal)))
            .OrderByDescending(o => o.RutaSinConsulta.Length).FirstOrDefault();
    }

    private static Dictionary<string, double> Pesar(GuiaDelAsistente g)
    {
        var peso = new Dictionary<string, double>(StringComparer.Ordinal);
        void Sumar(string? texto, double valor, double tope)
        {
            foreach (var grupo in Palabras(texto).GroupBy(p => p, StringComparer.Ordinal))
                peso[grupo.Key] = peso.GetValueOrDefault(grupo.Key) + Math.Min(tope, valor * (1 + Math.Log(grupo.Count())));
        }
        Sumar(g.Titulo, 6, 6);
        Sumar(string.Join(' ', g.Claves), 5, 5);
        Sumar(g.Resumen, 2.5, 4);
        Sumar(g.Modulo, 1.5, 1.5);
        Sumar(g.Texto, 1, 3);
        return peso;
    }

    private static readonly HashSet<string> Vacias = new(StringComparer.Ordinal)
    {
        "de", "la", "el", "los", "las", "un", "una", "en", "que", "se", "por", "para", "con", "del", "al", "como", "es", "su", "y", "o", "a", "lo", "me", "mi",
        "si", "no", "le", "donde", "cual", "cuando", "hago", "hacer", "hace", "puedo", "quiero", "esta", "este", "ese", "eso", "hay", "ser", "sin", "ya",
    };

    /// <summary>Palabras sin tildes, en minúscula y en una raíz burda (sin plural ni terminación de verbo), para que «comprobantes» encuentre «comprobante».</summary>
    internal static IEnumerable<string> Palabras(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) yield break;
        var actual = new StringBuilder();
        foreach (var c in texto.Normalize(NormalizationForm.FormD).Append(' '))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) { actual.Append(char.ToLowerInvariant(c)); continue; }
            if (actual.Length == 0) continue;
            var p = actual.ToString();
            actual.Clear();
            if (p.Length < 2 || Vacias.Contains(p)) continue;
            if (p.Length > 5 && p.EndsWith("es", StringComparison.Ordinal)) p = p[..^2];
            else if (p.Length > 4 && (p[^1] is 's' or 'e')) p = p[..^1];
            // «anulo», «anular» y «anula» son la misma palabra para buscar.
            if (p.Length > 5 && (p.EndsWith("ar", StringComparison.Ordinal) || p.EndsWith("er", StringComparison.Ordinal) || p.EndsWith("ir", StringComparison.Ordinal))) p = p[..^2];
            yield return p.Length > 4 && p[^1] is 'a' or 'o' ? p[..^1] : p;
        }
    }
}
