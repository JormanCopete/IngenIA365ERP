using IngenIA365ERP.Application.Common.Reports;

namespace IngenIA365ERP.Application.Accounting.Reports;

/// <summary>
/// 2026-12-21: las cuentas de la presentación de un informe contable sobre tablas ya consultadas: juntar dos períodos con su variación, escoger
/// las cifras clave y pasar a miles o millones. Sin base de datos. (nuevo)
/// </summary>
public static class ComparadorDeInformes
{
    private const string Contrario = " · saldo contrario";

    /// <summary>La variación en porcentaje sobre el valor con que se compara; nula si ese valor es cero.</summary>
    public static decimal? Porcentaje(decimal? actual, decimal? otro) =>
        actual is { } a && otro is { } b && b != 0m ? Math.Round((a - b) / Math.Abs(b) * 100m, 2, MidpointRounding.AwayFromZero) : null;

    // ------------------------------------------------------------------------------------------------ estados financieros --

    /// <summary>
    /// Un estado financiero ya trae su comparativo: sin comparación se le quitan esas columnas; con <paramref name="vestir"/> los títulos dicen el
    /// período de cada una, se suma la variación en porcentaje y se quita el código del rubro (sigue en la columna oculta).
    /// </summary>
    public static TablaExportable EstadoFinanciero(TablaExportable t, string a, string? b, bool vestir)
    {
        if (b is null) t = SinColumnas(t, "comparativo", "variacion");
        if (!vestir) return t;
        t = SinColumnas(t, "rubro");
        if (b is not null)
        {
            var (otra, variacion) = (Indice(t, "comparativo"), Indice(t, "variacion"));
            t = ConColumna(t, variacion + 1, new ColumnaExportable("Var. %", TipoDeColumna.PorcentajeContable, "variacionPorcentual"),
                f => Porcentaje(Numero(f, otra) + Numero(f, variacion), Numero(f, otra)));
        }
        return t with
        {
            Columnas = t.Columnas.Select(c => c.Clave switch
            {
                "saldo" or "valor" => c with { Nombre = a },
                "comparativo" => c with { Nombre = Indice(t, "saldoFinal") >= 0 ? $"Saldo final {b}" : b! },
                _ => c,
            }).ToList(),
        };
    }

    // ------------------------------------------------------------------------------------------------- renglón por renglón --

    /// <summary>
    /// Junta dos períodos del mismo informe: cada renglón con el valor del otro período, la variación y su porcentaje. Un renglón que sólo está en
    /// el otro período entra en su sitio con las cifras de éste en cero, para que ningún saldo que desapareció se pierda de vista.
    /// </summary>
    public static TablaExportable PorFila(TablaExportable actual, TablaExportable otro, VistaContable vista, string a, string b, bool soloLosDeLaPrimera)
    {
        var medida = Indice(actual, vista.Medida);
        if (medida < 0) throw new InvalidOperationException($"El informe «{actual.Titulo}» no tiene la columna «{vista.Medida}» que se compara.");
        var claves = vista.Identidad.Select(k => Indice(actual, k)).Where(i => i >= 0).ToArray();
        var deA = Identificar(actual.Filas, claves);
        var deB = Identificar(otro.Filas, claves);
        var valoresDeB = deB.ToDictionary(x => x.Clave, x => Numero(x.Fila, medida), StringComparer.Ordinal);

        var juntas = new List<(string Clave, FilaExportable Fila)>(deA);
        if (!soloLosDeLaPrimera)
        {
            var enA = deA.Select(x => x.Clave).ToHashSet(StringComparer.Ordinal);
            var faltan = new Dictionary<string, List<(string, FilaExportable)>>(StringComparer.Ordinal);
            var anterior = string.Empty;
            foreach (var x in deB)
            {
                if (enA.Contains(x.Clave)) { anterior = x.Clave; continue; }
                if (!faltan.TryGetValue(anterior, out var lista)) faltan[anterior] = lista = [];
                lista.Add((x.Clave, EnCero(actual, x.Fila)));
            }
            juntas = [.. faltan.GetValueOrDefault(string.Empty) ?? []];
            foreach (var x in deA)
            {
                juntas.Add(x);
                if (faltan.TryGetValue(x.Clave, out var siguen)) juntas.AddRange(siguen);
            }
        }

        var columnas = actual.Columnas.ToList();
        columnas[medida] = columnas[medida] with { Nombre = $"{columnas[medida].Nombre} {a}" };
        columnas.InsertRange(medida + 1, Comparadas($"{vista.Medida} {b}"));
        FilaExportable Con(FilaExportable f, decimal? valorB)
        {
            var valores = f.Valores.ToList();
            valores.InsertRange(medida + 1, Comparar(Numero(f, medida), valorB));
            return f with { Valores = valores };
        }
        return actual with
        {
            Columnas = columnas,
            Filas = juntas.Select(x => Con(x.Fila, valoresDeB.TryGetValue(x.Clave, out var v) ? v ?? 0m : 0m)).ToList(),
            Totales = actual.Totales is { } t ? Con(t, otro.Totales is { } tb ? Numero(tb, medida) : null) : null,
            Subtitulo = $"{actual.Subtitulo} · comparado con {b}",
        };
    }

    /// <summary>Un libro de comprobantes no se compara línea por línea: van los totales de los dos períodos en un cuadro aparte.</summary>
    public static TablaExportable PorTotales(TablaExportable actual, TablaExportable otro, string a, string b)
    {
        var filas = actual.Columnas.Select((c, i) => (c, i)).Where(x => EsDinero(x.c.Tipo))
            .Select(x =>
            {
                var (va, vb) = (Total(actual, x.i), Total(otro, x.i));
                return new FilaExportable([x.c.Nombre, va, .. Comparar(va, vb)]);
            }).ToList();
        var cuadro = new TablaExportable($"Totales de {a} contra {b}", string.Empty,
            [new("Concepto"), new(a, TipoDeColumna.MontoContable), .. Comparadas(b)], filas, null, []);
        return actual with { Bloques = [.. actual.Bloques, cuadro], Subtitulo = $"{actual.Subtitulo} · comparado con {b}" };

        static decimal Total(TablaExportable t, int i) => t.Totales is { } tot ? Numero(tot, i) ?? 0m : 0m;
    }

    private static ColumnaExportable[] Comparadas(string nombre) =>
        [new(nombre, TipoDeColumna.MontoContable, "comparativo"), new("Variación", TipoDeColumna.MontoContable, "variacion"), new("Var. %", TipoDeColumna.PorcentajeContable, "variacionPorcentual")];

    private static object?[] Comparar(decimal? a, decimal? b) => [b, a - b, Porcentaje(a, b)];

    /// <summary>La clave de cada fila con su número de aparición: dos renglones iguales se emparejan en orden y ninguno se cuenta dos veces.</summary>
    private static List<(string Clave, FilaExportable Fila)> Identificar(IReadOnlyList<FilaExportable> filas, int[] claves)
    {
        var veces = new Dictionary<string, int>(StringComparer.Ordinal);
        return filas.Select(f =>
        {
            var clave = string.Join('\u001F', claves.Select(i => f.Valores[i]?.ToString()));
            var n = veces[clave] = veces.GetValueOrDefault(clave) + 1;
            return ($"{clave}\u001F{n}", f);
        }).ToList();
    }

    private static FilaExportable EnCero(TablaExportable t, FilaExportable f) => f with
    {
        // El semáforo del presupuesto habla de cifras que aquí quedaron en cero.
        Valores = f.Valores.Select((v, i) => t.Columnas[i].Clave is "estado" or "efecto" or "_tono" ? null : v is decimal && EsDinero(t.Columnas[i].Tipo) ? 0m : v is string s ? s.Replace(Contrario, string.Empty) : v).ToList(),
    };

    // ----------------------------------------------------------------------------------------------------- cifras clave --

    /// <summary>Lo que resume el informe: los renglones que la vista nombra o, sin ellos, los totales de sus columnas de dinero.</summary>
    public static IReadOnlyList<DatoDeEncabezado> CifrasClave(TablaExportable t, VistaContable vista)
    {
        if (vista.RenglonesClave.Count > 0)
        {
            var (rubro, nombre) = (Indice(t, "_rubro"), t.Columnas.ToList().FindIndex(c => !c.EsOculta));
            var valor = t.Columnas.ToList().FindIndex(c => EsDinero(c.Tipo));
            var datos = vista.RenglonesClave
                .Select(k => t.Filas.FirstOrDefault(f => Equals(f.Valores[rubro], k) || Equals(f.Valores[nombre], k)))
                .OfType<FilaExportable>().Select(f => new DatoDeEncabezado(f.Valores[nombre]?.ToString() ?? string.Empty, f.Valores[valor], TipoDeColumna.MontoContable)).ToList();
            if (datos.Count > 0) datos[^1] = datos[^1] with { Destacado = true };
            return datos;
        }
        if (t.Totales is not { } totales) return [];
        return t.Columnas.Select((c, i) => (c, Valor: Numero(totales, i))).Where(x => EsDinero(x.c.Tipo) && x.Valor is not null)
            .Take(4).Select(x => new DatoDeEncabezado(x.c.Nombre, x.Valor, TipoDeColumna.MontoContable)).ToList();
    }

    // ---------------------------------------------------------------------------------------------------------- unidad --

    /// <summary>
    /// La misma tabla en miles (sin decimales) o en millones (con dos). El valor se divide sin redondear: se redondea sólo al pintarlo, así los
    /// totales salen de las cifras exactas y Excel conserva la precisión.
    /// </summary>
    public static TablaExportable EnUnidad(TablaExportable t, string? unidad)
    {
        var divisor = UnidadDeInforme.Divisor(unidad);
        if (divisor == 1m) return t;
        var texto = UnidadDeInforme.Texto(unidad).ToLowerInvariant();
        var r = Escalar(t, divisor, UnidadDeInforme.Normalizar(unidad) == UnidadDeInforme.Miles ? TipoDeColumna.MontoSinCentavos : TipoDeColumna.MontoContable);
        return r with
        {
            Subtitulo = $"{r.Subtitulo} · cifras en {texto}",
            Notas = [.. r.Notas, $"Cifras en {texto}, redondeadas al mostrarlas: la suma de los renglones puede diferir del total en la última cifra. Los valores que citan las notas van en pesos."],
        };
    }

    private static TablaExportable Escalar(TablaExportable t, decimal divisor, TipoDeColumna tipo)
    {
        var dinero = t.Columnas.Select(c => EsDinero(c.Tipo)).ToArray();
        FilaExportable Fila(FilaExportable f) => f with { Valores = f.Valores.Select((v, i) => i < dinero.Length && dinero[i] && v is decimal d ? d / divisor : v).ToList() };
        DatoDeEncabezado Dato(DatoDeEncabezado d) => EsDinero(d.Tipo) && d.Valor is decimal v ? d with { Valor = v / divisor, Tipo = tipo } : d;
        return t with
        {
            Columnas = t.Columnas.Select(c => EsDinero(c.Tipo) ? c with { Tipo = tipo } : c).ToList(),
            Filas = t.Filas.Select(Fila).ToList(),
            Totales = t.Totales is { } tot ? Fila(tot) : null,
            Encabezado = t.Encabezado.Select(Dato).ToList(),
            Resumen = t.Resumen.Select(Dato).ToList(),
            Bloques = t.Bloques.Select(b => Escalar(b, divisor, tipo)).ToList(),
        };
    }

    // ---------------------------------------------------------------------------------------------------------- piezas --

    private static bool EsDinero(TipoDeColumna t) => t is TipoDeColumna.MontoContable or TipoDeColumna.Moneda or TipoDeColumna.MonedaConCentavos;

    private static decimal? Numero(FilaExportable f, int i) => i >= 0 && i < f.Valores.Count ? f.Valores[i] as decimal? : null;

    private static int Indice(TablaExportable t, string claveONombre)
    {
        for (var i = 0; i < t.Columnas.Count; i++)
            if (t.Columnas[i].Clave == claveONombre || (t.Columnas[i].Clave is null && t.Columnas[i].Nombre == claveONombre)) return i;
        return -1;
    }

    private static TablaExportable SinColumnas(TablaExportable t, params string[] claves)
    {
        var quedan = t.Columnas.Select((c, i) => (c, i)).Where(x => x.c.Clave is null || !claves.Contains(x.c.Clave)).Select(x => x.i).ToArray();
        FilaExportable Recortar(FilaExportable f) => f with { Valores = quedan.Select(i => i < f.Valores.Count ? f.Valores[i] : null).ToList() };
        return t with { Columnas = quedan.Select(i => t.Columnas[i]).ToList(), Filas = t.Filas.Select(Recortar).ToList(), Totales = t.Totales is { } tot ? Recortar(tot) : null };
    }

    private static TablaExportable ConColumna(TablaExportable t, int lugar, ColumnaExportable columna, Func<FilaExportable, object?> valor)
    {
        FilaExportable Con(FilaExportable f) { var v = f.Valores.ToList(); v.Insert(lugar, valor(f)); return f with { Valores = v }; }
        var columnas = t.Columnas.ToList();
        columnas.Insert(lugar, columna);
        return t with { Columnas = columnas, Filas = t.Filas.Select(Con).ToList(), Totales = t.Totales is { } tot ? Con(tot) : null };
    }
}
