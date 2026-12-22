namespace IngenIA365ERP.Domain.Accounting;

/// <summary>
/// 2026-12-21 (pedido del dueño): lo que cada usuario puede cambiar de la ventana del comprobante contable. Las listas son cerradas porque la
/// preferencia la escribe el propio usuario y termina como clase en el HTML. «cuenta» va siempre: una lista vacía quiere decir «automático».
/// La copia de la pantalla la vigila <c>LaVistaDelComprobanteEsLaMisma</c>.
/// </summary>
public static class VistaDeDigitacion
{
    public static readonly IReadOnlySet<string> Columnas =
        new HashSet<string>(StringComparer.Ordinal) { "cuenta", "tercero", "cruce", "centro", "sucursal", "base" };

    public static readonly IReadOnlySet<string> ModosDeDetalle = new HashSet<string>(StringComparer.Ordinal) { "boton", "linea", "oculto" };

    public static readonly IReadOnlySet<string> Tamanos =
        new HashSet<string>(StringComparer.Ordinal) { "muy-pequeno", "pequeno", "normal", "grande", "muy-grande" };
}
