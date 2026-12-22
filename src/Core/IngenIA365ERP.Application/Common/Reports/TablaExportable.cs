using System.Text.Json.Serialization;

namespace IngenIA365ERP.Application.Common.Reports;

/// <summary>
/// Tipo de dato de una columna: decide alineación y formato en pantalla y en los archivos.
/// Viaja en JSON <b>por nombre</b> («Moneda», no 2): la pantalla lo lee como texto
/// (<c>ColumnaReporteDto.Tipo</c>) y hasta el 2026-09-13 la API lo mandaba como número, así que
/// Reportes de nómina fallaba al deserializar con «DeserializeUnableToConvertValue … $.columnas[0].tipo».
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TipoDeColumna
{
    Texto = 0,
    Entero = 1,
    Moneda = 2,
    Decimal = 3,
    Fecha = 4,
    /// <summary>Un porcentaje ya expresado en puntos (12,5 = 12,5 %); dos decimales y el signo «%» al pintar (feature 009 E2, FR-063).</summary>
    Porcentaje = 5,
    /// <summary>Una cantidad con cuatro decimales (<c>0.0000</c>; feature 012, T49, T157, R17).</summary>
    Cantidad = 6,
    /// <summary>Un costo unitario o un factor con seis decimales (<c>0.000000</c>; feature 012, T49, T157, R17).</summary>
    Costo = 7,
    /// <summary>
    /// Pesos con centavos (<c>#,##0.00</c>): para los informes que deben cuadrar al centavo con lo facturado, como el informe diario
    /// de ventas (2026-12-09). <see cref="Moneda"/> sigue sin decimales.
    /// </summary>
    MonedaConCentavos = 8,
    /// <summary>Pesos con centavos y sin el signo (<c>#,##0.00</c>): los valores del estado de cuenta, que no llevan «$» (2026-12-17).</summary>
    Importe = 9,
    /// <summary>
    /// Pesos con centavos, coma de miles y punto decimal, sin el signo (<c>1,234,567.89</c>): los valores de los informes contables
    /// (2026-12-21, pedido del dueño). En pantalla, PDF y Word sale siempre así; en Excel es un número con dos decimales y los
    /// separadores los pone el equipo de quien lo abre.
    /// </summary>
    MontoContable = 10,
    /// <summary>2026-12-21: un valor contable en miles de pesos, con coma de miles y sin decimales (<c>1,234,568</c>).</summary>
    MontoSinCentavos = 11,
    /// <summary>2026-12-21: la variación en porcentaje de un informe contable, con el mismo punto decimal de sus valores (<c>27.58 %</c>).</summary>
    PorcentajeContable = 12,
}

/// <summary>
/// Un dato suelto del encabezado de un informe (fecha, filtros, conteos y totales del día), con el tipo que decide cómo se pinta. Nació
/// con el informe diario de ventas (2026-12-09). <paramref name="Destacado"/>: la cifra que resume (el neto), en negrita y más grande.
/// (nuevo)
/// </summary>
public sealed record DatoDeEncabezado(string Etiqueta, object? Valor, TipoDeColumna Tipo = TipoDeColumna.Texto, bool Destacado = false);

/// <summary>La cooperativa que emite el informe, para el encabezado del PDF y del Excel: nombre y NIT con su dígito. (nuevo)</summary>
public sealed record MembreteDeInforme(string Nombre, string? Nit)
{
    /// <summary>2026-12-17: la imagen del logotipo, para los archivos (nunca viaja a la pantalla). Nulo en los informes que no lo llevan.</summary>
    [JsonIgnore] public byte[]? Logotipo { get; init; }
}

public sealed record ColumnaExportable(string Nombre, TipoDeColumna Tipo = TipoDeColumna.Texto, string? Clave = null)
{
    /// <summary>2026-12-17: el ancho de la columna en el PDF (y en el Word de los informes con bloques), relativo a las demás. Nulo = el que le toca por su tipo.</summary>
    [JsonIgnore] public float? Ancho { get; init; }

    /// <summary>
    /// Una columna cuya <see cref="Clave"/> empieza con «_» viaja a la pantalla pero no se pinta ni
    /// se exporta: lleva claves de profundización (el nodo del libro auxiliar, el comprobante que
    /// abre una fila). Desde la feature 009 E2; los exportadores la quitan con <see cref="TablaExportable.SinOcultas"/>.
    /// </summary>
    public bool EsOculta => Clave is not null && Clave.StartsWith('_');
}

/// <summary>
/// Un reporte como tabla: lo que la pantalla pinta y lo que los exportadores (Excel, PDF,
/// Word) convierten sin saber del módulo que la produjo. Los valores van crudos (para las
/// celdas numéricas del archivo), así el archivo suma lo mismo que se ve. Las secciones
/// sirven para agrupar filas (devengos / deducciones; clase / grupo / cuenta) sin inventar
/// otra estructura.
///
/// <para>
/// Nació en nómina (feature 006) como <c>Application.Payroll.Reports</c>; desde la feature 009
/// vive aquí porque contabilidad produce las mismas tablas y las entrega por el mismo camino
/// (<c>EntregaDeInformes</c> en la API). Los nombres no cambiaron.
/// </para>
/// </summary>
public sealed record TablaExportable(
    string Titulo,
    string Subtitulo,
    IReadOnlyList<ColumnaExportable> Columnas,
    IReadOnlyList<FilaExportable> Filas,
    FilaExportable? Totales,
    IReadOnlyList<string> Notas)
{
    /// <summary>
    /// Feature 010 (FR-012, contracts/archivos.md §3.1): en Excel, además de la hoja completa, cada
    /// <see cref="FilaExportable.Seccion"/> va en su propia hoja con sus filas y su subtotal, para
    /// entregar a cada fondo de cesantías sólo lo suyo. PDF y Word no cambian. Apagado por defecto.
    /// </summary>
    public bool HojaPorSeccion { get; init; }

    /// <summary>
    /// Datos sueltos que van arriba, antes de las filas (2026-12-09, informe diario de ventas). Vacío en los demás informes: nada
    /// cambia para ellos.
    /// </summary>
    public IReadOnlyList<DatoDeEncabezado> Encabezado { get; init; } = [];

    /// <summary>
    /// Tablas que van una tras otra, cada una con su título y sus propias columnas (2026-12-09, informe diario de ventas: numeración,
    /// por categoría, por tarifa, por medio de pago…). Las secciones de <see cref="FilaExportable.Seccion"/> comparten columnas; los
    /// bloques, no. Con bloques, la tabla principal suele ir sin columnas ni filas. Vacío en los demás informes.
    /// </summary>
    public IReadOnlyList<TablaExportable> Bloques { get; init; } = [];

    /// <summary>
    /// Quién emite el informe (2026-12-09, diseño del informe diario de ventas). Con él, el PDF y el Excel de un informe con encabezado o
    /// bloques abren con el nombre y el NIT de la cooperativa. Nulo en los demás informes.
    /// </summary>
    public MembreteDeInforme? Membrete { get; init; }

    /// <summary>Dónde está el informe en el menú («Ventas › Informes de ventas»), para el pie del PDF. Nulo en los demás informes.</summary>
    public string? Ubicacion { get; init; }

    /// <summary>
    /// 2026-12-20, libro auxiliar: dónde está lo que se ve, de arriba abajo (clase › … › cuenta › tercero › documento cruce), con el
    /// nombre del nivel y el nodo de cada paso, para que la pantalla arme las migas con nombres aunque llegue por la dirección. Los
    /// archivos no lo pintan (el título ya dice el camino). Vacío en los demás informes.
    /// </summary>
    public IReadOnlyList<PasoDelCamino> Camino { get; init; } = [];

    /// <summary>
    /// 2026-12-21, libro auxiliar: las cifras que resumen lo que se ve (saldo inicial, débitos, créditos, saldo final), para la pantalla. Los
    /// archivos no las pintan: ya van en la fila de totales. Vacío en los demás informes.
    /// </summary>
    public IReadOnlyList<DatoDeEncabezado> Resumen { get; init; } = [];

    /// <summary>Cuándo se generó, en hora local, para el pie del PDF. Nulo en los demás informes.</summary>
    public DateTimeOffset? GeneradoEl { get; init; }

    /// <summary>
    /// 2026-12-21 (pedido del dueño), informes contables: el diseño del informe diario de ventas para una tabla larga. Las secciones van como título
    /// de grupo, los renglones resaltados en el tono de la marca (son subtotales, no avisos) y el Excel abre en la tabla, con filtro y encabezado fijo.
    /// </summary>
    public bool Gerencial { get; init; }

    /// <summary>2026-12-17: la hoja del PDF y del Word acostada o de pie. Nulo = según las columnas, como siempre.</summary>
    [JsonIgnore] public bool? Horizontal { get; init; }

    /// <summary>2026-12-17: un texto de quien lo emite, que cierra el documento en un recuadro. Nulo = sin él.</summary>
    [JsonIgnore] public string? TextoFinal { get; init; }

    /// <summary>Las filas de la tabla y de sus bloques: lo que la auditoría de una exportación cuenta.</summary>
    public int ContarFilas() => Filas.Count + Bloques.Sum(b => b.ContarFilas());

    public static TablaExportable Vacia(string titulo, string subtitulo, IReadOnlyList<ColumnaExportable> columnas) =>
        new(titulo, subtitulo, columnas, [], null, []);

    /// <summary>La misma tabla sin las columnas ocultas (ni sus valores): lo que se pinta y se exporta.</summary>
    public TablaExportable SinOcultas()
    {
        var tabla = Bloques.Count == 0 ? this : this with { Bloques = Bloques.Select(b => b.SinOcultas()).ToList() };
        return tabla.SinOcultasPropias();
    }

    private TablaExportable SinOcultasPropias()
    {
        if (!Columnas.Any(c => c.EsOculta)) return this;
        var visibles = Columnas.Select((c, i) => (c, i)).Where(x => !x.c.EsOculta).Select(x => x.i).ToArray();
        FilaExportable Recortar(FilaExportable f) => f with { Valores = visibles.Select(i => i < f.Valores.Count ? f.Valores[i] : null).ToList() };
        return this with
        {
            Columnas = visibles.Select(i => Columnas[i]).ToList(),
            Filas = Filas.Select(Recortar).ToList(),
            Totales = Totales is null ? null : Recortar(Totales),
        };
    }
}

/// <summary>Una fila: un valor por columna. <see cref="Seccion"/> agrupa (puede ser nula).</summary>
public sealed record FilaExportable(IReadOnlyList<object?> Valores, string? Seccion = null, bool Resaltada = false)
{
    /// <summary>
    /// Feature 037 (2026-12-19): la profundidad de la fila en un informe agrupado (0 = el grupo de arriba). Los archivos sangran la primera
    /// columna por nivel y el Excel deja las filas plegables. 0 en los demás informes: nada cambia para ellos. (nuevo)
    /// </summary>
    public int Nivel { get; init; }

    /// <summary>Feature 037: si la fila es un grupo, el subtotal de un grupo o un renglón de detalle (el de siempre). (nuevo)</summary>
    public ClaseDeFila Clase { get; init; }
}

/// <summary>
/// Feature 037 (2026-12-19): la clase de una fila de un informe agrupado. Viaja en JSON <b>por nombre</b>, como <see cref="TipoDeColumna"/>,
/// porque la pantalla la lee como texto. (nuevo)
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClaseDeFila
{
    Detalle = 0,
    /// <summary>El encabezado de un grupo con sus cifras (débitos, créditos, neto y, si aplica, saldos).</summary>
    Grupo = 1,
    /// <summary>El cierre de un grupo (el saldo final de una cuenta, por ejemplo).</summary>
    Subtotal = 2,
}

/// <summary>Un paso del camino del libro auxiliar: el nivel («Clase», «Cuenta», «Tercero»…), qué es y el nodo que lo abre.</summary>
public sealed record PasoDelCamino(string Nivel, string Texto, string? Nodo);
