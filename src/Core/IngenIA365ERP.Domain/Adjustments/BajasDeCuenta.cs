namespace IngenIA365ERP.Domain.Adjustments;

/// <summary>
/// Las cuentas que una nota de ajuste de cartera puede <b>bajar</b> sin dinero (2026-12-10, pedido del dueño): el parámetro <c>Ajustes.BajarCuentas</c>, general o
/// por línea. Vacío de fábrica: la nota no baja ninguna cuenta. Lo que no está en la lista se rechaza con <c>Lending.Adjustment.WithdrawNotAllowed</c>. (nuevo)
/// </summary>
[Flags]
public enum BajaDeCuenta
{
    Ninguna = 0,

    /// <summary>Las cuentas de aportes sociales.</summary>
    Aportes = 1,

    /// <summary>Las cuentas de ahorro (a la vista, permanente, contractual vencido, CDAT vencido).</summary>
    Ahorros = 2,

    Todas = Aportes | Ahorros,
}

/// <summary>El texto del parámetro <c>Ajustes.BajarCuentas</c>: los nombres de <see cref="BajaDeCuenta"/> separados por coma. (nuevo)</summary>
public static class BajasDeCuenta
{
    /// <summary>Los nombres admitidos, en el orden en que se muestran.</summary>
    public static IReadOnlyList<string> Nombres { get; } = [nameof(BajaDeCuenta.Aportes), nameof(BajaDeCuenta.Ahorros)];

    /// <summary>La forma del texto: vacío, o uno o más nombres admitidos separados por coma, sin espacios.</summary>
    public static string Patron { get; } = $"^$|^({string.Join("|", Nombres)})(,({string.Join("|", Nombres)}))*$";

    /// <summary>Lee el texto; vacío o con un nombre desconocido, <see cref="BajaDeCuenta.Ninguna"/> (lo seguro: no se baja nada).</summary>
    public static BajaDeCuenta Leer(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return BajaDeCuenta.Ninguna;
        var resultado = BajaDeCuenta.Ninguna;
        foreach (var parte in texto.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var nombre = Nombres.FirstOrDefault(n => string.Equals(n, parte, StringComparison.OrdinalIgnoreCase));
            if (nombre is null) return BajaDeCuenta.Ninguna;
            resultado |= Enum.Parse<BajaDeCuenta>(nombre);
        }
        return resultado;
    }

    /// <summary>Lo permitido como texto del parámetro, en el orden de <see cref="Nombres"/>.</summary>
    public static string Escribir(BajaDeCuenta permitidas) =>
        string.Join(",", Nombres.Where(n => permitidas.HasFlag(Enum.Parse<BajaDeCuenta>(n))));

    /// <summary>El nombre que ve la persona.</summary>
    public static string Texto(BajaDeCuenta baja) => baja switch
    {
        BajaDeCuenta.Aportes => "Aportes",
        BajaDeCuenta.Ahorros => "Ahorros",
        _ => baja.ToString(),
    };
}
