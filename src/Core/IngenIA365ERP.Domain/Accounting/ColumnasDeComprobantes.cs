namespace IngenIA365ERP.Domain.Accounting;

/// <summary>
/// 2026-12-02 (pedido del dueño): las columnas opcionales de la lista de comprobantes (<c>/contabilidad/comprobantes</c>). Cada usuario elige
/// las suyas y quedan en su preferencia <c>contabilidad.comprobantes.columnas</c>; la lista es cerrada porque la preferencia la escribe el
/// propio usuario. Comprobante, fecha, descripción y débitos van siempre. Molde: <see cref="ColumnasDelLibroAuxiliar"/>; la copia de la
/// pantalla la vigila <c>LasColumnasDeComprobantesSonLasMismas</c>.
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

    public static readonly IReadOnlySet<string> Codigos = Todas.Select(c => c.Codigo).ToHashSet(StringComparer.Ordinal);

    public static readonly IReadOnlyList<string> PorDefecto = Todas.Where(c => c.PorDefecto).Select(c => c.Codigo).ToList();

    /// <summary>Las elegidas en el orden del catálogo, sin repetir ni desconocidas; vacía o nula = las de por defecto.</summary>
    public static IReadOnlyList<string> Normalizar(IEnumerable<string>? elegidas)
    {
        var pedidas = (elegidas ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToHashSet(StringComparer.Ordinal);
        var validas = Todas.Where(c => pedidas.Contains(c.Codigo)).Select(c => c.Codigo).ToList();
        return validas.Count == 0 ? PorDefecto : validas;
    }
}
