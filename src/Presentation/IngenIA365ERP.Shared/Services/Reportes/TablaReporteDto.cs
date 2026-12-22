using IngenIA365ERP.Shared.Configuration;

namespace IngenIA365ERP.Shared.Services.Reportes;

/// <summary>
/// Espejo de <c>TablaExportable</c> (Application/Common/Reports): lo que pintan las pantallas de
/// reportes de nómina y contabilidad. Nació en Nómina (feature 006); desde la 009 E2 vive aquí
/// porque contabilidad usa las mismas tablas. Una columna cuya <see cref="Clave"/> empieza con «_»
/// es <b>oculta</b>: lleva claves de profundización y no se pinta.
/// </summary>
public sealed record ColumnaReporteDto(string Nombre, string Tipo, string? Clave)
{
    public bool EsNumerica => TablaReporteDto.EsTipoNumerico(Tipo);
    public bool EsOculta => Clave is not null && Clave.StartsWith('_');
}

/// <summary>
/// Un dato del encabezado de un informe: etiqueta, valor crudo y su tipo (como el de una columna). <see cref="Destacado"/>: la cifra que
/// resume (el neto), en negrita y más grande. (nuevo)
/// </summary>
public sealed record DatoDeEncabezadoDto(string Etiqueta, System.Text.Json.JsonElement Valor, string Tipo, bool Destacado = false)
{
    public bool EsNumerico => TablaReporteDto.EsTipoNumerico(Tipo);

    /// <summary>El valor como se pinta, con el mismo formato que las celdas.</summary>
    public string Texto => TablaReporteDto.Texto(Valor, Tipo);
}

/// <summary>La cooperativa que emite el informe: nombre y NIT con su dígito. (nuevo)</summary>
public sealed record MembreteDeInformeDto(string Nombre, string? Nit);

public sealed record FilaReporteDto(IReadOnlyList<System.Text.Json.JsonElement> Valores, string? Seccion, bool Resaltada)
{
    /// <summary>Feature 037: la profundidad de la fila en un informe agrupado (0 = arriba).</summary>
    public int Nivel { get; init; }

    /// <summary>Feature 037: <c>Detalle</c>, <c>Grupo</c> o <c>Subtotal</c> (por nombre); nulo en los informes de antes, que son todo detalle.</summary>
    public string? Clase { get; init; }

    public bool EsGrupo => Clase == "Grupo";
    public bool EsSubtotal => Clase == "Subtotal";
}

/// <summary>Un paso del camino del libro auxiliar: el nivel («Clase», «Tercero»…), qué es y el nodo que lo abre.</summary>
public sealed record PasoDelCaminoDto(string Nivel, string Texto, string? Nodo);

public sealed record TablaReporteDto(
    string Titulo,
    string Subtitulo,
    IReadOnlyList<ColumnaReporteDto> Columnas,
    IReadOnlyList<FilaReporteDto> Filas,
    FilaReporteDto? Totales,
    IReadOnlyList<string> Notas)
{
    /// <summary>Los datos sueltos de arriba (2026-12-09, informe diario de ventas); vacío en los demás informes.</summary>
    public IReadOnlyList<DatoDeEncabezadoDto> Encabezado { get; init; } = [];

    /// <summary>Las tablas que van una tras otra, cada una con su título y sus columnas (2026-12-09); vacío en los demás informes.</summary>
    public IReadOnlyList<TablaReporteDto> Bloques { get; init; } = [];

    /// <summary>Quién emite el informe (2026-12-09, diseño del informe diario de ventas); nulo en los demás informes.</summary>
    public MembreteDeInformeDto? Membrete { get; init; }

    /// <summary>2026-12-20, libro auxiliar: el camino hasta lo que se ve, con el nombre de cada nivel; vacío en los demás informes.</summary>
    public IReadOnlyList<PasoDelCaminoDto> Camino { get; init; } = [];

    /// <summary>2026-12-21, libro auxiliar: las cifras que resumen lo que se ve; vacío en los demás informes.</summary>
    public IReadOnlyList<DatoDeEncabezadoDto> Resumen { get; init; } = [];

    /// <summary>2026-12-21, informes contables: las secciones van como título de grupo y los subtotales en el tono de la marca, como en el PDF.</summary>
    public bool Gerencial { get; init; }

    /// <summary>Un informe con encabezado o bloques: se pinta con el diseño de documento (membrete, resumen enmarcado, bloques con título).</summary>
    public bool EsCompuesta => Encabezado.Count > 0 || Bloques.Count > 0;

    /// <summary>
    /// El encabezado en dos columnas, como en el PDF: los textos (fecha, filtros) a la izquierda y las cifras a la derecha. Si todos son
    /// de una sola clase, la mitad en cada una.
    /// </summary>
    public (IReadOnlyList<DatoDeEncabezadoDto> Izquierda, IReadOnlyList<DatoDeEncabezadoDto> Derecha) EncabezadoEnDosColumnas()
    {
        var textos = Encabezado.Where(d => !d.EsNumerico).ToList();
        var cifras = Encabezado.Where(d => d.EsNumerico).ToList();
        if (textos.Count > 0 && cifras.Count > 0) return (textos, cifras);
        var mitad = (Encabezado.Count + 1) / 2;
        return (Encabezado.Take(mitad).ToList(), Encabezado.Skip(mitad).ToList());
    }

    /// <summary>Si un tipo de columna se alinea a la derecha como número.</summary>
    public static bool EsTipoNumerico(string tipo) =>
        tipo is "Entero" or "Moneda" or "MonedaConCentavos" or "Decimal" or "Porcentaje" or "Cantidad" or "Costo"
            or "MontoContable" or "MontoSinCentavos" or "PorcentajeContable";

    /// <summary>Formatea un valor JSON según el tipo de su columna, igual que los exportadores.</summary>
    public static string Texto(System.Text.Json.JsonElement v, string tipo)
    {
        var cultura = CulturaDelProducto.Cultura;
        switch (v.ValueKind)
        {
            case System.Text.Json.JsonValueKind.Null or System.Text.Json.JsonValueKind.Undefined: return string.Empty;
            case System.Text.Json.JsonValueKind.Number:
                var d = v.GetDecimal();
                return tipo switch
                {
                    "Moneda" => d.ToString("N0", cultura),
                    // Los pesos con centavos llevan «$», como en el PDF y el Excel (2026-12-09).
                    "MonedaConCentavos" => "$ " + d.ToString("N2", cultura),
                    // Libro auxiliar (2026-12-21): coma de miles y punto decimal, «1,234,567.89».
                    "MontoContable" => d.ToString("N2", System.Globalization.CultureInfo.InvariantCulture),
                    // Informes contables en miles (2026-12-21).
                    "MontoSinCentavos" => d.ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
                    "PorcentajeContable" => d.ToString("N2", System.Globalization.CultureInfo.InvariantCulture) + " %",
                    "Entero" => d.ToString("N0", cultura),
                    "Decimal" => d.ToString("0.##", cultura),
                    "Porcentaje" => d.ToString("N2", cultura) + " %",
                    // Feature 012 (T157): cantidades a 4 decimales y costos o factores a 6, como en los archivos.
                    "Cantidad" => d.ToString("N4", cultura),
                    "Costo" => d.ToString("N6", cultura),
                    _ => d.ToString("N2", cultura),
                };
            case System.Text.Json.JsonValueKind.True: return "Sí";
            case System.Text.Json.JsonValueKind.False: return "No";
            default:
                var s = v.GetString() ?? string.Empty;
                if (tipo == "Fecha" && DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.RoundtripKind, out var f))
                    return f.ToString("dd/MM/yyyy", cultura);
                return s;
        }
    }
}
