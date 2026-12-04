using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Egresos;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Treasury;

/// <summary>
/// Feature 034 (D-03): el egreso directo como una sola operación. <c>setup</c> da lo que la pantalla necesita (tipos de comprobante permitidos, cuentas por
/// pagar y de retención), <c>review</c> revisa sin grabar y el <c>POST</c> registra todo o nada (con <c>Idempotency-Key</c>). La ruta pide pagar cuentas por
/// pagar; los demás permisos de cada paso los exige la revisión. (nuevo)
/// </summary>
public class DirectPaymentsEndpoints : ICarterModule
{
    public const string Pagar = "Treasury.Payables.Pay";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var g = TreasuryGroup.Grupo(app, "/direct-payments", "Tesorería Egreso directo");
        g.MapGet("/setup", async (ISender s, CancellationToken ct) => await s.Send(new GetDirectPaymentSetupQuery(), ct))
            .WithName("Treasury_DirectPayments_Setup").RequirePermission(Pagar);
        g.MapPost("/review", async (EgresoDirectoInput body, ISender s, CancellationToken ct) => await s.Send(new ReviewDirectPaymentQuery(body), ct))
            .WithName("Treasury_DirectPayments_Review").RequirePermission(Pagar);
        g.MapPost("/", async (EgresoDirectoInput body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new RegisterDirectPaymentCommand(body) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Treasury_DirectPayments_Register").ConClaveDeOperacion().RequirePermission(Pagar);
    }
}
