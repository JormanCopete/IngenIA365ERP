using System.Globalization;

namespace IngenIA365ERP.Shared.Configuration;

/// <summary>El formato solo, sin nada de Syncfusion: <c>LecturaDeValor</c> lo usa y las pruebas del servidor enlazan los dos archivos.</summary>
public static partial class CulturaDelProducto
{
    public const string Nombre = "es-CO";

    /// <summary>
    /// El español de Colombia con coma de miles y punto decimal. Parte de <c>GetCultureInfo</c> y no de <c>new CultureInfo</c>, que en la app
    /// instalable tomaría los ajustes regionales del equipo.
    /// </summary>
    public static CultureInfo Cultura { get; } = Crear();

    private static CultureInfo Crear()
    {
        var cultura = (CultureInfo)CultureInfo.GetCultureInfo(Nombre).Clone();
        var n = cultura.NumberFormat;
        n.NumberGroupSeparator = n.CurrencyGroupSeparator = n.PercentGroupSeparator = ",";
        n.NumberDecimalSeparator = n.CurrencyDecimalSeparator = n.PercentDecimalSeparator = ".";
        return CultureInfo.ReadOnly(cultura);
    }
}
