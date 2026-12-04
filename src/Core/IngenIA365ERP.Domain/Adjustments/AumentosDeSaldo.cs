namespace IngenIA365ERP.Domain.Adjustments;

/// <summary>
/// Lo que una nota de ajuste de cartera puede <b>subir</b> (feature 035, FR-009, D2; pedido del dueño). Cada cooperativa —o cada línea— lo elige con el
/// parámetro <c>Ajustes.AumentarSaldos</c>; vacío de fábrica: la nota sólo baja o abona. Lo que no está en la lista se rechaza con
/// <c>Lending.Adjustment.IncreaseNotAllowed</c>. (nuevo)
/// </summary>
[Flags]
public enum AumentoDeSaldo
{
    Ninguno = 0,

    /// <summary>El capital de un crédito (entrega B).</summary>
    Capital = 1,

    /// <summary>El interés corriente de un crédito (entrega B).</summary>
    Interes = 2,

    /// <summary>La mora de un crédito (entrega B).</summary>
    Mora = 4,

    /// <summary>El seguro de un crédito (entrega B).</summary>
    Seguro = 8,

    /// <summary>Otros cargos de un crédito (entrega B).</summary>
    Otros = 16,

    /// <summary>Consignar sin dinero en una cuenta de aportes.</summary>
    Aportes = 32,

    /// <summary>Consignar sin dinero en una cuenta de ahorro.</summary>
    Ahorros = 64,

    /// <summary>Crear un saldo a favor de la persona en Recaudo.</summary>
    SaldoAFavor = 128,

    /// <summary>Crear un anticipo de concepto.</summary>
    Anticipos = 256,

    Todos = Capital | Interes | Mora | Seguro | Otros | Aportes | Ahorros | SaldoAFavor | Anticipos,
}

/// <summary>El texto del parámetro <c>Ajustes.AumentarSaldos</c>: los nombres de <see cref="AumentoDeSaldo"/> separados por coma. Molde de los grupos editables. (nuevo)</summary>
public static class AumentosDeSaldo
{
    /// <summary>Los nombres admitidos, en el orden en que se muestran.</summary>
    public static IReadOnlyList<string> Nombres { get; } =
    [
        nameof(AumentoDeSaldo.Capital), nameof(AumentoDeSaldo.Interes), nameof(AumentoDeSaldo.Mora), nameof(AumentoDeSaldo.Seguro),
        nameof(AumentoDeSaldo.Otros), nameof(AumentoDeSaldo.Aportes), nameof(AumentoDeSaldo.Ahorros), nameof(AumentoDeSaldo.SaldoAFavor),
        nameof(AumentoDeSaldo.Anticipos),
    ];

    /// <summary>La forma del texto: vacío, o uno o más nombres admitidos separados por coma, sin espacios.</summary>
    public static string Patron { get; } = $"^$|^({string.Join("|", Nombres)})(,({string.Join("|", Nombres)}))*$";

    /// <summary>Lee el texto; vacío o con un nombre desconocido, <see cref="AumentoDeSaldo.Ninguno"/> (lo seguro: no se sube nada).</summary>
    public static AumentoDeSaldo Leer(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return AumentoDeSaldo.Ninguno;
        var resultado = AumentoDeSaldo.Ninguno;
        foreach (var parte in texto.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var nombre = Nombres.FirstOrDefault(n => string.Equals(n, parte, StringComparison.OrdinalIgnoreCase));
            if (nombre is null) return AumentoDeSaldo.Ninguno;
            resultado |= Enum.Parse<AumentoDeSaldo>(nombre);
        }
        return resultado;
    }

    /// <summary>Lo permitido como texto del parámetro, en el orden de <see cref="Nombres"/>.</summary>
    public static string Escribir(AumentoDeSaldo permitidos) =>
        string.Join(",", Nombres.Where(n => permitidos.HasFlag(Enum.Parse<AumentoDeSaldo>(n))));

    /// <summary>El nombre que ve la persona.</summary>
    public static string Texto(AumentoDeSaldo aumento) => aumento switch
    {
        AumentoDeSaldo.Capital => "Capital de un crédito",
        AumentoDeSaldo.Interes => "Interés corriente",
        AumentoDeSaldo.Mora => "Interés de mora",
        AumentoDeSaldo.Seguro => "Seguro",
        AumentoDeSaldo.Otros => "Otros cargos",
        AumentoDeSaldo.Aportes => "Aportes (consignar sin dinero)",
        AumentoDeSaldo.Ahorros => "Ahorros (consignar sin dinero)",
        AumentoDeSaldo.SaldoAFavor => "Saldo a favor (crear)",
        AumentoDeSaldo.Anticipos => "Anticipos de concepto (crear)",
        _ => aumento.ToString(),
    };
}
