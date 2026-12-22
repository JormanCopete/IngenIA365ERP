using System.Text.Json;
using FluentValidation;
using IngenIA365ERP.Application.Assistant.Common;
using IngenIA365ERP.Application.Assistant.Orquestacion;
using IngenIA365ERP.Application.Assistant.Uso;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Assistant;
using IngenIA365ERP.Domain.Entities.Assistant;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Assistant.Conversaciones;

/// <summary>Lo que el panel necesita para mostrarse (FR-005, FR-060): si está encendido, hasta dónde llega y cuántas preguntas quedan.</summary>
public sealed record GetAssistantStatusQuery : IRequest<Result<AssistantStatusDto>>;

/// <param name="Aviso">Por qué responde en un nivel menor o no responde; nulo si no hay límite.</param>
public sealed record AssistantStatusDto(bool Encendido, bool Disponible, int Nivel, int PreguntasRestantes, bool GuardaTexto, string? Aviso);

public sealed class GetAssistantStatusQueryHandler(LectorDeSituacionDelAsistente situacion) : IRequestHandler<GetAssistantStatusQuery, Result<AssistantStatusDto>>
{
    public async Task<Result<AssistantStatusDto>> Handle(GetAssistantStatusQuery request, CancellationToken ct)
    {
        var leida = await situacion.LeerAsync(ct);
        if (leida.IsFailure) return Result.Failure<AssistantStatusDto>(leida.Error);
        var s = leida.Value;
        var aviso = s.Decision.Limite == LimiteDelAsistente.Ninguno ? null
            : s.Decision.Responde ? "La empresa llegó al tope del mes: el asistente sigue guiando, pero no lee informes."
            : ErroresDelAsistente.Limite(s.Decision.Limite, s.Uso.PreguntasPorDia).Message;
        return Result.Success(new AssistantStatusDto(s.Encendido, s.ModeloDisponible, s.Decision.Nivel,
            Math.Max(0, s.Uso.PreguntasPorDia - s.Uso.PreguntasDeHoy), s.GuardarTexto, aviso));
    }
}

/// <summary>Las conversaciones propias, de la más reciente a la más vieja.</summary>
public sealed record ListConversationsQuery : IRequest<Result<IReadOnlyList<ConversationSummaryDto>>>;

public sealed record ConversationSummaryDto(Guid PublicId, string Titulo, DateTime UltimoMensaje, int Mensajes);

public sealed class ListConversationsQueryHandler(IApplicationDbContext db, IActorActual actor)
    : IRequestHandler<ListConversationsQuery, Result<IReadOnlyList<ConversationSummaryDto>>>
{
    private const int Cuantas = 30;

    public async Task<Result<IReadOnlyList<ConversationSummaryDto>>> Handle(ListConversationsQuery request, CancellationToken ct)
    {
        if ((await actor.ObtenerAsync(ct)).UserId is not { } usuario) return Result.Failure<IReadOnlyList<ConversationSummaryDto>>(ErroresDelAsistente.SinUsuario());
        // Sin título no hay texto que volver a leer: se depuró o la empresa no lo guarda.
        var filas = await db.AssistantConversations.AsNoTracking().Where(c => c.UserId == usuario && c.Title != null)
            .OrderByDescending(c => c.LastMessageAt).Take(Cuantas)
            .Select(c => new ConversationSummaryDto(c.PublicId, c.Title!, c.LastMessageAt, c.MessageCount)).ToListAsync(ct);
        return Result.Success<IReadOnlyList<ConversationSummaryDto>>(filas);
    }
}

/// <summary>Una conversación propia con sus mensajes.</summary>
public sealed record GetConversationQuery(Guid ConversationPublicId) : IRequest<Result<ConversationDto>>;

public sealed record ConversationDto(Guid PublicId, string? Titulo, IReadOnlyList<ConversationMessageDto> Mensajes);

/// <param name="DeLaPersona">Verdadero, la pregunta; falso, la respuesta del asistente.</param>
/// <param name="Util">La calificación: útil, no útil o sin calificar.</param>
public sealed record ConversationMessageDto(
    Guid PublicId, bool DeLaPersona, string? Texto, DateTime Cuando, IReadOnlyList<FuenteDelAsistente> Fuentes, bool Dudosa, bool Cortada, bool? Util);

public sealed class GetConversationQueryValidator : AbstractValidator<GetConversationQuery>
{
    public GetConversationQueryValidator() => RuleFor(x => x.ConversationPublicId).NotEmpty();
}

public sealed class GetConversationQueryHandler(IApplicationDbContext db, IActorActual actor) : IRequestHandler<GetConversationQuery, Result<ConversationDto>>
{
    public async Task<Result<ConversationDto>> Handle(GetConversationQuery request, CancellationToken ct)
    {
        var usuario = (await actor.ObtenerAsync(ct)).UserId;
        var conversacion = await db.AssistantConversations.AsNoTracking()
            .FirstOrDefaultAsync(c => c.PublicId == request.ConversationPublicId && usuario != null && c.UserId == usuario, ct);
        if (conversacion is null) return Result.Failure<ConversationDto>(ErroresDelAsistente.ConversacionNoEncontrada());

        var mensajes = await db.AssistantMessages.AsNoTracking().Where(m => m.ConversationId == conversacion.Id).OrderBy(m => m.Sequence).ToListAsync(ct);
        var ids = mensajes.Select(m => m.Id).ToList();
        var calificaciones = await db.AssistantFeedback.AsNoTracking().Where(f => ids.Contains(f.MessageId)).ToDictionaryAsync(f => f.MessageId, f => f.Rating, ct);
        return Result.Success(new ConversationDto(conversacion.PublicId, conversacion.Title, mensajes.Select(m => new ConversationMessageDto(
            m.PublicId, m.Role == AssistantRole.User, m.Text, m.CreatedAt, AnswerQuestionStreamHandler.Fuentes(m.SourcesJson), m.IsDoubtful,
            m.StopReason is AssistantStopReason.Cancelled or AssistantStopReason.MaxTokens,
            calificaciones.TryGetValue(m.Id, out var c) ? c == AssistantRating.Useful : null)).ToList()));
    }
}

/// <summary>Borra una conversación propia (FR-074): baja lógica de la conversación y su texto vacío; quedan las cifras de uso.</summary>
public sealed record DeleteConversationCommand(Guid ConversationPublicId) : IRequest<Result>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class DeleteConversationCommandValidator : AbstractValidator<DeleteConversationCommand>
{
    public DeleteConversationCommandValidator() => RuleFor(x => x.ConversationPublicId).NotEmpty();
}

public sealed class DeleteConversationCommandHandler(IApplicationDbContext db, IActorActual actor, ICurrentTenantService cooperativa, MemoriaCorta memoria, IDateTimeService reloj)
    : IRequestHandler<DeleteConversationCommand, Result>
{
    public async Task<Result> Handle(DeleteConversationCommand request, CancellationToken ct)
    {
        var quien = await actor.ObtenerAsync(ct);
        var conversacion = await db.AssistantConversations.Include(c => c.Messages)
            .FirstOrDefaultAsync(c => c.PublicId == request.ConversationPublicId && quien.UserId != null && c.UserId == quien.UserId, ct);
        if (conversacion is null) return Result.Failure(ErroresDelAsistente.ConversacionNoEncontrada());

        await DepuradorDeTexto.DepurarAsync(db, [conversacion], reloj.UtcNow, ct);
        conversacion.IsDeleted = true;
        conversacion.DeletedAt = reloj.UtcNow;
        conversacion.DeletedBy = quien.Clave.Length > 100 ? quien.Clave[..100] : quien.Clave;
        await db.SaveChangesAsync(ct);
        if (Guid.TryParse(cooperativa.TenantId, out var tenant)) await memoria.BorrarAsync(tenant, conversacion.PublicId, ct);
        return Result.Success();
    }
}

/// <summary>Vacía el texto de unas conversaciones con sus mensajes ya cargados: título, equivalencias, mensajes y comentarios.</summary>
public static class DepuradorDeTexto
{
    public static async Task DepurarAsync(IApplicationDbContext db, IReadOnlyList<AssistantConversation> conversaciones, DateTime ahora, CancellationToken ct)
    {
        var ids = new List<int>();
        foreach (var c in conversaciones)
        {
            c.DepurarTexto(ahora);
            foreach (var m in c.Messages)
            {
                m.DepurarTexto();
                ids.Add(m.Id);
            }
        }
        foreach (var f in await db.AssistantFeedback.Where(f => ids.Contains(f.MessageId) && f.Comment != null).ToListAsync(ct)) f.DepurarTexto();
    }
}

/// <summary>Califica una respuesta propia (FR-082). Repetirla cambia la calificación.</summary>
public sealed record RateAnswerCommand(Guid MessagePublicId, bool Useful, TextoPrivado? Comment) : IRequest<Result>, IOperacionIdempotente
{
    public const int LargoDelComentario = 500;

    public Guid OperationKey { get; init; }
}

public sealed class RateAnswerCommandValidator : AbstractValidator<RateAnswerCommand>
{
    public RateAnswerCommandValidator()
    {
        RuleFor(x => x.MessagePublicId).NotEmpty();
        RuleFor(x => x.Comment).Must(c => c is null || c.Leer().Length <= RateAnswerCommand.LargoDelComentario)
            .WithMessage($"El comentario admite hasta {RateAnswerCommand.LargoDelComentario} caracteres.");
    }
}

public sealed class RateAnswerCommandHandler(IApplicationDbContext db, IActorActual actor) : IRequestHandler<RateAnswerCommand, Result>
{
    public async Task<Result> Handle(RateAnswerCommand request, CancellationToken ct)
    {
        var usuario = (await actor.ObtenerAsync(ct)).UserId;
        var mensaje = await db.AssistantMessages.AsNoTracking().FirstOrDefaultAsync(m => m.PublicId == request.MessagePublicId
            && m.Role == AssistantRole.Assistant && usuario != null && m.Conversation!.UserId == usuario, ct);
        if (mensaje is null) return Result.Failure(ErroresDelAsistente.MensajeNoEncontrado());

        var calificacion = request.Useful ? AssistantRating.Useful : AssistantRating.NotUseful;
        var previa = await db.AssistantFeedback.FirstOrDefaultAsync(f => f.MessageId == mensaje.Id, ct);
        if (previa is null) db.AssistantFeedback.Add(AssistantFeedback.Nueva(mensaje.Id, calificacion, request.Comment?.Leer()));
        else previa.Calificar(calificacion, request.Comment?.Leer());
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
