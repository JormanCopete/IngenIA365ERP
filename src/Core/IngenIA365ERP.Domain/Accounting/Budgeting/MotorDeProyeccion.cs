namespace IngenIA365ERP.Domain.Accounting.Budgeting;

/// <summary>De qué base sale la proyección (feature 042, plan §5.2).</summary>
public enum MetodoDeProyeccion
{
    /// <summary>Cada mes, el mismo mes del último año.</summary>
    SameMonth = 1,
    /// <summary>Lo acumulado del último año ÷ meses con datos × 12.</summary>
    Annualized = 2,
    /// <summary>El promedio de los años elegidos, con pesos opcionales.</summary>
    MultiYearAverage = 3,
    /// <summary>El crecimiento anual compuesto entre el primer y el último año completos.</summary>
    Trend = 4,
    /// <summary>El promedio de los últimos N meses × 12.</summary>
    LastMonths = 5,
    /// <summary>Lo que se escriba: no usa historia.</summary>
    Fixed = 6,
}

/// <summary>Cómo se reparte el total del año en los meses.</summary>
public enum RepartoMensual { Seasonal = 1, Equal = 2, Percent = 3 }

/// <summary>
/// Lo que se sabe de una cuenta en un año. Un mes nulo es <b>sin dato</b>, que no es lo mismo que cero. <see cref="SinDetalle"/> es un acumulado de
/// <see cref="MesesSinDetalle"/> meses que no se sabe repartir (una apertura a mitad de año o un histórico sólo anual).
/// </summary>
public sealed record HistoriaDelAnio(int Anio, IReadOnlyList<decimal?> Meses, decimal SinDetalle = 0m, int MesesSinDetalle = 0)
{
    public int MesesConDato => Math.Min(MotorDeProyeccion.Meses, Meses.Count(m => m is not null) + MesesSinDetalle);
    public bool Completo => MesesConDato == MotorDeProyeccion.Meses;
    public bool ConDetalle => Meses.All(m => m is not null);
    public decimal Total => Meses.Sum(m => m ?? 0m) + SinDetalle;
}

/// <summary>El aumento, en fracción (0,0662 = 6,62 %), y desde qué mes rige: un arriendo puede subir en julio.</summary>
public sealed record AumentoDeProyeccion(decimal Fraccion, int DesdeMes = 1)
{
    public static readonly AumentoDeProyeccion Ninguno = new(0m);
}

public sealed record ReglaDeProyeccion(
    MetodoDeProyeccion Metodo, AumentoDeProyeccion Aumento, RepartoMensual Reparto = RepartoMensual.Seasonal,
    decimal? ValorFijo = null, int? UltimosMeses = null, IReadOnlyDictionary<int, decimal>? PesosPorAnio = null,
    IReadOnlyList<decimal>? Porcentajes = null, decimal RedondearA = 1m);

/// <summary>
/// El resultado y de dónde salió. <see cref="PorRevisar"/>: no se pudo calcular con lo que hay (base negativa, sin historia, meses faltantes); los
/// meses van en cero y no pasan al presupuesto hasta que alguien lo resuelva.
/// </summary>
public sealed record ResultadoDeProyeccion(
    IReadOnlyList<decimal> Meses, decimal BaseAnual, int MesesUsados, IReadOnlyList<int> AniosUsados, bool PorRevisar, IReadOnlyList<string> Notas)
{
    public decimal Total => Meses.Sum();
}

/// <summary>
/// La proyección de una cuenta (feature 042, plan §5). Puro: sin base de datos, sin fecha de hoy y sin valores legales; el aumento llega resuelto. Los
/// meses siempre suman el total redondeado: la diferencia va al último mes con valor.
/// </summary>
public static class MotorDeProyeccion
{
    public const int Meses = 12;

    public static ResultadoDeProyeccion Proyectar(int anioDestino, IReadOnlyList<HistoriaDelAnio> historia, ReglaDeProyeccion regla)
    {
        ArgumentNullException.ThrowIfNull(historia);
        ArgumentNullException.ThrowIfNull(regla);
        if (regla.Aumento.DesdeMes is < 1 or > Meses) throw new ArgumentOutOfRangeException(nameof(regla), "El aumento empieza entre el mes 1 y el 12.");
        if (regla.RedondearA <= 0m) throw new ArgumentOutOfRangeException(nameof(regla), "El redondeo es a una unidad mayor que cero.");

        var anteriores = historia.Where(h => h.Anio < anioDestino && h.MesesConDato > 0).OrderBy(h => h.Anio).ToList();
        if (regla.Metodo == MetodoDeProyeccion.Fixed)
            return regla.ValorFijo is { } fijo
                ? Terminar(fijo, 0, [], anteriores, regla, [])
                : Pendiente(0m, 0, [], "Falta el valor fijo.");
        if (anteriores.Count == 0) return Pendiente(0m, 0, [], "No hay historia de esta cuenta.");

        var ultimo = anteriores[^1];
        return regla.Metodo switch
        {
            MetodoDeProyeccion.SameMonth => MismoMes(ultimo, regla),
            MetodoDeProyeccion.Annualized => Terminar(Anualizar(ultimo), ultimo.MesesConDato, [ultimo.Anio], anteriores, regla, []),
            MetodoDeProyeccion.MultiYearAverage => Promedio(anteriores, regla),
            MetodoDeProyeccion.Trend => Tendencia(anioDestino, anteriores, regla),
            MetodoDeProyeccion.LastMonths => UltimosMeses(anteriores, regla),
            _ => throw new ArgumentOutOfRangeException(nameof(regla), regla.Metodo, "Método de proyección desconocido."),
        };
    }

    private static decimal Anualizar(HistoriaDelAnio h) => h.Completo ? h.Total : h.Total / h.MesesConDato * Meses;

    private static ResultadoDeProyeccion MismoMes(HistoriaDelAnio h, ReglaDeProyeccion regla)
    {
        if (!h.ConDetalle)
        {
            var faltan = Enumerable.Range(1, Meses).Where(m => h.Meses[m - 1] is null).ToList();
            return Pendiente(h.Total, h.MesesConDato, [h.Anio],
                $"Al año {h.Anio} le falta el detalle de {(faltan.Count == 1 ? "un mes" : $"{faltan.Count} meses")} ({string.Join(", ", faltan)}): use el acumulado anualizado o cargue el histórico mensual.");
        }
        return ConMeses(h.Meses.Select(m => m!.Value).ToList(), h.Total, Meses, [h.Anio], regla, []);
    }

    private static ResultadoDeProyeccion Promedio(List<HistoriaDelAnio> anteriores, ReglaDeProyeccion regla)
    {
        var elegidos = regla.PesosPorAnio is { Count: > 0 } pesos ? anteriores.Where(h => pesos.GetValueOrDefault(h.Anio) > 0m).ToList() : anteriores;
        if (elegidos.Count == 0) return Pendiente(0m, 0, [], "Ninguno de los años elegidos tiene historia de esta cuenta.");
        decimal Peso(HistoriaDelAnio h) => regla.PesosPorAnio is { Count: > 0 } p ? p[h.Anio] : 1m;
        // Los pesos se reparten entre los años que sí tienen datos; un año a medias se lleva a doce meses para no bajar el promedio.
        var notas = elegidos.Where(h => !h.Completo).Select(h => $"El año {h.Anio} sólo tiene {h.MesesConDato} meses: se llevó a doce.").ToList();
        var faltantes = regla.PesosPorAnio?.Where(p => p.Value > 0m && elegidos.All(h => h.Anio != p.Key)).Select(p => p.Key).Order().ToList() ?? [];
        if (faltantes.Count > 0) notas.Add($"Sin historia de {string.Join(", ", faltantes)}: su peso se repartió entre los demás años.");
        var total = elegidos.Sum(h => Anualizar(h) * Peso(h)) / elegidos.Sum(Peso);
        return Terminar(total, elegidos.Sum(h => h.MesesConDato), elegidos.Select(h => h.Anio).ToList(), elegidos, regla, notas);
    }

    private static ResultadoDeProyeccion Tendencia(int anioDestino, List<HistoriaDelAnio> anteriores, ReglaDeProyeccion regla)
    {
        var completos = anteriores.Where(h => h.Completo).ToList();
        if (completos.Count < 2) return Pendiente(anteriores[^1].Total, anteriores[^1].MesesConDato, completos.Select(h => h.Anio).ToList(), "La tendencia necesita al menos dos años completos.");
        var (primero, ultimo) = (completos[0], completos[^1]);
        if (primero.Total <= 0m || ultimo.Total <= 0m) return Pendiente(ultimo.Total, Meses, [primero.Anio, ultimo.Anio], "La tendencia necesita valores mayores que cero en el primer y el último año.");
        var razon = (double)(ultimo.Total / primero.Total);
        var crecimiento = Math.Pow(razon, 1d / (ultimo.Anio - primero.Anio));
        var total = ultimo.Total * (decimal)Math.Pow(crecimiento, anioDestino - ultimo.Anio);
        return Terminar(total, completos.Count * Meses, completos.Select(h => h.Anio).ToList(), completos, regla,
            [$"Crecimiento anual de {Math.Round((decimal)(crecimiento - 1d) * 100m, 2)} % entre {primero.Anio} y {ultimo.Anio}."]);
    }

    private static ResultadoDeProyeccion UltimosMeses(List<HistoriaDelAnio> anteriores, ReglaDeProyeccion regla)
    {
        if (regla.UltimosMeses is not { } n || n < 1) return Pendiente(0m, 0, [], "Falta decir cuántos meses se promedian.");
        // Hacia atrás desde el último mes con dato. Un hueco en medio detiene la cuenta: no se salta como si no existiera.
        var valores = new List<decimal>();
        var anios = new SortedSet<int>();
        var empezo = false;
        foreach (var (anio, valor) in anteriores.SelectMany(h => h.Meses.Select((v, i) => (Indice: h.Anio * Meses + i, h.Anio, Valor: v)))
                     .OrderByDescending(x => x.Indice).Select(x => (x.Anio, x.Valor)))
        {
            if (valor is null) { if (empezo) break; continue; }
            empezo = true;
            valores.Add(valor.Value);
            anios.Add(anio);
            if (valores.Count == n) break;
        }
        if (valores.Count < n) return Pendiente(valores.Sum(), valores.Count, [.. anios], $"Se pidieron {n} meses seguidos y sólo hay {valores.Count}.");
        return Terminar(valores.Sum() / n * Meses, n, [.. anios], anteriores, regla, []);
    }

    // ------------------------------------------------------------------------------------------------- reparto --

    private static ResultadoDeProyeccion Terminar(decimal baseAnual, int mesesUsados, IReadOnlyList<int> anios, IReadOnlyList<HistoriaDelAnio> perfil, ReglaDeProyeccion regla, List<string> notas)
    {
        if (baseAnual < 0m) return Pendiente(baseAnual, mesesUsados, anios, "La base es contraria a la naturaleza de la cuenta (negativa).");
        IReadOnlyList<decimal> proporcion;
        if (regla.Reparto == RepartoMensual.Percent)
        {
            if (regla.Porcentajes is not { Count: Meses } p || p.Any(x => x < 0m) || p.Sum() != 100m)
                return Pendiente(baseAnual, mesesUsados, anios, "El reparto por porcentajes necesita doce valores que sumen 100.");
            proporcion = p.Select(x => x / 100m).ToList();
        }
        else if (regla.Reparto == RepartoMensual.Seasonal && Estacionalidad(perfil) is { } estacional) proporcion = estacional;
        else
        {
            if (regla.Reparto == RepartoMensual.Seasonal && baseAnual != 0m) notas.Add("Sin un año con los doce meses no se conoce la estacionalidad: se repartió por igual.");
            proporcion = Enumerable.Repeat(1m / Meses, Meses).ToList();
        }
        return ConMeses(proporcion.Select(p => baseAnual * p).ToList(), baseAnual, mesesUsados, anios, regla, notas);
    }

    /// <summary>La proporción de cada mes en los años con detalle completo; nula si no hay ninguno o si algún mes sale contrario.</summary>
    private static List<decimal>? Estacionalidad(IReadOnlyList<HistoriaDelAnio> anios)
    {
        var completos = anios.Where(h => h.ConDetalle).ToList();
        if (completos.Count == 0) return null;
        var sumas = Enumerable.Range(0, Meses).Select(i => completos.Sum(h => h.Meses[i]!.Value)).ToList();
        var total = sumas.Sum();
        return total <= 0m || sumas.Any(s => s < 0m) ? null : sumas.Select(s => s / total).ToList();
    }

    private static ResultadoDeProyeccion ConMeses(List<decimal> meses, decimal baseAnual, int mesesUsados, IReadOnlyList<int> anios, ReglaDeProyeccion regla, List<string> notas)
    {
        var conAumento = meses.Select((v, i) => i + 1 >= regla.Aumento.DesdeMes ? v * (1m + regla.Aumento.Fraccion) : v).ToList();
        if (conAumento.FindIndex(v => v < 0m) is >= 0 and var contrario)
            return Pendiente(baseAnual, mesesUsados, anios, $"El mes {contrario + 1} queda negativo.");
        var redondeados = conAumento.Select(v => Redondear(v, regla.RedondearA)).ToArray();
        var diferencia = Redondear(conAumento.Sum(), regla.RedondearA) - redondeados.Sum();
        // Al último mes que la soporte sin quedar negativo.
        for (var i = Meses - 1; diferencia != 0m && i >= 0; i--)
        {
            if (conAumento[i] == 0m || redondeados[i] + diferencia < 0m) continue;
            redondeados[i] += diferencia;
            diferencia = 0m;
        }
        return new ResultadoDeProyeccion(redondeados, baseAnual, mesesUsados, anios, false, notas);
    }

    private static decimal Redondear(decimal valor, decimal a) => Math.Round(valor / a, 0, MidpointRounding.AwayFromZero) * a;

    private static ResultadoDeProyeccion Pendiente(decimal baseAnual, int mesesUsados, IReadOnlyList<int> anios, string porQue) =>
        new(new decimal[Meses], baseAnual, mesesUsados, anios, true, [porQue]);
}
