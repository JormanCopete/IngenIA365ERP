using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Identity.Seed;

/// <summary>
/// Feature 009 — permisos del módulo de contabilidad para <c>SEC_Permissions</c>, hermano de
/// <see cref="CorePermissionCatalogSeeder"/> y <see cref="PayrollPermissionCatalogSeeder"/>:
/// misma convención <c>Resource.Action</c>, misma idempotencia (sólo inserta los que faltan).
///
/// <para>
/// Hasta el 2026-09-14 ninguna de las veinte rutas de <c>/api/accounting</c> exigía permiso:
/// cualquier sesión creaba, contabilizaba o anulaba comprobantes. Los códigos <c>Accounting.*</c>
/// sólo existían como glob en <c>IdentitySeedData</c>, que nadie ejecuta. Las acciones de
/// lectura son <c>View</c> a propósito (patrón <c>*.View</c> de los roles integrados);
/// <c>Vouchers.Create</c> (registrar borradores) y <c>Vouchers.Post</c> (contabilizar) son
/// permisos distintos por decisión del dueño (spec 009, Clarifications), y la regla de cuatro
/// ojos por empresa se apoya en esa separación.
/// </para>
/// </summary>
public static class AccountingPermissionCatalogSeeder
{
    internal static readonly (string Resource, string Action, string Description)[] Catalog =
    [
        ("Accounting.Setup",          "View",         "Ver la configuración contable y los catálogos PUC"),
        ("Accounting.Setup",          "Manage",       "Iniciar la contabilidad, cambiar la configuración, importar y validar catálogos"),

        ("Accounting.Accounts",       "View",         "Ver el plan de cuentas y buscar cuentas (también desde otros módulos)"),
        ("Accounting.Accounts",       "Manage",       "Crear y editar auxiliares y sus reglas; inactivar y eliminar cuentas"),

        ("Accounting.VoucherTypes",   "View",         "Ver tipos de comprobante y tipos de documento cruce"),
        ("Accounting.VoucherTypes",   "Manage",       "Crear y editar tipos de comprobante y de documento cruce"),

        ("Accounting.Vouchers",       "View",         "Ver comprobantes y sus líneas"),
        ("Accounting.Vouchers",       "Create",       "Registrar y editar borradores de comprobantes manuales"),
        // Feature 038: además de Create; lo cargado queda en borrador.
        ("Accounting.Vouchers",       "Import",       "Cargar comprobantes desde un archivo (quedan en borrador)"),
        ("Accounting.Vouchers",       "Post",         "Contabilizar un borrador (recibe número; queda inmutable)"),
        ("Accounting.Vouchers",       "Void",         "Anular un comprobante contabilizado mediante reversión"),

        // Feature 039 (frente D): facturas de servicios y gastos de proveedores. Confirmar contabiliza (si la empresa causa al confirmar).
        ("Accounting.ServiceInvoices", "View",        "Ver las facturas de servicios"),
        ("Accounting.ServiceInvoices", "Create",      "Digitar y descartar borradores de facturas de servicios"),
        ("Accounting.ServiceInvoices", "Confirm",     "Confirmar facturas de servicios (causa la cuenta por pagar)"),
        ("Accounting.ServiceInvoices", "Void",        "Anular facturas de servicios confirmadas (con motivo)"),
        ("Accounting.ServiceInvoices", "Configure",   "Configurar las cuentas y reglas de las facturas de servicios"),

        ("Accounting.Periods",        "View",         "Ver ejercicios y períodos"),
        ("Accounting.Periods",        "Close",        "Cerrar un período mensual"),
        ("Accounting.Periods",        "Reopen",       "Reabrir un período mensual (con motivo)"),
        ("Accounting.Periods",        "CloseYear",    "Abrir, cerrar y reabrir el ejercicio"),

        ("Accounting.Opening",        "Manage",       "Cargar los saldos de apertura"),

        ("Accounting.Reports",        "View",         "Consultar libros, informes y estados financieros en pantalla"),
        ("Accounting.Reports",        "Export",       "Exportar informes a Excel, PDF y Word"),

        ("Accounting.Reconciliation", "View",         "Ver conciliaciones bancarias"),
        ("Accounting.Reconciliation", "Manage",       "Cargar extractos, conciliar, cerrar y reabrir conciliaciones"),

        ("Accounting.Budget",         "View",         "Ver el presupuesto y su ejecución"),
        ("Accounting.Budget",         "Manage",       "Digitar, copiar y proyectar el presupuesto"),
        // Feature 042: cargar y aprobar tienen permiso propio. Ver HeredadosDe: al nacer los reciben los roles que ya tenían Manage.
        ("Accounting.Budget",         "Import",       "Cargar el presupuesto desde un archivo"),
        ("Accounting.Budget",         "Approve",      "Aprobar o devolver el presupuesto"),
        ("Accounting.Budget",         "Configure",    "Configurar límites, responsables y vistas compartidas del presupuesto"),

        ("Accounting.Taxes",          "View",         "Ver cuentas de impuesto, tarifas, formularios e informes tributarios"),
        ("Accounting.Taxes",          "Manage",       "Parametrizar cuentas de impuesto, tarifas y formularios"),
        ("Accounting.Taxes",          "Certificates", "Generar, reexpedir y enviar certificados de retención"),

        ("Accounting.Exogenous",      "View",         "Ver formatos, conceptos y generaciones de información exógena"),
        ("Accounting.Exogenous",      "Manage",       "Parametrizar formatos y conceptos; generar la información"),
        ("Accounting.Exogenous",      "Export",       "Exportar la exógena en Excel y en el formato del prevalidador de la DIAN"),

        ("Accounting.Assets",         "View",         "Ver activos fijos, diferidos y sus cuotas"),
        ("Accounting.Assets",         "Manage",       "Registrar y editar activos y diferidos; dar de baja"),
        ("Accounting.Assets",         "Run",          "Ejecutar y reversar la depreciación y amortización del período"),

        // Feature 012 (T125, decisiones-transversales §2.10): el lado contable del inventario —la matriz de
        // contabilización y los lotes que pasan los mensajes al libro—; la consulta de lo contabilizado usa
        // Accounting.Vouchers.View.
        ("Accounting.InventoryRules",   "View",       "Ver la matriz de contabilización del inventario"),
        ("Accounting.InventoryRules",   "Manage",     "Parametrizar la matriz de contabilización del inventario"),
        ("Accounting.InventoryBatches", "View",       "Ver los lotes de contabilización del inventario"),
        ("Accounting.InventoryBatches", "Run",        "Ejecutar los lotes de contabilización del inventario"),

        // Feature 013, US7 (T0638; contracts/contabilidad.md §3.8, §15; api.md §23): el lado contable de Cartera —la matriz y el mapeo de
        // tipos de comprobante, los lotes que pasan los hechos al libro y los indicadores de la entidad—. Los siembra la API al arrancar,
        // nunca el DbMigrator (T60); la consulta de lo contabilizado usa Accounting.Vouchers.View.
        ("Accounting.LendingRules",          "View",   "Ver la matriz de contabilización de la cartera, su completitud y sus tipos de comprobante"),
        ("Accounting.LendingRules",          "Manage", "Parametrizar la matriz de contabilización de la cartera y sus tipos de comprobante"),
        ("Accounting.LendingBatches",        "View",   "Ver y previsualizar los lotes de contabilización de la cartera"),
        ("Accounting.LendingBatches",        "Run",    "Ordenar los lotes de contabilización de la cartera"),
        ("Accounting.RegulatoryIndicators",  "View",   "Ver el patrimonio técnico y la relación de solvencia registrados"),
        ("Accounting.RegulatoryIndicators",  "Manage", "Registrar el patrimonio técnico y la relación de solvencia con su soporte"),
    ];

    /// <summary>
    /// Permisos que se separaron de otro (feature 042, D-03): el día que nacen los recibe todo rol que tenía el de origen, para que nadie pierda
    /// lo que ya hacía. Sólo ese día: si después un administrador se lo quita a un rol, la siembra no se lo devuelve.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> HeredadosDe = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Accounting.Budget.Import"] = "Accounting.Budget.Manage",
        ["Accounting.Budget.Approve"] = "Accounting.Budget.Manage",
    };

    /// <summary>Los vínculos de los permisos recién nacidos con los roles que tenían el de origen; se guardan junto con el permiso.</summary>
    private static async Task HeredarAsync(IApplicationDbContext db, IReadOnlyList<Permission> nuevos)
    {
        foreach (var nuevo in nuevos)
        {
            if (!HeredadosDe.TryGetValue($"{nuevo.Resource}.{nuevo.Action}", out var origen)) continue;
            var corte = origen.LastIndexOf('.');
            var (recurso, accion) = (origen[..corte], origen[(corte + 1)..]);
            var roles = await db.RolePermissions.IgnoreQueryFilters()
                .Where(rp => !rp.IsDeleted && rp.Permission!.Resource == recurso && rp.Permission.Action == accion)
                .Select(rp => rp.RoleId).Distinct().ToListAsync();
            foreach (var rol in roles)
                db.RolePermissions.Add(new RolePermission { RoleId = rol, Permission = nuevo, CreatedBy = "Seed", UpdatedBy = "Seed" });
        }
    }

    public static async Task SeedAsync(IApplicationDbContext db, ILogger logger)
    {
        var existing = await db.Permissions
            .IgnoreQueryFilters()
            .Where(p => p.Resource.StartsWith("Accounting."))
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
            logger.LogDebug("Permisos de contabilidad ya presentes ({Count}).", Catalog.Length);
            return;
        }

        db.Permissions.AddRange(toInsert);
        await HeredarAsync(db, toInsert);
        await db.SaveChangesAsync(default);
        logger.LogInformation("Permisos de contabilidad sembrados: {Inserted} nuevos de {Total}.", toInsert.Count, Catalog.Length);
    }
}
