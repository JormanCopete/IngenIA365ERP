using System.Globalization;

namespace IngenIA365ERP.Shared.Components.Kit;

/// <summary>
/// Feature 036 (etapa 3): las medidas fijas del estándar (contracts/estandar.md, «Medidas fijas») en un solo sitio. Las usan los
/// componentes del kit; una pantalla no las repite ni las cambia.
/// </summary>
public static class MedidasDelKit
{
    /// <summary>El formato de toda fecha del producto: día/mes/año.</summary>
    public const string FormatoDeFecha = "dd/MM/yyyy";

    /// <summary>El tamaño de página de toda tabla mientras la persona no elija otro.</summary>
    public const int TamanoDePagina = 20;

    /// <summary>Los tamaños que la persona puede elegir en el paginador.</summary>
    public static readonly int[] TamanosDePagina = [10, 20, 50, 100];

    /// <summary>El ancho de cada tamaño de diálogo: S 560, M 720, L 900, XL 1.100 y Completo.</summary>
    public static string AnchoDe(TamanoDeDialogo tamano) => tamano switch
    {
        TamanoDeDialogo.S => "560px",
        TamanoDeDialogo.M => "720px",
        TamanoDeDialogo.L => "900px",
        TamanoDeDialogo.XL => "1100px",
        _ => "100%",
    };

    /// <summary>El ancho de cada tamaño de columna: corta 110, media 150, larga 220 y amplia 320. Sin decirlo, las columnas se reparten lo que haya.</summary>
    public static string? AnchoDe(AnchoDeColumna ancho) => ancho switch
    {
        AnchoDeColumna.Corta => "110",
        AnchoDeColumna.Media => "150",
        AnchoDeColumna.Larga => "220",
        AnchoDeColumna.Amplia => "320",
        _ => null,
    };

    /// <summary>El formato .NET de cada clase de columna, el mismo en la tabla de datos, la de detalle y el árbol.</summary>
    public static string? FormatoDe(FormatoDeColumna formato) => formato switch
    {
        FormatoDeColumna.Entero => "N0",
        FormatoDeColumna.Dinero => "N2",
        FormatoDeColumna.Cantidad => "#,##0.####",
        FormatoDeColumna.Fecha => FormatoDeFecha,
        FormatoDeColumna.FechaHora => FormatoDeFecha + " HH:mm",
        _ => null,
    };

    /// <summary>Las columnas de números se alinean a la derecha: comparar importes alineados a la izquierda obliga a contar dígitos.</summary>
    public static bool EsNumerica(FormatoDeColumna formato) =>
        formato is FormatoDeColumna.Entero or FormatoDeColumna.Dinero or FormatoDeColumna.Cantidad;

    /// <summary>Un valor como lo muestra una columna de ese formato, con la cultura del producto.</summary>
    public static string TextoDe(object? valor, FormatoDeColumna formato)
    {
        var patron = FormatoDe(formato);
        return valor switch
        {
            null => "",
            DateOnly fecha when patron is not null => fecha.ToString(patron, CultureInfo.CurrentCulture),
            IFormattable formateable when patron is not null => formateable.ToString(patron, CultureInfo.CurrentCulture),
            IFormattable formateable => formateable.ToString(null, CultureInfo.CurrentCulture),
            _ => valor.ToString() ?? "",
        };
    }
}

/// <summary>Qué lleva una columna: decide su formato y su alineación. La pantalla dice el formato, no el patrón.</summary>
public enum FormatoDeColumna
{
    /// <summary>Texto, a la izquierda.</summary>
    Texto,

    /// <summary>Un número entero con separador de miles.</summary>
    Entero,

    /// <summary>Pesos con centavos.</summary>
    Dinero,

    /// <summary>Una cantidad con los decimales que tenga, hasta cuatro: los mismos que se pueden digitar en una línea.</summary>
    Cantidad,

    /// <summary>Día/mes/año.</summary>
    Fecha,

    /// <summary>Día/mes/año y la hora.</summary>
    FechaHora,
}

/// <summary>Lo que ocupa una columna en una tabla de muchas: la pantalla dice cuál, no cuántos píxeles. Si no caben todas, la tabla se desplaza.</summary>
public enum AnchoDeColumna
{
    /// <summary>Las columnas se reparten el ancho por partes iguales. Sirve mientras sean pocas.</summary>
    Repartida,

    /// <summary>110 px: una fecha, un estado, un número corto.</summary>
    Corta,

    /// <summary>150 px: un valor, un usuario, una referencia.</summary>
    Media,

    /// <summary>220 px: el nombre de una persona. Lo que no cabe se lee al pasar el ratón.</summary>
    Larga,

    /// <summary>320 px: una descripción. Lo que no cabe se lee al pasar el ratón.</summary>
    Amplia,
}

/// <summary>Los cinco tamaños de diálogo del estándar. Un ancho de hoy sube al tamaño siguiente; ninguno se encoge.</summary>
public enum TamanoDeDialogo
{
    /// <summary>560 px: una confirmación, un motivo.</summary>
    S,

    /// <summary>720 px: un formulario corto. Es el de por defecto.</summary>
    M,

    /// <summary>900 px: una ficha.</summary>
    L,

    /// <summary>1.100 px: una ficha con tablas.</summary>
    XL,

    /// <summary>Toda la pantalla.</summary>
    Completo,
}
