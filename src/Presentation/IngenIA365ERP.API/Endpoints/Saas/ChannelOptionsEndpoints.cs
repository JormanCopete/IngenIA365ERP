using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Filters.CentralIdentity;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Platform.ChannelOptions;
using IngenIA365ERP.Domain.Enums.Channel;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Saas;

/// <summary>
/// Lo que la plataforma decide de Cuenta365 (feature 039, FR-014, FR-018, FR-078; contracts/opciones.md §C): qué opciones tiene disponibles
/// cada cooperativa, qué funciones, enlaces y páginas van en las zonas pública y personal, y sus textos legales. Sólo del maestro con segundo factor
/// (<see cref="RequireMasterAdminAttribute.Check"/>, sin código de permiso). No escribe en la base de ninguna cooperativa.
/// </summary>
public sealed class ChannelOptionsEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var disponibles = Grupo(app, "/api/saas/tenants/{tenantId:guid}/channel-options");
        disponibles.MapGet("/", async (Guid tenantId, ISender s, CancellationToken ct) => await s.Send(new GetTenantChannelOptionsQuery(tenantId), ct))
            .WithName("Saas_TenantChannelOptions_List");
        disponibles.MapPut("/{code}", async (Guid tenantId, string code, DisponibilidadRequest body, ISender s, CancellationToken ct) =>
                SinContenido(await s.Send(new SetTenantChannelOptionCommand(tenantId, code, body.Available, body.Reason ?? string.Empty), ct)))
            .WithName("Saas_TenantChannelOptions_Set");

        var plataforma = Grupo(app, "/api/saas/channel-platform-options");
        plataforma.MapGet("/", async (ISender s, CancellationToken ct) => await s.Send(new ListChannelPlatformOptionsQuery(), ct))
            .WithName("Saas_ChannelPlatformOptions_List");
        plataforma.MapPut("/{id:guid}", async (Guid id, OpcionDePlataformaRequest body, ISender s, CancellationToken ct) =>
                SinContenido(await s.Send(new SaveChannelPlatformOptionCommand(id, body.Zone, body.Kind, body.Name ?? string.Empty, body.Icon ?? string.Empty,
                    body.Url, body.Content, body.SortOrder, body.IsActive, string.IsNullOrWhiteSpace(body.Code) ? null : body.Code.Trim()), ct)))
            .WithName("Saas_ChannelPlatformOptions_Save");
        plataforma.MapDelete("/{id:guid}", async (Guid id, ISender s, CancellationToken ct) =>
                SinContenido(await s.Send(new DeleteChannelPlatformOptionCommand(id), ct)))
            .WithName("Saas_ChannelPlatformOptions_Delete");

        // M2: los textos legales de la plataforma. La versión va en la ruta: publicar dos veces lo mismo no crea dos versiones.
        var textos = Grupo(app, "/api/saas/channel-platform-legal-texts");
        textos.MapGet("/", async (ISender s, CancellationToken ct) => await s.Send(new ListChannelPlatformLegalTextsQuery(), ct))
            .WithName("Saas_ChannelPlatformLegalTexts_List");
        textos.MapPut("/{kind}/{version:int}", async (LegalTextKind kind, int version, TextoLegalDePlataformaRequest body, ISender s, CancellationToken ct) =>
                SinContenido(await s.Send(new PublishChannelPlatformLegalTextCommand(kind, version, body.Content ?? string.Empty), ct)))
            .WithName("Saas_ChannelPlatformLegalTexts_Publish");
    }

    private static object SinContenido(Result r) => r.IsSuccess ? Results.NoContent() : r;

    private static RouteGroupBuilder Grupo(IEndpointRouteBuilder app, string prefijo) =>
        app.MapGroup(prefijo)
            .WithTags("SaaS / Cuenta365")
            .RequireAuthorization()
            .AddEndpointFilter<ErrorEnvelopeFilter>()
            .AddEndpointFilter(async (contexto, siguiente) =>
            {
                var guarda = RequireMasterAdminAttribute.Check(contexto.HttpContext);
                return guarda.IsAllowed ? await siguiente(contexto) : Result.Failure(guarda.ErrorCode!, guarda.Message!);
            });

    public sealed record DisponibilidadRequest(bool Available, string? Reason);

    public sealed record OpcionDePlataformaRequest(ChannelOptionZone Zone, ChannelOptionKind Kind, string? Name, string? Icon, string? Url, string? Content,
        int SortOrder, bool IsActive, string? Code = null);

    public sealed record TextoLegalDePlataformaRequest(string? Content);
}
