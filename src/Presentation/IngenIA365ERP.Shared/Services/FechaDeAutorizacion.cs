using System.Globalization;

namespace IngenIA365ERP.Shared.Services;

/// <summary>
/// 2026-12-16: la fecha en que el titular autorizó el tratamiento de sus datos. Quien registra elige un <b>día</b> y el servidor guarda un
/// <b>instante</b>: el día se guardaba como medianoche UTC, que en Colombia es la noche anterior, y la lista lo mostraba un día atrás. El día
/// viaja como la medianoche de Colombia (UTC−5, sin horario de verano) y se lee en Colombia, sin depender de la zona del equipo.
/// Lo ya guardado como medianoche UTC se reconoce y conserva el día que se eligió.
/// </summary>
public static class FechaDeAutorizacion
{
    private static readonly TimeSpan Colombia = TimeSpan.FromHours(-5);

    /// <summary>El instante que se guarda para el día elegido: su medianoche en Colombia, en UTC.</summary>
    public static DateTime Instante(DateOnly dia) => new DateTimeOffset(dia.ToDateTime(TimeOnly.MinValue), Colombia).UtcDateTime;

    /// <summary>El día de la autorización en Colombia.</summary>
    public static DateOnly Dia(DateTime instante)
    {
        var utc = EnUtc(instante);
        return EsSoloUnDia(utc) ? DateOnly.FromDateTime(utc) : DiaDeCaja.En(new DateTimeOffset(utc));
    }

    /// <summary>El día y, si se registró con hora (una aceptación o una revocación en el momento), también la hora de Colombia.</summary>
    public static string ConHora(DateTime instante)
    {
        var local = new DateTimeOffset(EnUtc(instante)).ToOffset(Colombia);
        return EsSoloUnDia(EnUtc(instante)) || local.TimeOfDay == TimeSpan.Zero
            ? Dia(instante).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>Medianoche UTC exacta: así se guardaba el día elegido antes del 2026-12-16.</summary>
    private static bool EsSoloUnDia(DateTime utc) => utc.TimeOfDay == TimeSpan.Zero;

    private static DateTime EnUtc(DateTime instante) =>
        instante.Kind == DateTimeKind.Local ? instante.ToUniversalTime() : DateTime.SpecifyKind(instante, DateTimeKind.Utc);
}
