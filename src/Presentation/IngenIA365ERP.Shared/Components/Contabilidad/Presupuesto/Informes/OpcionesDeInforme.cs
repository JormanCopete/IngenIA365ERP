using System.Globalization;
using IngenIA365ERP.Shared.Services.Contabilidad;

namespace IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto.Informes;

/// <summary>Lo propio de los informes del presupuesto, con los nombres de la API. Qué ofrece cada informe lo dice <c>Usa…</c>. (nuevo)</summary>
public sealed class OpcionesDeInforme
{
    public const string Ejecucion = "execution", MesAMes = "monthly", Desviaciones = "deviations", Cierre = "forecast", AniosAnteriores = "previous-years",
        PorDimension = "by-dimension", Comparativo = "comparison", Aprobado = "approved";

    public string Version { get; set; } = "";
    public string Contra { get; set; } = "";
    public string Mostrar { get; set; } = "all";
    public bool ConApertura { get; set; }
    public string Cifra { get; set; } = "executed";
    public string Por { get; set; } = "branch";
    public string Metodo { get; set; } = "remaining";
    public int Anios { get; set; } = 3;
    public decimal? MinimoPorcentaje { get; set; }
    public decimal? MinimoEnPesos { get; set; }
    /// <summary>Las columnas elegidas, en orden; vacía: las de siempre.</summary>
    public List<string> Columnas { get; set; } = [];

    /// <summary>El informe va por meses; los otros son del año completo.</summary>
    public static bool UsaPeriodo(string vista) => vista is Ejecucion or MesAMes or Desviaciones or PorDimension;
    public static bool UsaCorte(string vista) => UsaPeriodo(vista) || vista == Cierre;
    public static bool UsaMostrar(string vista) => vista is Ejecucion or MesAMes or Cierre;
    public static bool UsaCifra(string vista) => vista is MesAMes or PorDimension;
    public static bool UsaApertura(string vista) => vista is Ejecucion or Desviaciones;

    public string ToQuery(string vista)
    {
        var partes = new List<string>();
        void Poner(bool va, string clave, string? valor) { if (va && !string.IsNullOrEmpty(valor)) partes.Add($"{clave}={Uri.EscapeDataString(valor)}"); }
        Poner(true, "version", Version);
        Poner(vista == Comparativo, "against", Contra);
        Poner(UsaMostrar(vista) && Mostrar != "all", "show", Mostrar);
        Poner(UsaApertura(vista) && ConApertura, "includeOpening", "true");
        Poner(UsaCifra(vista), "measure", Cifra);
        Poner(vista == PorDimension, "by", Por);
        Poner(vista == Cierre, "closingMethod", Metodo);
        Poner(vista == AniosAnteriores, "years", Anios.ToString(CultureInfo.InvariantCulture));
        Poner(vista == Desviaciones, "minPercent", MinimoPorcentaje?.ToString(CultureInfo.InvariantCulture));
        Poner(vista == Desviaciones, "minAmount", MinimoEnPesos?.ToString(CultureInfo.InvariantCulture));
        Poner(Columnas.Count > 0, "columns", string.Join(',', Columnas));
        return string.Join('&', partes);
    }

    public static OpcionesDeInforme DesdeQuery(string query)
    {
        var q = System.Web.HttpUtility.ParseQueryString(query);
        static decimal? Numero(string? t) => decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
        return new OpcionesDeInforme
        {
            Version = q["version"] ?? "", Contra = q["against"] ?? "", Mostrar = q["show"] ?? "all", ConApertura = q["includeOpening"] == "true", Cifra = q["measure"] ?? "executed",
            Por = q["by"] ?? "branch", Metodo = q["closingMethod"] ?? "remaining", Anios = int.TryParse(q["years"], out var a) ? a : 3,
            MinimoPorcentaje = Numero(q["minPercent"]), MinimoEnPesos = Numero(q["minAmount"]),
            Columnas = [.. (q["columns"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)],
        };
    }
}
