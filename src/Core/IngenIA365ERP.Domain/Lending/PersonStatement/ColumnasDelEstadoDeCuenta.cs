namespace IngenIA365ERP.Domain.Lending.PersonStatement;

/// <summary>
/// 2026-11-13 (pedido del dueño): las columnas que el estado de cuenta de una persona (<c>/cartera/estado-de-cuenta</c>) puede mostrar por cada
/// producto —crédito, aportes, ahorro—. Cada usuario elige las suyas y quedan en su preferencia <c>cartera.estado-de-cuenta.columnas</c>; la lista
/// es cerrada porque la preferencia la escribe el propio usuario y sin ella sería un almacén libre. La pantalla (Shared) repite estos códigos con
/// sus nombres. El tipo y el valor de cada columna los pone la aplicación. (nuevo)
/// </summary>
public static class ColumnasDelEstadoDeCuenta
{
    public sealed record Columna(string Codigo, string Nombre, bool PorDefecto);

    public const string Referencia = "referencia";

    public static readonly IReadOnlyList<Columna> Todas =
    [
        new("producto", "Producto", true),
        new("numero", "Número", true),
        // 2026-12-21 (feature 039): con qué se reconoce la obligación («ABC123 · 045 · DIC-2026»). Sin esta columna va junto al producto.
        new(Referencia, "Referencia", false),
        new("rol", "Rol", false),
        new("estado", "Estado", true),
        new("fecha", "Fecha del crédito o apertura", true),
        new("valorInicial", "Valor inicial", true),
        new("saldo", "Saldo", true),
        new("paraCancelar", "Total para cancelar", false),
        new("cuota", "Cuota", true),
        new("periodicidad", "Periodicidad", true),
        new("plazo", "Plazo (cuotas)", true),
        new("plazoMeses", "Plazo (meses)", false),
        new("tasa", "Tasa E.A.", true),
        new("tipoDeCuota", "Tipo de cuota", true),
        new("primerVencimiento", "Primer vencimiento", true),
        new("proximoVencimiento", "Próximo vencimiento", false),
        new("valorProximaCuota", "Valor próxima cuota", false),
        new("ultimoVencimiento", "Último vencimiento", false),
        new("cuotasPagadas", "Cuotas pagadas", false),
        new("cuotasPendientes", "Cuotas pendientes", true),
        new("cuotasVencidas", "Cuotas vencidas", false),
        new("cuotasAnticipadas", "Cuotas anticipadas", false),
        new("cuotasExtras", "Cuotas extras", false),
        new("diasDeMora", "Días de mora", true),
        new("valorVencido", "Valor vencido", true),
        new("interesCorriente", "Interés corriente", false),
        new("interesDeMora", "Interés de mora", false),
        new("seguro", "Seguro", false),
        // 2026-11-16 (pedido del dueño; feature 024, fase 2): la administración, aparte del seguro.
        new("administracion", "Administración", false),
        // 2026-11-16 (pedido del dueño; feature 024, fase 4): la cuota del período reconocida al inicio del ciclo y todavía no causada.
        new("reconocidoPorCausar", "Cuota reconocida por causar", false),
        new("anticipo", "Anticipo / saldo a favor", false),
        new("disponible", "Disponible", false),
        new("calificacion", "Calificación", false),
        new("oficina", "Oficina", false),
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

/// <summary>
/// 2026-12-17 (pedido del dueño): qué columnas del estado de cuenta caben en la hoja del PDF y del Word. El Excel lleva todas las que se ven; el
/// papel, sólo las que quepan a lo ancho de una carta, vertical u horizontal. Cada columna tiene un ancho en milímetros, pensado para que su valor
/// más largo no se parta; la pantalla (Shared) repite estos números para decir cuánto espacio queda. (nuevo)
/// </summary>
public static class HojaDelEstadoDeCuenta
{
    /// <summary>Lo que queda de una carta (216 × 279 mm) sin las márgenes.</summary>
    public const int AnchoVertical = 190;
    public const int AnchoHorizontal = 253;

    /// <summary>Los valores de la preferencia de la hoja.</summary>
    public const string Vertical = "vertical";
    public const string Horizontal = "horizontal";

    /// <summary>El ancho de cada columna, en milímetros.</summary>
    public static readonly IReadOnlyDictionary<string, int> Anchos = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["producto"] = 42, ["numero"] = 26, ["referencia"] = 34, ["rol"] = 16, ["estado"] = 17, ["fecha"] = 20, ["valorInicial"] = 21, ["saldo"] = 21,
        ["paraCancelar"] = 21, ["cuota"] = 21, ["periodicidad"] = 18, ["plazo"] = 13, ["plazoMeses"] = 13, ["tasa"] = 15, ["tipoDeCuota"] = 20,
        ["primerVencimiento"] = 20, ["proximoVencimiento"] = 20, ["valorProximaCuota"] = 21, ["ultimoVencimiento"] = 20, ["cuotasPagadas"] = 15,
        ["cuotasPendientes"] = 17, ["cuotasVencidas"] = 15, ["cuotasAnticipadas"] = 17, ["cuotasExtras"] = 13, ["diasDeMora"] = 13,
        ["valorVencido"] = 21, ["interesCorriente"] = 21, ["interesDeMora"] = 21, ["seguro"] = 19, ["administracion"] = 21,
        ["reconocidoPorCausar"] = 21, ["anticipo"] = 21, ["disponible"] = 21, ["calificacion"] = 17, ["oficina"] = 26,
    };

    /// <summary>Lo más importante de cada producto, que cabe en la hoja vertical.</summary>
    public static readonly IReadOnlyList<string> PorDefecto =
        ["producto", "numero", "saldo", "paraCancelar", "cuota", "proximoVencimiento", "diasDeMora", "valorVencido"];

    public static int AnchoUtil(bool horizontal) => horizontal ? AnchoHorizontal : AnchoVertical;

    /// <summary>Las elegidas que caben, en el orden del catálogo y sin desconocidas; ninguna = las de por defecto. Lo que no quepa queda por fuera.</summary>
    public static IReadOnlyList<string> QueCaben(IEnumerable<string>? elegidas, bool horizontal)
    {
        var pedidas = (elegidas ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToHashSet(StringComparer.Ordinal);
        if (!pedidas.Overlaps(ColumnasDelEstadoDeCuenta.Codigos)) pedidas = [.. PorDefecto];
        var libre = AnchoUtil(horizontal);
        var caben = new List<string>();
        foreach (var codigo in ColumnasDelEstadoDeCuenta.Todas.Select(c => c.Codigo).Where(pedidas.Contains))
        {
            if (Anchos[codigo] > libre) continue;
            libre -= Anchos[codigo];
            caben.Add(codigo);
        }
        return caben;
    }
}
