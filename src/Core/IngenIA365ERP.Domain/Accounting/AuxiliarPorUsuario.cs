namespace IngenIA365ERP.Domain.Accounting;

/// <summary>
/// Feature 037 (2026-12-19, pedido del dueño): los catálogos cerrados del informe «Auxiliar por usuario y módulo»
/// (<c>/contabilidad/auxiliar-por-usuario</c>): por qué se puede agrupar, qué nivel de detalle se puede pedir y qué columnas opcionales
/// lleva el detalle. Son cerrados porque viajan por la dirección y quedan en las vistas guardadas del usuario (la preferencia
/// <c>contabilidad.auxiliar-usuario-modulo.vistas</c>), que sin lista blanca serían un almacén libre. La pantalla tiene su copia
/// (Shared) y <c>LosCatalogosDelAuxiliarSonLosMismos</c> vigila que sean iguales. (nuevo)
/// </summary>
public static class AuxiliarPorUsuario
{
    public sealed record Opcion(string Codigo, string Nombre);

    // ---- Agrupamientos (hasta tres, en el orden que se elija) ----
    public const string PorCuenta = "account";
    public const string PorDia = "day";
    public const string PorUsuario = "user";
    public const string PorModulo = "module";
    public const string PorTipo = "voucherType";
    public const string PorOficina = "branch";
    public const string PorTercero = "person";

    public const int MaximoDeAgrupamientos = 3;

    public static readonly IReadOnlyList<Opcion> Agrupamientos =
    [
        new(PorCuenta, "Cuenta"),
        new(PorDia, "Día"),
        new(PorUsuario, "Usuario"),
        new(PorModulo, "Módulo"),
        new(PorTipo, "Tipo de comprobante"),
        new(PorOficina, "Oficina"),
        new(PorTercero, "Tercero"),
    ];

    // ---- Nivel de detalle ----
    public const string Resumen = "summary";
    public const string PorComprobante = "voucher";
    public const string PorLinea = "line";

    public static readonly IReadOnlyList<Opcion> Detalles =
    [
        new(Resumen, "Resumen"),
        new(PorComprobante, "Detalle por comprobante"),
        new(PorLinea, "Detalle por línea"),
    ];

    // ---- Columnas opcionales del detalle (fecha, comprobante, módulo, usuario, débito, crédito y saldo van siempre) ----
    public const string ColTercero = "person";
    public const string ColDescripcion = "description";
    public const string ColDocumentoCruce = "crossDocument";
    public const string ColCentroDeCosto = "costCenter";
    public const string ColOficina = "branch";
    public const string ColHoraDeRegistro = "registeredAt";

    public static readonly IReadOnlyList<Opcion> Columnas =
    [
        new(ColTercero, "Tercero"),
        new(ColDescripcion, "Descripción"),
        new(ColDocumentoCruce, "Documento cruce"),
        new(ColCentroDeCosto, "Centro de costo"),
        new(ColOficina, "Oficina"),
        new(ColHoraDeRegistro, "Hora de registro"),
    ];

    public static readonly IReadOnlyList<string> ColumnasPorDefecto = [ColTercero, ColDescripcion];

    /// <summary>Cómo viaja «ninguna columna opcional» (vacío en la dirección se perdería y daría las de por defecto).</summary>
    public const string Ninguna = "-";

    // ---- Módulos: incluir los elegidos o excluirlos ----
    public const string Incluir = "include";
    public const string Excluir = "exclude";

    public static bool EsAgrupamiento(string? codigo) => codigo is not null && Agrupamientos.Any(a => a.Codigo == codigo);
    public static bool EsDetalle(string? codigo) => codigo is not null && Detalles.Any(a => a.Codigo == codigo);
    public static bool EsColumna(string? codigo) => codigo is not null && Columnas.Any(a => a.Codigo == codigo);

    public static string NombreDeAgrupamiento(string codigo) => Agrupamientos.FirstOrDefault(a => a.Codigo == codigo)?.Nombre ?? codigo;

    /// <summary>Una lista separada por comas a sus partes limpias, sin vacíos ni repetidos, en el orden en que vinieron.</summary>
    public static IReadOnlyList<string> Partes(string? lista) =>
        (lista ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Las columnas elegidas en el orden del catálogo, sin desconocidas; nula = las de por defecto, vacía = ninguna.</summary>
    public static IReadOnlyList<string> NormalizarColumnas(string? lista)
    {
        if (lista is null) return ColumnasPorDefecto;
        if (lista.Trim() == Ninguna) return [];
        var pedidas = Partes(lista).ToHashSet(StringComparer.Ordinal);
        return Columnas.Where(c => pedidas.Contains(c.Codigo)).Select(c => c.Codigo).ToList();
    }

    // ---- Vistas guardadas ----

    /// <summary>Lo más que se guarda: la preferencia tiene 4.000 caracteres.</summary>
    public const int MaximoDeVistas = 10;
    public const int LargoMaximoDelNombre = 60;
    public const int LargoMaximoDeLaConsulta = 280;

    /// <summary>
    /// Las claves que una vista puede guardar en su consulta. Las fechas no: una vista es «cómo lo quiero ver», y el día lo elige quien
    /// consulta cada vez.
    /// </summary>
    public static readonly IReadOnlySet<string> ClavesDeVista = new HashSet<string>(StringComparer.Ordinal)
    {
        "accountFrom", "accountTo", "accounts", "branch", "users", "modules", "modulesMode", "voucherType", "groupBy", "detail", "columns", "summaries",
    };

    /// <summary>Si la consulta de una vista sólo trae claves de <see cref="ClavesDeVista"/> y nada que pueda romper la dirección o el HTML.</summary>
    public static bool EsConsultaDeVista(string? consulta)
    {
        if (consulta is null || consulta.Length > LargoMaximoDeLaConsulta) return false;
        if (consulta.IndexOfAny(['<', '>', '"', '\'', ' ']) >= 0) return false;
        foreach (var par in consulta.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var igual = par.IndexOf('=');
            var clave = igual < 0 ? par : par[..igual];
            if (!ClavesDeVista.Contains(clave)) return false;
        }
        return true;
    }

    /// <summary>Si el nombre de una vista se puede guardar: no vacío, corto y sin caracteres de marcado.</summary>
    public static bool EsNombreDeVista(string? nombre) =>
        !string.IsNullOrWhiteSpace(nombre) && nombre.Trim().Length <= LargoMaximoDelNombre && nombre.IndexOfAny(['<', '>', '"']) < 0;
}
