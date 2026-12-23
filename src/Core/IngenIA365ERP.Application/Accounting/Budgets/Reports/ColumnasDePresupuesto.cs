using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Domain.Accounting.Budgeting;

namespace IngenIA365ERP.Application.Accounting.Budgets.Reports;

/// <summary>Las cifras de una cuenta: doce meses de cada cosa, y <see cref="Otras"/> para las columnas que dependen del informe.</summary>
public sealed class CifrasDeCuenta(int otras)
{
    public decimal[] Presupuesto { get; } = new decimal[ArmadoDePresupuesto.Meses];
    /// <summary>La versión 1 o, en el comparativo, aquello con que se compara.</summary>
    public decimal[] Referencia { get; } = new decimal[ArmadoDePresupuesto.Meses];
    public decimal[] Ejecutado { get; } = new decimal[ArmadoDePresupuesto.Meses];
    public decimal Apertura { get; set; }
    public decimal[] Otras { get; } = new decimal[otras];

    public void Sumar(CifrasDeCuenta o, decimal signo)
    {
        for (var i = 0; i < Presupuesto.Length; i++)
        {
            Presupuesto[i] += signo * o.Presupuesto[i];
            Referencia[i] += signo * o.Referencia[i];
            Ejecutado[i] += signo * o.Ejecutado[i];
        }
        Apertura += signo * o.Apertura;
        for (var i = 0; i < Otras.Length; i++) Otras[i] += signo * o.Otras[i];
    }

    public bool EsCero => Apertura == 0m && Presupuesto.All(v => v == 0m) && Referencia.All(v => v == 0m) && Ejecutado.All(v => v == 0m) && Otras.All(v => v == 0m);
}

/// <summary>Los meses del informe y cómo se cierra el año.</summary>
public sealed record PeriodoDelInforme(int Anio, int DesdeMes, int HastaMes, UmbralesDePresupuesto Umbrales)
{
    /// <summary>Por tendencia: los meses que lleva lo ejecutado. Nulo: el cierre se completa con lo presupuestado.</summary>
    public int? MesesDeTendencia { get; init; }
    public bool ConApertura { get; init; }
}

/// <summary>Un renglón listo para pintar.</summary>
public sealed record RenglonDePresupuesto(string Codigo, string Nombre, int Sentido, CifrasDeCuenta V, PeriodoDelInforme P)
{
    public string? Explicacion { get; init; }

    private static decimal Suma(decimal[] meses, int desde, int hasta) => meses.Skip(desde - 1).Take(Math.Max(0, hasta - desde + 1)).Sum();

    public decimal Presupuesto => Suma(V.Presupuesto, P.DesdeMes, P.HastaMes);
    public decimal Ejecutado => Suma(V.Ejecutado, P.DesdeMes, P.HastaMes) + V.Apertura;
    public decimal PresupuestoAcumulado => Suma(V.Presupuesto, 1, P.HastaMes);
    public decimal EjecutadoAcumulado => Suma(V.Ejecutado, 1, P.HastaMes) + V.Apertura;
    public decimal PresupuestoInicial => Suma(V.Referencia, P.DesdeMes, P.HastaMes);
    public decimal PresupuestoDelAnio => V.Presupuesto.Sum();
    public decimal ReferenciaDelAnio => V.Referencia.Sum();

    public decimal PorVenir => P.MesesDeTendencia switch
    {
        null => Suma(V.Presupuesto, P.HastaMes + 1, ArmadoDePresupuesto.Meses),
        0 => 0m,
        { } meses => Math.Round(EjecutadoAcumulado / meses * (ArmadoDePresupuesto.Meses - P.HastaMes), 0, MidpointRounding.AwayFromZero),
    };
    public decimal CierreEstimado => EjecutadoAcumulado + PorVenir;

    public SenalDePresupuesto Senal => SemaforoDePresupuesto.Evaluar(Sentido, Presupuesto, Ejecutado, P.Umbrales);
    public SenalDePresupuesto SenalDelCierre => SemaforoDePresupuesto.Evaluar(Sentido, PresupuestoDelAnio, CierreEstimado, P.Umbrales);
}

/// <summary>Una columna que se puede elegir. <see cref="Clave"/> es la que viaja en <c>columns</c>. (nuevo)</summary>
public sealed record ColumnaDePresupuesto(string Clave, string Nombre, TipoDeColumna Tipo, Func<RenglonDePresupuesto, object?> Valor, bool PorDefecto = true)
{
    /// <summary>La clave con que la tabla la distingue (el semáforo se pinta por ella); nula: su nombre.</summary>
    public string? EnLaTabla { get; init; }
}

/// <summary>Las columnas de cada informe. Mes a mes y por sucursal arman las suyas con lo que haya. (nuevo)</summary>
public static class ColumnasDePresupuesto
{
    public const string NombreDeEjecutado = "Ejecutado";
    public const string ClaveDeEstado = "estado", ClaveDeEfecto = "efecto", ClaveDeTono = "_tono";

    private const TipoDeColumna Pesos = TipoDeColumna.MontoContable, Puntos = TipoDeColumna.PorcentajeContable;
    private static readonly ColumnaDePresupuesto Explicacion = new("explicacion", "Explicación", TipoDeColumna.Texto, r => r.Explicacion);

    private static ColumnaDePresupuesto Estado(Func<RenglonDePresupuesto, SenalDePresupuesto> senal) => new(ClaveDeEstado, "Estado", TipoDeColumna.Texto, r => senal(r).Estado) { EnLaTabla = ClaveDeEstado };
    private static ColumnaDePresupuesto Efecto(Func<RenglonDePresupuesto, SenalDePresupuesto> senal) => new(ClaveDeEfecto, "Efecto", TipoDeColumna.Texto, r => senal(r).Efecto) { EnLaTabla = ClaveDeEfecto };

    private static readonly ColumnaDePresupuesto[] DelPeriodo =
    [
        new("presupuesto", "Presupuestado", Pesos, r => r.Presupuesto),
        new("ejecutado", NombreDeEjecutado, Pesos, r => r.Ejecutado),
        new("diferencia", "Diferencia", Pesos, r => r.Ejecutado - r.Presupuesto),
        new("ejecucion", "% ejecutado", Puntos, r => FuenteDeEjecucion.Porcentaje(r.Ejecutado, r.Presupuesto)),
        Estado(r => r.Senal),
        Efecto(r => r.Senal),
    ];

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<ColumnaDePresupuesto>> PorVista = new Dictionary<string, IReadOnlyList<ColumnaDePresupuesto>>(StringComparer.Ordinal)
    {
        [VistasDePresupuesto.Ejecucion] =
        [
            .. DelPeriodo,
            new("presupuesto-acumulado", "Ppto. acumulado", Pesos, r => r.PresupuestoAcumulado, false),
            new("ejecutado-acumulado", "Ejec. acumulado", Pesos, r => r.EjecutadoAcumulado, false),
            new("ejecucion-acumulada", "% acumulado", Puntos, r => FuenteDeEjecucion.Porcentaje(r.EjecutadoAcumulado, r.PresupuestoAcumulado), false),
            new("presupuesto-inicial", "Ppto. inicial", Pesos, r => r.PresupuestoInicial, false),
            new("presupuesto-anual", "Ppto. del año", Pesos, r => r.PresupuestoDelAnio, false),
            new("por-ejecutar", "Por ejecutar en el año", Pesos, r => r.PresupuestoDelAnio - r.EjecutadoAcumulado, false),
            Explicacion with { PorDefecto = false },
        ],
        [VistasDePresupuesto.Desviaciones] =
        [
            .. DelPeriodo.Where(c => c.Clave != "ejecucion"),
            new("variacion-porcentual", "Dif. %", Puntos, r => SemaforoDePresupuesto.PorcentajeDeDiferencia(r.Presupuesto, r.Ejecutado)),
            Explicacion,
        ],
        [VistasDePresupuesto.Cierre] =
        [
            new("presupuesto-anual", "Ppto. del año", Pesos, r => r.PresupuestoDelAnio),
            new("ejecutado-acumulado", "Ejecutado a la fecha", Pesos, r => r.EjecutadoAcumulado),
            new("por-venir", "Por venir", Pesos, r => r.PorVenir),
            new("cierre", "Cierre estimado", Pesos, r => r.CierreEstimado),
            new("diferencia", "Diferencia", Pesos, r => r.CierreEstimado - r.PresupuestoDelAnio),
            new("ejecucion", "% del año", Puntos, r => FuenteDeEjecucion.Porcentaje(r.CierreEstimado, r.PresupuestoDelAnio)),
            Estado(r => r.SenalDelCierre),
            Efecto(r => r.SenalDelCierre),
            new("presupuesto-acumulado", "Ppto. a la fecha", Pesos, r => r.PresupuestoAcumulado, false),
        ],
        [VistasDePresupuesto.Comparativo] =
        [
            new("referencia", "Antes", Pesos, r => r.ReferenciaDelAnio),
            new("presupuesto-anual", "Ahora", Pesos, r => r.PresupuestoDelAnio),
            new("diferencia", "Cambio", Pesos, r => r.PresupuestoDelAnio - r.ReferenciaDelAnio),
            new("variacion-porcentual", "Cambio %", Puntos, r => SemaforoDePresupuesto.PorcentajeDeDiferencia(r.ReferenciaDelAnio, r.PresupuestoDelAnio)),
            new("explicacion", "Por qué", TipoDeColumna.Texto, r => r.Explicacion),
        ],
        [VistasDePresupuesto.Aprobado] =
        [
            new("presupuesto-anual", "Total del año", Pesos, r => r.PresupuestoDelAnio),
            new("promedio", "Promedio mensual", Pesos, r => Math.Round(r.PresupuestoDelAnio / ArmadoDePresupuesto.Meses, 2, MidpointRounding.AwayFromZero)),
            .. Enumerable.Range(0, 4).Select(t => new ColumnaDePresupuesto($"trimestre-{t + 1}", $"Trimestre {t + 1}", Pesos, r => r.V.Presupuesto.Skip(t * 3).Take(3).Sum(), false)),
            new("explicacion", "Cómo se calculó", TipoDeColumna.Texto, r => r.Explicacion, false),
        ],
    };

    public static IReadOnlyList<ColumnaDePresupuesto> De(string vista) => PorVista.GetValueOrDefault(vista) ?? [];

    /// <summary>Las pedidas, en el orden pedido; sin ninguna conocida, las de siempre. <paramref name="obligatoria"/> no se puede quitar.</summary>
    public static IReadOnlyList<ColumnaDePresupuesto> Elegir(string vista, string? pedidas, string? obligatoria = null)
    {
        var todas = De(vista);
        var claves = (pedidas ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase);
        var elegidas = claves.Select(k => todas.FirstOrDefault(c => string.Equals(c.Clave, k, StringComparison.OrdinalIgnoreCase))).OfType<ColumnaDePresupuesto>().ToList();
        if (elegidas.Count == 0) return todas.Where(c => c.PorDefecto).ToList();
        if (obligatoria is not null && elegidas.All(c => c.Clave != obligatoria)) elegidas.Insert(0, todas.Single(c => c.Clave == obligatoria));
        return elegidas;
    }
}
