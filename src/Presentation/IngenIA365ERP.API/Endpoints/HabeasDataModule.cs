using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Compliance.HabeasData;
using IngenIA365ERP.Application.Compliance.HabeasData.AcceptConsent;
using IngenIA365ERP.Application.Compliance.HabeasData.Authorizations;
using IngenIA365ERP.Application.Compliance.HabeasData.PublishPolicyVersion;
using IngenIA365ERP.Application.Compliance.HabeasData.Queries;
using IngenIA365ERP.Application.Compliance.HabeasData.RevokeConsent;
using IngenIA365ERP.Domain.Enums.Compliance;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace IngenIA365ERP.API.Endpoints;

/// <summary>
/// T129 — Endpoints REST de habeas data (US7, Ley 1581/2012 CO).
///
/// <para>
/// Dos sub-recursos: <c>/policies</c> (versiones) y <c>/consents</c>
/// (consentimientos por titular). Cada operación exige el permiso
/// específico catalogado en T066 (<c>Compliance.HabeasData.*</c>).
/// </para>
/// </summary>
public sealed class HabeasDataModule : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var policies = app.MapGroup("/api/compliance/habeas-data/policies")
            .WithTags("Compliance / Habeas Data")
            .RequireAuthorization()
            .AddEndpointFilter<ErrorEnvelopeFilter>();

        policies.MapGet("/", ListPoliciesAsync)
            .WithName("HabeasData_ListPolicies")
            .RequirePermission("Compliance.HabeasData.ViewHistory");

        // Feature 012 (T46, T175): la política que el POS y Compras muestran al crear una persona. La pide quien crea
        // personas, no quien administra el registro de consentimientos. Sin política publicada, 404 Generic.NotFound.
        policies.MapGet("/current", CurrentPolicyAsync)
            .WithName("HabeasData_CurrentPolicy")
            .RequirePermission("Core.People.Create");

        policies.MapGet("/{publicId:guid}", GetPolicyAsync)
            .WithName("HabeasData_GetPolicy")
            .RequirePermission("Compliance.HabeasData.ViewHistory");

        policies.MapPost("/", PublishAsync)
            .WithName("HabeasData_PublishPolicy")
            .RequirePermission("Compliance.HabeasData.Publish");

        // 2026-11-24 (pedido del dueño): la misma política para varias finalidades en un paso, una versión por finalidad.
        policies.MapPost("/several", async ([FromBody] PublishPoliciesBody body, ISender sender, CancellationToken ct) =>
                await sender.Send(new PublishPolicyVersionsCommand(body.Title, body.ContentMarkdown, body.EffectiveFrom, body.Purposes ?? []), ct))
            .WithName("HabeasData_PublishPolicies")
            .RequirePermission("Compliance.HabeasData.Publish");

        var consents = app.MapGroup("/api/compliance/habeas-data/consents")
            .WithTags("Compliance / Habeas Data")
            .RequireAuthorization()
            .AddEndpointFilter<ErrorEnvelopeFilter>();

        // Feature 013 (T0086): las rutas por Id interno quedan en desuso (Principio VI); las nuevas van por personPublicId en
        // /authorizations y la revocación es una solicitud del titular (/api/compliance/data-subject-requests, contracts/api.md §22.2).
        consents.MapPost("/accept", AcceptAsync)
            .WithName("HabeasData_AcceptConsent")
            .RequirePermission("Compliance.HabeasData.RecordConsent");

        consents.MapPost("/revoke", RevokeAsync)
            .WithName("HabeasData_RevokeConsent")
            .WithMetadata(new ObsoleteAttribute(EnDesuso))
            .RequirePermission("Compliance.HabeasData.Revoke");

        consents.MapGet("/history/{personId:int}", HistoryAsync)
            .WithName("HabeasData_History")
            .WithMetadata(new ObsoleteAttribute(EnDesuso))
            .RequirePermission("Compliance.HabeasData.ViewHistory");

        // Feature 013 (T69 a, T0086; contracts/api.md §22.2): autorizaciones por finalidad y por PublicId.
        var autorizaciones = app.MapGroup("/api/compliance/habeas-data/authorizations")
            .WithTags("Compliance / Habeas Data")
            .RequireAuthorization()
            .AddEndpointFilter<ErrorEnvelopeFilter>();

        autorizaciones.MapGet("/", async ([FromQuery] Guid? personPublicId, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListDataAuthorizationsQuery(personPublicId ?? Guid.Empty), ct))
            .WithName("HabeasData_ListAuthorizations")
            .RequirePermission("Compliance.HabeasData.ViewHistory");

        // Feature 039: qué autorizaciones tiene y cuáles faltan, sin la historia; también para quien sólo registra (en el alta del asociado, la cuenta o la
        // solicitud de crédito).
        autorizaciones.MapGet("/status", async ([FromQuery] Guid? personPublicId, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetDataAuthorizationStatusQuery(personPublicId ?? Guid.Empty), ct))
            .WithName("HabeasData_AuthorizationStatus")
            .RequirePermission(new AlgunPermiso("Compliance.HabeasData.ViewHistory", "Compliance.HabeasData.RecordConsent"));

        autorizaciones.MapPost("/", async ([FromBody] RecordAuthorizationBody body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var r = await sender.Send(new RecordDataAuthorizationCommand(
                    body.PersonPublicId, body.Purpose, body.ContactChannel, body.PolicyVersionPublicId, body.EvidenceAttachmentPublicId,
                    body.Origin ?? DataAuthorizationOrigin.PersonRegistration, body.GrantedAt,
                    body.Decision ?? DecisionDeAutorizacion.Accepted, body.Notes)
                {
                    OperationKey = http.ClaveDeOperacion(),
                }, ct);
                return r.IsSuccess ? (object)Results.Created($"/api/compliance/habeas-data/authorizations?personPublicId={body.PersonPublicId}", new { publicId = r.Value }) : r;
            })
            .WithName("HabeasData_RecordAuthorization")
            .ConClaveDeOperacion()
            .RequirePermission("Compliance.HabeasData.RecordConsent");

        // 2026-11-24 (pedido del dueño): la autorización general, una decisión por finalidad en un paso; la respuesta dice lo que quedó por fuera.
        autorizaciones.MapPost("/general", async ([FromBody] RecordGeneralAuthorizationBody body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new RecordGeneralDataAuthorizationCommand(
                    body.PersonPublicId, body.EvidenceAttachmentPublicId, body.Origin ?? DataAuthorizationOrigin.PersonRegistration, body.GrantedAt,
                    body.Decision ?? DecisionDeAutorizacion.Accepted, body.Notes)
                {
                    OperationKey = http.ClaveDeOperacion(),
                }, ct))
            .WithName("HabeasData_RecordGeneralAuthorization")
            .ConClaveDeOperacion()
            .RequirePermission("Compliance.HabeasData.RecordConsent");
    }

    private const string EnDesuso = "En desuso desde la feature 013 (Principio VI): use /api/compliance/habeas-data/authorizations por personPublicId y, para revocar, una solicitud del titular.";

    private static async Task<object?> ListPoliciesAsync(ISender sender, CancellationToken ct) =>
        await sender.Send(new ListPoliciesQuery(), ct);

    private static async Task<object?> CurrentPolicyAsync(ISender sender, CancellationToken ct) =>
        await sender.Send(new GetCurrentPolicyQuery(), ct);

    private static async Task<object?> GetPolicyAsync(
        Guid publicId, ISender sender, CancellationToken ct) =>
        await sender.Send(new GetPolicyByPublicIdQuery(publicId), ct);

    private static async Task<object?> PublishAsync(
        [FromBody] PublishPolicyBody body, ISender sender, CancellationToken ct) =>
        await sender.Send(new PublishPolicyVersionCommand(
            body.Title, body.ContentMarkdown, body.EffectiveFrom, body.Purpose ?? DataAuthorizationPurpose.GeneralTreatment), ct);

    private static async Task<object?> AcceptAsync(
        [FromBody] AcceptConsentBody body, ISender sender, CancellationToken ct) =>
        await sender.Send(new AcceptConsentCommand(body.PersonId, body.Channel, body.Notes), ct);

    private static async Task<object?> RevokeAsync(
        [FromBody] RevokeConsentBody body, ISender sender, CancellationToken ct) =>
        await sender.Send(new RevokeConsentCommand(body.PersonId, body.Notes), ct);

    private static async Task<object?> HistoryAsync(
        int personId, ISender sender, CancellationToken ct) =>
        await sender.Send(new ListHabeasDataHistoryQuery(personId), ct);
}

/// <summary>
/// La versión de la política (feature 013, US2, bloque 6C): <c>purpose</c> es la finalidad que cubre (sin ella, el tratamiento general). Hasta el
/// 2026-10-10 la ruta no la reenviaba y toda versión publicada era de tratamiento general: ninguna autorización de estudio del crédito ni de
/// consulta a centrales se podía registrar (<c>Compliance.HabeasData.NoCurrentPolicy</c>).
/// </summary>
public sealed record PublishPolicyBody(
    string Title, string ContentMarkdown, DateTime EffectiveFrom, DataAuthorizationPurpose? Purpose = null);

public sealed record AcceptConsentBody(int PersonId, string Channel, string? Notes);

public sealed record RevokeConsentBody(int PersonId, string? Notes);

/// <summary>La misma política para varias finalidades (2026-11-24): <c>purposes</c> lleva al menos una.</summary>
public sealed record PublishPoliciesBody(
    string Title, string ContentMarkdown, DateTime EffectiveFrom, IReadOnlyList<DataAuthorizationPurpose>? Purposes);

/// <summary>El cuerpo de la autorización general (2026-11-24): sin finalidad ni canal, porque las cubre todas.</summary>
public sealed record RecordGeneralAuthorizationBody(
    Guid PersonPublicId,
    Guid? EvidenceAttachmentPublicId,
    DataAuthorizationOrigin? Origin,
    DateTime GrantedAt,
    DecisionDeAutorizacion? Decision,
    string? Notes);

/// <summary>Feature 013 (contracts/api.md §22.2): el cuerpo de una autorización por finalidad.</summary>
public sealed record RecordAuthorizationBody(
    Guid PersonPublicId,
    DataAuthorizationPurpose Purpose,
    DataAuthorizationChannel? ContactChannel,
    Guid? PolicyVersionPublicId,
    Guid? EvidenceAttachmentPublicId,
    DataAuthorizationOrigin? Origin,
    DateTime GrantedAt,
    DecisionDeAutorizacion? Decision,
    string? Notes);
