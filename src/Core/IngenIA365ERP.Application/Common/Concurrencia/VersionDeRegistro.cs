using IngenIA365ERP.Domain.Common;

namespace IngenIA365ERP.Application.Common.Concurrencia;

/// <summary>
/// El sello con el que una pantalla dice qué versión de una fila leyó (feature 029, FR-010): la última modificación, o la creación si
/// nunca se modificó, en ticks. Si al guardar ya no coincide, alguien más la cambió y se pide recargar en vez de pisar su cambio.
/// </summary>
public static class VersionDeRegistro
{
    public static string De(DateTime creada, DateTime? modificada) => (modificada ?? creada).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static string De(AuditableEntity fila) => De(fila.CreatedAt, fila.UpdatedAt);

    /// <summary>¿La versión leída sigue vigente? Sin versión leída (un cliente que no la manda) no se comprueba.</summary>
    public static bool SigueVigente(string? leida, DateTime creada, DateTime? modificada) =>
        string.IsNullOrWhiteSpace(leida) || string.Equals(leida.Trim(), De(creada, modificada), StringComparison.Ordinal);
}
