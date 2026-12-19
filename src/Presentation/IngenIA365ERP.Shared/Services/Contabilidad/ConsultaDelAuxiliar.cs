using System.Globalization;

namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// Feature 037: los filtros y agrupamientos del «Auxiliar por usuario y módulo» como los ve la pantalla, y su paso a la dirección y a la
/// consulta de la API. Los catálogos son la copia de <c>Domain.Accounting.AuxiliarPorUsuario</c>; <c>LosCatalogosDelAuxiliarSonLosMismos</c>
/// vigila que digan lo mismo. Las vistas rápidas son las de los ejemplos que aprobó el dueño. (nuevo)
/// </summary>
public sealed class ConsultaDelAuxiliar
{
    public sealed record Opcion(string Codigo, string Nombre);

    public static readonly IReadOnlyList<Opcion> Agrupamientos =
    [
        new("account", "Cuenta"),
        new("day", "Día"),
        new("user", "Usuario"),
        new("module", "Módulo"),
        new("voucherType", "Tipo de comprobante"),
        new("branch", "Oficina"),
        new("person", "Tercero"),
    ];

    public static readonly IReadOnlyList<Opcion> Detalles =
    [
        new("summary", "Resumen"),
        new("voucher", "Detalle por comprobante"),
        new("line", "Detalle por línea"),
    ];

    public static readonly IReadOnlyList<Opcion> Columnas =
    [
        new("person", "Tercero"),
        new("description", "Descripción"),
        new("crossDocument", "Documento cruce"),
        new("costCenter", "Centro de costo"),
        new("branch", "Oficina"),
        new("registeredAt", "Hora de registro"),
    ];

    public static readonly IReadOnlyList<string> ColumnasPorDefecto = ["person", "description"];

    /// <summary>Una vista rápida fija: su nombre, qué muestra y su consulta (sin fechas).</summary>
    public sealed record VistaRapida(string Nombre, string Descripcion, string Consulta);

    public static readonly IReadOnlyList<VistaRapida> VistasRapidas =
    [
        new("Por módulo", "Cada cuenta con su saldo inicial, lo de cada módulo y su saldo final.", "groupBy=account,module&detail=summary&summaries=true"),
        new("Comprobantes de la caja", "Saldo inicial, cada comprobante con su saldo corrido y saldo final.", "groupBy=account&detail=voucher"),
        new("Por día", "El saldo de cada día encadenado con el siguiente.", "groupBy=account,day&detail=summary"),
        new("Por usuario y módulo", "Lo que movió cada usuario en cada módulo, con su neto.", "groupBy=account,user,module&detail=summary&summaries=true"),
        new("Fuera de Recaudo y Comercial", "Sólo lo que movieron los demás módulos (ajustes, comprobantes manuales…).", "modules=REC,INV&modulesMode=exclude&groupBy=user&detail=voucher"),
        new("Por usuario con comprobantes", "Cada usuario con sus comprobantes y su total.", "groupBy=user&detail=voucher&summaries=true"),
        new("Líneas por día y usuario", "Cada línea, por día y usuario, con tercero y descripción.", "groupBy=day,user&detail=line"),
    ];

    public DateTime? Desde { get; set; } = DateTime.Today;
    public DateTime? Hasta { get; set; } = DateTime.Today;
    public string? CuentaDesde { get; set; }
    public string? CuentaHasta { get; set; }
    public string? CuentasSueltas { get; set; }
    public string? TipoDeComprobante { get; set; }
    public IReadOnlyList<string> Usuarios { get; set; } = [];
    public IReadOnlyList<string> Modulos { get; set; } = [];
    public bool ExcluirModulos { get; set; }
    public string Nivel1 { get; set; } = "account";
    public string Nivel2 { get; set; } = "module";
    public string Nivel3 { get; set; } = "";
    public string Detalle { get; set; } = "summary";
    public IReadOnlyList<string> ColumnasElegidas { get; set; } = ColumnasPorDefecto;
    public bool Resumenes { get; set; }

    public IReadOnlyList<string> Grupos => new[] { Nivel1, Nivel2, Nivel3 }.Where(g => !string.IsNullOrEmpty(g)).Distinct().ToList();

    /// <summary>Lo que no son fechas, como pares de la dirección: es lo que guarda una vista.</summary>
    public Dictionary<string, string?> SinFechas() => new()
    {
        ["accountFrom"] = Valor(CuentaDesde),
        ["accountTo"] = Valor(CuentaHasta),
        ["accounts"] = Valor(CuentasSueltas?.Replace(" ", string.Empty)),
        ["voucherType"] = Valor(TipoDeComprobante?.ToUpperInvariant()),
        ["users"] = Usuarios.Count == 0 ? null : string.Join(',', Usuarios),
        ["modules"] = Modulos.Count == 0 ? null : string.Join(',', Modulos),
        ["modulesMode"] = Modulos.Count > 0 && ExcluirModulos ? "exclude" : null,
        ["groupBy"] = string.Join(',', Grupos),
        ["detail"] = Detalle,
        // Vacía no es lo mismo que sin elegir: «ninguna» viaja como «-» y la API la lee como ninguna.
        ["columns"] = Detalle == "summary" ? null : ColumnasElegidas.Count == 0 ? "-" : string.Join(',', ColumnasElegidas),
        ["summaries"] = Resumenes ? "true" : null,
    };

    /// <summary>Todo, con las fechas: la dirección de la página y la consulta de la API.</summary>
    public Dictionary<string, string?> Completa()
    {
        var pares = SinFechas();
        pares["from"] = Desde?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        pares["to"] = Hasta?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return pares;
    }

    public string Query() => ArmarQuery(Completa());

    public string QuerySinFechas() => ArmarQuery(SinFechas());

    public static string ArmarQuery(IReadOnlyDictionary<string, string?> pares) =>
        string.Join('&', pares.Where(p => !string.IsNullOrEmpty(p.Value))
            .Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value!).Replace("%2C", ",", StringComparison.OrdinalIgnoreCase)}"));

    /// <summary>Aplica los pares de una dirección o de una vista; los que no vienen quedan en blanco (las fechas sólo si vienen).</summary>
    public void Aplicar(Func<string, string?> leer, bool conFechas)
    {
        if (conFechas)
        {
            if (Fecha(leer("from")) is { } d) Desde = d;
            if (Fecha(leer("to")) is { } h) Hasta = h;
        }
        CuentaDesde = leer("accountFrom");
        CuentaHasta = leer("accountTo");
        CuentasSueltas = leer("accounts");
        TipoDeComprobante = leer("voucherType");
        Usuarios = Lista(leer("users"));
        Modulos = Lista(leer("modules"));
        ExcluirModulos = leer("modulesMode") == "exclude";
        var grupos = Lista(leer("groupBy")).Where(g => Agrupamientos.Any(a => a.Codigo == g)).ToList();
        if (grupos.Count == 0) grupos = ["account", "module"];
        Nivel1 = grupos[0];
        Nivel2 = grupos.Count > 1 ? grupos[1] : "";
        Nivel3 = grupos.Count > 2 ? grupos[2] : "";
        Detalle = Detalles.Any(d => d.Codigo == leer("detail")) ? leer("detail")! : "summary";
        var columnas = leer("columns");
        ColumnasElegidas = columnas is null ? ColumnasPorDefecto : columnas == "-" ? [] : Lista(columnas).Where(c => Columnas.Any(o => o.Codigo == c)).ToList();
        Resumenes = leer("summaries") is "1" or "true";
    }

    /// <summary>Aplica la consulta de una vista (pares «clave=valor» separados por «&amp;»), sin tocar las fechas.</summary>
    public void AplicarVista(string consulta)
    {
        var pares = consulta.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p.Length > 1 ? Uri.UnescapeDataString(p[1]) : string.Empty, StringComparer.Ordinal);
        Aplicar(k => pares.TryGetValue(k, out var v) && v.Length > 0 ? v : null, conFechas: false);
    }

    private static string? Valor(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static IReadOnlyList<string> Lista(string? texto) =>
        (texto ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();

    private static DateTime? Fecha(string? texto) =>
        DateTime.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : null;
}
