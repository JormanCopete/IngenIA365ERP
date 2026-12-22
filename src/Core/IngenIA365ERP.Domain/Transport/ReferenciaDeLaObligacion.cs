using IngenIA365ERP.Domain.Common;

namespace IngenIA365ERP.Domain.Transport;

/// <summary>
/// 2026-12-21 (feature 039, B1; pedido del dueño): el texto del parámetro <c>Transporte.ReferenciaDeLaObligacion</c> —las partes de la referencia
/// con que se reconoce una obligación de la facturación mensual, <b>en el orden en que se leen</b>, separadas por coma— y su composición. El
/// orden lo pone la cooperativa; ninguna parte se repite. Vacío: las obligaciones salen sin referencia. (nuevo)
/// </summary>
public static class ReferenciaDeLaObligacion
{
    public const string Placa = "Placa";

    /// <summary>El número interno del vehículo.</summary>
    public const string Lateral = "Lateral";

    /// <summary>El mes facturado: <c>DIC-2026</c>.</summary>
    public const string Periodo = "Periodo";

    /// <summary>El número de la factura; se conoce al confirmarla (<see cref="ReferenciaParaMostrar.NumeroDelDocumento"/>).</summary>
    public const string Factura = "Factura";

    public static IReadOnlyList<string> Partes { get; } = [Placa, Lateral, Periodo, Factura];

    public const string PorDefecto = $"{Placa},{Lateral},{Periodo}";

    /// <summary>Una muestra de cada parte, para el ejemplo de la pantalla.</summary>
    public static IReadOnlyDictionary<string, string> Muestras { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Placa] = "ABC123", [Lateral] = "045", [Periodo] = "DIC-2026", [Factura] = "FE-1234",
    };

    /// <summary>Vacío, o partes conocidas separadas por coma, sin espacios y sin repetir.</summary>
    public static string Patron { get; } =
        $@"^$|^(?!.*\b(\w+)\b.*\b\1\b)({string.Join("|", Partes)})(,({string.Join("|", Partes)}))*$";

    private static readonly string[] Meses = ["ENE", "FEB", "MAR", "ABR", "MAY", "JUN", "JUL", "AGO", "SEP", "OCT", "NOV", "DIC"];

    /// <summary>
    /// La referencia de un vehículo en un período según las partes elegidas; nula si no queda ninguna. Donde va la factura queda la marca del
    /// número del documento, que pone quien confirma la venta.
    /// </summary>
    public static string? Componer(string? partes, string? placa, string? lateral, PeriodoDeServicio periodo) =>
        ReferenciaParaMostrar.Componer((partes ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p switch
            {
                Placa => placa,
                Lateral => lateral,
                Periodo => $"{Meses[periodo.Mes - 1]}-{periodo.Anio:0000}",
                Factura => ReferenciaParaMostrar.NumeroDelDocumento,
                _ => null,
            }));
}
