using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Identity.Seed;

/// <summary>
/// Los permisos del asistente integrado (feature 041, plan §4). Los siembra la API al arrancar en toda cooperativa; con el módulo <c>AST</c>
/// apagado no llegan a la sesión. CompanyAdmin los recibe por <c>*</c>; a los demás roles los asigna la cooperativa. Ninguno da acceso a un
/// dato: el asistente lee con los permisos de quien pregunta.
/// </summary>
public static class AssistantPermissionCatalogSeeder
{
    internal static readonly (string Resource, string Action, string Description)[] Catalog =
    [
        ("Assistant", "Use",      "Usar el asistente: preguntar cómo se hace algo y ver sus propias conversaciones"),
        ("Assistant", "ReadData", "Pedir al asistente que explique los informes y el estado de cuenta que el usuario ya puede ver"),
        ("Assistant", "Admin",    "Configurar el asistente de la cooperativa y ver su consumo y calificación (no las conversaciones)"),
    ];

    public static async Task SeedAsync(IApplicationDbContext db, ILogger logger)
    {
        var existentes = (await db.Permissions.IgnoreQueryFilters()
                .Where(p => p.Resource == "Assistant")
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
        logger.LogInformation("Permisos del asistente sembrados: {Nuevos} de {Total}.", nuevos.Count, Catalog.Length);
    }
}
