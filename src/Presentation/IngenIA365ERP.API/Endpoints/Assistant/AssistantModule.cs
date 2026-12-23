using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Assistant.Common;
using IngenIA365ERP.Application.Assistant.Conversaciones;
using IngenIA365ERP.Application.Assistant.Orquestacion;
using IngenIA365ERP.Application.Assistant.Uso;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Parameters.AddParameterVersion;
using IngenIA365ERP.Application.Common.Parameters.ListParameters;
using IngenIA365ERP.Domain.Assistant;
using IngenIA365ERP.Domain.Enums.Parameters;
using IngenIA365ERP.Domain.Platform;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Assistant;

/// <summary>
/// El asistente integrado (feature 041, plan §3.1): las conversaciones propias con <c>Assistant.Use</c> y el consumo con <c>Assistant.Admin</c>.
/// Preguntar responde con un flujo de eventos (<c>text/event-stream</c>); si la pregunta no se admite —apagado, tope, conversación ajena— sale el
/// sobre de error de siempre, antes de abrir el flujo.
/// </summary>
public sealed class AssistantModule : ICarterModule
{
    public const string Prefijo = "/api/assistant";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Prefijo)
            .WithTags("Asistente")
            .RequireAuthorization()
            .RequireModulo(ModulosHabilitables.Asistente)
            .AuditarIntentoDenegado(ModuloDeAuditoria.Assistant)
            .AddEndpointFilter<ErrorEnvelopeFilter>();

        g.MapGet("/status", async (ISender s, CancellationToken ct) => await s.Send(new GetAssistantStatusQuery(), ct))
            .WithName("Assistant_Status").RequirePermission(PermisosDelAsistente.Use);
        g.MapGet("/conversations", async (ISender s, CancellationToken ct) => await s.Send(new ListConversationsQuery(), ct))
            .WithName("Assistant_Conversations_List").RequirePermission(PermisosDelAsistente.Use);
        g.MapGet("/conversations/{id:guid}", async (Guid id, ISender s, CancellationToken ct) => await s.Send(new GetConversationQuery(id), ct))
            .WithName("Assistant_Conversations_Get").RequirePermission(PermisosDelAsistente.Use);
        g.MapPost("/conversations", async (ISender s, HttpContext http, CancellationToken ct) =>
                await s.Send(new StartConversationCommand { OperationKey = http.ClaveDeOperacion() }, ct))
            .ConClaveDeOperacion().WithName("Assistant_Conversations_Start").RequirePermission(PermisosDelAsistente.Use);
        g.MapDelete("/conversations/{id:guid}", async (Guid id, ISender s, HttpContext http, CancellationToken ct) =>
                await s.Send(new DeleteConversationCommand(id) { OperationKey = http.ClaveDeOperacion() }, ct))
            .ConClaveDeOperacion().WithName("Assistant_Conversations_Delete").RequirePermission(PermisosDelAsistente.Use);

        g.MapPost("/conversations/{id:guid}/messages", async (Guid id, PreguntaRequest b, ISender s, HttpContext http, CancellationToken ct) =>
            {
                var recibida = await s.Send(new AskAssistantCommand(id, b.Text, b.Screen?.Route) { OperationKey = http.ClaveDeOperacion() }, ct);
                if (recibida.IsFailure) return (object)recibida;
                var pantalla = new PantallaDelUsuario(b.Screen?.Route, b.Screen?.Title, b.Screen?.Query, b.Screen?.LastError);
                var flujo = s.CreateStream(new AnswerQuestionStream(id, recibida.Value.MessagePublicId, b.Text, pantalla, recibida.Value.Level, recibida.Value.Aviso), ct);
                return TypedResults.ServerSentEvents(ComoEventos(flujo, ct));
            })
            .ConClaveDeOperacion().WithName("Assistant_Messages_Ask").RequirePermission(PermisosDelAsistente.Use);

        g.MapPost("/messages/{id:guid}/rating", async (Guid id, CalificacionRequest b, ISender s, HttpContext http, CancellationToken ct) =>
                await s.Send(new RateAnswerCommand(id, b.Useful, b.Comment) { OperationKey = http.ClaveDeOperacion() }, ct))
            .ConClaveDeOperacion().WithName("Assistant_Messages_Rate").RequirePermission(PermisosDelAsistente.Use);

        g.MapGet("/usage", async (int year, int month, ISender s, CancellationToken ct) => await s.Send(new GetAssistantUsageQuery(year, month), ct))
            .WithName("Assistant_Usage").RequirePermission(PermisosDelAsistente.Admin);
        // Lo que la empresa decide de su asistente: las mismas vigencias de parámetros, con el permiso de quien lo administra.
        g.MapGet("/settings", async (ISender s, CancellationToken ct) => await s.Send(new ListParametersQuery(ParametrosDelAsistente.Modulo), ct))
            .WithName("Assistant_Settings").RequirePermission(PermisosDelAsistente.Admin);
        g.MapPost("/settings/{key}", async (string key, ParametroRequest b, ISender s, IDateTimeService reloj, HttpContext http, CancellationToken ct) =>
                await s.Send(new AddParameterVersionCommand(ParametrosDelAsistente.Modulo, key, ParameterScopeKind.None, null, null, b.Value ?? string.Empty,
                    reloj.HoyLocal, b.Reason ?? string.Empty, null) { OperationKey = http.ClaveDeOperacion() }, ct))
            .ConClaveDeOperacion().WithName("Assistant_Settings_Set").RequirePermission(PermisosDelAsistente.Admin);
    }

    /// <summary>Cada evento con su nombre; <c>object</c> para que se escriba con el tipo que tiene y no con el de la base.</summary>
    private static async IAsyncEnumerable<SseItem<object>> ComoEventos(IAsyncEnumerable<EventoDelAsistente> eventos, [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var evento in eventos.WithCancellation(ct)) yield return new SseItem<object>(evento, evento.Nombre);
    }

    public sealed record PreguntaRequest(string? Text, PantallaRequest? Screen);

    /// <param name="Query">La última consulta de informe que hizo esa pantalla, para poder explicarla.</param>
    public sealed record PantallaRequest(string? Route, string? Title, string? Query, string? LastError);

    public sealed record ParametroRequest(string? Value, string? Reason);

    public sealed record CalificacionRequest(bool Useful, string? Comment);
}
