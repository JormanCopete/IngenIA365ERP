using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Integration.Inbound;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Domain.Platform;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Integraciones;

/// <summary>
/// Feature 033 (FR-060 a FR-062): la administración de las integraciones de entrada desde el ERP, con la sesión de una persona. Clientes
/// con <c>Integration.Inbound.ManageClients</c>; lecturas con <c>.View</c>. Sin el módulo <c>INT</c> encendido, 403 <c>Module.NotEnabled</c>.
/// Las únicas respuestas que traen un secreto son las de generarlo, una vez.
/// </summary>
public sealed class IntegracionesAdminModule : ICarterModule
{
    public const string Prefijo = "/api/integraciones/admin";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Prefijo)
            .WithTags("Integraciones de entrada (administración)")
            .RequireAuthorization()
            .RequireModulo(ModulosHabilitables.IntegracionesEntrada)
            .AuditarIntentoDenegado(ModuloDeAuditoria.Integration)
            .AddEndpointFilter<ErrorEnvelopeFilter>();

        g.MapGet("/clients", async (ISender s, CancellationToken ct) => await s.Send(new ListInboundClientsQuery(), ct))
            .WithName("IntegracionesAdmin_Clients_List").RequirePermission(PermisosDeIntegracionEntrada.View);
        g.MapGet("/clients/{id:guid}", async (Guid id, ISender s, CancellationToken ct) => await s.Send(new GetInboundClientQuery(id), ct))
            .WithName("IntegracionesAdmin_Clients_Get").RequirePermission(PermisosDeIntegracionEntrada.View);

        g.MapPost("/clients", async (CrearClienteRequest b, ISender s, CancellationToken ct) =>
            {
                var r = await s.Send(new CreateInboundClientCommand(b.Name ?? "", b.NoticePolicy, b.PaymentMeansPublicId, b.Scopes ?? InboundScopes.All,
                    b.AllowedIps, b.RateLimitPerMinute ?? 120, b.ResponsibleUserPublicId), ct);
                return r.IsSuccess ? Results.Created($"{Prefijo}/clients/{r.Value.ClientPublicId}", r.Value) : (object)r;
            })
            .WithName("IntegracionesAdmin_Clients_Create").RequirePermission(PermisosDeIntegracionEntrada.ManageClients);

        g.MapPut("/clients/{id:guid}", async (Guid id, ActualizarClienteRequest b, ISender s, CancellationToken ct) =>
                await s.Send(new UpdateInboundClientCommand(id, b.Name ?? "", b.NoticePolicy, b.PaymentMeansPublicId, b.Scopes, b.AllowedIps,
                    b.RateLimitPerMinute, b.WebhookUrl, b.WebhookEvents, b.AllowedKinds, b.CollectionPaymentMeansPublicId,
                    b.ResponsibleUserPublicId), ct))
            .WithName("IntegracionesAdmin_Clients_Update").RequirePermission(PermisosDeIntegracionEntrada.ManageClients);

        g.MapPost("/clients/{id:guid}/status", async (Guid id, EstadoRequest b, ISender s, CancellationToken ct) =>
                await s.Send(new SetInboundClientStatusCommand(id, b.Status, b.Reason ?? ""), ct))
            .WithName("IntegracionesAdmin_Clients_Status").RequirePermission(PermisosDeIntegracionEntrada.ManageClients);

        g.MapPost("/clients/{id:guid}/secrets", async (Guid id, ISender s, CancellationToken ct) => await s.Send(new RotateInboundClientSecretCommand(id), ct))
            .WithName("IntegracionesAdmin_Clients_RotateSecret").RequirePermission(PermisosDeIntegracionEntrada.ManageClients);

        g.MapDelete("/clients/{id:guid}/secrets/{secretId:guid}", async (Guid id, Guid secretId, ISender s, CancellationToken ct) =>
                await s.Send(new RevokeInboundClientSecretCommand(id, secretId), ct))
            .WithName("IntegracionesAdmin_Clients_RevokeSecret").RequirePermission(PermisosDeIntegracionEntrada.ManageClients);

        g.MapPost("/clients/{id:guid}/webhook-secret", async (Guid id, ISender s, CancellationToken ct) =>
            {
                var r = await s.Send(new GenerateInboundWebhookSecretCommand(id), ct);
                return r.IsSuccess ? Results.Ok(new { secret = r.Value }) : (object)r;
            })
            .WithName("IntegracionesAdmin_Clients_WebhookSecret").RequirePermission(PermisosDeIntegracionEntrada.ManageClients);

        g.MapPut("/clients/{id:guid}/service-mappings", async (Guid id, EquivalenciasRequest b, ISender s, CancellationToken ct) =>
                await s.Send(new SetInboundServiceMappingsCommand(id, b.Mappings ?? []), ct))
            .WithName("IntegracionesAdmin_Clients_ServiceMappings").RequirePermission(PermisosDeIntegracionEntrada.ManageClients);

        g.MapGet("/transactions", async (Guid? client, DateTime? desde, DateTime? hasta, string? estado, string? buscar, int? pagina, int? tamano,
                ISender s, CancellationToken ct) =>
                await s.Send(new ListInboundTransactionsQuery(client, desde, hasta, estado, buscar, pagina ?? 1, tamano ?? 50), ct))
            .WithName("IntegracionesAdmin_Transactions_List").RequirePermission(PermisosDeIntegracionEntrada.View);

        g.MapGet("/transactions/{id:guid}", async (Guid id, ISender s, CancellationToken ct) =>
                await s.Send(new GetInboundTransactionQuery(null, null, id), ct))
            .WithName("IntegracionesAdmin_Transactions_Get").RequirePermission(PermisosDeIntegracionEntrada.View);

        // I2 (FR-041, FR-042): corregir y reprocesar lo que está en revisión o detenido, con motivo.
        g.MapPost("/transactions/{id:guid}/correction", async (Guid id, CorreccionRequest b, ISender s, CancellationToken ct) =>
                await s.Send(new CorrectInboundTransactionCommand(id, b.VehiculoReferencia, b.PlacaExterno, b.Servicio, b.Reason ?? string.Empty), ct))
            .WithName("IntegracionesAdmin_Transactions_Correct").RequirePermission(PermisosDeIntegracionEntrada.Reprocess);
        g.MapPost("/transactions/{id:guid}/reprocess", async (Guid id, MotivoRequest b, ISender s, CancellationToken ct) =>
                await s.Send(new ReprocessInboundTransactionCommand(id, b.Reason ?? string.Empty), ct))
            .WithName("IntegracionesAdmin_Transactions_Reprocess").RequirePermission(PermisosDeIntegracionEntrada.Reprocess);

        // I4 (FR-042, FR-043): «Enviar prueba» del webhook (firmado, en el momento, sin guardar) y reenvío de una entrega, con motivo.
        g.MapPost("/clients/{id:guid}/webhook-test", async (Guid id, ISender s, CancellationToken ct) =>
                await s.Send(new SendInboundWebhookTestCommand(id), ct))
            .WithName("IntegracionesAdmin_Clients_WebhookTest").RequirePermission(PermisosDeIntegracionEntrada.ManageClients);
        g.MapPost("/webhooks/{id:guid}/resend", async (Guid id, MotivoRequest b, ISender s, CancellationToken ct) =>
                await s.Send(new ResendInboundWebhookCommand(id, b.Reason ?? string.Empty), ct))
            .WithName("IntegracionesAdmin_Webhooks_Resend").RequirePermission(PermisosDeIntegracionEntrada.Reprocess);
    }

    public sealed record CorreccionRequest(string? VehiculoReferencia, string? PlacaExterno, string? Servicio, string? Reason);

    public sealed record MotivoRequest(string? Reason);

    public sealed record CrearClienteRequest(string? Name, InboundNoticePolicy NoticePolicy, Guid? PaymentMeansPublicId, InboundScopes? Scopes,
        string? AllowedIps, int? RateLimitPerMinute, Guid? ResponsibleUserPublicId = null);

    public sealed record ActualizarClienteRequest(string? Name, InboundNoticePolicy NoticePolicy, Guid? PaymentMeansPublicId, InboundScopes Scopes,
        string? AllowedIps, int RateLimitPerMinute, string? WebhookUrl, InboundWebhookEvents WebhookEvents, InboundKinds? AllowedKinds = null,
        Guid? CollectionPaymentMeansPublicId = null, Guid? ResponsibleUserPublicId = null);

    public sealed record EstadoRequest(InboundClientStatus Status, string? Reason);

    public sealed record EquivalenciasRequest(IReadOnlyList<EquivalenciaInput>? Mappings);
}
