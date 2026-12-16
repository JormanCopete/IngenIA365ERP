using IngenIA365ERP.Application.Common.Interfaces;

namespace IngenIA365ERP.Application.Integration.Inbound;

/// <summary>
/// El rango de fechas de la consulta de transacciones, en UTC y con el final <b>excluido</b>. Un valor con zona es ese instante; uno sin zona es
/// hora de Colombia, y una fecha sola en <c>hasta</c> incluye todo ese día. Hasta el 2026-12-16 la fecha sola se leía como las 00:00 UTC: consultar
/// un día devolvía la lista vacía, y lo recibido después de las 7 p. m. caía en el día siguiente.
/// </summary>
public static class RangoDeConsulta
{
    public static DateTime? Desde(DateTime? valor) => valor is { } d ? EnUtc(d) : null;

    public static DateTime? HastaExcluido(DateTime? valor) => valor switch
    {
        null => null,
        { Kind: DateTimeKind.Unspecified, TimeOfDay.Ticks: 0 } dia => EnUtc(dia.AddDays(1)),
        { } h => EnUtc(h),
    };

    private static DateTime EnUtc(DateTime valor) => valor.Kind switch
    {
        DateTimeKind.Utc => valor,
        DateTimeKind.Local => valor.ToUniversalTime(),
        _ => new DateTimeOffset(valor, IDateTimeService.DesfaseColombia).UtcDateTime,
    };
}
