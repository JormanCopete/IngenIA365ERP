using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Identity.Seed;

/// <summary>
/// Feature 008 — permisos de los maestros de Core (personas y asociados) para
/// <c>SEC_Permissions</c>, hermano de <see cref="DomainPermissionCatalogSeeder"/> y
/// <see cref="PayrollPermissionCatalogSeeder"/>: misma convención <c>Resource.Action</c>,
/// misma idempotencia (sólo inserta los que faltan).
///
/// <para>
/// Hasta el 2026-09-13 <c>/api/core/people</c> y <c>/api/core/associates</c> sólo exigían
/// sesión: los códigos <c>Core.People.*</c> existían únicamente en <c>IdentitySeedData</c>,
/// que nadie ejecuta, y con la acción <c>Read</c>, que no casa con el patrón <c>*.View</c> de
/// los roles built-in. La acción aquí es <c>View</c> a propósito: así Auditor, Operator y
/// ReadOnly reciben la lectura por su glob sin tocar sus patrones.
/// </para>
///
/// <para>
/// «Restaurar persona» no tiene código propio: usa <c>Core.People.Delete</c>, la misma
/// potestad que eliminar.
/// </para>
/// </summary>
public static class CorePermissionCatalogSeeder
{
    internal static readonly (string Resource, string Action, string Description)[] Catalog =
    [
        ("Core.People",     "View",   "Ver y buscar personas (maestro centralizado)"),
        ("Core.People",     "Create", "Crear personas, también desde Empleados y Asociados en un solo paso"),
        ("Core.People",     "Update", "Editar los datos personales de una persona"),
        ("Core.People",     "Delete", "Eliminar una persona (lógico) y restaurar una eliminada"),

        ("Core.Associates", "View",   "Ver asociados y su afiliación"),
        ("Core.Associates", "Create", "Registrar asociados (con persona existente o nueva)"),
        ("Core.Associates", "Update", "Editar la afiliación de un asociado"),
        // 2026-12-09 (pedido del dueño): el reingreso de un retirado, sólo del administrador (el operador no lo trae).
        ("Core.Associates", "Rejoin", "Reingresar un asociado retirado"),

        // Grupos del asociado: clasificación libre (zona, empresa, gremio, agencia…), sin efecto contable.
        ("Core.AssociateGroups", "View",   "Ver los grupos del asociado"),
        ("Core.AssociateGroups", "Manage", "Crear, editar, inactivar y reactivar grupos del asociado"),

        // Feature 010 (N4, D-42): los formatos de archivo bancario son de Core, ligados al banco, y los
        // comparten nómina, tesorería y contabilidad; verlos lo tiene todo rol (*.View), administrarlos
        // el administrador de la cooperativa.
        ("Core.BankFileFormats", "View",   "Ver los formatos de archivo plano de cada banco"),
        ("Core.BankFileFormats", "Manage", "Crear, versionar y desactivar formatos de archivo plano de los bancos"),

        // Feature 012 (T125, decisiones-transversales §2.10): el catálogo tributario y los medios de pago son de
        // Core porque los comparten inventario, compras, ventas y contabilidad.
        ("Core.Taxes",           "View",   "Ver el catálogo tributario: conceptos de retención, impuestos y tarifas con vigencia"),
        ("Core.Taxes",           "Manage", "Administrar e importar el catálogo tributario; registrar parámetros tributarios"),
        ("Core.PaymentMeans",    "View",   "Ver los medios de pago"),
        ("Core.PaymentMeans",    "Manage", "Administrar los medios de pago"),

        // Feature 020 (R19): los conectores externos que el maestro habilitó para la cooperativa. Verlos no muestra credenciales;
        // configurarlos (poner credenciales y probar la conexión) es del administrador.
        ("Core.Connectors",      "View",      "Ver los conectores externos habilitados para la cooperativa"),
        ("Core.Connectors",      "Configure", "Poner o reemplazar las credenciales de un conector externo y probar la conexión"),

        // 2026-11-23: hasta ese día las escrituras de estos catálogos sólo pedían sesión y cualquier usuario podía crear,
        // editar o borrar bancos, ciudades, empresas… La lectura sigue abierta a toda sesión porque los demás módulos los
        // usan como listas; escribir es del administrador (CompanyAdmin, por «*») o de quien se lo asigne.
        ("Core.Catalogs",        "Manage",    "Crear, editar y eliminar catálogos generales: países, ciudades, bancos, empresas, centros de costo, cargos, profesiones, entidades, comités, convenios y similares"),
        ("Core.Branches",        "Manage",    "Crear, editar y eliminar agencias y su vínculo con la oficina, que decide el alcance de sucursal en contabilidad"),
    ];

    public static async Task SeedAsync(IApplicationDbContext db, ILogger logger)
    {
        var existing = await db.Permissions
            .IgnoreQueryFilters()
            .Where(p => p.Resource.StartsWith("Core."))
            .Select(p => new { p.Resource, p.Action })
            .ToListAsync();

        var existingKeys = existing
            .Select(p => $"{p.Resource}.{p.Action}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var toInsert = Catalog
            .Where(p => !existingKeys.Contains($"{p.Resource}.{p.Action}"))
            .Select(p => new Permission
            {
                Resource = p.Resource,
                Action = p.Action,
                Description = p.Description,
                CreatedBy = "Seed",
                UpdatedBy = "Seed"
            })
            .ToList();

        if (toInsert.Count == 0)
        {
            logger.LogDebug("Permisos de Core ya presentes ({Count}).", Catalog.Length);
            return;
        }

        db.Permissions.AddRange(toInsert);
        await db.SaveChangesAsync(default);
        logger.LogInformation("Permisos de Core sembrados: {Inserted} nuevos de {Total}.", toInsert.Count, Catalog.Length);
    }
}
