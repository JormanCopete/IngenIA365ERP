using System.Globalization;

namespace IngenIA365ERP.Domain.Common.Text;

/// <summary>
/// 2026-12-21 (decisión del dueño): cómo se escriben los valores en todo el producto —coma de miles y punto decimal, «1,234,567.89»—, con las
/// fechas, los meses y el orden alfabético del español de Colombia. Lo usan los mensajes, los PDF, Word y correos del servidor; la pantalla tiene el
/// suyo (<c>Shared/Configuration/CulturaDelProducto</c>), y <c>ElFormatoDeLosValoresEsUno</c> vigila que sean iguales y que nadie arme otro.
/// <para>
/// No aplica a los números de documento («31.234.567»: <see cref="NumeroDeDocumento"/>) ni a la lectura de archivos, que admite los dos formatos.
/// </para>
/// </summary>
public static class FormatoDelProducto
{
    public static CultureInfo Cultura { get; } = Crear();

    /// <summary>Una cédula o un NIT con puntos de miles, como los escribe la Registraduría: «31.234.567». No es un valor.</summary>
    public static string NumeroDeDocumento(long numero) => numero.ToString("N0", CultureInfo.GetCultureInfo("es-CO"));

    private static CultureInfo Crear()
    {
        var cultura = (CultureInfo)CultureInfo.GetCultureInfo("es-CO").Clone();
        var n = cultura.NumberFormat;
        n.NumberGroupSeparator = n.CurrencyGroupSeparator = n.PercentGroupSeparator = ",";
        n.NumberDecimalSeparator = n.CurrencyDecimalSeparator = n.PercentDecimalSeparator = ".";
        return CultureInfo.ReadOnly(cultura);
    }
}
