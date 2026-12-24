using Carter;
using IngenIA365ERP.API.Endpoints.Common;
using IngenIA365ERP.API.Endpoints.Reports;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Reports;
using IngenIA365ERP.Application.Accounting.Budgets.FollowUp;
using IngenIA365ERP.Application.Accounting.Budgets.Reports;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Parameters.AddParameterVersion;
using IngenIA365ERP.Application.Common.Parameters.GetParameterHistory;
using IngenIA365ERP.Application.Common.Parameters.ListParameters;
using IngenIA365ERP.Domain.Accounting.Budgeting;
using IngenIA365ERP.Domain.Enums.Parameters;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace IngenIA365ERP.API.Endpoints.Accounting;

/// <summary>
/// Seguimiento del presupuesto (feature 042, P3 y P4), bajo <c>/api/accounting/budgets</c>: los ocho informes (<c>/reports/{vista}</c>), las vistas
/// guardadas, las explicaciones, los responsables, el envío a aprobación y la configuración. Los informes se sirven también bajo
/// <c>/api/reports/accounting/budget/{vista}</c> con el permiso de los informes contables; es la misma consulta.
/// </summary>
public class BudgetFollowUpEndpoints : ICarterModule
{
    private const string Ver = "Accounting.Budget.View", Elaborar = "Accounting.Budget.Manage", Aprobar = "Accounting.Budget.Approve", Configurar = ParametrosDePresupuesto.Permiso;
    private const string Ruta = "/api/accounting/budgets";

    /// <summary>Lo propio de los informes del presupuesto (<see cref="OpcionesDelInforme"/>).</summary>
    public sealed class OpcionesQuery
    {
        public string? Version { get; set; }
        public string? Against { get; set; }
        public string? Show { get; set; }
        public bool? IncludeOpening { get; set; }
        public string? Measure { get; set; }
        public string? By { get; set; }
        public string? ClosingMethod { get; set; }
        public int? Years { get; set; }
        public decimal? MinPercent { get; set; }
        public decimal? MinAmount { get; set; }

        public OpcionesDelInforme ToOpciones() => new()
        {
            Version = Version, Against = Against, Show = Show, IncludeOpening = IncludeOpening ?? false, Measure = Measure, By = By,
            ClosingMethod = ClosingMethod, Years = Years, MinPercent = MinPercent, MinAmount = MinAmount,
        };
    }

    public sealed record EnviarRequest(string? Revision);
    public sealed record DevolverRequest(string? Reason);
    public sealed record ResponsableRequest(string? UserEmail, string? AccountPrefix, Guid? BranchPublicId, Guid? CostCenterPublicId);
    public sealed record ExplicacionRequest(int Year, int Month, Guid AccountPublicId, Guid? BranchPublicId, Guid? CostCenterPublicId, string? Text);
    public sealed record VistaRequest(string? ReportKey, string? Name, string? Settings, bool Share);
    public sealed record VigenciaRequest(string? Value, DateOnly ValidFrom, string? Reason);

    private static async Task<IResult> InformeAsync(string vista, AccountingReportsEndpoints.FiltrosQuery q, OpcionesQuery o, ISender sender, IDateTimeService clock, CancellationToken ct) =>
        VistasDePresupuesto.Buscar(vista) is not { } v
            ? Results.NotFound()
            : await EntregaDeInformes.EntregarAsync(await sender.Send(BudgetReportQuery.Presentado(v, o.ToOpciones(), q.ToFiltros(), clock.HoyLocal), ct), q.Format, $"presupuesto-{v.Clave}");

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(Ruta).WithTags("AccountingBudgets").RequireAuthorization();

        grupo.MapGet("/reports", async (ISender sender, CancellationToken ct) => await sender.Send(new ListBudgetReportsQuery(), ct))
            .WithName("Accounting_BudgetReports_List").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);
        grupo.MapGet("/reports/{vista}", async (string vista, [AsParameters] AccountingReportsEndpoints.FiltrosQuery q, [AsParameters] OpcionesQuery o, ISender sender, IDateTimeService clock, CancellationToken ct) =>
                await InformeAsync(vista, q, o, sender, clock, ct))
            .WithName("Accounting_BudgetReports_Get").RequirePermission(Ver).RequirePermissionWhenExporting("Accounting.Reports.Export");
        app.MapGet("/api/reports/accounting/budget/{vista}", async (string vista, [AsParameters] AccountingReportsEndpoints.FiltrosQuery q, [AsParameters] OpcionesQuery o, ISender sender, IDateTimeService clock, CancellationToken ct) =>
                await InformeAsync(vista, q, o, sender, clock, ct))
            .WithName("Reportes_Contabilidad_Presupuesto").WithTags("Accounting Reports").RequireAuthorization()
            .RequirePermission("Accounting.Reports.View").RequirePermissionWhenExporting("Accounting.Reports.Export");

        // Las vistas guardadas: cada quien las suyas; compartir con la empresa exige configurar.
        grupo.MapGet("/views", async ([FromQuery] string report, ISender sender, CancellationToken ct) => await sender.Send(new ListReportViewsQuery(report), ct))
            .WithName("Accounting_BudgetViews_List").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);
        grupo.MapPost("/views", async (VistaRequest b, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new SaveReportViewCommand(b.ReportKey ?? string.Empty, b.Name, b.Settings, b.Share, b.Share && await PermissionAuthorizationFilter.TieneAsync(http, Configurar)), ct))
            .WithName("Accounting_BudgetViews_Save").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);
        grupo.MapDelete("/views/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new DeleteReportViewCommand(id), ct))
            .WithName("Accounting_BudgetViews_Delete").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);

        grupo.MapGet("/notes", async ([FromQuery] int year, [FromQuery] Guid account, ISender sender, CancellationToken ct) => await sender.Send(new ListBudgetNotesQuery(year, account), ct))
            .WithName("Accounting_BudgetNotes_List").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);
        grupo.MapPost("/notes", async (ExplicacionRequest b, ISender sender, CancellationToken ct) =>
                await sender.Send(new AddBudgetNoteCommand(b.Year, b.Month, b.AccountPublicId, b.BranchPublicId, b.CostCenterPublicId, b.Text), ct))
            .WithName("Accounting_BudgetNotes_Add").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Elaborar);
        grupo.MapDelete("/notes/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new DeleteBudgetNoteCommand(id), ct))
            .WithName("Accounting_BudgetNotes_Delete").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Elaborar);

        grupo.MapPost("/{year:int}/submit", async (int year, EnviarRequest b, ISender sender, CancellationToken ct) => await sender.Send(new SubmitBudgetCommand(year, b.Revision), ct))
            .WithName("Accounting_Budgets_Submit").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Elaborar);
        grupo.MapPost("/{year:int}/return", async (int year, DevolverRequest b, ISender sender, CancellationToken ct) => await sender.Send(new ReturnBudgetCommand(year, b.Reason), ct))
            .WithName("Accounting_Budgets_Return").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Aprobar);

        grupo.MapGet("/owners", async (ISender sender, CancellationToken ct) => await sender.Send(new ListBudgetOwnersQuery(), ct))
            .WithName("Accounting_BudgetOwners_List").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Configurar);
        grupo.MapPost("/owners", async (ResponsableRequest b, ISender sender, CancellationToken ct) =>
                await sender.Send(new AddBudgetOwnerCommand(b.UserEmail ?? string.Empty, b.AccountPrefix, b.BranchPublicId, b.CostCenterPublicId), ct))
            .WithName("Accounting_BudgetOwners_Add").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Configurar);
        grupo.MapDelete("/owners/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new DeleteBudgetOwnerCommand(id), ct))
            .WithName("Accounting_BudgetOwners_Delete").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Configurar);

        grupo.MapGet("/settings", async (ISender sender, CancellationToken ct) => await sender.Send(new GetBudgetSettingsQuery(), ct))
            .WithName("Accounting_Budgets_Settings").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);
        grupo.MapGet("/parameters", async ([FromQuery] DateOnly? date, ISender sender, CancellationToken ct) => await sender.Send(new ListParametersQuery(ParametrosDePresupuesto.Modulo, null, date), ct))
            .WithName("Accounting_Budgets_Parameters_List").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Configurar);
        grupo.MapGet("/parameters/{key}/history", async (string key, ISender sender, CancellationToken ct) => await sender.Send(new GetParameterHistoryQuery(ParametrosDePresupuesto.Modulo, key), ct))
            .WithName("Accounting_Budgets_Parameters_History").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Configurar);
        grupo.MapPost("/parameters/{key}/versions", async (string key, VigenciaRequest b, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var r = await sender.Send(new AddParameterVersionCommand(ParametrosDePresupuesto.Modulo, key, ParameterScopeKind.None, null, null, b.Value ?? string.Empty, b.ValidFrom, b.Reason ?? string.Empty, null)
                    { OperationKey = http.ClaveDeOperacion() }, ct);
                return r.IsSuccess ? (object)Results.Created($"{Ruta}/parameters/{Uri.EscapeDataString(key)}/history", r.Value) : r;
            })
            .WithName("Accounting_Budgets_Parameters_AddVersion").AddEndpointFilter<ErrorEnvelopeFilter>().ConClaveDeOperacion().RequirePermission(Configurar);
    }
}
