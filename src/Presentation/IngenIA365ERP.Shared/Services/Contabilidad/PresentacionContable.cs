using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// 2026-12-21 (pedido del dueño): cómo se lee un informe contable —en pesos, miles o millones; del rango o acumulado del año; y con qué se compara—,
/// igual en «Estados financieros» y en «Informes contables». No son filtros: no cuentan en «Filtros (n)», «Limpiar» no los toca y se le recuerdan
/// al usuario. Los valores son los de la API (<c>UnidadDeInforme</c> y <c>ComparacionDeInforme</c> de Application). (nuevo)
/// </summary>
public static class PresentacionContable
{
    public const string Pesos = "units", Miles = "thousands", Millones = "millions";
    public const string SinComparar = "none", AnioAnterior = "previous-year", PeriodoAnterior = "previous-period", OtroPeriodo = "custom";

    private const string ClaveUnidad = "contabilidad.informes.unidad", ClaveAcumulado = "contabilidad.informes.acumulado",
        ClaveComparar = "contabilidad.informes.comparar", ClaveCompararEstados = "contabilidad.estados-financieros.comparar";

    public static readonly IReadOnlyList<(string Valor, string Texto)> Unidades = [(Pesos, "Pesos"), (Miles, "Miles de pesos"), (Millones, "Millones de pesos")];

    public static readonly IReadOnlyList<(string Valor, string Texto)> Comparaciones =
        [(SinComparar, "Sin comparar"), (AnioAnterior, "Año anterior"), (PeriodoAnterior, "Período anterior"), (OtroPeriodo, "Otro período…")];

    /// <summary>Pone lo recordado donde la dirección no dijo nada.</summary>
    public static void Recordar(FiltrosDeInformeModelo f, PresentacionContableDto? guardada, bool estados)
    {
        f.Unit ??= guardada?.Unidad ?? Pesos;
        f.Compare ??= (estados ? guardada?.CompararEstados : guardada?.Comparar) ?? (estados ? AnioAnterior : SinComparar);
        if (guardada?.Acumulado == true) f.Accumulated = true;
    }

    /// <summary>Lo que se guarda. «Otro período» no se recuerda: sus fechas son de una consulta.</summary>
    public static Dictionary<string, string?> Preferencias(FiltrosDeInformeModelo f, bool estados)
    {
        var d = new Dictionary<string, string?> { [ClaveUnidad] = f.Unit ?? Pesos, [ClaveAcumulado] = f.Accumulated ? "si" : "no" };
        if (f.Compare is { } c && c != OtroPeriodo) d[estados ? ClaveCompararEstados : ClaveComparar] = c;
        return d;
    }

    /// <summary>Los filtros con que se consulta: los aplicados y la presentación elegida, con el diseño del archivo.</summary>
    public static FiltrosDeInformeModelo Con(FiltrosDeInformeModelo aplicados, FiltrosDeInformeModelo elegida)
    {
        var f = aplicados.Copia();
        (f.Unit, f.Accumulated, f.Compare, f.CompareFrom, f.CompareTo, f.Executive) = (elegida.Unit, elegida.Accumulated, elegida.Compare, elegida.CompareFrom, elegida.CompareTo, true);
        return f;
    }

    /// <summary>
    /// Los filtros para abrir el libro auxiliar, que va siempre en pesos y sin comparar. Un acumulado abre desde enero: el libro suma lo mismo que
    /// la cifra en que se hizo clic.
    /// </summary>
    public static FiltrosDeInformeModelo ParaElLibro(FiltrosDeInformeModelo aplicados, bool desdeEnero)
    {
        var f = aplicados.Copia();
        if (desdeEnero) f.From = new DateOnly((f.To ?? DateOnly.FromDateTime(DateTime.Today)).Year, 1, 1);
        (f.Unit, f.Accumulated, f.Compare, f.CompareFrom, f.CompareTo, f.Executive) = (null, false, null, null, null, false);
        return f;
    }

    /// <summary>«Otro período» sin sus fechas todavía no se puede consultar.</summary>
    public static bool FaltanFechas(FiltrosDeInformeModelo f, bool soloHasta) =>
        f.Compare == OtroPeriodo && (f.CompareTo is null || (!soloHasta && f.CompareFrom is null));
}
