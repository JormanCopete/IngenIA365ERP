using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Lending.Accrual;
using IngenIA365ERP.Application.Lending.Ledger;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Lending;

/// <summary>
/// La integridad del libro de Cartera (feature 013, US4, T0506; contracts/api.md §16.5; T33): <c>POST /integrity/verify</c> compara, crédito por
/// crédito y día por día hasta su marca (o hasta <c>upTo</c>), el libro con la reconstrucción, sobre los créditos pedidos, una muestra o todos
/// (<c>Lending.Integrity.Verify</c>). Es una consulta por POST: <b>sin clave</b> (api.md §1.5), no corrige nada, y una diferencia levanta
/// <c>Cartera.LibroDescuadrado</c>. La ruta sólo reenvía al <see cref="ISender"/>. (nuevo)
/// <para>
/// 2026-12-11 (decisión del dueño): <c>POST /integrity/default-rate-corrections</c> es soporte del administrador de Cartera
/// (<c>Lending.Integrity.CorrectDefaultRate</c>): corrige la tasa de mora fija de unos créditos vivos desde una fecha valor y causa la mora que faltó
/// (<see cref="CorrectDefaultRateCommand"/>). Corre en la petición y responde 200 con la corrida; repetirla no duplica nada. Sin pantalla.
/// </para>
/// </summary>
public class IntegrityEndpoints : ICarterModule
{
    public const string Verificar = "Lending.Integrity.Verify";
    public const string CorregirMora = "Lending.Integrity.CorrectDefaultRate";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var integridad = LendingGroup.Grupo(app, "/integrity", "Cartera Integridad");

        integridad.MapPost("/verify", async (VerificacionRequest? body, ISender sender, CancellationToken ct) =>
            {
                var pedido = body ?? new VerificacionRequest();
                return await sender.Send(new VerifyLendingLedgerIntegrityQuery(pedido.LoanPublicIds, pedido.SampleSize, pedido.UpTo), ct);
            })
            .WithName("Lending_Integrity_Verify")
            .RequirePermission(Verificar);

        integridad.MapPost("/default-rate-corrections", async (CorreccionDeMoraRequest body, ISender sender, CancellationToken ct) =>
                await sender.Send(new CorrectDefaultRateCommand(body.LoanPublicIds, body.LoanNumbers, body.CreditLineCode, body.DefaultRate, body.FromDate,
                    body.Reason ?? string.Empty), ct))
            .WithName("Lending_Integrity_CorrectDefaultRate")
            .ConClaveDeOperacion()
            .RequirePermission(CorregirMora);
    }

    /// <summary><c>{ loanPublicIds?[], sampleSize?, upTo? }</c> (§16.5).</summary>
    /// <summary>
    /// <c>{ loanPublicIds?[], loanNumbers?[], creditLineCode?, defaultRate, fromDate, reason }</c>: los créditos (al menos uno de los tres), la mora EA como
    /// fracción (0.268242 = 26,8242 %), la fecha valor desde la que rige y el motivo.
    /// </summary>
    public sealed record CorreccionDeMoraRequest(IReadOnlyList<Guid>? LoanPublicIds, IReadOnlyList<string>? LoanNumbers, string? CreditLineCode,
        decimal DefaultRate, DateOnly FromDate, string? Reason);

    public sealed record VerificacionRequest(IReadOnlyList<Guid>? LoanPublicIds = null, int? SampleSize = null, DateOnly? UpTo = null);
}
