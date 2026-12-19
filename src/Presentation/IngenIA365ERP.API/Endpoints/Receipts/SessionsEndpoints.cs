using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Receipts;

/// <summary>
/// La sesión de caja, el arqueo y el cierre del día (feature 015, US2, T0097; contracts/api.md §3): abrir, consultar, lo esperado (lectura sensible, oculto
/// con arqueo ciego), movimientos, reclasificaciones, lo contado, la aprobación de diferencias, la sesión olvidada, los ajustes, el arqueo sorpresivo, el cierre
/// del día, los faltantes y sobrantes, el cuadre diario y los documentos en PDF. Las escrituras llevan <c>Idempotency-Key</c>; las que piden aprobador presente
/// se repiten con <c>X-Approval-Request</c>. Cada ruta sólo reenvía al <see cref="ISender"/>. (nuevo)
/// </summary>
public class SessionsEndpoints : ICarterModule
{
    public const string Abrir = "Receipts.Session.Open";
    public const string Ver = "Receipts.Session.View";
    public const string VerEsperado = "Receipts.Session.ViewExpected";
    public const string Mover = "Receipts.Session.Move";
    public const string Reclasificar = "Receipts.Session.Reclassify";
    public const string Cerrar = "Receipts.Session.Close";
    public const string CerrarOlvidada = "Receipts.Session.CloseForgotten";
    public const string Ajustar = "Receipts.Session.Adjust";
    public const string ArquearSorpresa = "Receipts.Session.SurpriseCount";
    public const string RechazarEntregaDelPuntoDeVenta = "Receipts.Session.RejectPosDelivery";
    public const string AprobarDiferencia = "Receipts.Count.ApproveDifference";
    public const string CerrarDia = "Receipts.Day.Close";
    public const string VerInformes = "Receipts.Reports.View";
    public const string AbrirCajaDelPuntoDeVenta = "Inventory.CashSessions.Open";
    public const string CerrarCajaDelPuntoDeVenta = "Inventory.CashSessions.Close";
    public const string VerCajasDelPuntoDeVenta = "Inventory.CashSessions.View";

    /// <summary>El encabezado con la solicitud aprobada al repetir una operación con aprobador presente.</summary>
    public const string EncabezadoDeAprobacion = "X-Approval-Request";

    public static Guid? SolicitudDeAprobacion(HttpContext http) =>
        Guid.TryParse(http.Request.Headers[EncabezadoDeAprobacion].ToString(), out var id) ? id : null;

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        Sesiones(ReceiptsGroup.Grupo(app, "/sessions", "Recaudo Sesiones"));
        var otros = ReceiptsGroup.Grupo(app, string.Empty, "Recaudo Sesiones");
        Otros(otros);
    }

    private static void Sesiones(RouteGroupBuilder g)
    {
        // 2026-11-23, caja única: abierta la sesión, se abre la caja del punto de venta vinculada; si no se puede, la sesión queda abierta y la pantalla
        // lo dice (GET /{id}/point-of-sale) y deja reintentar (POST /{id}/point-of-sale/open). 2026-12-07: el motivo vuelve en la respuesta
        // (PointOfSaleNotOpened); hasta ese día se descartaba y nadie se enteraba de por qué el punto de venta no abrió.
        g.MapPost("/", async (OpenCashSessionCommand body, HttpContext http, ISender s, CajaUnica cajaUnica, CancellationToken ct) =>
            {
                var clave = http.ClaveDeOperacion();
                var abierta = await s.Send(body with { OperationKey = clave }, ct);
                if (abierta.IsSuccess && await cajaUnica.AbrirConLaSesionAsync(abierta.Value.PublicId, clave, ct) is { } motivo)
                    abierta = Result.Success(abierta.Value with { PointOfSaleNotOpened = motivo });
                return ReceiptsGroup.Creado(abierta, v => $"/api/receipts/sessions/{v.PublicId}");
            })
            .WithName("Receipts_Sessions_Open").ConClaveDeOperacion().RequirePermission(Abrir);
        g.MapGet("/{id:guid}/point-of-sale", async (Guid id, CajaUnica cajaUnica, CancellationToken ct) => await cajaUnica.EstadoAsync(id, ct))
            .WithName("Receipts_Sessions_PointOfSale").RequirePermission(new AlgunPermiso(Abrir, Ver));
        g.MapPost("/{id:guid}/point-of-sale/open", async (Guid id, HttpContext http, CajaUnica cajaUnica, CancellationToken ct) =>
                await cajaUnica.AbrirAsync(id, http.ClaveDeOperacion(), ct))
            .WithName("Receipts_Sessions_PointOfSale_Open").ConClaveDeOperacion().RequirePermission(Abrir);
        g.MapGet("/", async (CashSessionState? state, Guid? point, DateOnly? date, ISender s, CancellationToken ct) =>
                await s.Send(new ListCashSessionsQuery(state, point, date), ct))
            .WithName("Receipts_Sessions_List").RequirePermission(Ver);
        // 2026-11-23: cómo se cuenta el efectivo (Caja.FormaDeConteoDelEfectivo); lo pide también la caja del punto de venta.
        g.MapGet("/cash-count-mode", async (ISender s, CancellationToken ct) => await s.Send(new GetCashCountModeQuery(), ct))
            .WithName("Receipts_Sessions_CashCountMode").RequirePermission(new AlgunPermiso(Abrir, Cerrar, AbrirCajaDelPuntoDeVenta, CerrarCajaDelPuntoDeVenta));
        // 2026-11-24: la forma de contar y si el arqueo es estricto (Caja.ArqueoEstricto); la piden las dos cajas.
        g.MapGet("/count-policy", async (ISender s, CancellationToken ct) => await s.Send(new GetCashCountPolicyQuery(), ct))
            .WithName("Receipts_Sessions_CountPolicy")
            .RequirePermission(new AlgunPermiso(Abrir, Cerrar, Ver, CerrarOlvidada, AbrirCajaDelPuntoDeVenta, CerrarCajaDelPuntoDeVenta, VerCajasDelPuntoDeVenta));
        // 2026-12-04 (fase 2 de las cajas, Caja.PuntoDeVentaEnRecaudo): el efectivo de cada caja del día y las cajas sueltas del punto de venta.
        g.MapGet("/overview", async (DateOnly? day, ISender s, IngenIA365ERP.Application.Common.Interfaces.IDateTimeService reloj, CancellationToken ct) =>
                await s.Send(new GetCashBoxesOverviewQuery(day ?? reloj.HoyLocal), ct))
            .WithName("Receipts_Sessions_Overview").RequirePermission(VerEsperado);
        g.MapGet("/current", async (ISender s, CancellationToken ct) => await s.Send(new GetCurrentSessionQuery(), ct))
            .WithName("Receipts_Sessions_Current").RequirePermission(Abrir);
        g.MapGet("/{id:guid}", async (Guid id, ISender s, CancellationToken ct) => await s.Send(new GetCashSessionQuery(id), ct))
            .WithName("Receipts_Sessions_Get").RequirePermission(Ver);
        g.MapGet("/{id:guid}/expected", async (Guid id, ISender s, CancellationToken ct) => await s.Send(new GetSessionExpectedQuery(id), ct))
            .WithName("Receipts_Sessions_Expected").RequirePermission(VerEsperado);
        // 2026-12-01: a dónde lleva esta caja su efectivo (caja principal, caja fuerte) y sus movimientos de efectivo para el arqueo.
        g.MapGet("/{id:guid}/cash-destinations", async (Guid id, ISender s, CancellationToken ct) => await s.Send(new GetCashDestinationsQuery(id), ct))
            .WithName("Receipts_Sessions_CashDestinations").RequirePermission(Mover);
        g.MapGet("/{id:guid}/cash-moves", async (Guid id, ISender s, CancellationToken ct) => await s.Send(new ListSessionCashMovesQuery(id), ct))
            .WithName("Receipts_Sessions_CashMoves").RequirePermission(new AlgunPermiso(Abrir, Cerrar, Ver));
        // 2026-12-03 (pedido del dueño): el comprobante impreso de un movimiento de efectivo de la sesión.
        g.MapGet("/{id:guid}/cash-moves/{moveId:guid}/document", async (Guid id, Guid moveId, ISender s, IDocumentosDeRecaudoEnPdf pdf, CancellationToken ct) =>
            {
                var r = await s.Send(new GetCashMoveDocumentQuery(id, moveId), ct);
                return r.IsSuccess ? Results.File(pdf.Movimiento(r.Value), "application/pdf", $"movimiento-de-efectivo-{r.Value.Number}.pdf") : (object)r;
            })
            .WithName("Receipts_Sessions_CashMoveDocument").RequirePermission(new AlgunPermiso(Abrir, Mover, Cerrar, Ver));
        // 2026-12-03: los puntos de venta abiertos de la oficina, para el panel de la caja principal (informativo).
        g.MapGet("/{id:guid}/points-of-sale", async (Guid id, ISender s, CancellationToken ct) => await s.Send(new ListOpenPointsOfSaleQuery(id), ct))
            .WithName("Receipts_Sessions_OpenPointsOfSale").RequirePermission(new AlgunPermiso(Abrir, Cerrar, Ver));
        // 2026-12-01, Caja.EntregaConConfirmacion: las entregas entre cajas que espera recibir o que entregó, y su recepción o devolución.
        g.MapGet("/{id:guid}/pending-deliveries", async (Guid id, ISender s, CancellationToken ct) => await s.Send(new ListPendingDeliveriesQuery(id), ct))
            .WithName("Receipts_Sessions_PendingDeliveries").RequirePermission(new AlgunPermiso(Abrir, Cerrar, Ver));
        g.MapPost("/{id:guid}/deliveries/{deliveryId:guid}/receive", async (Guid id, Guid deliveryId, RecepcionDeEntregaRequest body, HttpContext http, ISender s,
                CancellationToken ct) =>
                await s.Send(new ReceiveCashDeliveryCommand(id, deliveryId, body.Denominations ?? [], body.Reason, body.Total) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_Sessions_ReceiveDelivery").ConClaveDeOperacion().RequirePermission(Mover);
        // 2026-12-19, Caja.RechazoDeEntregasDelPuntoDeVenta: la caja principal rechaza una entrega del punto de venta que no le llegó.
        g.MapPost("/{id:guid}/pos-deliveries/{deliveryId:guid}/reject", async (Guid id, Guid deliveryId, RechazoDeEntregaRequest body, HttpContext http, ISender s,
                CancellationToken ct) =>
                await s.Send(new RejectPosDeliveryCommand(deliveryId, body.Outcome, body.Reason ?? string.Empty, body.Denominations, SessionPublicId: id)
                    { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_Sessions_RejectPosDelivery").ConClaveDeOperacion().RequirePermission(RechazarEntregaDelPuntoDeVenta);
        g.MapPost("/deliveries/{deliveryId:guid}/return", async (Guid deliveryId, DevolucionDeEntregaRequest body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new ReturnCashDeliveryCommand(deliveryId, body.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_Sessions_ReturnDelivery").ConClaveDeOperacion().RequirePermission(Mover);
        // 2026-12-04 (fase 2 de las cajas, Caja.PuntoDeVentaEnRecaudo en «Concentrar»): antes de entregar a la caja principal o llevar a la caja fuerte, el
        // efectivo de la caja del punto de venta unida (caja única) pasa a la sesión; así el tope ya lo cuenta. 2026-12-05: primero se comprueba el
        // movimiento sin escribir; si se va a rechazar, el efectivo no se mueve, y si falla después del traspaso, vuelve al punto de venta.
        g.MapPost("/{id:guid}/movements", async (Guid id, MovimientoRequest body, HttpContext http, ISender s, CajaUnica cajaUnica, CancellationToken ct) =>
            {
                var movimiento = new RegisterCashMovementCommand(id, body.Kind, body.Denominations ?? [], body.Reason ?? string.Empty,
                    body.CounterpartSessionPublicId, body.SecondCustodianUserPublicId, body.BagSeal, body.Total) { OperationKey = http.ClaveDeOperacion() };
                if (!CajaUnica.SaleConTraspaso(body.Kind)) return await s.Send(movimiento, ct);
                return await cajaUnica.ConTraspasoAsync(id, movimiento.OperationKey,
                    porEntrar => s.Send(new CheckCashMovementQuery(movimiento, porEntrar), ct), () => s.Send(movimiento, ct), ct);
            })
            .WithName("Receipts_Sessions_Movement").ConClaveDeOperacion().RequirePermission(Mover);
        g.MapPost("/{id:guid}/reclassifications", async (Guid id, ReclasificacionRequest body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new ReclassifyMeansCommand(id, body.FromMeansPublicId, body.ToMeansPublicId, body.Amount, body.Reason ?? string.Empty,
                    body.SupportAttachmentPublicId) { OperationKey = http.ClaveDeOperacion(), ApprovalRequestPublicId = SolicitudDeAprobacion(http) }, ct))
            .WithName("Receipts_Sessions_Reclassify").ConClaveDeOperacion().RequirePermission(Reclasificar);
        // 2026-11-23, caja única: antes del arqueo se cierra cuadrada la caja del punto de venta vinculada y lo que recibió entra a la sesión. 2026-11-25:
        // primero se comprueba el arqueo con lo del punto de venta, sin escribir; si se va a rechazar, la caja del punto de venta sigue abierta.
        g.MapPost("/{id:guid}/count", async (Guid id, ConteoRequest body, HttpContext http, ISender s, CajaUnica cajaUnica, CancellationToken ct) =>
            {
                var clave = http.ClaveDeOperacion();
                var contado = body.Means ?? [];
                // 2026-12-03: y si el efectivo sale al cerrar (a la caja principal o a la caja fuerte), que la salida pase.
                var preparada = await cajaUnica.PrepararCierreAsync(id, clave, async pendiente =>
                {
                    var comprobado = await s.Send(new CheckClosingCountQuery(id, contado, false, null, pendiente), ct);
                    return comprobado.IsFailure || body.CashOut is null
                        ? comprobado
                        : await s.Send(new CheckClosingCashOutQuery(id, contado, body.CashOut), ct);
                }, ct);
                if (preparada.IsFailure) return Result.Failure<CashCountDto>(preparada.Error);
                return await s.Send(new RegisterClosingCountCommand(id, contado, body.CashOut) { OperationKey = clave }, ct);
            })
            .WithName("Receipts_Sessions_Count").ConClaveDeOperacion().RequirePermission(Cerrar);
        g.MapPost("/{id:guid}/differences/{lineId:guid}/approve", async (Guid id, Guid lineId, AprobacionRequest body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new ApproveCountDifferenceCommand(id, lineId, body.Reason ?? string.Empty, body.Treatment) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_Sessions_ApproveDifference").ConClaveDeOperacion().RequirePermission(AprobarDiferencia);
        g.MapPost("/{id:guid}/close-forgotten", async (Guid id, OlvidadaRequest body, HttpContext http, ISender s, CajaUnica cajaUnica, CancellationToken ct) =>
            {
                var clave = http.ClaveDeOperacion();
                var contado = body.Means ?? [];
                var preparada = await cajaUnica.PrepararCierreAsync(id, clave,
                    pendiente => s.Send(new CheckClosingCountQuery(id, contado, true, body.WitnessUserPublicId, pendiente), ct), ct);
                if (preparada.IsFailure) return Result.Failure<CashCountDto>(preparada.Error);
                return await s.Send(new CloseForgottenSessionCommand(id, body.WitnessUserPublicId, contado) { OperationKey = clave }, ct);
            })
            .WithName("Receipts_Sessions_CloseForgotten").ConClaveDeOperacion().RequirePermission(CerrarOlvidada);
        g.MapPost("/{id:guid}/adjustments", async (Guid id, AjusteRequest body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new RegisterSessionAdjustmentCommand(id, body.Kind, body.PaymentMeansPublicId, body.Amount, body.Reason ?? string.Empty,
                    body.SupportAttachmentPublicId) { OperationKey = http.ClaveDeOperacion(), ApprovalRequestPublicId = SolicitudDeAprobacion(http) }, ct))
            .WithName("Receipts_Sessions_Adjust").ConClaveDeOperacion().RequirePermission(Ajustar);
        // 2026-12-04, Caja.CorreccionDelCuadre: el cajero corrige el arqueo de su caja cerrada o pide reabrirla; la caja principal o un supervisor decide.
        g.MapGet("/mine/closed", async (ISender s, CancellationToken ct) => await s.Send(new ListMyClosedSessionsQuery(), ct))
            .WithName("Receipts_Sessions_MineClosed").RequirePermission(Cerrar);
        g.MapGet("/{id:guid}/count-correction", async (Guid id, ISender s, CancellationToken ct) => await s.Send(new GetCountCorrectionQuery(id), ct))
            .WithName("Receipts_Sessions_CountCorrection_Get").RequirePermission(Cerrar);
        g.MapPost("/{id:guid}/count-correction", async (Guid id, CorreccionDeArqueoRequest body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new CorrectClosingCountCommand(id, body.Means ?? [], body.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_Sessions_CountCorrection").ConClaveDeOperacion().RequirePermission(Cerrar);
        g.MapPost("/{id:guid}/reopen-requests", async (Guid id, PedidoDeReaperturaRequest body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new RequestSessionReopeningCommand(id, body.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_Sessions_RequestReopening").ConClaveDeOperacion().RequirePermission(Cerrar);
        g.MapPost("/reopen-requests/{requestId:guid}/withdraw", async (Guid requestId, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new WithdrawReopenRequestCommand(requestId) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_Sessions_WithdrawReopening").ConClaveDeOperacion().RequirePermission(Cerrar);
        g.MapGet("/reopen-requests", async (ISender s, CancellationToken ct) => await s.Send(new ListReopenRequestsQuery(), ct))
            .WithName("Receipts_Sessions_ReopenRequests").RequirePermission(new AlgunPermiso(Mover, Ajustar));
        g.MapPost("/reopen-requests/{requestId:guid}/decide", async (Guid requestId, DecisionDeReaperturaRequest body, HttpContext http, ISender s,
                CancellationToken ct) =>
                await s.Send(new DecideReopenRequestCommand(requestId, body.Approve, body.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_Sessions_DecideReopening").ConClaveDeOperacion().RequirePermission(new AlgunPermiso(Mover, Ajustar));
        g.MapGet("/{id:guid}/counts", async (Guid id, ISender s, CancellationToken ct) => await s.Send(new ListSessionCountsQuery(id), ct))
            .WithName("Receipts_Sessions_Counts").RequirePermission(Ver);
        g.MapGet("/{id:guid}/close-report", async (Guid id, ISender s, IDocumentosDeRecaudoEnPdf pdf, CancellationToken ct) =>
            {
                var r = await s.Send(new GetSessionCloseReportQuery(id), ct);
                return r.IsSuccess ? Results.File(pdf.CierreDeSesion(r.Value), "application/pdf", $"cierre-de-sesion-{r.Value.Number}.pdf") : (object)r;
            })
            .WithName("Receipts_Sessions_CloseReport").RequirePermission(Ver);
    }

    private static void Otros(RouteGroupBuilder g)
    {
        // 2026-12-19, Caja.RechazoDeEntregasDelPuntoDeVenta: qué salidas admite hoy el rechazo, las entregas del punto de venta por recibir de las oficinas
        // del alcance (para el supervisor en Cajas del día) y su rechazo sin sesión de la caja principal.
        g.MapGet("/pos-deliveries/rejection-policy", async (ISender s, CancellationToken ct) => await s.Send(new GetPosDeliveryRejectionPolicyQuery(), ct))
            .WithName("Receipts_PosDeliveries_RejectionPolicy").RequirePermission(new AlgunPermiso(Abrir, Ver, RechazarEntregaDelPuntoDeVenta));
        g.MapGet("/pos-deliveries/pending", async (ISender s, CancellationToken ct) => await s.Send(new ListPendingPosDeliveriesQuery(), ct))
            .WithName("Receipts_PosDeliveries_Pending").RequirePermission(RechazarEntregaDelPuntoDeVenta);
        g.MapPost("/pos-deliveries/{deliveryId:guid}/reject", async (Guid deliveryId, RechazoDeEntregaDeLaOficinaRequest body, HttpContext http, ISender s,
                CancellationToken ct) =>
                await s.Send(new RejectPosDeliveryCommand(deliveryId, body.Outcome, body.Reason ?? string.Empty, body.Denominations, BranchPublicId: body.BranchPublicId)
                    { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_PosDeliveries_Reject").ConClaveDeOperacion().RequirePermission(RechazarEntregaDelPuntoDeVenta);
        // 2026-11-25, caja única: el sorpresivo cuenta el cajón entero, también lo que la caja vinculada del punto de venta lleva recibido.
        g.MapPost("/surprise-counts", async (SorpresivoRequest body, HttpContext http, ISender s, CajaUnica cajaUnica, CancellationToken ct) =>
            {
                var (_, _, pendiente) = await cajaUnica.PendienteAsync(body.SessionPublicId, ct);
                return await s.Send(new RegisterSurpriseCountCommand(body.SessionPublicId, body.MinutesAttachmentPublicId, body.Means ?? [], body.WitnessUserPublicId)
                {
                    OperationKey = http.ClaveDeOperacion(),
                    DelPuntoDeVenta = pendiente,
                }, ct);
            })
            .WithName("Receipts_SurpriseCounts_Register").ConClaveDeOperacion().RequirePermission(ArquearSorpresa);
        g.MapGet("/surprise-counts/{id:guid}/minutes", async (Guid id, ISender s, IDocumentosDeRecaudoEnPdf pdf, CancellationToken ct) =>
            {
                var r = await s.Send(new GetSurpriseCountMinutesQuery(id), ct);
                return r.IsSuccess ? Results.File(pdf.Acta(r.Value), "application/pdf", $"acta-de-arqueo-{r.Value.Number}.pdf") : (object)r;
            })
            .WithName("Receipts_SurpriseCounts_Minutes").RequirePermission(Ver);
        // 2026-12-04 (fase 2 de las cajas, Caja.CierreDelDiaUnico): cerrar y reabrir pasan por el cierre del día de la oficina, que sin el cierre único
        // manda los mismos comandos de siempre; con él cierra y reabre todo junto, también el día del punto de venta.
        g.MapPost("/collection-points/{id:guid}/days/{date}/close", async (Guid id, DateOnly date, HttpContext http, CierreDelDiaDeLaOficina oficina,
                CancellationToken ct) =>
                await oficina.CerrarAsync(id, date, http.ClaveDeOperacion(), ct))
            .WithName("Receipts_Days_Close").ConClaveDeOperacion().RequirePermission(CerrarDia);
        // 2026-11-26 (pedido del dueño, como el punto de venta): el supervisor reabre el día con su motivo.
        g.MapPost("/collection-points/{id:guid}/days/{date}/reopen", async (Guid id, DateOnly date, ReaperturaRequest body, HttpContext http,
                CierreDelDiaDeLaOficina oficina, CancellationToken ct) =>
                await oficina.ReabrirAsync(id, date, body.Reason ?? string.Empty, http.ClaveDeOperacion(), ct))
            .WithName("Receipts_Days_Reopen").ConClaveDeOperacion().RequirePermission(CerrarDia);
        // 2026-12-04: la lista de verificación del día de la oficina (vacía y con «applies» en falso sin el cierre único).
        g.MapGet("/collection-points/{id:guid}/days/{date}/office-close", async (Guid id, DateOnly date, CierreDelDiaDeLaOficina oficina, CancellationToken ct) =>
                await oficina.ListaAsync(id, date, ct))
            .WithName("Receipts_Days_OfficeChecklist").RequirePermission(Ver);
        g.MapGet("/collection-points/{id:guid}/days/{date}/report", async (Guid id, DateOnly date, ISender s, IDocumentosDeRecaudoEnPdf pdf, CancellationToken ct) =>
            {
                var r = await s.Send(new GetDayCloseReportQuery(id, date), ct);
                return r.IsSuccess ? Results.File(pdf.CierreDelDia(r.Value), "application/pdf", $"cierre-del-dia-{r.Value.Number}.pdf") : (object)r;
            })
            .WithName("Receipts_Days_Report").RequirePermission(Ver);
        g.MapGet("/cashier-receivables", async (CashierReceivableState? state, ISender s, CancellationToken ct) =>
                await s.Send(new ListCashierReceivablesQuery(state), ct))
            .WithName("Receipts_CashierReceivables_List").RequirePermission(Ver);
        g.MapPost("/cashier-receivables/{id:guid}/payroll-authorization", async (Guid id, AutorizacionRequest body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new AttachPayrollDeductionAuthorizationCommand(id, body.AttachmentPublicId) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_CashierReceivables_Authorize").ConClaveDeOperacion().RequirePermission(AprobarDiferencia);
        g.MapGet("/cash-surpluses", async (CashSurplusState? state, ISender s, CancellationToken ct) => await s.Send(new ListCashSurplusesQuery(state), ct))
            .WithName("Receipts_CashSurpluses_List").RequirePermission(Ver);
        g.MapPost("/cash-surpluses/{id:guid}/to-income", async (Guid id, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new MoveSurplusToIncomeCommand(id) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_CashSurpluses_ToIncome").ConClaveDeOperacion().RequirePermission(AprobarDiferencia);
        g.MapGet("/daily-squares", async (Guid? branch, DateOnly? date, ISender s, CancellationToken ct) => await s.Send(new ListDailySquaresQuery(branch, date), ct))
            .WithName("Receipts_DailySquares_List").RequirePermission(VerInformes);
        g.MapPost("/daily-squares/{id:guid}/explain", async (Guid id, ExplicacionRequest body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new ExplainDailySquareCommand(id, body.Explanation ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_DailySquares_Explain").ConClaveDeOperacion().RequirePermission(CerrarDia);
    }

    public sealed record MovimientoRequest(CashMovementKindR Kind, IReadOnlyList<DenominacionContadaDto>? Denominations, string? Reason,
        Guid? CounterpartSessionPublicId, Guid? SecondCustodianUserPublicId, string? BagSeal, decimal? Total = null);

    public sealed record RecepcionDeEntregaRequest(IReadOnlyList<DenominacionContadaDto>? Denominations, string? Reason, decimal? Total = null);

    public sealed record DevolucionDeEntregaRequest(string? Reason);

    /// <summary>2026-12-19: el rechazo de una entrega del punto de venta desde la sesión de la caja principal.</summary>
    public sealed record RechazoDeEntregaRequest(PosDeliveryRejectionOutcome Outcome, string? Reason, IReadOnlyList<DenominacionContadaDto>? Denominations = null);

    /// <summary>2026-12-19: el rechazo de una entrega del punto de venta por un supervisor, con la oficina.</summary>
    public sealed record RechazoDeEntregaDeLaOficinaRequest(Guid BranchPublicId, PosDeliveryRejectionOutcome Outcome, string? Reason,
        IReadOnlyList<DenominacionContadaDto>? Denominations = null);

    public sealed record ReclasificacionRequest(Guid FromMeansPublicId, Guid ToMeansPublicId, decimal Amount, string? Reason, Guid? SupportAttachmentPublicId);

    public sealed record ConteoRequest(IReadOnlyList<ConteoDeMedioDto>? Means, SalidaDelEfectivoDto? CashOut = null);

    public sealed record AprobacionRequest(string? Reason, CountTreatment? Treatment);

    public sealed record ReaperturaRequest(string? Reason);

    public sealed record CorreccionDeArqueoRequest(IReadOnlyList<ConteoDeMedioDto>? Means, string? Reason);

    public sealed record PedidoDeReaperturaRequest(string? Reason);

    public sealed record DecisionDeReaperturaRequest(bool Approve, string? Reason);

    public sealed record OlvidadaRequest(Guid? WitnessUserPublicId, IReadOnlyList<ConteoDeMedioDto>? Means);

    public sealed record AjusteRequest(SessionAdjustmentKind Kind, Guid PaymentMeansPublicId, decimal Amount, string? Reason, Guid? SupportAttachmentPublicId);

    public sealed record SorpresivoRequest(Guid SessionPublicId, Guid? MinutesAttachmentPublicId, IReadOnlyList<ConteoDeMedioDto>? Means, Guid? WitnessUserPublicId);

    public sealed record AutorizacionRequest(Guid AttachmentPublicId);

    public sealed record ExplicacionRequest(string? Explanation);
}
