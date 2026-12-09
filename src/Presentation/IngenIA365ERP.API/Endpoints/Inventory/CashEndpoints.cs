using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Common.Paging;
using IngenIA365ERP.Application.Inventory.Cash;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Inventory;

/// <summary>
/// La caja (feature 012; contracts/api.md §21; T631): sesiones (<c>/api/inventory/cash-sessions</c> con su esperado, cierre con arqueo,
/// recuento y el PDF del arqueo), movimientos de caja (<c>/cash-movements</c>: documentos de la clase <c>CashMovement</c> del grupo
/// <c>Cash</c>, con su recibo en PDF) y cierre del día (<c>/day-closes</c> y su reapertura). Permisos de §21: <c>CashSessions.{View,
/// Open, Close}</c>, <c>CashMovements.{Create, Approve}</c> y <c>DayClose.{Execute, Reopen}</c>; <c>ViewAll</c> lo mira la consulta
/// (una sesión ajena sin él es el 404 de lo inexistente). Toda escritura con <c>Idempotency-Key</c>. Cada ruta sólo reenvía al
/// <see cref="ISender"/>. (nuevo)
/// </summary>
public class CashEndpoints : ICarterModule
{
    public const string VerSesiones = "Inventory.CashSessions.View";
    public const string AbrirSesion = "Inventory.CashSessions.Open";
    public const string CerrarSesion = "Inventory.CashSessions.Close";
    public const string CrearMovimiento = "Inventory.CashMovements.Create";
    public const string AprobarMovimiento = "Inventory.CashMovements.Approve";
    public const string EjecutarCierreDelDia = "Inventory.DayClose.Execute";
    public const string ReabrirCierreDelDia = "Inventory.DayClose.Reopen";

    private const string TipoPdf = "application/pdf";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        Sesiones(app);
        Movimientos(app);
        CierresDelDia(app);
    }

    private static void Sesiones(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inventory/cash-sessions")
            .WithTags("Inventory Cash Sessions")
            .RequireAuthorization();

        group.MapGet("/", async (
                bool? mine, Guid? pointOfSale, Guid? cashRegister, CashSessionStatus? status, DateOnly? from, DateOnly? to, Guid? cashier,
                int? page, int? pageSize, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListCashSessionsQuery(mine, pointOfSale, cashRegister, status, from, to, cashier,
                    new PageRequest(page ?? 1, pageSize ?? 20)), ct))
            .WithName("Inventory_CashSessions_List")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(VerSesiones);

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetCashSessionQuery(id), ct))
            .WithName("Inventory_CashSessions_Get")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(VerSesiones);

        group.MapPost("/", async (AbrirSesionRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new OpenCashSessionCommand(body.CashRegisterPublicId ?? Guid.Empty, body.OpeningBase, body.Denominations)
                {
                    OperationKey = http.ClaveDeOperacion(),
                }, ct);
                return result.IsSuccess
                    ? (object)Results.Created($"/api/inventory/cash-sessions/{result.Value.Session.CashSessionPublicId}", result.Value)
                    : result;
            })
            .WithName("Inventory_CashSessions_Open")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(AbrirSesion);

        // Feature 022 (T041; FR-047): las cuentas propias que el cajero puede elegir para una transferencia o consignación en su sesión (la factura
        // de oficina, que arma sus medios en el cliente).
        group.MapGet("/{id:guid}/transfer-accounts", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new IngenIA365ERP.Application.Inventory.Pos.GetCashSessionTransferAccountsQuery(id), ct))
            .WithName("Inventory_CashSessions_TransferAccounts")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(new AlgunPermiso("Inventory.Sales.Create", "Inventory.Pos.Sell"));

        group.MapGet("/{id:guid}/expected", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetCashSessionExpectedQuery(id), ct))
            .WithName("Inventory_CashSessions_Expected")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(VerSesiones);

        // 2026-12-07 (pedido del dueño): a dónde puede llevar su efectivo esta caja, para la ventana «Movimiento de efectivo» (como la de Recaudo).
        group.MapGet("/{id:guid}/cash-destinations", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetPosCashDestinationsQuery(id), ct))
            .WithName("Inventory_CashSessions_CashDestinations")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(VerSesiones);

        group.MapPost("/{id:guid}/close", async (Guid id, CerrarSesionRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new CloseCashSessionCommand(id, body.Counts ?? [], body.ClosingWithdrawal) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Inventory_CashSessions_Close")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(CerrarSesion);

        group.MapPost("/{id:guid}/recount", async (Guid id, CerrarSesionRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new RecountCashSessionCommand(id, body.Counts ?? []) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Inventory_CashSessions_Recount")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(CerrarSesion);

        group.MapGet("/{id:guid}/count-report", async (Guid id, HttpContext http, ISender sender, IDocumentosDeCajaEnPdf pdf, CancellationToken ct) =>
            {
                var modelo = await sender.Send(new GetCashCountReportQuery(id), ct);
                if (modelo.IsFailure) return ErrorEnvelopeFilter.Translate(http, modelo);
                return Results.File(pdf.Arqueo(modelo.Value), TipoPdf, $"arqueo-{id:N}.pdf");
            })
            .WithName("Inventory_CashSessions_CountReport")
            .RequirePermission(VerSesiones);
    }

    private static void Movimientos(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inventory/cash-movements")
            .WithTags("Inventory Cash Movements")
            .RequireAuthorization();

        group.MapGet("/", async (
                Guid? cashSession, Guid? pointOfSale, CashMovementKind? kind, DocumentStatus? status, DateOnly? from, DateOnly? to,
                int? page, int? pageSize, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListCashMovementsQuery(cashSession, pointOfSale, kind, status, from, to, new PageRequest(page ?? 1, pageSize ?? 20)), ct))
            .WithName("Inventory_CashMovements_List")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(VerSesiones);

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetCashMovementQuery(id), ct))
            .WithName("Inventory_CashMovements_Get")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(VerSesiones);

        group.MapPost("/", async (CashMovementInput body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var borrador = await BorradorAsync(body, sender, ct);
                var result = await sender.Send(new SaveInventoryDraftCommand(null, DocumentClassGroup.Cash, borrador) { OperationKey = http.ClaveDeOperacion() }, ct);
                if (result.IsFailure) return (object)result;
                var movimiento = await sender.Send(new GetCashMovementQuery(result.Value.PublicId), ct);
                return Results.Created($"/api/inventory/cash-movements/{result.Value.PublicId}", movimiento.IsSuccess ? (object)movimiento.Value : result.Value);
            })
            .WithName("Inventory_CashMovements_Create")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(CrearMovimiento);

        group.MapPut("/{id:guid}", async (Guid id, CashMovementInput body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var borrador = await BorradorAsync(body, sender, ct);
                var result = await sender.Send(new SaveInventoryDraftCommand(id, DocumentClassGroup.Cash, borrador) { OperationKey = http.ClaveDeOperacion() }, ct);
                if (result.IsFailure) return (object)result;
                var movimiento = await sender.Send(new GetCashMovementQuery(id), ct);
                return movimiento.IsSuccess ? (object)movimiento.Value : result.Value;
            })
            .WithName("Inventory_CashMovements_Update")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(CrearMovimiento);

        // 2026-12-07 (pedido del dueño: «sencillo y seguro como en Recaudo»): registrar en un paso. Guarda y confirma con claves derivadas de la de la
        // petición (repetirla da los mismos pasos); si la confirmación falla, descarta el borrador para que no quede nada pendiente que trabe el cierre de la
        // caja. Con aprobación queda en aprobación, como siempre.
        group.MapPost("/register", async (CashMovementInput body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var clave = http.ClaveDeOperacion();
                var borrador = await BorradorAsync(body, sender, ct);
                var guardado = await sender.Send(new SaveInventoryDraftCommand(null, DocumentClassGroup.Cash, borrador)
                {
                    OperationKey = IngenIA365ERP.Application.Receipts.Sessions.CajaUnica.Derivada(clave, "guardar"),
                }, ct);
                if (guardado.IsFailure) return (object)guardado;
                var confirmado = await sender.Send(new ConfirmInventoryDocumentCommand(guardado.Value.PublicId, DocumentClassGroup.Cash)
                {
                    OperationKey = IngenIA365ERP.Application.Receipts.Sessions.CajaUnica.Derivada(clave, "confirmar"),
                }, ct);
                if (confirmado.IsFailure)
                {
                    var motivo = $"No se pudo registrar: {confirmado.Error.Message}";
                    await sender.Send(new DiscardInventoryDraftCommand(guardado.Value.PublicId, DocumentClassGroup.Cash, motivo.Length > 300 ? motivo[..300] : motivo)
                    {
                        OperationKey = IngenIA365ERP.Application.Receipts.Sessions.CajaUnica.Derivada(clave, "descartar"),
                    }, ct);
                    return confirmado;
                }
                var movimiento = await sender.Send(new GetCashMovementQuery(guardado.Value.PublicId), ct);
                return Results.Created($"/api/inventory/cash-movements/{guardado.Value.PublicId}", movimiento.IsSuccess ? (object)movimiento.Value : confirmado.Value);
            })
            .WithName("Inventory_CashMovements_Register")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(CrearMovimiento);

        group.MapPost("/{id:guid}/confirm", async (Guid id, CicloDeDocumentoRutas.ConfirmarRequest? body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new ConfirmInventoryDocumentCommand(id, DocumentClassGroup.Cash)
                {
                    RowVersion = body?.RowVersion,
                    OperationKey = http.ClaveDeOperacion(),
                }, ct))
            .WithName("Inventory_CashMovements_Confirm")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(CrearMovimiento);

        group.MapPost("/{id:guid}/void", async (Guid id, CicloDeDocumentoRutas.AnularRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new VoidInventoryDocumentCommand(id, DocumentClassGroup.Cash, body.Reason ?? string.Empty, body.OperationDate)
                {
                    OperationKey = http.ClaveDeOperacion(),
                }, ct);
                return result.IsSuccess ? (object)Results.Created($"{http.Request.Path.Value}", result.Value) : result;
            })
            .WithName("Inventory_CashMovements_Void")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(AprobarMovimiento);

        group.MapPost("/{id:guid}/discard", async (Guid id, CicloDeDocumentoRutas.MotivoRequest? body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new DiscardInventoryDraftCommand(id, DocumentClassGroup.Cash, body?.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Inventory_CashMovements_Discard")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(CrearMovimiento);

        group.MapGet("/{id:guid}/receipt", async (Guid id, HttpContext http, ISender sender, IDocumentosDeCajaEnPdf pdf, CancellationToken ct) =>
            {
                var modelo = await sender.Send(new GetCashMovementReceiptQuery(id), ct);
                if (modelo.IsFailure) return ErrorEnvelopeFilter.Translate(http, modelo);
                return Results.File(pdf.ComprobanteDeMovimiento(modelo.Value), TipoPdf, $"movimiento-de-caja-{id:N}.pdf");
            })
            .WithName("Inventory_CashMovements_Receipt")
            .RequirePermission(VerSesiones);
    }

    private static void CierresDelDia(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inventory/day-closes")
            .WithTags("Inventory Day Closes")
            .RequireAuthorization();

        group.MapGet("/", async (Guid? pointOfSale, DateOnly? from, DateOnly? to, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListDayClosesQuery(pointOfSale, from, to), ct))
            .WithName("Inventory_DayCloses_List")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(VerSesiones);

        // 2026-12-04 (fase 2 de las cajas, Caja.CierreDelDiaUnico): los puntos del alcance cuyo día se cierra desde Recaudo.
        group.MapGet("/closed-by-receipts", async (DateOnly? date, ISender sender, IngenIA365ERP.Application.Common.Interfaces.IDateTimeService reloj, CancellationToken ct) =>
                await sender.Send(new ListPointsClosedByReceiptsQuery(date ?? reloj.HoyLocal), ct))
            .WithName("Inventory_DayCloses_ClosedByReceipts")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(VerSesiones);

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetDayCloseQuery(id), ct))
            .WithName("Inventory_DayCloses_Get")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .RequirePermission(VerSesiones);

        group.MapPost("/", async (CierreDelDiaRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new ExecuteDayCloseCommand(body.PointOfSalePublicId ?? Guid.Empty, body.OperatingDate ?? DateOnly.MinValue)
                {
                    OperationKey = http.ClaveDeOperacion(),
                    // Feature 015, T1 (T0412; E-03): la remesa del efectivo del día por Tesorería, opcional.
                    Remittance = body.Remittance is { } r
                        ? new RemesaDelCierreDelDia(r.OwnBankAccountPublicId ?? Guid.Empty, r.Amount ?? 0m, r.BagSeal, r.MinutesAttachmentPublicId)
                        : null,
                }, ct);
                return result.IsSuccess ? (object)Results.Created($"/api/inventory/day-closes/{result.Value.DayClosePublicId}", result.Value) : result;
            })
            .WithName("Inventory_DayCloses_Execute")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(EjecutarCierreDelDia);

        group.MapPost("/{id:guid}/reopen", async (Guid id, CicloDeDocumentoRutas.MotivoRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new ReopenDayCloseCommand(id, body.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Inventory_DayCloses_Reopen")
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .ConClaveDeOperacion()
            .RequirePermission(ReabrirCierreDelDia);
    }

    /// <summary>
    /// El borrador del ciclo común para un movimiento: sin <c>documentTypePublicId</c>, el tipo por defecto de la clase
    /// (<see cref="GetDefaultCashMovementTypeQuery"/>); si la cooperativa no tiene ninguno, el vacío, y el guardado responde el error del tipo.
    /// </summary>
    private static async Task<SaveInventoryDraftRequest> BorradorAsync(CashMovementInput body, ISender sender, CancellationToken ct)
    {
        var porDefecto = Guid.Empty;
        if (body.DocumentTypePublicId is null && await sender.Send(new GetDefaultCashMovementTypeQuery(), ct) is { IsSuccess: true, Value: { } tipo })
            porDefecto = tipo;
        return body.ComoBorrador(porDefecto);
    }

    /// <summary><c>POST /cash-sessions</c>: la caja, la base (obligatoria con base del día) y sus denominaciones.</summary>
    public sealed record AbrirSesionRequest(Guid? CashRegisterPublicId, decimal? OpeningBase, IReadOnlyList<DenominationCountInput>? Denominations);

    /// <summary><c>POST /cash-sessions/{id}/close</c> y <c>/recount</c>: lo contado por medio y, al cerrar, el retiro de cierre.</summary>
    public sealed record CerrarSesionRequest(IReadOnlyList<CashCountInput>? Counts, ClosingWithdrawalInput? ClosingWithdrawal);

    /// <summary><c>POST /day-closes</c>: el punto y la fecha operativa.</summary>
    public sealed record CierreDelDiaRequest(Guid? PointOfSalePublicId, DateOnly? OperatingDate, RemesaDelCierreRequest? Remittance = null);

    /// <summary>Feature 015, T1 (T0412; E-03): la remesa del efectivo del día al banco por Tesorería. (nuevo)</summary>
    public sealed record RemesaDelCierreRequest(Guid? OwnBankAccountPublicId, decimal? Amount, string? BagSeal, Guid? MinutesAttachmentPublicId);
}
