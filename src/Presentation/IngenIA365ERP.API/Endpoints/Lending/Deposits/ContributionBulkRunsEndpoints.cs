using Carter;
using IngenIA365ERP.API.Endpoints.Common;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Reports;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Deposits.BulkAccounts;
using IngenIA365ERP.Domain.Enums.Lending;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Lending.Deposits;

/// <summary>
/// Las corridas masivas de aportes (2026-12-01, pedido del dueño), una ruta y un permiso por clase:
/// <list type="bullet">
/// <item><c>/api/lending/contribution-installment-runs</c>: actualizar en masa la cuota y el canal de las cuentas de aportes, desde un mes (el futuro queda
/// programado), con vista previa, motivo y deshacer (<c>Lending.Accounts.BulkInstallments</c>).</item>
/// <item><c>/api/lending/contribution-opening-runs</c>: abrir en masa cuentas de aportes, por tandas que avanza la pantalla
/// (<c>Lending.Accounts.BulkOpen</c>).</item>
/// </list>
/// Ver las corridas y sus cuentas exige además <c>Lending.Accounts.Read</c> (traen titulares); exportarlas, los permisos de exportar informes de Cartera
/// con datos personales. Toda escritura lleva <c>Idempotency-Key</c>. Cada ruta sólo reenvía al <see cref="ISender"/>. (nuevo)
/// </summary>
public class ContributionBulkRunsEndpoints : ICarterModule
{
    public const string Leer = "Lending.Accounts.Read";
    public const string Actualizar = "Lending.Accounts.BulkInstallments";
    public const string Abrir = "Lending.Accounts.BulkOpen";

    public sealed record ConfirmarRequest(string ExpectedPreviewSha256, string Reason);

    public sealed record MotivoRequest(string? Reason);

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        Rutas(app, ContributionBulkRunKind.InstallmentUpdate, "/contribution-installment-runs", "Cartera Cuotas masivas de aportes", Actualizar,
            "ContributionInstallmentRuns");
        Rutas(app, ContributionBulkRunKind.AccountOpening, "/contribution-opening-runs", "Cartera Apertura masiva de aportes", Abrir,
            "ContributionOpeningRuns");

        // El plano de cada clase (GET /plano/template.xlsx y POST /plano/import?mode=review|apply), en su grupo base.
        LendingGroup.Grupo(app, "/contribution-installment-runs/plano", "Cartera Cuotas masivas de aportes").MapPlantilla(
            () => PlantillasDeCorridasDeAportes.Cuotas, "plantilla-cartera-cuotas-de-aportes", Actualizar, Actualizar, "Lending_ContributionInstallmentRuns_File",
            "Lending.Reports.ExportPersonalData", IngenIA365ERP.Application.Common.Audit.AuditEventTypes.LendingReportExported,
            importar: (modo, archivo, motivo, clave) => new ImportContributionInstallmentLinesCommand(modo, archivo, motivo ?? string.Empty) { OperationKey = clave });
        LendingGroup.Grupo(app, "/contribution-opening-runs/plano", "Cartera Apertura masiva de aportes").MapPlantilla(
            () => PlantillasDeCorridasDeAportes.Aperturas, "plantilla-cartera-apertura-de-aportes", Abrir, Abrir, "Lending_ContributionOpeningRuns_File",
            "Lending.Reports.ExportPersonalData", IngenIA365ERP.Application.Common.Audit.AuditEventTypes.LendingReportExported,
            importar: (modo, archivo, motivo, clave) => new ImportContributionOpeningLinesCommand(modo, archivo, motivo ?? string.Empty) { OperationKey = clave });

        // Lo que la versión nueva de una línea de aportes avisa: cuántas cuentas tienen cuota propia (no siguen la línea). Sin titulares.
        LendingGroup.Grupo(app, "/contribution-installment-runs", "Cartera Cuotas masivas de aportes")
            .MapGet("/own-installments", async (Guid line, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetOwnInstallmentSummaryQuery(line), ct))
            .WithName("Lending_ContributionInstallmentRuns_OwnInstallments")
            .RequirePermission("Lending.ContributionLines.View");

        // La apertura avanza por tandas.
        LendingGroup.Grupo(app, "/contribution-opening-runs", "Cartera Apertura masiva de aportes")
            .MapPost("/{id:guid}/next", async (Guid id, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new AdvanceContributionOpeningRunCommand(id) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_ContributionOpeningRuns_Next")
            .ConClaveDeOperacion()
            .RequirePermission(Abrir);

        // La actualización se deshace.
        LendingGroup.Grupo(app, "/contribution-installment-runs", "Cartera Cuotas masivas de aportes")
            .MapPost("/{id:guid}/undo", async (Guid id, MotivoRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new UndoContributionBulkRunCommand(id, body.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_ContributionInstallmentRuns_Undo")
            .ConClaveDeOperacion()
            .RequirePermission(Actualizar);
    }

    /// <summary>Las cuentas de la corrida en Excel o PDF; cada exportación queda en la auditoría como las demás de Cartera.</summary>
    private static async Task<IResult> ExportarAsync(ContributionBulkRunKind clase, Guid id, string? format, HttpContext http, ISender sender,
        LendingAuditEmitter auditoria, CancellationToken ct)
    {
        var formato = string.IsNullOrWhiteSpace(format) ? "xlsx" : format;
        var resultado = await sender.Send(new ExportContributionBulkLinesQuery(clase, id), ct);
        if (resultado.IsSuccess && EntregaDeInformes.EsExportacion(formato) && EntregaDeInformes.EsFormatoValido(formato))
            await auditoria.EmitirExportacionAsync(clase == ContributionBulkRunKind.AccountOpening ? "contribution-opening-run" : "contribution-installment-run",
                new { run = id }, EntregaDeInformes.Normalizar(formato), resultado.Value.Filas.Count, ct);
        return await EntregaDeInformes.EntregarAsync(resultado, formato,
            clase == ContributionBulkRunKind.AccountOpening ? "apertura-masiva-de-aportes" : "cuotas-masivas-de-aportes", http);
    }

    private static void Rutas(IEndpointRouteBuilder app, ContributionBulkRunKind clase, string ruta, string etiqueta, string permiso, string nombre)
    {
        var g = LendingGroup.Grupo(app, ruta, etiqueta);

        g.MapGet("/options", async (ISender sender, CancellationToken ct) => await sender.Send(new GetContributionBulkOptionsQuery(), ct))
            .WithName($"Lending_{nombre}_Options")
            .RequirePermission(permiso);

        g.MapGet("/", async (Guid? creditLinePublicId, ContributionBulkRunStatus? status, int? page, int? pageSize, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListContributionBulkRunsQuery(clase, creditLinePublicId, status, page ?? 1, pageSize ?? 50), ct))
            .WithName($"Lending_{nombre}_List")
            .RequirePermission(Leer)
            .RequirePermission(permiso);

        g.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new GetContributionBulkRunQuery(clase, id), ct))
            .WithName($"Lending_{nombre}_Get")
            .RequirePermission(Leer)
            .RequirePermission(permiso);

        g.MapGet("/{id:guid}/lines", async (Guid id, ContributionBulkLineStatus? status, int? page, int? pageSize, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListContributionBulkLinesQuery(clase, id, status, page ?? 1, pageSize ?? 100), ct))
            .WithName($"Lending_{nombre}_Lines")
            .RequirePermission(Leer)
            .RequirePermission(permiso);

        g.MapGet("/{id:guid}/lines/export", (Guid id, string? format, HttpContext http, ISender sender, LendingAuditEmitter auditoria, CancellationToken ct) =>
                ExportarAsync(clase, id, format, http, sender, auditoria, ct))
            .WithName($"Lending_{nombre}_Export")
            .RequirePermission(Leer)
            .RequirePermission(permiso)
            .RequirePermission("Lending.Reports.Export")
            .RequirePermission("Lending.Reports.ExportPersonalData");

        g.MapPost("/", async (ContributionBulkRunInput body, HttpContext http, ISender sender, CancellationToken ct) =>
                LendingGroup.Creado(await sender.Send(new CreateContributionBulkRunCommand(clase, body) { OperationKey = http.ClaveDeOperacion() }, ct),
                    r => $"{LendingGroup.Prefijo}{ruta}/{r.PublicId}"))
            .WithName($"Lending_{nombre}_Create")
            .ConClaveDeOperacion()
            .RequirePermission(permiso);

        g.MapPut("/{id:guid}", async (Guid id, ContributionBulkRunInput body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new UpdateContributionBulkRunCommand(clase, id, body) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName($"Lending_{nombre}_Update")
            .ConClaveDeOperacion()
            .RequirePermission(permiso);

        g.MapPost("/{id:guid}/preview", async (Guid id, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new UpdateContributionBulkRunCommand(clase, id, null) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName($"Lending_{nombre}_Preview")
            .ConClaveDeOperacion()
            .RequirePermission(permiso);

        g.MapPost("/{id:guid}/discard", async (Guid id, MotivoRequest? body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new DiscardContributionBulkRunCommand(clase, id, body?.Reason) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName($"Lending_{nombre}_Discard")
            .ConClaveDeOperacion()
            .RequirePermission(permiso);

        g.MapPost("/{id:guid}/confirm", async (Guid id, ConfirmarRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new ConfirmContributionBulkRunCommand(clase, id, body.ExpectedPreviewSha256, body.Reason) { OperationKey = http.ClaveDeOperacion() },
                    ct))
            .WithName($"Lending_{nombre}_Confirm")
            .ConClaveDeOperacion()
            .RequirePermission(permiso);
    }
}
