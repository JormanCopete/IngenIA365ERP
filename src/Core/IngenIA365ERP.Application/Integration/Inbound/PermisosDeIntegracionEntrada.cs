namespace IngenIA365ERP.Application.Integration.Inbound;

/// <summary>
/// Los permisos de las integraciones de entrada (feature 033, FR-062). Los siembra la API al arrancar
/// (<c>IntegrationInboundPermissionCatalogSeeder</c>); con el módulo <c>INT</c> apagado no llegan a la sesión. Son del administrador:
/// ningún rol incorporado los recibe salvo la lectura por <c>*.View</c>.
/// </summary>
public static class PermisosDeIntegracionEntrada
{
    /// <summary>Ver clientes (sin secretos) y transacciones recibidas con su línea de tiempo.</summary>
    public const string View = "Integration.Inbound.View";

    /// <summary>Crear, pausar y configurar clientes; generar y retirar secretos.</summary>
    public const string ManageClients = "Integration.Inbound.ManageClients";

    /// <summary>Corregir, reprocesar y reintentar transacciones; reenviar webhooks.</summary>
    public const string Reprocess = "Integration.Inbound.Reprocess";
}
