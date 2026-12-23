namespace IngenIA365ERP.Shared.Services.Interfaz;

/// <summary>
/// Feature 036 (T400): las ventanas del piloto, el mismo catálogo cerrado de <c>Domain.Platform.VentanasNuevas</c> —el servidor rechaza un
/// código que no esté allá—, aquí para que la pantalla pregunte por su código y para pintar las casillas de Preferencias. Lo vigila
/// <c>LasVentanasNuevasSonLasMismas</c>.
/// </summary>
public static class VentanasNuevas
{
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

    /// <summary>
    /// Las que ya tienen su versión nueva hecha. Cada ventana se suma aquí en el PR que trae su versión con el kit (Personas en la T411,
    /// Productos en la T416, Estado de cuenta en la T421, Sesiones de caja en la T426, Compras en la T431, Comprobante en la T436, Solicitud de crédito en la T441, Nueva factura en la T446, Punto de venta en la T451, Caja de Recaudo en la T456); hasta entonces, encenderla no
    /// cambia nada y Preferencias no la ofrece.
    /// </summary>
    public static readonly IReadOnlySet<string> ConVersionNueva = new HashSet<string>(StringComparer.Ordinal) { "personas", "productos", "estado-de-cuenta", "sesiones-de-caja", "compras", "comprobante-contable", "solicitud-de-credito", "nueva-factura", "punto-de-venta", "caja-de-recaudo", "presupuesto" };

    public static bool EsCodigo(string? codigo) => codigo is not null && Todas.Any(v => v.Codigo == codigo);
}
