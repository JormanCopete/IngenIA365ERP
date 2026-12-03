using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Reports.Exportadores;
using IngenIA365ERP.Application.Accounting.Documents;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace IngenIA365ERP.API.Endpoints.Accounting;

/// <summary>Comprobantes (feature 009, contracts/api.md §6): lista, detalle, borradores, validación, contabilizar, reversar, imprimir, por origen.</summary>
public class DocumentsEndpoints : ICarterModule
{
    /// <summary>Cuerpo de <c>POST/PUT /drafts</c> y <c>POST /validate</c>.</summary>
    public sealed record BorradorRequest(string VoucherTypeCode, DateOnly Date, string Description, IReadOnlyList<LineaDeBorradorInput> Lines);

    public sealed record ReversionRequest(string Reason, DateOnly? Date);

    /// <summary>Los filtros y el orden de la lista de comprobantes (2026-12-02), los mismos para la pantalla y el Excel.</summary>
    public sealed record FiltrosDeLaLista(
        [FromQuery] DateOnly? From, [FromQuery] DateOnly? To, [FromQuery] string? VoucherType, [FromQuery] string? Status, [FromQuery] string? Origin,
        [FromQuery] long? Number, [FromQuery] long? NumberTo, [FromQuery] int? Page, [FromQuery] int? PageSize, [FromQuery] Guid? Person,
        [FromQuery] string? Account, [FromQuery] string? Text, [FromQuery] string? User, [FromQuery] decimal? AmountFrom, [FromQuery] decimal? AmountTo,
        [FromQuery] Guid? Branch, [FromQuery] string? CrossDocument, [FromQuery] string? Kind, [FromQuery] string? SortBy, [FromQuery] bool? SortDesc)
    {
        public ListDocumentsQuery Consulta() => new(From, To, VoucherType, Status, Origin, Number, Page ?? 1, PageSize ?? 50, Person, Account, Text, User,
            AmountFrom, AmountTo, Branch, CrossDocument, NumberTo, Kind, SortBy, SortDesc ?? false);
    }

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/accounting/documents")
            .WithTags("AccountingDocuments")
            .RequireAuthorization();

        group.MapGet("/", async ([AsParameters] FiltrosDeLaLista f, ISender sender, CancellationToken ct) => await sender.Send(f.Consulta(), ct))
            .WithName("Accounting_Documents_List")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.View");

        // 2026-12-02 (pedido del dueño): la lista filtrada y en el orden de la pantalla, a Excel.
        group.MapGet("/list-export", async ([AsParameters] FiltrosDeLaLista f, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new ExportDocumentListQuery(f.Consulta()), ct);
                if (!result.IsSuccess) return (object)result;
                var archivo = ExportadorDeTablas.Exportar(result.Value, "xlsx", $"comprobantes-{DateTime.Now:yyyyMMdd-HHmm}");
                return Results.File(archivo.Contenido, archivo.TipoContenido, archivo.NombreArchivo);
            })
            .WithName("Accounting_Documents_ListExport")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.View");

        // 2026-12-02 (pedido del dueño): saldos informativos al digitar, por el punto único de lectura del libro.
        group.MapGet("/entry-balances", async ([FromQuery] Guid account, [FromQuery] DateOnly date, [FromQuery] Guid? person, [FromQuery] string? crossType,
                [FromQuery] string? crossNumber, [FromQuery] Guid? costCenter, ISender sender, CancellationToken ct) =>
                await sender.Send(new EntryBalancesQuery(account, date, person, crossType, crossNumber, costCenter), ct))
            .WithName("Accounting_Documents_EntryBalances")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.Create");

        group.MapGet("/entry-balances/third-parties", async ([FromQuery] Guid account, [FromQuery] DateOnly date, [FromQuery] string? search,
                [FromQuery] int? page, [FromQuery] int? pageSize, ISender sender, CancellationToken ct) =>
                await sender.Send(new EntryThirdPartiesQuery(account, date, search, page ?? 1, pageSize ?? 10), ct))
            .WithName("Accounting_Documents_EntryThirdParties")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.Create");

        group.MapGet("/entry-balances/cross-documents", async ([FromQuery] Guid account, [FromQuery] Guid person, [FromQuery] DateOnly date,
                [FromQuery] bool? onlyOpen, [FromQuery] int? take, ISender sender, CancellationToken ct) =>
                await sender.Send(new EntryCrossDocumentsQuery(account, person, date, onlyOpen ?? false, take ?? 10), ct))
            .WithName("Accounting_Documents_EntryCrossDocuments")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.Create");

        group.MapGet("/by-source", async ([FromQuery] string module, [FromQuery] Guid sourcePublicId, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetDocumentBySourceQuery(module ?? string.Empty, sourcePublicId), ct))
            .WithName("Accounting_Documents_BySource")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.View");

        group.MapGet("/my-drafts", async (ISender sender, CancellationToken ct) => await sender.Send(new GetMyDraftsQuery(), ct))
            .WithName("Accounting_Documents_MyDrafts")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.Create");

        // 2026-11-16: el modo de F2 y la sucursal que la ventana de digitación propone (y las que puede elegir quien digita).
        group.MapGet("/entry-settings", async (ISender sender, CancellationToken ct) => await sender.Send(new GetVoucherEntrySettingsQuery(), ct))
            .WithName("Accounting_Documents_EntrySettings")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.Create");

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new GetDocumentQuery(id), ct))
            .WithName("Accounting_Documents_Get")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.View");

        group.MapGet("/{id:guid}/print", async (Guid id, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new PrintDocumentQuery(id), ct);
                return result.IsSuccess ? Results.File(result.Value.Content, "application/pdf", result.Value.FileName) : (object)result;
            })
            .WithName("Accounting_Documents_Print")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.View");

        // 2026-11-16 (pedido del dueño): todo comprobante que se imprime también se baja a Excel, con filtro en los encabezados.
        group.MapGet("/{id:guid}/export", async (Guid id, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new ExportDocumentQuery(id), ct);
                if (!result.IsSuccess) return (object)result;
                var archivo = ExportadorDeTablas.Exportar(result.Value.Tabla, "xlsx", result.Value.NombreBase);
                return Results.File(archivo.Contenido, archivo.TipoContenido, archivo.NombreArchivo);
            })
            .WithName("Accounting_Documents_Export")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.View");

        group.MapPost("/drafts", async (BorradorRequest body, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new SaveDraftDocumentCommand(null, body.VoucherTypeCode, body.Date, body.Description ?? string.Empty, body.Lines ?? []), ct);
                return result.IsSuccess ? (object)Results.Created($"/api/accounting/documents/{result.Value.PublicId}", result.Value) : result;
            })
            .WithName("Accounting_Documents_CreateDraft")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.Create");

        group.MapPut("/drafts/{id:guid}", async (Guid id, BorradorRequest body, ISender sender, CancellationToken ct) =>
                await sender.Send(new SaveDraftDocumentCommand(id, body.VoucherTypeCode, body.Date, body.Description ?? string.Empty, body.Lines ?? []), ct))
            .WithName("Accounting_Documents_UpdateDraft")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.Create");

        group.MapDelete("/drafts/{id:guid}", async (Guid id, bool? deleteAttachments, ISender sender, CancellationToken ct) =>
                await sender.Send(new DiscardDraftCommand(id, deleteAttachments ?? false), ct))
            .WithName("Accounting_Documents_DiscardDraft")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.Create");

        group.MapPost("/validate", async (BorradorRequest body, ISender sender, CancellationToken ct) =>
                await sender.Send(new ValidateDraftQuery(body.VoucherTypeCode, body.Date, body.Description ?? string.Empty, body.Lines ?? []), ct))
            .WithName("Accounting_Documents_Validate")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.Create");

        group.MapPost("/{id:guid}/post", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new PostDocumentCommand(id), ct))
            .WithName("Accounting_Documents_Post")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.Post");

        group.MapPost("/{id:guid}/reverse", async (Guid id, ReversionRequest body, ISender sender, CancellationToken ct) =>
                await sender.Send(new ReverseDocumentCommand(id, body.Reason ?? string.Empty, body.Date), ct))
            .WithName("Accounting_Documents_Reverse")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission("Accounting.Vouchers.Void");
    }
}
