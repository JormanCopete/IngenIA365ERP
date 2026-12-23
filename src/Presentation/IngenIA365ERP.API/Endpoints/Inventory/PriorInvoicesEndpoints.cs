using Carter;
using IngenIA365ERP.API.Endpoints.Common;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Common.Paging;
using IngenIA365ERP.Application.Inventory.Purchasing;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Inventory;

/// <summary>
/// Feature 039: las facturas anteriores del proveedor (<c>/api/inventory/purchases/prior-invoices</c>), el estado de la nota de las devoluciones y la lectura del
/// XML de una nota crédito. Con los permisos de Compras; toda escritura exige <c>Idempotency-Key</c>. El XML de la factura anterior se lee con el mismo
/// <c>/supplier-invoices/prefill</c>. (nuevo)
/// </summary>
public class PriorInvoicesEndpoints : ICarterModule
{
    private const string Ver = "Inventory.Purchases.View";
    private const string Crear = "Inventory.Purchases.Create";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var compras = app.MapGroup(PurchasesEndpoints.Ruta).WithTags("Inventory Purchases").RequireAuthorization();
        var anteriores = compras.MapGroup("/prior-invoices");
        anteriores.MapGet("/", async (Guid? supplierPersonPublicId, string? number, int? page, int? pageSize, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListPriorSupplierInvoicesQuery(supplierPersonPublicId, number, new PageRequest(page ?? 1, pageSize ?? 20)), ct))
            .WithName("Inventory_Purchases_PriorInvoices_List")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(Ver);
        anteriores.MapGet("/tax-options", async (DateOnly? issueDate, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetPriorInvoiceTaxOptionsQuery(issueDate), ct))
            .WithName("Inventory_Purchases_PriorInvoices_TaxOptions")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(Ver);
        anteriores.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new GetPriorSupplierInvoiceQuery(id), ct))
            .WithName("Inventory_Purchases_PriorInvoices_Get")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(Ver);
        anteriores.MapPost("/", async (PriorSupplierInvoiceRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new SavePriorSupplierInvoiceCommand(null, body) { OperationKey = http.ClaveDeOperacion() }, ct);
                return result.IsSuccess ? (object)Results.Created($"{PurchasesEndpoints.Ruta}/prior-invoices/{result.Value.PublicId}", result.Value) : result;
            })
            .WithName("Inventory_Purchases_PriorInvoices_Create")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Crear);
        anteriores.MapPut("/{id:guid}", async (Guid id, PriorSupplierInvoiceRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new SavePriorSupplierInvoiceCommand(id, body) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Inventory_Purchases_PriorInvoices_Update")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Crear);
        // Con su motivo en el cuerpo, como las demás bajas de Compras: POST …/discard.
        anteriores.MapPost("/{id:guid}/discard", async (Guid id, CicloDeDocumentoRutas.MotivoRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new DeletePriorSupplierInvoiceCommand(id, body.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Inventory_Purchases_PriorInvoices_Discard")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Crear);

        // ¿A qué devoluciones les falta la nota? Las de una página de la lista (ids separados por coma).
        compras.MapGet("/returns/credit-status", async (string? ids, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetReturnsCreditStatusQuery((ids ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(x => Guid.TryParse(x, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList()), ct))
            .WithName("Inventory_Purchases_Returns_CreditStatus")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(Ver);

        // La nota crédito del proveedor desde su XML: se lee en memoria y no se guarda.
        compras.MapPost("/supplier-notes/prefill", async (HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var formulario = await http.Request.ReadFormAsync(ct);
                var archivo = formulario.Files["archivo"] ?? formulario.Files["file"] ?? formulario.Files.FirstOrDefault();
                using var memoria = new MemoryStream();
                if (archivo is not null) await archivo.CopyToAsync(memoria, ct);
                return await sender.Send(new PrefillSupplierNoteQuery(memoria.ToArray(), Guid.TryParse(formulario["supplierPublicId"].FirstOrDefault(), out var p) ? p : null), ct);
            })
            .WithName("Inventory_Purchases_SupplierNotes_Prefill").RequireRateLimiting(LimiteDeCargas.Politica)
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .DisableAntiforgery()
            .RequirePermission(Crear);
    }
}
