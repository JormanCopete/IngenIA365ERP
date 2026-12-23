using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Filters.CentralIdentity;
using IngenIA365ERP.Application.Assistant.Plataforma;
using IngenIA365ERP.Application.Common.Models;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Saas;

/// <summary>
/// El asistente visto por el proveedor (feature 041, plan §5): aceptación, modelo, nivel, tope y tarifas. Sólo del maestro con segundo factor.
/// </summary>
public sealed class AssistantPlatformEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/saas/assistant")
            .WithTags("SaaS / Asistente")
            .RequireAuthorization()
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .AddEndpointFilter(async (contexto, siguiente) =>
            {
                var guarda = RequireMasterAdminAttribute.Check(contexto.HttpContext);
                return guarda.IsAllowed ? await siguiente(contexto) : Result.Failure(guarda.ErrorCode!, guarda.Message!);
            });

        g.MapGet("/", async (int year, int month, ISender s, CancellationToken ct) => await s.Send(new GetAssistantPlatformQuery(year, month), ct))
            .WithName("Saas_Assistant_Get");
        g.MapPost("/tenants/{tenantId:guid}/acceptances", async (Guid tenantId, AceptacionRequest b, ISender s, CancellationToken ct) =>
                await s.Send(new RegisterAssistantAcceptanceCommand(tenantId, b.TextVersion ?? "", b.AcceptedBy ?? "", b.AcceptedByRole ?? "", b.AcceptedOn), ct))
            .WithName("Saas_Assistant_Accept");
        g.MapPut("/tenants/{tenantId:guid}", async (Guid tenantId, ConfiguracionRequest b, ISender s, CancellationToken ct) =>
                await s.Send(new SetAssistantTenantSettingCommand(tenantId, b.Model ?? "", b.MaxLevel, b.HardMonthlyLimitUsd), ct))
            .WithName("Saas_Assistant_Configure");
        g.MapPost("/rates", async (AddAssistantModelRateCommand b, ISender s, CancellationToken ct) => await s.Send(b, ct))
            .WithName("Saas_Assistant_AddRate");
    }

    public sealed record AceptacionRequest(string? TextVersion, string? AcceptedBy, string? AcceptedByRole, DateOnly AcceptedOn);

    public sealed record ConfiguracionRequest(string? Model, int MaxLevel, decimal? HardMonthlyLimitUsd);
}
