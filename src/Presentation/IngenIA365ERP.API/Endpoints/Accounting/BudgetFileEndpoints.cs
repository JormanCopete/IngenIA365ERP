using System.Globalization;
using Carter;
using IngenIA365ERP.API.Endpoints.Common;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Reports;
using IngenIA365ERP.Application.Accounting.Budgets;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;

namespace IngenIA365ERP.API.Endpoints.Accounting;

/// <summary>
/// Cargar el presupuesto desde un archivo (feature 042): la guía, la plantilla —vacía, con las cuentas (<c>withData=true&amp;contents=accounts</c>) o con
/// el presupuesto del año (<c>withData=true&amp;year=</c>)— y <c>POST /import?mode=review|apply</c>, bajo <c>/api/accounting/budgets/plano</c>. El año, el
/// modo y la revisión van como campos del formulario (<c>year</c>, <c>replaceAll</c>, <c>revision</c>).
/// </summary>
public class BudgetFileEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(PlantillaDePresupuesto.RutaBase)
            .WithTags("AccountingBudgets")
            .RequireAuthorization()
            .RequirePermission(PlantillaDePresupuesto.PermisoDeVer);

        grupo.MapGet("/guide", () => PlantillaDePresupuesto.Guia)
            .WithName("Accounting_Budgets_File_Guide")
            .RequirePermission(PlantillaDePresupuesto.PermisoDeCargar);

        grupo.MapGet("/guide.pdf", (IDateTimeService reloj) => Results.File(
                GuiaDePlantillaReport.Generate(PlantillaDePresupuesto.Guia, reloj.AhoraLocal), "application/pdf",
                $"{GuiaDePlantillaReport.NombreDelArchivo(PlantillaDePresupuesto.Guia)}.pdf"))
            .WithName("Accounting_Budgets_File_GuidePdf")
            .RequirePermission(PlantillaDePresupuesto.PermisoDeCargar);

        grupo.MapPlantillaPorRuta(
            _ => Result.Success(PlantillaDePresupuesto.Definicion), _ => "plantilla-presupuesto",
            PlantillaDePresupuesto.PermisoDeCargar, PlantillaDePresupuesto.PermisoDeCargar, "Accounting_Budgets_File",
            RutasDePlantilla.PermisoDeDatosPersonales, "Accounting.Budget.TemplateExported",
            importar: (_, modo, archivo, motivo, clave) => new ImportBudgetCommand(modo, archivo, 0, false, null, motivo ?? string.Empty) { OperationKey = clave },
            datos: http => new DatosDeLaPlantillaDePresupuestoQuery(
                int.TryParse(http.Request.Query["year"], NumberStyles.None, CultureInfo.InvariantCulture, out var anio) ? anio : DateTime.UtcNow.Year,
                string.Equals(http.Request.Query["contents"], "accounts", StringComparison.OrdinalIgnoreCase)),
            camposDelFormulario: (comando, formulario) => (ImportBudgetCommand)comando with
            {
                Year = int.TryParse(formulario["year"], NumberStyles.None, CultureInfo.InvariantCulture, out var anio) ? anio : 0,
                ReplaceAll = string.Equals(formulario["replaceAll"], "true", StringComparison.OrdinalIgnoreCase),
                Revision = formulario["revision"].ToString() is { Length: > 0 } revision ? revision : null,
            });
    }
}
