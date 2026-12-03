namespace IngenIA365ERP.Shared.Services.Cartera;

/// <summary>
/// 2026-12-03 (pedido del dueño): el período por omisión de los movimientos (F8) de una cuenta de aportes, ahorro o CDAT en el estado de cuenta: los
/// últimos 12 meses hasta el corte, o desde la apertura si la cuenta es más nueva. El extracto en pantalla del servidor cubre a lo sumo
/// <see cref="DiasMaximos"/> días; antes la pantalla pedía desde la apertura y una cuenta de más de un año daba error.
/// </summary>
public static class MovimientosDeCuentaPorOmision
{
    /// <summary>Los días que cubre a lo sumo el extracto en pantalla (los mismos del servidor).</summary>
    public const int DiasMaximos = 366;

    /// <summary>El primer día del período por omisión: el día siguiente al mismo día de un año antes, o la apertura si es posterior.</summary>
    public static DateOnly Desde(DateOnly? apertura, DateOnly hasta)
    {
        var haceUnAnio = hasta.AddYears(-1).AddDays(1);
        return apertura is { } a && a > haceUnAnio ? (a > hasta ? hasta : a) : haceUnAnio;
    }
}
