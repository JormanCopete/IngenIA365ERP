using System.Text.RegularExpressions;
using IngenIA365ERP.Application.Assistant.Conocimiento;

namespace IngenIA365ERP.Application.Assistant.Orquestacion;

/// <summary>
/// Deja en una respuesta sólo enlaces internos que existen y que quien pregunta puede abrir (feature 041, FR-012, FR-021). Un enlace externo o una
/// imagen se quitan siempre: serían la vía para sacar datos. El texto del enlace se conserva.
/// </summary>
public sealed partial class VerificadorDeEnlaces(BaseDeConocimiento conocimiento)
{
    public string Limpiar(string texto, IReadOnlySet<string> permisos)
    {
        var s = Imagen().Replace(texto, m => m.Groups[1].Value);
        s = Enlace().Replace(s, m => Aceptar(m.Groups[2].Value, permisos) is { } ruta ? $"[{m.Groups[1].Value}]({ruta})" : m.Groups[1].Value);
        return Direccion().Replace(s, "(enlace omitido)");
    }

    /// <summary>La ruta tal como se puede enlazar, o nula.</summary>
    public string? Aceptar(string? destino, IReadOnlySet<string> permisos)
    {
        var d = destino?.Trim() ?? string.Empty;
        if (d.Length < 2 || d[0] != '/' || d[1] is '/' or '\\') return null;
        var ruta = d.Split('?', '#')[0].TrimEnd('/');
        if (ruta.StartsWith("/manual/", StringComparison.OrdinalIgnoreCase)) return conocimiento.Abrir(ruta["/manual/".Length..]) is null ? null : ruta;
        // Con consulta, sólo la que el menú trae escrita: el modelo no arma filtros.
        if (conocimiento.Menu.FirstOrDefault(o => string.Equals(o.Ruta, d, StringComparison.OrdinalIgnoreCase)) is { } exacta)
            return exacta.PuedeVer(permisos) ? exacta.Ruta : null;
        var opcion = conocimiento.Menu.FirstOrDefault(o => o.RutaSinConsulta == ruta.ToLowerInvariant() && o.PuedeVer(permisos));
        return opcion is null ? null : ruta;
    }

    [GeneratedRegex(@"!\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Imagen();

    [GeneratedRegex(@"\[([^\]]+)\]\(\s*([^)\s]+)[^)]*\)")]
    private static partial Regex Enlace();

    [GeneratedRegex(@"\b(?:https?|ftp|data|javascript):[^\s)]+|\bwww\.[^\s)]+", RegexOptions.IgnoreCase)]
    private static partial Regex Direccion();
}
