namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// 2026-12-21 (pedido del dueño): los tamaños de letra de las tablas del libro auxiliar, de menor a mayor. Los códigos son los que admite la
/// preferencia (<c>UserSettingKeys.LibroAuxiliarTamanoDeLetra</c>); lo vigila <c>LosTamanosDeLetraDelLibroAuxiliarSonLosMismos</c>.
/// </summary>
public static class LetraDelLibroAuxiliar
{
    public const string Preferencia = "contabilidad.libro-auxiliar.tamano-de-letra";
    public const string Normal = "normal";

    public static readonly IReadOnlyList<(string Codigo, string Nombre)> Tamanos =
        [("pequena", "Pequeña"), (Normal, "Normal"), ("grande", "Grande"), ("muy-grande", "Muy grande")];

    /// <summary>El código si existe; si no, el normal.</summary>
    public static string Normalizar(string? codigo) => Tamanos.Any(t => t.Codigo == codigo) ? codigo! : Normal;

    public static string Nombre(string codigo) => Tamanos[Posicion(codigo)].Nombre;

    /// <summary>La clase que envuelve las tablas. El tamaño normal es el de siempre y no cambia ninguna regla.</summary>
    public static string Clase(string codigo) => $"letra-libro-{Normalizar(codigo)}";

    /// <summary>El tamaño vecino (<c>-1</c> más pequeña, <c>+1</c> más grande); nulo si ya está en el extremo.</summary>
    public static string? Vecino(string codigo, int paso)
    {
        var i = Posicion(codigo) + paso;
        return i >= 0 && i < Tamanos.Count ? Tamanos[i].Codigo : null;
    }

    private static int Posicion(string codigo)
    {
        var normal = Normalizar(codigo);
        for (var i = 0; i < Tamanos.Count; i++) if (Tamanos[i].Codigo == normal) return i;
        return 1;
    }
}
