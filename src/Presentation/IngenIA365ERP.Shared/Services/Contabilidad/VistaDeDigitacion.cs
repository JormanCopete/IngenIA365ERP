using IngenIA365ERP.Shared.Models.Contabilidad;

namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// 2026-12-21 (pedido del dueño): qué se ve de las líneas de un comprobante al digitar, para que quepan sin desplazamiento horizontal. Una columna
/// oculta reaparece si alguna cuenta la exige, si trae un dato que no es el propuesto o si tiene un error: nunca se esconde algo por corregir.
/// Los códigos son los de <c>Domain.Accounting.VistaDeDigitacion</c>; lo vigila <c>LaVistaDelComprobanteEsLaMisma</c>.
/// </summary>
public static class VistaDeDigitacion
{
    public const string PreferenciaColumnas = "contabilidad.comprobante.columnas";
    public const string PreferenciaDetalle = "contabilidad.comprobante.detalle";
    public const string PreferenciaAncho = "contabilidad.comprobante.ancho-de-campos";
    public const string PreferenciaLetra = "contabilidad.comprobante.tamano-de-letra";
    public const string PreferenciaBotones = "contabilidad.comprobante.tamano-de-botones";

    public const string Cuenta = "cuenta", Tercero = "tercero", Cruce = "cruce", Centro = "centro", Sucursal = "sucursal", Base = "base";
    public const string DetalleConBoton = "boton", DetalleEnLinea = "linea", DetalleOculto = "oculto";
    public const string Normal = "normal";

    /// <summary>Las que el usuario puede mostrar u ocultar, en el orden de la grilla. Cuenta, débito y crédito van siempre.</summary>
    public static readonly IReadOnlyList<(string Codigo, string Nombre)> Opcionales =
        [(Tercero, "Tercero"), (Cruce, "Doc. cruce"), (Centro, "Centro"), (Sucursal, "Sucursal"), (Base, "Base")];

    public static readonly IReadOnlyList<(string Codigo, string Nombre)> ModosDeDetalle =
        [(DetalleConBoton, "Botón con ventana"), (DetalleEnLinea, "En la línea"), (DetalleOculto, "Oculto")];

    public static readonly IReadOnlyList<(string Codigo, string Nombre)> Tamanos =
        [("muy-pequeno", "Muy pequeño"), ("pequeno", "Pequeño"), (Normal, "Normal"), ("grande", "Grande"), ("muy-grande", "Muy grande")];

    public static string TamanoValido(string? codigo) => Tamanos.Any(t => t.Codigo == codigo) ? codigo! : Normal;

    public static string NombreDelTamano(string codigo) => Tamanos.First(t => t.Codigo == TamanoValido(codigo)).Nombre;

    /// <summary>El tamaño vecino (−1 menor, +1 mayor); nulo si ya está en el extremo.</summary>
    public static string? Vecino(string codigo, int paso)
    {
        var i = Tamanos.ToList().FindIndex(t => t.Codigo == TamanoValido(codigo)) + paso;
        return i >= 0 && i < Tamanos.Count ? Tamanos[i].Codigo : null;
    }

    /// <summary>Lo que hay en el comprobante, para saber qué columnas hacen falta.</summary>
    public sealed record Contenido(IReadOnlyList<LineaDeComprobanteModelo> Lineas, IReadOnlyList<ErrorDeLineaDto> Errores, IReadOnlyList<Guid> Sucursales,
        IReadOnlyList<Guid> Centros, Guid? SucursalPropuesta);

    /// <summary>Las columnas opcionales a la vista. <paramref name="elegidas"/> vacía = automático.</summary>
    public static IReadOnlySet<string> Visibles(IReadOnlyCollection<string> elegidas, Contenido c) =>
        Opcionales.Select(o => o.Codigo).Where(o => HaceFalta(o, c) || (elegidas.Count == 0 ? EsAutomatica(o, c) : elegidas.Contains(o)))
            .ToHashSet(StringComparer.Ordinal);

    private static bool EsAutomatica(string columna, Contenido c) => columna switch
    {
        Centro => c.Centros.Count > 1,
        Sucursal => c.Sucursales.Count > 1,
        Base => false,
        _ => true,
    };

    private static bool HaceFalta(string columna, Contenido c) => columna switch
    {
        Tercero => ConError(c, "Person") || c.Lineas.Any(l => l.Tercero is not null || l.Cuenta is { RequiresThirdParty: true }),
        Cruce => ConError(c, "CrossDocument") || c.Lineas.Any(l => !string.IsNullOrEmpty(l.TipoCruce) || !string.IsNullOrEmpty(l.NumeroCruce) || l.Cuenta is { RequiresCrossDocument: true }),
        Centro => ConError(c, "CostCenter") || c.Lineas.Any(l => l.CentroPublicId is { } id ? !EsElUnico(c.Centros, id) : l.Cuenta is { RequiresCostCenter: true }),
        Sucursal => ConError(c, "Branch") || c.Lineas.Any(l => (l.SucursalPublicId is { } id && id != c.SucursalPropuesta && !EsElUnico(c.Sucursales, id))
                                                              || (l.Cuenta is { RequiresBranch: true } && c.Sucursales.Count > 1)),
        Base => ConError(c, "TaxBase") || c.Lineas.Any(l => l.Base is not null || l.Cuenta is { RequiresTaxBase: true }),
        _ => true,
    };

    private static bool EsElUnico(IReadOnlyList<Guid> ids, Guid id) => ids.Count == 1 && ids[0] == id;

    private static bool ConError(Contenido c, string campo) => c.Errores.Any(e => e.LineNumber > 0 && string.Equals(e.Field, campo, StringComparison.OrdinalIgnoreCase));

    /// <summary>El detalle como se dibuja: oculto sólo mientras ninguna línea lo tenga ni haya un error en él.</summary>
    public static string DetalleQueSeVe(string modo, Contenido c) =>
        modo == DetalleOculto && (ConError(c, "Detail") || c.Lineas.Any(l => !string.IsNullOrWhiteSpace(l.Detalle))) ? DetalleConBoton
        : ModosDeDetalle.Any(m => m.Codigo == modo) ? modo : DetalleConBoton;
}
