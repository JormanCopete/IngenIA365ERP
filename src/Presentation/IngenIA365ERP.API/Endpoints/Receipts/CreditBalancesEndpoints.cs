using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Receipts.CreditBalances;
using IngenIA365ERP.Application.Receipts.Reversals;
using IngenIA365ERP.Application.Receipts.Voidings;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Receipts;

/// <summary>Los saldos a favor de pagadores y el saldo a favor de Cartera devuelto por el recaudador (feature 015, US5, T0180; api.md §4). (nuevo)</summary>
public class CreditBalancesEndpoints : ICarterModule
{
    public const string Ver = "Receipts.CreditBalances.View";
    public const string Resolver = "Receipts.CreditBalances.Resolve";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var g = ReceiptsGroup.Grupo(app, "/payer-credit-balances", "Recaudo Saldos a favor");
        g.MapGet("/", async (PayerCreditBalanceState? state, Guid? person, bool? advances, ISender s, CancellationToken ct) =>
                await s.Send(new ListPayerCreditBalancesQuery(state, person, advances ?? true), ct))
            .WithName("Receipts_PayerCreditBalances_List").RequirePermission(new AlgunPermiso(Ver, Resolver));
        g.MapPost("/{id:guid}/refund-by-order", async (Guid id, DevolucionRequest body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new RefundPayerCreditBalanceByOrderCommand(id, body.Amount, body.PersonBankAccountPublicId, body.Form ?? "Transfer")
                {
                    OperationKey = http.ClaveDeOperacion(),
                }, ct))
            .WithName("Receipts_PayerCreditBalances_RefundByOrder").ConClaveDeOperacion().RequirePermission(Resolver);
        g.MapPost("/{id:guid}/apply", async (Guid id, AplicacionRequest body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new ApplyPayerCreditBalanceCommand(id, body.Amount, body.ReceiptPublicId) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_PayerCreditBalances_Apply").ConClaveDeOperacion().RequirePermission(Resolver);

        // 2026-11-23 (pedido del dueño): lo recaudado para terceros por tercero, concepto y documento cruce, con sus pagos.
        var terceros = ReceiptsGroup.Grupo(app, "/third-party-collections", "Recaudo para terceros");
        terceros.MapGet("/", async (DateOnly? from, DateOnly? to, Guid? thirdParty, ISender s, CancellationToken ct) =>
                await s.Send(new IngenIA365ERP.Application.Receipts.Reports.ListThirdPartyCollectionsQuery(from, to, thirdParty), ct))
            .WithName("Receipts_ThirdPartyCollections_List").RequirePermission(Reports.ReceiptsReportsEndpoints.PermisoDeVer);

        var cartera = ReceiptsGroup.Grupo(app, "/lending-credit-balances", "Recaudo Saldos a favor");
        cartera.MapPost("/refund-by-order", async (RefundLendingCreditBalanceByOrderCommand body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(body with { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_LendingCreditBalances_RefundByOrder").ConClaveDeOperacion().RequirePermission(Resolver);
        // Feature 031 (FR-007): el saldo a favor de un crédito pasa a saldo a favor de su deudor en Recaudo, para usarlo en la caja.
        cartera.MapPost("/to-payer-balance", async (MoveLendingCreditBalanceToPayerCommand body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(body with { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Receipts_LendingCreditBalances_ToPayerBalance").ConClaveDeOperacion().RequirePermission(Resolver);
    }

    public sealed record DevolucionRequest(decimal Amount, Guid? PersonBankAccountPublicId, string? Form);

    public sealed record AplicacionRequest(decimal Amount, Guid ReceiptPublicId);
}
