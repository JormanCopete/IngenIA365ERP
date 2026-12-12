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
