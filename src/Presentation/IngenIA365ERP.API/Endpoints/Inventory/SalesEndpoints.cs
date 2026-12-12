using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Reports;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Paging;
using IngenIA365ERP.Application.Inventory.Reports;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Pos;
using IngenIA365ERP.Application.Inventory.Pricing.Promotions;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Application.Inventory.Sales.Quotes;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Inventory;

/// <summary>
/// Las ventas de oficina (feature 012; contracts/api.md §18.1–§18.3, §20.3; T632): la consulta de documentos de venta
/// (<c>/api/inventory/sales/documents</c>, su detalle y la primera entrega), las facturas y comprobantes no electrónicos
/// (<c>/sales/invoices</c>) y las notas de venta (<c>/sales/credit-notes</c>), con la familia <c>Inventory.Sales.*</c>. Toda escritura con
/// <c>Idempotency-Key</c>. Qué clase admite cada ruta lo decide el borrador (<c>BorradorDeVenta</c>, <c>SaveCreditNoteDraftCommand</c>):
/// otra clase es <c>Inventory.Document.TypeNotForRoute</c>. Los 422 por permisos que dependen del cuerpo
/// (<c>Payments.RefundMeansNotAllowed</c>, <c>Payments.MeansNotAvailable</c>) salen del handler, no del filtro: el recurso ya es visible
/// (§1.2). La reimpresión, que sirve para cualquier grupo, está en <see cref="DocumentsEndpoints"/>. Cada ruta sólo reenvía al
/// <see cref="ISender"/>. (nuevo)
/// <para>
/// I6 (T891, T892; §18.4, §19.4): cotizaciones, pedidos, remisiones y notas débito (<c>/sales/{quotes, orders, shipments, debit-notes}</c>) con
/// las mismas cinco operaciones del ciclo común y los mismos permisos <c>Sales.*</c>; cada prefijo admite sólo su clase
/// (<see cref="RutasDeVenta"/>), <c>POST /quotes/{id}/to-order</c> crea el borrador del pedido, y <c>POST /invoices</c> admite además la
/// factura desde remisiones con <c>originPublicIds</c>. Las promociones (<c>/api/inventory/promotions</c>) viven en este archivo
/// (decisiones-transversales §2.9) con <c>Inventory.Prices.View</c> y <c>.Manage</c>.
/// </para>
/// </summary>
public class SalesEndpoints : ICarterModule
{
    public const string Ver = "Inventory.Sales.View";
    public const string Crear = "Inventory.Sales.Create";
    public const string Confirmar = "Inventory.Sales.Confirm";
    public const string Anular = "Inventory.Sales.Void";
    public const string VenderACredito = "Inventory.Sales.SellOnCredit";
    public const string EnviarCotizacion = "Inventory.Sales.SendQuote";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        Documentos(app);
        Facturas(app);
        Notas(app);
        Credito(app);
        CicloComercial(app);
        Promociones(app);
    }

    /// <summary>
    /// I6 (T891; §18.4): cotizaciones, pedidos, remisiones y notas débito sobre el ciclo común; cada prefijo admite sólo su clase y otra
    /// responde <c>Inventory.Document.TypeNotForRoute</c> (<c>data { class, group }</c>). «Convertir en pedido» responde 201 con el borrador.
    /// </summary>
    private static void CicloComercial(IEndpointRouteBuilder app)
    {
        var cotizaciones = MapBorradoresDeVenta(app, "/api/inventory/sales/quotes", "Inventory Sales Quotes", "Inventory_Sales_Quotes", RutasDeVenta.Cotizaciones);
        // 2026-12-04 (pedido del dueño): los totales de la cotización mientras se digita, sin guardarla (F9 guarda el borrador si se quiere).
        // Corre el mismo guardado y lo descarta: 200 con los totales y lo de cada línea, o el error que daría guardar. Nuevo o sobre un borrador.
        cotizaciones.MapPost("/calculate", async (SalesDraftInput body, ISender sender, CancellationToken ct) =>
                await sender.Send(new CalcularBorradorDeVentaQuery(null, body.ComoBorrador(RutasDeVenta.Cotizaciones)), ct))
            .WithName("Inventory_Sales_Quotes_Calculate")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(Ver);
        cotizaciones.MapPost("/{id:guid}/calculate", async (Guid id, SalesDraftInput body, ISender sender, CancellationToken ct) =>
                await sender.Send(new CalcularBorradorDeVentaQuery(id, body.ComoBorrador(RutasDeVenta.Cotizaciones)), ct))
            .WithName("Inventory_Sales_Quotes_CalculateDraft")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(Ver);
        cotizaciones.MapPost("/{id:guid}/to-order", async (Guid id, ConvertirEnPedidoRequest? body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new ConvertQuoteToOrderCommand(id, body?.DocumentTypePublicId) { OperationKey = http.ClaveDeOperacion() }, ct);
                if (result.IsFailure) return (object)result;
                return Results.Created($"/api/inventory/sales/orders/{result.Value.PublicId}", await DetalleAsync(sender, result.Value, ct));
            })
            .WithName("Inventory_Sales_Quotes_ToOrder")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Crear);

        // 2026-11-12 (decisión del dueño): «Cargar cotización» en la factura de oficina o en la venta del POS. Ver la cotización y crear la venta
        // de ese canal: Sales.View + Sales.Create (factura) o Sales.View + Pos.Sell (POS). Responde 200 con el borrador y si se repreció.
        cotizaciones.MapPost("/{id:guid}/to-invoice", async (Guid id, CargarCotizacionRequest? body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new LoadQuoteIntoSaleCommand(id, DestinoDeCotizacion.Invoice, body?.DraftPublicId, null, body?.DocumentTypePublicId,
                    body?.WarehousePublicId) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Inventory_Sales_Quotes_ToInvoice")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Ver)
            .RequirePermission(Crear);

        cotizaciones.MapPost("/{id:guid}/to-pos", async (Guid id, CargarCotizacionRequest? body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new LoadQuoteIntoSaleCommand(id, DestinoDeCotizacion.Pos, body?.DraftPublicId, body?.CashSessionPublicId)
                {
                    OperationKey = http.ClaveDeOperacion(),
                }, ct))
            .WithName("Inventory_Sales_Quotes_ToPos")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Ver)
            .RequirePermission(PosEndpoints.PermisoDeVenta);

        // La cotización para el cliente: el PDF (ver o imprimir) y el envío por correo (su propio permiso, auditado).
        cotizaciones.MapGet("/{id:guid}/pdf", async (Guid id, ISender sender, CancellationToken ct) =>
            {
                var pdf = await sender.Send(new GetSalesQuotePdfQuery(id), ct);
                return pdf.IsSuccess ? (object)Results.File(pdf.Value.Pdf, "application/pdf", pdf.Value.FileName) : pdf;
            })
            .WithName("Inventory_Sales_Quotes_Pdf")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(Ver);

        cotizaciones.MapPost("/{id:guid}/send", async (Guid id, EnviarCotizacionRequest? body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var r = await sender.Send(new SendSalesQuoteCommand(id, body?.Email) { OperationKey = http.ClaveDeOperacion() }, ct);
                return r.IsSuccess ? (object)Results.NoContent() : r;
            })
            .WithName("Inventory_Sales_Quotes_Send")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(EnviarCotizacion);

        // Los conceptos de corrección de la DIAN para las notas (dato del catálogo embebido, no una lista de la pantalla).
        app.MapGet("/api/inventory/sales/correction-concepts", async (string? note, DateOnly? asOf, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListCorrectionConceptsQuery(note, asOf), ct))
            .WithTags("Inventory Sales Documents")
            .WithName("Inventory_Sales_CorrectionConcepts")
            .RequireAuthorization()
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(Ver);

        var pedidos = MapBorradoresDeVenta(app, "/api/inventory/sales/orders", "Inventory Sales Orders", "Inventory_Sales_Orders", RutasDeVenta.Pedidos);
        var remisiones = MapBorradoresDeVenta(app, "/api/inventory/sales/shipments", "Inventory Sales Shipments", "Inventory_Sales_Shipments", RutasDeVenta.Remisiones);
        // 2026-11-23 (pedido del dueño): el pedido y la remisión impresos, con el molde de la cotización.
        foreach (var (grupo, clase, nombre) in new[]
                 {
                     (pedidos, DocumentClass.SalesOrder, "Inventory_Sales_Orders_Pdf"),
                     (remisiones, DocumentClass.Shipment, "Inventory_Sales_Shipments_Pdf"),
                 })
        {
            grupo.MapGet("/{id:guid}/pdf", async (Guid id, ISender sender, CancellationToken ct) =>
                {
                    var pdf = await sender.Send(new GetSalesCycleDocumentPdfQuery(id, clase), ct);
                    return pdf.IsSuccess ? (object)Results.File(pdf.Value.Pdf, "application/pdf", pdf.Value.FileName) : pdf;
                })
                .WithName(nombre)
                .AddEndpointFilter<ErrorEnvelopeFilter>()
                .RequirePermission(Ver);
        }
        MapBorradoresDeVenta(app, "/api/inventory/sales/debit-notes", "Inventory Sales Debit Notes", "Inventory_Sales_DebitNotes", RutasDeVenta.NotasDebito);
    }

    /// <summary>
    /// I6 (T892; §19.4): las promociones. Consultar con <c>Inventory.Prices.View</c>; crear y editar con <c>Inventory.Prices.Manage</c> y
    /// <c>Idempotency-Key</c>. Ya aplicada en un documento confirmado, sólo cambian nombre, fin de vigencia y activo
    /// (<c>Inventory.Promotion.InUse</c>).
    /// </summary>
    private static void Promociones(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inventory/promotions")
            .WithTags("Inventory Promotions")
            .RequireAuthorization();

        group.MapGet("/", async (DateOnly? asOf, bool? active, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListPromotionsQuery(asOf, active), ct))
            .WithName("Inventory_Promotions_List")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(PricingEndpoints.PermisoDeConsulta);

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetPromotionQuery(id), ct))
            .WithName("Inventory_Promotions_Get")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(PricingEndpoints.PermisoDeConsulta);

        group.MapPost("/", async (CreatePromotionCommand body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(body with { OperationKey = http.ClaveDeOperacion() }, ct);
                return result.IsSuccess
                    ? (object)Results.Created($"/api/inventory/promotions/{result.Value.PromotionPublicId}", result.Value)
                    : result;
            })
            .WithName("Inventory_Promotions_Create")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(PricingEndpoints.PermisoDeListas);

        group.MapPut("/{id:guid}", async (Guid id, UpdatePromotionCommand body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(body with { PromotionPublicId = id, OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Inventory_Promotions_Update")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(PricingEndpoints.PermisoDeListas);
    }

    /// <summary>
    /// Las cinco operaciones del ciclo común de un prefijo de ventas de I6 (§18.4): crear y reemplazar el borrador —sólo con las clases de
    /// <paramref name="clases"/>—, confirmar, anular y descartar. Devuelve el grupo para sumarle rutas propias.
    /// </summary>
    private static RouteGroupBuilder MapBorradoresDeVenta(IEndpointRouteBuilder app, string prefijo, string etiqueta, string nombre,
        IReadOnlyList<DocumentClass> clases)
    {
        var group = app.MapGroup(prefijo)
            .WithTags(etiqueta)
            .RequireAuthorization();

        group.MapPost("/", async (SalesDraftInput body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new SaveInventoryDraftCommand(null, DocumentClassGroup.Sales, body.ComoBorrador(clases)) { OperationKey = http.ClaveDeOperacion() }, ct);
                if (result.IsFailure) return (object)result;
                return Results.Created($"{prefijo}/{result.Value.PublicId}", await DetalleAsync(sender, result.Value, ct));
            })
            .WithName($"{nombre}_Create")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Crear);

        group.MapPut("/{id:guid}", async (Guid id, SalesDraftInput body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new SaveInventoryDraftCommand(id, DocumentClassGroup.Sales, body.ComoBorrador(clases)) { OperationKey = http.ClaveDeOperacion() }, ct);
                return result.IsFailure ? (object)result : await DetalleAsync(sender, result.Value, ct);
            })
            .WithName($"{nombre}_Update")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Crear);

        MapConfirmarAnularDescartar(group, nombre);
        return group;
    }

    /// <summary>
    /// I3 (T653, T657; §23.1, §23.2): evaluar una venta a crédito —una consulta, sin <c>Idempotency-Key</c>— y la pestaña «Crédito» de la
    /// venta (<c>GET /sales/documents/{id}/credit</c>). La venta nunca muestra saldos de Cartera.
    /// </summary>
    private static void Credito(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/inventory/sales/credit-evaluations", async (EvaluateSaleCreditQuery body, ISender sender, CancellationToken ct) =>
                await sender.Send(body, ct))
            .WithTags("Inventory Sales Credit")
            .WithName("Inventory_Sales_Credit_Evaluate")
            .RequireAuthorization()
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(VenderACredito);

        // Decisión del dueño del 2026-11-12: la aprobación de una venta a crédito con mora (política «Aprobacion»). La pide quien cobra; la decide un
        // supervisor presente por /api/inventory/approvals/{id}/presence-challenge y /decide, con Inventory.Sales.AuthorizeCreditInArrears.
        app.MapPost("/api/inventory/sales/credit-arrears-approvals", async (RequestCreditInArrearsApprovalCommand body, HttpContext http, ISender sender,
                CancellationToken ct) => await sender.Send(body with { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithTags("Inventory Sales Credit")
            .WithName("Inventory_Sales_Credit_ArrearsApproval")
            .RequireAuthorization()
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(VenderACredito);

        app.MapGet("/api/inventory/sales/documents/{id:guid}/credit", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetSalesDocumentCreditQuery(id), ct))
            .WithTags("Inventory Sales Documents")
            .WithName("Inventory_Sales_Documents_Credit")
            .RequireAuthorization()
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(Ver);
    }

    private static void Documentos(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inventory/sales/documents")
            .WithTags("Inventory Sales Documents")
            .RequireAuthorization();

        group.MapGet("/", async (
                DocumentClass? @class, Guid? documentType, DocumentStatus? status, DateOnly? from, DateOnly? to, Guid? pointOfSale, Guid? cashRegister,
                Guid? cashSession, Guid? person, Guid? salesperson, long? number, string? electronicStatus, bool? pendingDelivery,
                bool? pendingValidation, int? page, int? pageSize, string? validity, string? invoicing, string? customer, string? createdBy,
                Guid? paymentMeans, decimal? minTotal, decimal? maxTotal, DocumentClass[]? classes, bool? mine, Guid? document, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListSalesDocumentsQuery(@class, documentType, status, from, to, pointOfSale, cashRegister, cashSession, person,
                    salesperson, number, electronicStatus, pendingDelivery, pendingValidation, page ?? 1, pageSize ?? 20, validity, invoicing, customer, createdBy,
                    paymentMeans, minTotal, maxTotal, classes, mine, document), ct))
            .WithName("Inventory_Sales_Documents_List")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(Ver);

        // 2026-11-25 (pedido del dueño): la lista filtrada, a Excel o PDF, con los mismos filtros. Trae al cliente: exige exportar informes de
        // Inventario y sus datos personales, y queda en la auditoría como las demás exportaciones de Inventario.
        group.MapGet("/export", async (
                DocumentClass? @class, Guid? documentType, DocumentStatus? status, DateOnly? from, DateOnly? to, Guid? pointOfSale, Guid? cashRegister,
                Guid? cashSession, Guid? person, Guid? salesperson, long? number, string? electronicStatus, bool? pendingDelivery,
                bool? pendingValidation, string? validity, string? invoicing, string? customer, string? createdBy, Guid? paymentMeans, decimal? minTotal,
                decimal? maxTotal, string? format, HttpContext http, ISender sender, InventoryAuditEmitter auditoria, CancellationToken ct) =>
            {
                var filtros = new ListSalesDocumentsQuery(@class, documentType, status, from, to, pointOfSale, cashRegister, cashSession, person,
                    salesperson, number, electronicStatus, pendingDelivery, pendingValidation, 1, PageRequest.MaxPageSize, validity, invoicing, customer, createdBy,
                    paymentMeans, minTotal, maxTotal);
                var formato = string.IsNullOrWhiteSpace(format) ? "xlsx" : format;
                var resultado = await sender.Send(new ExportSalesDocumentsQuery(filtros), ct);
                if (resultado.IsSuccess && EntregaDeInformes.EsExportacion(formato) && EntregaDeInformes.EsFormatoValido(formato))
                    await auditoria.EmitirExportacionAsync("sales-documents", filtros, EntregaDeInformes.Normalizar(formato), resultado.Value.Filas.Count, ct);
                return await EntregaDeInformes.EntregarAsync(resultado, formato, "ventas", http);
            })
            .WithName("Inventory_Sales_Documents_Export")
            .RequirePermission(Ver)
            .RequirePermission(Reports.InventoryReportsRoutes.PermisoDeExportar)
            .RequirePermission(Reports.InventoryReportsRoutes.PermisoDeDatosPersonales);

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetSalesDocumentQuery(id), ct))
            .WithName("Inventory_Sales_Documents_Get")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(Ver);

        // §20.3: la primera entrega, sin «COPIA». La tirilla vuelve como JSON; la carta de un comprobante no electrónico, como PDF.
        group.MapPost("/{id:guid}/deliver", async (Guid id, EntregaRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                ComoArchivoOJson(http, await sender.Send(new DeliverSalesDocumentCommand(id, body.Format ?? CashRegisterPrintFormat.Ticket80, body.SendEmail ?? false, body.Email,
                    body.WaitForValidation ?? false)
                {
                    OperationKey = http.ClaveDeOperacion(),
                }, ct)))
            .WithName("Inventory_Sales_Documents_Deliver")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Ver);

        // 2026-12-12: cuánto esperaría la entrega en tirilla con waitForValidation (la pantalla lo dice mientras espera).
        group.MapGet("/{id:guid}/validation-wait", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetValidationWaitQuery(id), ct))
            .WithName("Inventory_Sales_Documents_ValidationWait")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(Ver);

        // §18.3.1 (I4, T748): el comprador pide factura cuando el documento equivalente POS ya se expidió. Una sola acción: la nota de ajuste
        // de anulación total y la factura con los mismos pagos, en una transacción.
        group.MapPost("/{id:guid}/invoice-instead", async (Guid id, FacturaEnLugarRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new ReplacePosDocumentWithInvoiceCommand(id, body.BuyerPersonPublicId, body.Reason ?? string.Empty, body.ExpectedAmountDue)
                {
                    OperationKey = http.ClaveDeOperacion(),
                }, ct))
            .WithName("Inventory_Sales_Documents_InvoiceInstead")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Confirmar);
    }

    private static void Facturas(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inventory/sales/invoices")
            .WithTags("Inventory Sales Invoices")
            .RequireAuthorization();

        group.MapPost("/", async (SalesDraftInput body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new SaveInventoryDraftCommand(null, DocumentClassGroup.Sales, body.ComoBorrador(RutasDeVenta.Facturas)) { OperationKey = http.ClaveDeOperacion() }, ct);
                if (result.IsFailure) return (object)result;
                return Results.Created($"/api/inventory/sales/invoices/{result.Value.PublicId}", await DetalleAsync(sender, result.Value, ct));
            })
            .WithName("Inventory_Sales_Invoices_Create")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Crear);

        group.MapPut("/{id:guid}", async (Guid id, SalesDraftInput body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new SaveInventoryDraftCommand(id, DocumentClassGroup.Sales, body.ComoBorrador(RutasDeVenta.Facturas)) { OperationKey = http.ClaveDeOperacion() }, ct);
                return result.IsFailure ? (object)result : await DetalleAsync(sender, result.Value, ct);
            })
            .WithName("Inventory_Sales_Invoices_Update")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Crear);

        MapConfirmarAnularDescartar(group, "Inventory_Sales_Invoices");
    }

    private static void Notas(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inventory/sales/credit-notes")
            .WithTags("Inventory Sales Credit Notes")
            .RequireAuthorization();

        group.MapPost("/", async (CreditNoteDraftInput body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new SaveCreditNoteDraftCommand(null, body) { OperationKey = http.ClaveDeOperacion() }, ct);
                if (result.IsFailure) return (object)result;
                return Results.Created($"/api/inventory/sales/credit-notes/{result.Value.PublicId}", await DetalleAsync(sender, result.Value, ct));
            })
            .WithName("Inventory_Sales_CreditNotes_Create")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Crear);

        group.MapPut("/{id:guid}", async (Guid id, CreditNoteDraftInput body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new SaveCreditNoteDraftCommand(id, body) { OperationKey = http.ClaveDeOperacion() }, ct);
                return result.IsFailure ? (object)result : await DetalleAsync(sender, result.Value, ct);
            })
            .WithName("Inventory_Sales_CreditNotes_Update")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Crear);

        MapConfirmarAnularDescartar(group, "Inventory_Sales_CreditNotes");
    }

    /// <summary>
    /// Confirmar (<c>{ expectedAmountDue }</c> → <c>Inventory.Document.TotalChanged</c> si no coincide), anular (documento contrario; un
    /// fiscal electrónico responde <c>FiscalUseCorrection</c>) y descartar el borrador: el ciclo común del grupo <c>Sales</c> (§18.2, §18.3).
    /// </summary>
    private static void MapConfirmarAnularDescartar(RouteGroupBuilder group, string nombre)
    {
        group.MapPost("/{id:guid}/confirm", async (Guid id, ConfirmarVentaRequest? body, HttpContext http, ISender sender,
                IngenIA365ERP.Application.Receipts.Sessions.CajaUnica cajaUnica, CancellationToken ct) =>
            {
                var clave = http.ClaveDeOperacion();
                // 2026-12-05 (opción B): la nota que devuelve efectivo de una caja unida a Recaudo trae antes de Recaudo lo que le falte; si la
                // confirmación falla, lo traído vuelve a Recaudo.
                return await cajaUnica.ConReintegrosCubiertosAsync(id, clave, () => sender.Send(new ConfirmInventoryDocumentCommand(id, DocumentClassGroup.Sales)
                {
                    RowVersion = body?.RowVersion,
                    ExpectedAmountDue = body?.ExpectedAmountDue,
                    OperationKey = clave,
                }, ct), ct);
            })
            .WithName($"{nombre}_Confirm")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Confirmar);

        group.MapPost("/{id:guid}/void", async (Guid id, AnularVentaRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new VoidInventoryDocumentCommand(id, DocumentClassGroup.Sales, body.Reason ?? string.Empty, body.OperationDate)
                {
                    OperationKey = http.ClaveDeOperacion(),
                }, ct);
                return result.IsSuccess ? (object)Results.Created($"{http.Request.Path.Value}", result.Value) : result;
            })
            .WithName($"{nombre}_Void")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Anular);

        group.MapPost("/{id:guid}/discard", async (Guid id, CicloDeDocumentoRutas.MotivoRequest? body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new DiscardInventoryDraftCommand(id, DocumentClassGroup.Sales, body?.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName($"{nombre}_Discard")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(Crear);
    }

    /// <summary>
    /// El <c>SalesDocumentDto</c> del borrador recién guardado (§18.2: <c>POST</c> y <c>PUT</c> responden con él); si la consulta no lo
    /// devuelve, lo que respondió el guardado.
    /// </summary>
    private static async Task<object> DetalleAsync(ISender sender, InventoryDocumentDto guardado, CancellationToken ct)
    {
        var detalle = await sender.Send(new GetSalesDocumentQuery(guardado.PublicId), ct);
        return detalle.IsSuccess ? (object)detalle.Value : guardado;
    }

    /// <summary>La entrega o la reimpresión: la carta en PDF como archivo; la tirilla (y cualquier error) por el sobre de siempre.</summary>
    internal static object ComoArchivoOJson(HttpContext http, Result<EntregaDto> entrega) =>
        entrega is { IsSuccess: true, Value.Pdf: { } pdf }
            ? Results.File(pdf, "application/pdf", entrega.Value.FileName ?? $"venta-{entrega.Value.DocumentPublicId:N}.pdf")
            : entrega;

    /// <summary>
    /// <c>POST …/deliver</c> y <c>/reprint</c>: formato (tirilla o carta), si se manda por correo y a cuál. Sólo en <c>/reprint</c> (2026-12-01, POS):
    /// <c>DianRepresentation</c> pide la representación gráfica guardada al validarse y <c>InlinePdf</c> la carta como archivo, no como enlace.
    /// 2026-12-12: sólo en <c>/deliver</c>, <c>WaitForValidation</c> espera la validación de la DIAN como el cobro del POS antes de la tirilla.
    /// </summary>
    public sealed record EntregaRequest(CashRegisterPrintFormat? Format, bool? SendEmail, string? Email, string? Reason, bool? DianRepresentation = null,
        bool? InlinePdf = null, bool? WaitForValidation = null);

    /// <summary><c>POST …/invoice-instead</c> (§18.3.1): a nombre de quién va la factura, el motivo y lo que la persona vio a pagar. (nuevo)</summary>
    public sealed record FacturaEnLugarRequest(Guid BuyerPersonPublicId, string? Reason, decimal ExpectedAmountDue);

    /// <summary><c>POST /quotes/{id}/to-order</c> (§18.4): el tipo del pedido; sin él, el primero activo de clase <c>SalesOrder</c>. (nuevo)</summary>
    public sealed record ConvertirEnPedidoRequest(Guid? DocumentTypePublicId);

    /// <summary>
    /// <c>POST /quotes/{id}/to-invoice</c> y <c>/to-pos</c> (2026-11-12): el borrador al que se agregan las líneas o, sin él, para la factura el
    /// tipo y la bodega (sin bodega, la de la cotización) y para el POS la sesión de caja en que se abre la venta. (nuevo)
    /// </summary>
    public sealed record CargarCotizacionRequest(Guid? DraftPublicId, Guid? DocumentTypePublicId, Guid? WarehousePublicId, Guid? CashSessionPublicId);

    /// <summary><c>POST /quotes/{id}/send</c> (2026-11-12): otro correo; sin él, el del cliente en el maestro. (nuevo)</summary>
    public sealed record EnviarCotizacionRequest(string? Email);

    /// <summary><c>POST …/confirm</c>: lo que la persona vio a pagar y, si la tiene, la versión leída.</summary>
    public sealed record ConfirmarVentaRequest(decimal? ExpectedAmountDue, byte[]? RowVersion);

    /// <summary>
    /// <c>POST …/void</c>: motivo y fecha. <c>cashSessionPublicId</c> (la sesión de la que sale un reintegro en efectivo, T50) se admite en el
    /// contrato; el documento contrario de un comprobante no electrónico hoy no reintegra por caja.
    /// </summary>
    public sealed record AnularVentaRequest(string? Reason, DateOnly? OperationDate, Guid? CashSessionPublicId);
}
