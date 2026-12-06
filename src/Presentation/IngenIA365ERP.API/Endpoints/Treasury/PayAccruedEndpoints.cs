using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Egresos;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Treasury;

/// <summary>
/// Feature 034 (2026-12-04): pagar lo causado en una sola ventana. <c>setup</c> dice qué permisos faltan, <c>review</c> revisa sin grabar y el <c>POST</c>
/// crea las órdenes y el lote —y, si la persona puede, lo aprueba y lo deja enviado— todo o nada (con <c>Idempotency-Key</c>). La ruta pide pagar cuentas por
/// pagar; los demás permisos los exige la revisión. (nuevo)
/// </summary>
public class PayAccruedEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var g = TreasuryGroup.Grupo(app, "/pay-accrued", "Tesorería Pagar lo causado");
        g.MapGet("/setup", async (ISender s, CancellationToken ct) => await s.Send(new GetPayAccruedSetupQuery(), ct))
            .WithName("Treasury_PayAccrued_Setup").RequirePermission(DirectPaymentsEndpoints.Pagar);
        g.MapPost("/review", async (PagoDeLoCausadoInput body, ISender s, CancellationToken ct) => await s.Send(new ReviewPayAccruedQuery(body), ct))
            .WithName("Treasury_PayAccrued_Review").RequirePermission(DirectPaymentsEndpoints.Pagar);
        g.MapPost("/", async (PagoDeLoCausadoInput body, HttpContext http, ISender s, CancellationToken ct) =>
                await s.Send(new RegisterPayAccruedCommand(body) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Treasury_PayAccrued_Register").ConClaveDeOperacion().RequirePermission(DirectPaymentsEndpoints.Pagar);
    }
}
