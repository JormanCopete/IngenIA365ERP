using Carter;
using IngenIA365ERP.API.Endpoints.Common;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Reports;
using IngenIA365ERP.Application.AjustesDeCartera;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Enums.Adjustments;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Lending;

/// <summary>
/// Las notas de ajuste de cartera (2026-12-04, feature 035; pedido del dueño: «una opción que permita hacer ajustes de todos los tipos en cartera, como los
/// recaudos pero más flexible, con contrapartidas contables y permisos especiales»), en <c>/api/lending/adjustments</c>:
/// <list type="bullet">
/// <item>la nota: lista, detalle, crear, cambiar el encabezado, reemplazar las líneas de la grilla, revisar, enviar, aprobar o rechazar, retirar, anular y
/// descartar;</item>
/// <item>los motivos (<c>/reasons</c>), las cuentas contables que una nota puede usar (<c>/accounts</c>) y lo que la grilla ofrece de una persona
/// (<c>/persons/{id}/options</c>);</item>
/// <item>el plano (<c>/plano/template.xlsx</c>, <c>/plano/import?mode=review|apply</c>) y su guía en pantalla (<c>/plano/guide</c>) o en PDF
/// (<c>/plano/guide.pdf</c>).</item>
/// </list>
/// Leer exige <c>Lending.Adjustments.Read</c>; preparar, <c>.Register</c>; aprobar o rechazar, <c>.Approve</c>; cargar el plano, <c>.Import</c>; anular,
/// <c>.Void</c>. La cuenta libre y la fecha atrás las revisa la regla de la nota con <c>.FreeAccount</c> y <c>.Backdate</c>. Toda escritura lleva
/// <c>Idempotency-Key</c>. Cada ruta sólo reenvía al <see cref="ISender"/>. (nuevo)
/// </summary>
public class AdjustmentNotesEndpoints : ICarterModule
{
    public const string Leer = NotasDeAjuste.PermisoLeer;
    public const string Registrar = NotasDeAjuste.PermisoRegistrar;
    public const string Aprobar = NotasDeAjuste.PermisoAprobar;
    public const string Importar = NotasDeAjuste.PermisoImportar;
    public const string Anular = NotasDeAjuste.PermisoAnular;

    private const string Etiqueta = "Cartera Notas de ajuste";

    public sealed record LineasRequest(IReadOnlyList<AdjustmentLineInput> Lines);

    public sealed record HuellaRequest(string ExpectedContentSha256, string? Reason = null);

    public sealed record MotivoRequest(string? Reason);

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var g = LendingGroup.Grupo(app, "/adjustments", Etiqueta);

        // ------------------------------------------------------------------------------------------------------ consultas --
        g.MapGet("/", async (AdjustmentNoteStatus? status, DateOnly? from, DateOnly? to, string? search, int? take, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListAdjustmentNotesQuery(status, from, to, search, take ?? 200), ct))
            .WithName("Lending_Adjustments_List")
            .RequirePermission(Leer);

        g.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new GetAdjustmentNoteQuery(id), ct))
            .WithName("Lending_Adjustments_Get")
            .RequirePermission(Leer);

        g.MapGet("/persons/{personId:guid}/options", async (Guid personId, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetAdjustmentPersonOptionsQuery(personId), ct))
            .WithName("Lending_Adjustments_PersonOptions")
            .RequirePermission(Leer);

        g.MapGet("/accounts", async (string? search, int? take, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListAdjustmentAccountsQuery(search, take ?? 50), ct))
            .WithName("Lending_Adjustments_Accounts")
            .RequirePermission(Leer);

        // 2026-12-08 (entrega D): el detalle de un crédito de la persona para la ventana de estado de cuenta, y revisar una línea al salir del campo.
        g.MapGet("/persons/{personId:guid}/loans/{loanId:guid}", async (Guid personId, Guid loanId, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetAdjustmentLoanDetailQuery(personId, loanId), ct))
            .WithName("Lending_Adjustments_LoanDetail")
            .RequirePermission(Leer);

        g.MapPost("/{id:guid}/lines/validate", async (Guid id, AdjustmentLineInput body, ISender sender, CancellationToken ct) =>
                await sender.Send(new ValidateAdjustmentLineQuery(id, body), ct))
            .WithName("Lending_Adjustments_ValidateLine")
            .RequirePermission(Registrar);

        // -------------------------------------------------------------------------------------------------------- la nota --
        g.MapPost("/", async (AdjustmentNoteHeaderInput body, HttpContext http, ISender sender, CancellationToken ct) =>
                LendingGroup.Creado(await sender.Send(new CreateAdjustmentNoteCommand(body) { OperationKey = http.ClaveDeOperacion() }, ct),
                    r => $"{LendingGroup.Prefijo}/adjustments/{r.PublicId}"))
            .WithName("Lending_Adjustments_Create")
            .ConClaveDeOperacion()
            .RequirePermission(Registrar);

        g.MapPut("/{id:guid}", async (Guid id, AdjustmentNoteHeaderInput body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new UpdateAdjustmentNoteHeaderCommand(id, body) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_Adjustments_Update")
            .ConClaveDeOperacion()
            .RequirePermission(Registrar);

        g.MapPut("/{id:guid}/lines", async (Guid id, LineasRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new SaveAdjustmentNoteLinesCommand(id, body.Lines ?? []) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_Adjustments_Lines")
            .ConClaveDeOperacion()
            .RequirePermission(Registrar);

        g.MapPost("/{id:guid}/review", async (Guid id, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new ReviewAdjustmentNoteCommand(id) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_Adjustments_Review")
            .ConClaveDeOperacion()
            .RequirePermission(Registrar);

        g.MapPost("/{id:guid}/submit", async (Guid id, HuellaRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new SubmitAdjustmentNoteCommand(id, body.ExpectedContentSha256) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_Adjustments_Submit")
            .ConClaveDeOperacion()
            .RequirePermission(Registrar);

        g.MapPost("/{id:guid}/approve", async (Guid id, HuellaRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new ApproveAdjustmentNoteCommand(id, body.ExpectedContentSha256, body.Reason) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_Adjustments_Approve")
            .ConClaveDeOperacion()
            .RequirePermission(Aprobar);

        g.MapPost("/{id:guid}/reject", async (Guid id, HuellaRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new RejectAdjustmentNoteCommand(id, body.ExpectedContentSha256, body.Reason ?? string.Empty)
                    { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_Adjustments_Reject")
            .ConClaveDeOperacion()
            .RequirePermission(Aprobar);

        g.MapPost("/{id:guid}/withdraw", async (Guid id, MotivoRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new WithdrawAdjustmentNoteCommand(id, body.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_Adjustments_Withdraw")
            .ConClaveDeOperacion()
            .RequirePermission(Registrar);

        g.MapPost("/{id:guid}/void", async (Guid id, MotivoRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new VoidAdjustmentNoteCommand(id, body.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_Adjustments_Void")
            .ConClaveDeOperacion()
            .RequirePermission(Anular);

        g.MapPost("/{id:guid}/discard", async (Guid id, MotivoRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new DiscardAdjustmentNoteCommand(id, body.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_Adjustments_Discard")
            .ConClaveDeOperacion()
            .RequirePermission(Registrar);

        // ---------------------------------------------------------------------------------------------------- los motivos --
        g.MapGet("/reasons", async (bool? includeInactive, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListAdjustmentReasonsQuery(includeInactive ?? false), ct))
            .WithName("Lending_Adjustments_Reasons")
            .RequirePermission(Leer);

        g.MapPost("/reasons", async (AdjustmentReasonInput body, HttpContext http, ISender sender, CancellationToken ct) =>
                LendingGroup.Creado(await sender.Send(new SaveAdjustmentReasonCommand(null, body) { OperationKey = http.ClaveDeOperacion() }, ct),
                    r => $"{LendingGroup.Prefijo}/adjustments/reasons/{r.PublicId}"))
            .WithName("Lending_Adjustments_Reasons_Create")
            .ConClaveDeOperacion()
            .RequirePermission(Registrar);

        g.MapPut("/reasons/{id:guid}", async (Guid id, AdjustmentReasonInput body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new SaveAdjustmentReasonCommand(id, body) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_Adjustments_Reasons_Update")
            .ConClaveDeOperacion()
            .RequirePermission(Registrar);

        // ------------------------------------------------------------------------------------------------------- el plano --
        g.MapGet("/plano/guide", () => PlantillaDeNotasDeAjuste.Guia)
            .WithName("Lending_Adjustments_File_Guide")
            .RequirePermission(Leer);

        g.MapGet("/plano/guide.pdf", (bool? download, IDateTimeService reloj) =>
            {
                var guia = PlantillaDeNotasDeAjuste.Guia;
                var pdf = GuiaDePlantillaReport.Generate(guia, reloj.AhoraLocal);
                // Para ver en la ventana va sin nombre (el navegador la muestra); para descargar, con nombre.
                return download == true
                    ? Results.File(pdf, "application/pdf", $"{GuiaDePlantillaReport.NombreDelArchivo(guia)}.pdf")
                    : Results.File(pdf, "application/pdf");
            })
            .WithName("Lending_Adjustments_File_GuidePdf")
            .RequirePermission(Leer);

        LendingGroup.Grupo(app, "/adjustments/plano", Etiqueta).MapPlantilla(
            () => PlantillaDeNotasDeAjuste.Definicion, "plantilla-cartera-notas-de-ajuste", Leer, Importar, "Lending_Adjustments_File",
            "Lending.Reports.ExportPersonalData", AuditEventTypes.LendingReportExported,
            importar: (modo, archivo, motivo, clave) => new ImportAdjustmentNoteLinesCommand(modo, archivo, motivo ?? string.Empty) { OperationKey = clave });
    }
}
