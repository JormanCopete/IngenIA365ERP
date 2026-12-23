using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Common.Paging;
using IngenIA365ERP.Application.Treasury.Payables;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Treasury;

/// <summary>
/// Feature 039: los saldos a favor de proveedores (<c>/api/treasury/supplier-credits</c>): la lista con su origen y sus usos, aplicarlos a una factura o cuenta por
/// pagar del mismo proveedor y retirar una aplicación mientras el pago no haya salido. (nuevo)
/// </summary>
public class SupplierCreditsEndpoints : ICarterModule
{
    public const string Aplicar = "Treasury.Payables.ApplyCredit";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var g = TreasuryGroup.Grupo(app, "/supplier-credits", "Tesorería Cuentas por pagar");
        g.MapGet("/", async (Guid? person, bool? onlyAvailable, int? page, int? pageSize, ISender s, CancellationToken ct) =>
                await s.Send(new ListSupplierCreditsQuery(person, onlyAvailable ?? false, new PageRequest(page ?? 1, pageSize ?? 20)), ct))
            .WithName("Treasury_SupplierCredits_List")
            .RequirePermission(new AlgunPermiso(PayablesEndpoints.Ver, PayablesEndpoints.Administrar, PayablesEndpoints.Pagar, Aplicar));
        g.MapPost("/{id:guid}/applications", async (Guid id, AplicacionRequest b, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new ApplySupplierCreditCommand(id, b.Amount ?? 0m, b.PaymentOrderPublicId, b.CrossDocument) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Treasury_SupplierCredits_Apply").ConClaveDeOperacion().RequirePermission(Aplicar);
        g.MapPost("/applications/{id:guid}/reversal", async (Guid id, RetiroRequest b, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new ReverseSupplierCreditApplicationCommand(id, b.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Treasury_SupplierCredits_Reverse").ConClaveDeOperacion().RequirePermission(Aplicar);
    }

    public sealed record AplicacionRequest(decimal? Amount, Guid? PaymentOrderPublicId, string? CrossDocument);

    public sealed record RetiroRequest(string? Reason);
}
