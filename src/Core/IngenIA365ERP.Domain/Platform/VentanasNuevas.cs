namespace IngenIA365ERP.Domain.Platform;

/// <summary>
/// Feature 036 (T400): las ventanas del piloto que tienen, o van a tener, una versión hecha con el kit de la interfaz. El interruptor
/// las enciende por cooperativa (parámetro <see cref="ClaveDelParametro"/>) y por usuario (preferencia <c>ui.ventanas-nuevas</c>): una
/// ventana usa la versión nueva para alguien si está encendida en cualquiera de los dos. Sin fila, vacío o con algo ilegible, todo queda
/// con la versión de hoy; regresar es apagar, sin despliegue ni datos (las dos versiones escriben lo mismo por la misma API).
///
/// <para>
/// La lista es cerrada porque la preferencia la escribe el propio usuario: lo que no esté aquí se rechaza al guardar y se ignora al leer.
/// Los códigos son los de las carpetas de capturas de los recorridos. La pantalla (Shared) los repite; la copia la vigila
/// <c>LasVentanasNuevasSonLasMismas</c>.
/// </para>
/// </summary>
public static class VentanasNuevas
{
    /// <summary>El parámetro de la cooperativa: los códigos encendidos, separados por coma.</summary>
    public const string ClaveDelParametro = "Interfaz.VentanasNuevas";

    public sealed record Ventana(string Codigo, string Nombre);

    public static readonly IReadOnlyList<Ventana> Todas =
    [
        new("personas", "Personas"),
        new("productos", "Productos"),
        new("estado-de-cuenta", "Estado de cuenta"),
        new("sesiones-de-caja", "Sesiones de caja y cierre"),
        new("compras", "Compra directa y factura de proveedor"),
        new("comprobante-contable", "Comprobante contable"),
        new("solicitud-de-credito", "Solicitud de crédito"),
        new("nueva-factura", "Nueva factura"),
        new("punto-de-venta", "Punto de venta"),
        new("caja-de-recaudo", "Caja de Recaudo"),
        new("presupuesto", "Presupuesto"),
    ];

    public static readonly IReadOnlySet<string> Codigos = new HashSet<string>(Todas.Select(v => v.Codigo), StringComparer.Ordinal);

    public static bool EsCodigo(string? codigo) => codigo is not null && Codigos.Contains(codigo);

    /// <summary>
    /// Lee el valor del parámetro: códigos separados por coma (o punto y coma), con o sin espacios y en mayúsculas o minúsculas. Lo que
    /// no sea un código se ignora y lo repetido cuenta una vez.
    /// </summary>
    public static IReadOnlyList<string> LeerParametro(string? valor) => Partir(valor).Where(EsCodigo).Distinct().ToList();

    /// <summary>Lo que el valor del parámetro trae y no es un código (vacía si todo vale). Sirve para rechazarlo al guardarlo.</summary>
    public static IReadOnlyList<string> Desconocidos(string? valor) => Partir(valor).Where(c => !EsCodigo(c)).Distinct().ToList();

    private static IEnumerable<string> Partir(string? valor) =>
        (valor ?? string.Empty)
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(c => c.ToLowerInvariant());
}
