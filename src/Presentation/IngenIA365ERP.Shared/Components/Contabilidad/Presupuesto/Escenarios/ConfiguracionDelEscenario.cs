using System.Text.RegularExpressions;
using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Services.Contabilidad;

namespace IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto.Escenarios;

/// <summary>Un supuesto mientras se escribe. Sin <see cref="Valor"/> no se usa.</summary>
public sealed class SupuestoEnEdicion
{
    public required string Clase { get; init; }
    public decimal? Anterior { get; set; }
    public decimal? Valor { get; set; }
    public bool Estimado { get; set; }
    public string? Fuente { get; set; }
    public decimal? Oficial { get; init; }

    public bool EsIpc => Clase == OpcionesDeProyeccion.Ipc;

    /// <summary>Lo que sube, en %: el IPC ya lo es; los demás salen de comparar los dos años.</summary>
    public decimal? Aumento => EsIpc ? Valor : Valor is { } v && Anterior is > 0m ? Math.Round((v / Anterior.Value - 1m) * 100m, 2) : null;
}

/// <summary>
/// De dónde sale la historia, los supuestos y las reglas de un escenario mientras se editan. <see cref="Falta"/> dice qué corregir antes de mandarlo; lo
/// demás lo valida el servidor.
/// </summary>
public sealed partial class ConfiguracionDelEscenario
{
    public string Nombre { get; set; } = "";
    public string? Notas { get; set; }
    public string Detalle { get; set; } = OpcionesDeProyeccion.TodaLaEmpresa;
    public int DesdeAnio { get; set; }
    public DateTime? Hasta { get; set; }
    public string? MesesExcluidos { get; set; }
    public string? ComprobantesExcluidos { get; set; }
    public int RedondeoA { get; set; } = 1;
    public List<SupuestoEnEdicion> Supuestos { get; private init; } = [];
    public List<ReglaDeEscenarioDto> Reglas { get; private init; } = [];

    public static ConfiguracionDelEscenario De(EscenarioDto e) => new()
    {
        Nombre = e.Summary.Name, Notas = e.Notes, Detalle = e.Detail, DesdeAnio = e.HistoryFromYear, Hasta = e.HistoryUntil.ToDateTime(TimeOnly.MinValue),
        MesesExcluidos = string.Join(", ", e.ExcludedMonths), ComprobantesExcluidos = string.Join(", ", e.ExcludedVouchers), RedondeoA = e.RoundTo,
        Supuestos = [.. OpcionesDeProyeccion.Supuestos.Select(clase =>
        {
            var a = e.Assumptions.FirstOrDefault(x => x.Kind == clase);
            return new SupuestoEnEdicion { Clase = clase, Anterior = a?.BaseValue, Valor = a?.Value, Estimado = a?.IsEstimated ?? false, Fuente = a?.Source, Oficial = a?.OfficialValue };
        })],
        Reglas = [.. e.Rules],
    };

    public string? Falta()
    {
        if (string.IsNullOrWhiteSpace(Nombre)) return "Escriba el nombre del escenario.";
        if (Hasta is null) return "Diga hasta qué mes se usa la historia.";
        if (Lista(MesesExcluidos).FirstOrDefault(m => !Mes().IsMatch(m)) is { } mes) return $"«{mes}» no es un mes: escríbalo año-mes, por ejemplo 2026-03.";
        if (Lista(ComprobantesExcluidos).FirstOrDefault(c => !Comprobante().IsMatch(c)) is { } c) return $"«{c}» no es un comprobante: escríbalo tipo-número, por ejemplo CG-15.";
        return Supuestos.FirstOrDefault(s => !s.EsIpc && s.Valor is not null && s.Anterior is not > 0m) is { } s
            ? $"Falta el valor del año anterior de {OpcionesDeProyeccion.NombreDelFactor(s.Clase)}."
            : Reglas.Select(r => r.Factor).FirstOrDefault(f => f != OpcionesDeProyeccion.SinFactor && Supuestos.All(x => x.Clase != f || x.Valor is null)) is { } f
                ? $"Una regla usa {OpcionesDeProyeccion.NombreDelFactor(f)} y no tiene valor: escríbalo arriba." : null;
    }

    public EscenarioInput Input() => new(Nombre.Trim(), Notas, Detalle, DesdeAnio, DateOnly.FromDateTime(Hasta!.Value), Lista(MesesExcluidos), Lista(ComprobantesExcluidos), RedondeoA,
        [.. Supuestos.Where(s => s.Valor is not null).Select(s => new SupuestoInput(s.Clase, s.EsIpc ? null : s.Anterior, s.Valor!.Value, s.Estimado, s.Fuente))],
        [.. Reglas.Select(r => new ReglaInput(r.AccountPrefix, r.BranchPublicId, r.CostCenterPublicId, r.Method, r.Factor, r.ExtraPercent, r.FromMonth, r.Spread, r.SpreadPercents, r.FixedAmount,
            r.LastMonths, r.YearWeights))]);

    /// <summary>Para empezar: ingresos y gastos con el IPC, y los gastos de personal con el salario mínimo si ya se sabe. Todo se puede cambiar.</summary>
    public void Sugerir()
    {
        var minimo = Supuestos.Any(s => s.Clase == OpcionesDeProyeccion.SalarioMinimo && s.Valor is not null);
        foreach (var (prefijo, factor) in new[] { ("4", OpcionesDeProyeccion.Ipc), ("5", OpcionesDeProyeccion.Ipc), ("5105", minimo ? OpcionesDeProyeccion.SalarioMinimo : OpcionesDeProyeccion.Ipc) })
            if (Reglas.All(r => r.AccountPrefix != prefijo))
                Reglas.Add(new(prefijo, null, null, null, null, null, OpcionesDeProyeccion.Anualizado, factor, 0m, 1, OpcionesDeProyeccion.ComoLaHistoria, null, null, null, null));
    }

    private static List<string> Lista(string? texto) => [.. (texto ?? "").Split([',', ';', ' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    [GeneratedRegex(@"^\d{4}-(0[1-9]|1[0-2])$")]
    private static partial Regex Mes();

    [GeneratedRegex(@"^[A-Za-z0-9]{1,6}-\d{1,12}$")]
    private static partial Regex Comprobante();
}

/// <summary>Los nombres con que la API manda cada método, factor, reparto y detalle, y cómo se le dicen a la persona.</summary>
public static class OpcionesDeProyeccion
{
    public const string Ipc = "Ipc", SalarioMinimo = "MinimumWage", SinFactor = "None", TodaLaEmpresa = "Company", Anualizado = "Annualized", PorAnios = "MultiYearAverage",
        UltimosMeses = "LastMonths", Fijo = "Fixed", ComoLaHistoria = "Seasonal", PorPorcentajes = "Percent";

    public static readonly string[] Supuestos = [Ipc, SalarioMinimo, "TransportAllowance", "Uvt"];

    public static readonly OpcionDeLista<string>[] Metodos =
    [
        new(Anualizado, "Lo que va del año, llevado a doce meses"), new("SameMonth", "Mes a mes, igual al año anterior"), new(PorAnios, "Promedio de varios años"),
        new("Trend", "Tendencia de los últimos años"), new(UltimosMeses, "Promedio de los últimos meses"), new(Fijo, "Un valor fijo"),
    ];

    public static readonly OpcionDeLista<string>[] Factores =
        [new(SinFactor, "Ninguno (sólo el porcentaje)"), new(Ipc, "IPC"), new(SalarioMinimo, "Salario mínimo"), new("TransportAllowance", "Auxilio de transporte"), new("Uvt", "UVT")];

    public static readonly OpcionDeLista<string>[] Repartos = [new(ComoLaHistoria, "Como se ha movido cada mes"), new("Equal", "Por igual"), new(PorPorcentajes, "Con porcentajes por mes")];

    public static readonly OpcionDeLista<string>[] Detalles = [new(TodaLaEmpresa, "Toda la empresa"), new("Branch", "Por sucursal"), new("BranchAndCenter", "Por sucursal y centro de costo")];

    public static string NombreDelFactor(string f) => f switch
    {
        Ipc => "IPC", SalarioMinimo => "Salario mínimo", "TransportAllowance" => "Auxilio de transporte", "Uvt" => "UVT", _ => "",
    };

    /// <summary>La regla en una frase: «IPC + 2 puntos desde marzo».</summary>
    public static string Aumento(ReglaDeEscenarioDto r)
    {
        if (r.Method == Fijo) return "—";
        var extra = r.ExtraPercent == 0m ? "" : $"{Math.Abs(r.ExtraPercent):0.##}";
        var texto = (r.Factor, extra) switch
        {
            (SinFactor, "") => "Sin aumento",
            (SinFactor, _) => $"{r.ExtraPercent:0.##} %",
            (_, "") => NombreDelFactor(r.Factor),
            _ => $"{NombreDelFactor(r.Factor)} {(r.ExtraPercent > 0m ? "+" : "−")} {extra} puntos",
        };
        return r.FromMonth > 1 ? $"{texto} desde {MesesDelPresupuesto.Corto(r.FromMonth - 1).ToLower(System.Globalization.CultureInfo.CurrentCulture)}" : texto;
    }

    public static string Metodo(ReglaDeEscenarioDto r) => r.Method switch
    {
        Fijo => $"Valor fijo de {MedidasDelKit.TextoDe(r.FixedAmount ?? 0m, FormatoDeColumna.Dinero)}",
        UltimosMeses => $"Promedio de los últimos {r.LastMonths} meses",
        _ => Metodos.FirstOrDefault(m => m.Valor == r.Method)?.Texto ?? r.Method,
    };
}
