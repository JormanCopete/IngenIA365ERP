namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// Las columnas opcionales de la lista de comprobantes (2026-12-02): el mismo catálogo cerrado de <c>Domain.Accounting.ColumnasDeComprobantes</c>
/// —el servidor rechaza un código que no esté allá—, aquí para pintar el selector. Comprobante, fecha, descripción y débitos van siempre.
/// Lo vigila <c>LasColumnasDeComprobantesSonLasMismas</c>.
/// </summary>
public static class ColumnasDeComprobantes
{
    public sealed record Columna(string Codigo, string Nombre, bool PorDefecto);

    public static readonly IReadOnlyList<Columna> Todas =
    [
        new("tipo", "Tipo de comprobante", false),
        new("tercero", "Tercero", true),
        new("origen", "Origen", true),
        new("estado", "Estado", true),
        new("clase", "Clase", false),
        new("creditos", "Créditos", true),
        new("lineas", "Líneas", false),
        new("registro", "Registró", true),
        new("registradoEl", "Registrado el", false),
        new("contabilizo", "Contabilizó", true),
        new("contabilizadoEl", "Contabilizado el", false),
        new("reversion", "Reversión", false),
    ];

    public static readonly IReadOnlyList<string> PorDefecto = Todas.Where(c => c.PorDefecto).Select(c => c.Codigo).ToList();

    /// <summary>Las elegidas en el orden del catálogo, sin repetir ni desconocidas; vacía o nula = las de por defecto.</summary>
    public static IReadOnlyList<string> Normalizar(IEnumerable<string>? elegidas)
    {
        var pedidas = (elegidas ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToHashSet(StringComparer.Ordinal);
        var validas = Todas.Where(c => pedidas.Contains(c.Codigo)).Select(c => c.Codigo).ToList();
        return validas.Count == 0 ? PorDefecto : validas;
    }
}
