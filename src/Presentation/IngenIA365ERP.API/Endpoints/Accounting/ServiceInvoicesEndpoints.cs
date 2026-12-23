using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Accounting.ServiceInvoices;
using IngenIA365ERP.Application.Common.Parameters.AddParameterVersion;
using IngenIA365ERP.Application.Common.Parameters.GetParameterHistory;
using IngenIA365ERP.Application.Common.Parameters.ListParameters;
using IngenIA365ERP.Application.ElectronicInvoicing.Documents;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Enums.Parameters;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace IngenIA365ERP.API.Endpoints.Accounting;

/// <summary>
/// Las facturas de servicios y gastos de Contabilidad (feature 039, frente D): lista, detalle, prellenado desde el XML o el ZIP, vista previa del
/// asiento, propuestas de cuentas y retenciones, borrador, confirmar, anular y su configuración. Cada ruta sólo reenvía al <see cref="ISender"/>. (nuevo)
/// </summary>
public class ServiceInvoicesEndpoints : ICarterModule
{
    public const string Ruta = "/api/accounting/service-invoices";
    public const string Ver = "Accounting.ServiceInvoices.View";
    public const string Digitar = "Accounting.ServiceInvoices.Create";
    public const string Confirmar = "Accounting.ServiceInvoices.Confirm";
    public const string Anular = "Accounting.ServiceInvoices.Void";
    public const string Configurar = ParametrosDeFacturasDeServicios.Permiso;

    public sealed record SugerirCuentasRequest(Guid SupplierPublicId, IReadOnlyList<string>? Descriptions);

    public sealed record AnularRequest(string? Reason, DateOnly? Date);

    public sealed record AgregarVigenciaRequest(string? Value, DateOnly ValidFrom, string? Reason);

    public sealed record RegistrarEventoRequest(SupplierInvoiceEventCode EventCode, DateOnly Date, string? Source, string? Cude, string? Notes, bool Correct = false);

    public sealed record EmitirEventosRequest(IReadOnlyList<SupplierInvoiceEventCode>? EventCodes);

    public sealed record ValoresDelProveedorRequest(string? AccountCode, Guid? CostCenterPublicId, Guid? WithholdingConceptPublicId);

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(Ruta).WithTags("AccountingServiceInvoices").RequireAuthorization();

        grupo.MapGet("/", async ([FromQuery] string? text, [FromQuery] Guid? supplier, [FromQuery] ServiceInvoiceStatus? status, [FromQuery] ServiceInvoiceKind? kind, [FromQuery] DateOnly? from,
                [FromQuery] DateOnly? to, [FromQuery] bool? onlyUnposted, [FromQuery] int? page, [FromQuery] int? pageSize, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListServiceInvoicesQuery(text, supplier, status, kind, from, to, onlyUnposted ?? false, page ?? 1, pageSize ?? 50), ct))
            .WithName("Accounting_ServiceInvoices_List").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);

        grupo.MapGet("/setup", async (ISender sender, CancellationToken ct) => await sender.Send(new GetServiceInvoiceSetupQuery(), ct))
            .WithName("Accounting_ServiceInvoices_Setup").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);

        grupo.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new GetServiceInvoiceQuery(id), ct))
            .WithName("Accounting_ServiceInvoices_Get").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);

        grupo.MapGet("/supplier/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) => await sender.Send(new GetServiceInvoiceSupplierQuery(id), ct))
            .WithName("Accounting_ServiceInvoices_Supplier").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Ver);

        // Consultas con cuerpo: no guardan nada y no llevan clave de operación.
        grupo.MapPost("/prefill", async (HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var (contenido, nombre, formulario) = await ArchivoAsync(http, ct);
                return await sender.Send(new PrefillServiceInvoiceQuery(contenido, nombre, Guid.TryParse(formulario["supplierPublicId"].FirstOrDefault(), out var p) ? p : null), ct);
            })
            .WithName("Accounting_ServiceInvoices_Prefill").RequireRateLimiting(LimiteDeCargas.Politica).AddEndpointFilter<ErrorEnvelopeFilter>().DisableAntiforgery().RequirePermission(Digitar);

        grupo.MapPost("/preview-entry", async (ServiceInvoiceInput body, ISender sender, CancellationToken ct) => await sender.Send(new PreviewServiceInvoiceEntryQuery(body), ct))
            .WithName("Accounting_ServiceInvoices_PreviewEntry").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Digitar);

        grupo.MapPost("/propose-withholdings", async (ServiceInvoiceInput body, ISender sender, CancellationToken ct) => await sender.Send(new ProposeServiceInvoiceWithholdingsQuery(body), ct))
            .WithName("Accounting_ServiceInvoices_ProposeWithholdings").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Digitar);

        grupo.MapPost("/suggest-accounts", async (SugerirCuentasRequest body, ISender sender, CancellationToken ct) =>
                await sender.Send(new SuggestServiceInvoiceAccountsQuery(body.SupplierPublicId, body.Descriptions ?? []), ct))
            .WithName("Accounting_ServiceInvoices_SuggestAccounts").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Digitar);

        // ------------------------------------------------------------------------------------------------ escritura --
        grupo.MapPost("/", async (ServiceInvoiceInput body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var r = await sender.Send(new SaveServiceInvoiceCommand(null, body) { OperationKey = http.ClaveDeOperacion() }, ct);
                return r.IsSuccess ? (object)Results.Created($"{Ruta}/{r.Value.PublicId}", r.Value) : r;
            })
            .WithName("Accounting_ServiceInvoices_Create").AddEndpointFilter<ErrorEnvelopeFilter>().ConClaveDeOperacion().RequirePermission(Digitar);

        grupo.MapPut("/{id:guid}", async (Guid id, ServiceInvoiceInput body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new SaveServiceInvoiceCommand(id, body) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Accounting_ServiceInvoices_Update").AddEndpointFilter<ErrorEnvelopeFilter>().ConClaveDeOperacion().RequirePermission(Digitar);

        // El XML o el ZIP que ya se leyó para prellenar: el servidor deja el XML y el PDF como soportes. Repetirlo no los duplica.
        grupo.MapPost("/{id:guid}/source-file", async (Guid id, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var (contenido, nombre, _) = await ArchivoAsync(http, ct);
                return await sender.Send(new AttachServiceInvoiceSourceFileCommand(id, contenido, nombre), ct);
            })
            .WithName("Accounting_ServiceInvoices_SourceFile").RequireRateLimiting(LimiteDeCargas.Politica).AddEndpointFilter<ErrorEnvelopeFilter>().DisableAntiforgery().RequirePermission(Digitar);

        grupo.MapPost("/{id:guid}/discard", async (Guid id, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new DiscardServiceInvoiceCommand(id) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Accounting_ServiceInvoices_Discard").AddEndpointFilter<ErrorEnvelopeFilter>().ConClaveDeOperacion().RequirePermission(Digitar);

        grupo.MapPost("/{id:guid}/confirm", async (Guid id, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new ConfirmServiceInvoiceCommand(id) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Accounting_ServiceInvoices_Confirm").AddEndpointFilter<ErrorEnvelopeFilter>().ConClaveDeOperacion().RequirePermission(Confirmar);

        grupo.MapPost("/{id:guid}/void", async (Guid id, AnularRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new VoidServiceInvoiceCommand(id, body.Reason ?? string.Empty, body.Date) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Accounting_ServiceInvoices_Void").AddEndpointFilter<ErrorEnvelopeFilter>().ConClaveDeOperacion().RequirePermission(Anular);

        // ------------------------------------------------------------------------------------------- eventos RADIAN --
        grupo.MapPost("/{id:guid}/radian-events", async (Guid id, RegistrarEventoRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new RegisterServiceInvoiceRadianEventCommand(id, body.EventCode, body.Date, body.Source ?? string.Empty, body.Cude, body.Notes, body.Correct)
                    { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Accounting_ServiceInvoices_RadianEvents_Register").AddEndpointFilter<ErrorEnvelopeFilter>().ConClaveDeOperacion().RequirePermission(Confirmar);

        // 202: quedan pendientes y los lleva el procesador de documentos electrónicos.
        grupo.MapPost("/{id:guid}/radian-events/emit", async (Guid id, EmitirEventosRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var r = await sender.Send(new EmitRadianEventCommand(id, body.EventCodes ?? []) { SourceModule = ParametrosDeFacturasDeServicios.Modulo, OperationKey = http.ClaveDeOperacion() }, ct);
                return r.IsSuccess ? (object)Results.Accepted($"{Ruta}/{id}", r.Value) : r;
            })
            .WithName("Accounting_ServiceInvoices_RadianEvents_Emit").AddEndpointFilter<ErrorEnvelopeFilter>().ConClaveDeOperacion().RequirePermission(Confirmar);

        // --------------------------------------------------------------------------------------------- configuración --
        grupo.MapPut("/supplier/{id:guid}/defaults", async (Guid id, ValoresDelProveedorRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new SaveServiceInvoiceDefaultsCommand(id, body.AccountCode, body.CostCenterPublicId, body.WithholdingConceptPublicId) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Accounting_ServiceInvoices_Supplier_Defaults").AddEndpointFilter<ErrorEnvelopeFilter>().ConClaveDeOperacion().RequirePermission(Configurar);

        grupo.MapGet("/parameters", async ([FromQuery] DateOnly? date, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListParametersQuery(ParametrosDeFacturasDeServicios.Modulo, null, date), ct))
            .WithName("Accounting_ServiceInvoices_Parameters_List").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Configurar);

        grupo.MapGet("/parameters/{key}/history", async (string key, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetParameterHistoryQuery(ParametrosDeFacturasDeServicios.Modulo, key), ct))
            .WithName("Accounting_ServiceInvoices_Parameters_History").AddEndpointFilter<ErrorEnvelopeFilter>().RequirePermission(Configurar);

        grupo.MapPost("/parameters/{key}/versions", async (string key, AgregarVigenciaRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var r = await sender.Send(new AddParameterVersionCommand(ParametrosDeFacturasDeServicios.Modulo, key, ParameterScopeKind.None, null, null, body.Value ?? string.Empty,
                    body.ValidFrom, body.Reason ?? string.Empty, null) { OperationKey = http.ClaveDeOperacion() }, ct);
                return r.IsSuccess ? (object)Results.Created($"{Ruta}/parameters/{Uri.EscapeDataString(key)}/history", r.Value) : r;
            })
            .WithName("Accounting_ServiceInvoices_Parameters_AddVersion").AddEndpointFilter<ErrorEnvelopeFilter>().ConClaveDeOperacion().RequirePermission(Configurar);
    }

    /// <summary>El archivo del formulario (campo <c>file</c>), leído en memoria.</summary>
    private static async Task<(byte[] Contenido, string? Nombre, IFormCollection Formulario)> ArchivoAsync(HttpContext http, CancellationToken ct)
    {
        var formulario = await http.Request.ReadFormAsync(ct);
        var archivo = formulario.Files["file"] ?? formulario.Files.FirstOrDefault();
        using var memoria = new MemoryStream();
        if (archivo is not null) await archivo.CopyToAsync(memoria, ct);
        return (memoria.ToArray(), archivo?.FileName, formulario);
    }
}
