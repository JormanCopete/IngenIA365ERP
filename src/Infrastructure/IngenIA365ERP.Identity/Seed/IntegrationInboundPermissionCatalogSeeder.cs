using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Identity.Seed;

/// <summary>
/// Los permisos de las integraciones de entrada (feature 033, FR-062). Los siembra la API al arrancar en toda cooperativa; con el módulo
/// <c>INT</c> apagado no llegan a la sesión. CompanyAdmin los recibe por <c>*</c>; ReadOnly y Auditor, la lectura por <c>*.View</c>; nadie
/// más administra clientes ni reprocesa.
/// </summary>
public static class IntegrationInboundPermissionCatalogSeeder
{
    internal static readonly (string Resource, string Action, string Description)[] Catalog =
    [
        ("Integration.Inbound", "View",          "Ver los clientes de integración (sin secretos) y las transacciones recibidas con su registro"),
        ("Integration.Inbound", "ManageClients", "Crear, pausar y configurar clientes de integración; generar y retirar sus secretos"),
        ("Integration.Inbound", "Reprocess",     "Corregir, reprocesar y reintentar transacciones recibidas; reenviar webhooks"),
    ];

    public static async Task SeedAsync(IApplicationDbContext db, ILogger logger)
    {
        var existentes = (await db.Permissions.IgnoreQueryFilters()
                .Where(p => p.Resource == "Integration.Inbound")
                .Select(p => new { p.Resource, p.Action })
                .ToListAsync())
            .Select(p => $"{p.Resource}.{p.Action}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var nuevos = Catalog
            .Where(p => !existentes.Contains($"{p.Resource}.{p.Action}"))
            .Select(p => new Permission
            {
                Resource = p.Resource, Action = p.Action, Description = p.Description, CreatedBy = "Seed", UpdatedBy = "Seed",
            })
            .ToList();
        if (nuevos.Count == 0) return;

        db.Permissions.AddRange(nuevos);
        await db.SaveChangesAsync(default);
        logger.LogInformation("Permisos de integraciones de entrada sembrados: {Nuevos} de {Total}.", nuevos.Count, Catalog.Length);
    }
}
