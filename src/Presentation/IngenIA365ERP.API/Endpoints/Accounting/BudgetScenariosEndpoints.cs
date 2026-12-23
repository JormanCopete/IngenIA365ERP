using Carter;
using IngenIA365ERP.API.Endpoints.Common;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Reports;
using IngenIA365ERP.Application.Accounting.Budgets;
using IngenIA365ERP.Application.Accounting.Budgets.Projection;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace IngenIA365ERP.API.Endpoints.Accounting;

/// <summary>
/// Proyección del presupuesto (feature 042, P2), bajo <c>/api/accounting/budgets</c>: escenarios (<c>/scenarios</c>), supuestos publicados
/// (<c>/assumptions</c>) y el histórico informativo (<c>/history</c>). Ver exige <c>Accounting.Budget.View</c>; armar, <c>Manage</c>; cargar, <c>Import</c>.
/// </summary>
public class BudgetScenariosEndpoints : ICarterModule
{
    private const string Ver = "Accounting.Budget.View", Elaborar = "Accounting.Budget.Manage", Cargar = "Accounting.Budget.Import";

    public sealed record CrearEscenarioRequest(int Year, string? Name, Guid? CopyFrom);
    public sealed record ConfigurarEscenarioRequest(string? Revision, ScenarioInput? Input);
    public sealed record CalcularEscenarioRequest(string? Revision, bool DiscardManual);
    public sealed record AjustarEscenarioRequest(string? Revision, IReadOnlyList<ScenarioAdjustment>? Changes);
    public sealed record ConvertirEscenarioRequest(string? Revision, string? BudgetRevision, bool ReplaceAll, string? Reason);

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/api/accounting/budgets").WithTags("AccountingBudgets").RequireAuthorization();

        grupo.MapGet("/assumptions", async ([FromQuery] int year, ISender sender, CancellationToken ct) => await sender.Send(new GetPublishedAssumptionsQuery(year), ct))
            .WithName("Accounting_Budgets_Assumptions").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);

        grupo.MapGet("/scenarios", async ([FromQuery] int year, ISender sender, CancellationToken ct) => await sender.Send(new ListBudgetScenariosQuery(year), ct))
            .WithName("Accounting_BudgetScenarios_List").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);
        grupo.MapPost("/scenarios", async (CrearEscenarioRequest b, ISender sender, CancellationToken ct) => await sender.Send(new CreateBudgetScenarioCommand(b.Year, b.Name ?? string.Empty, b.CopyFrom), ct))
            .WithName("Accounting_BudgetScenarios_Create").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Elaborar);
        grupo.MapGet("/scenarios/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new GetBudgetScenarioQuery(id), ct))
            .WithName("Accounting_BudgetScenarios_Get").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);
        grupo.MapPut("/scenarios/{id:guid}", async (Guid id, ConfigurarEscenarioRequest b, ISender sender, CancellationToken ct) => await sender.Send(new UpdateBudgetScenarioCommand(id, b.Revision, b.Input!), ct))
            .WithName("Accounting_BudgetScenarios_Update").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Elaborar);
        grupo.MapPost("/scenarios/{id:guid}/calculate", async (Guid id, CalcularEscenarioRequest b, ISender sender, CancellationToken ct) => await sender.Send(new CalculateBudgetScenarioCommand(id, b.Revision, b.DiscardManual), ct))
            .WithName("Accounting_BudgetScenarios_Calculate").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Elaborar);
        grupo.MapPatch("/scenarios/{id:guid}/lines", async (Guid id, AjustarEscenarioRequest b, ISender sender, CancellationToken ct) => await sender.Send(new AdjustBudgetScenarioCommand(id, b.Revision, b.Changes ?? []), ct))
            .WithName("Accounting_BudgetScenarios_Adjust").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Elaborar);
        grupo.MapPost("/scenarios/{id:guid}/convert", async (Guid id, ConvertirEscenarioRequest b, ISender sender, CancellationToken ct) => await sender.Send(new ConvertBudgetScenarioCommand(id, b.Revision, b.BudgetRevision, b.ReplaceAll, b.Reason), ct))
            .WithName("Accounting_BudgetScenarios_Convert").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Elaborar);
        grupo.MapPost("/scenarios/{id:guid}/save-rules", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new SaveBudgetRuleTemplateCommand(id), ct))
            .WithName("Accounting_BudgetScenarios_SaveRules").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Elaborar);
        grupo.MapDelete("/scenarios/{id:guid}", async (Guid id, [FromQuery] string? revision, ISender sender, CancellationToken ct) => await sender.Send(new DeleteBudgetScenarioCommand(id, revision), ct))
            .WithName("Accounting_BudgetScenarios_Delete").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Elaborar);

        grupo.MapGet("/history", async (ISender sender, CancellationToken ct) => await sender.Send(new ListBudgetHistoryQuery(), ct))
            .WithName("Accounting_BudgetHistory_List").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);
        grupo.MapDelete("/history/{year:int}", async (int year, ISender sender, CancellationToken ct) => await sender.Send(new DeleteBudgetHistoryCommand(year), ct))
            .WithName("Accounting_BudgetHistory_Delete").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Cargar);

        var plano = app.MapGroup(PlantillaDeHistoria.RutaBase).WithTags("AccountingBudgets").RequireAuthorization().RequirePermission(Ver);
        plano.MapGet("/guide", () => PlantillaDeHistoria.Guia).WithName("Accounting_BudgetHistory_File_Guide").RequirePermission(Cargar);
        plano.MapGet("/guide.pdf", (IDateTimeService reloj) => Results.File(GuiaDePlantillaReport.Generate(PlantillaDeHistoria.Guia, reloj.AhoraLocal), "application/pdf",
                $"{GuiaDePlantillaReport.NombreDelArchivo(PlantillaDeHistoria.Guia)}.pdf"))
            .WithName("Accounting_BudgetHistory_File_GuidePdf").RequirePermission(Cargar);
        plano.MapPlantillaPorRuta(_ => Result.Success(PlantillaDeHistoria.Definicion), _ => "plantilla-historico-presupuesto", Cargar, Cargar, "Accounting_BudgetHistory_File",
            RutasDePlantilla.PermisoDeDatosPersonales, "Accounting.BudgetHistory.TemplateExported",
            importar: (_, modo, archivo, motivo, clave) => new ImportBudgetHistoryCommand(modo, archivo, false, motivo ?? string.Empty) { OperationKey = clave },
            camposDelFormulario: (comando, formulario) => (ImportBudgetHistoryCommand)comando with
            {
                ConfirmReplace = string.Equals(formulario["confirmReplace"], "true", StringComparison.OrdinalIgnoreCase),
            });
    }
}
