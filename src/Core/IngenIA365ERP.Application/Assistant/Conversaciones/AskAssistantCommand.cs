using FluentValidation;
using IngenIA365ERP.Application.Assistant.Common;
using IngenIA365ERP.Application.Assistant.Uso;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Assistant;
using IngenIA365ERP.Domain.Entities.Assistant;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Assistant.Conversaciones;

/// <summary>Empieza una conversación propia (feature 041, FR-003).</summary>
public sealed record StartConversationCommand : IRequest<Result<ConversacionIniciada>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed record ConversacionIniciada(Guid ConversationPublicId);

public sealed class StartConversationCommandValidator : AbstractValidator<StartConversationCommand>
{
    public StartConversationCommandValidator() => RuleFor(x => x.OperationKey).NotEmpty().WithMessage("Falta la clave de la operación.");
}

public sealed class StartConversationCommandHandler(IApplicationDbContext db, LectorDeSituacionDelAsistente situacion, IDateTimeService reloj)
    : IRequestHandler<StartConversationCommand, Result<ConversacionIniciada>>
{
    public async Task<Result<ConversacionIniciada>> Handle(StartConversationCommand request, CancellationToken ct)
    {
        var s = await situacion.LeerAsync(ct);
        if (s.IsFailure) return Result.Failure<ConversacionIniciada>(s.Error);
        if (!s.Value.Encendido) return Result.Failure<ConversacionIniciada>(ErroresDelAsistente.Apagado());
        var conversacion = AssistantConversation.Nueva(s.Value.UserId, reloj.UtcNow);
        db.AssistantConversations.Add(conversacion);
        await db.SaveChangesAsync(ct);
        return Result.Success(new ConversacionIniciada(conversacion.PublicId));
    }
}

/// <summary>
/// Recibe una pregunta (feature 041, plan §3.1): aplica topes, decide el nivel y la anexa a la conversación. La respuesta la arma después
/// <see cref="AnswerQuestionStream"/>. Su resultado queda guardado con la clave de operación, así que sólo lleva identificadores, y el texto viaja
/// en <see cref="TextoPrivado"/> para que la auditoría no lo copie (FR-072).
/// </summary>
/// <param name="ScreenRoute">La pantalla desde la que se pregunta; se guarda sin su consulta.</param>
public sealed record AskAssistantCommand(Guid ConversationPublicId, TextoPrivado Text, string? ScreenRoute) : IRequest<Result<PreguntaRecibida>>, IOperacionIdempotente
{
    public const int LargoMaximo = 2_000;

    public Guid OperationKey { get; init; }
}

/// <param name="Aviso">Si se responde en un nivel menor por el tope del mes, por qué.</param>
public sealed record PreguntaRecibida(Guid MessagePublicId, int Level, string? Aviso);

public sealed class AskAssistantCommandValidator : AbstractValidator<AskAssistantCommand>
{
    public AskAssistantCommandValidator()
    {
        RuleFor(x => x.ConversationPublicId).NotEmpty().WithMessage("Falta la conversación.");
        RuleFor(x => x.Text).Must(t => !string.IsNullOrWhiteSpace(t?.Leer())).WithMessage("Escriba su pregunta.")
            .Must(t => (t?.Leer().Length ?? 0) <= AskAssistantCommand.LargoMaximo).WithMessage($"La pregunta admite hasta {AskAssistantCommand.LargoMaximo} caracteres.");
        RuleFor(x => x.ScreenRoute).MaximumLength(2_000);
    }
}

public sealed class AskAssistantCommandHandler(IApplicationDbContext db, LectorDeSituacionDelAsistente situacion, IDateTimeService reloj)
    : IRequestHandler<AskAssistantCommand, Result<PreguntaRecibida>>
{
    public async Task<Result<PreguntaRecibida>> Handle(AskAssistantCommand request, CancellationToken ct)
    {
        var leida = await situacion.LeerAsync(ct);
        if (leida.IsFailure) return Result.Failure<PreguntaRecibida>(leida.Error);
        var s = leida.Value;
        if (!s.Encendido) return Result.Failure<PreguntaRecibida>(ErroresDelAsistente.Apagado());
        if (!s.ModeloDisponible) return Result.Failure<PreguntaRecibida>(ErroresDelAsistente.NoDisponible());
        if (!s.Decision.Responde) return Result.Failure<PreguntaRecibida>(ErroresDelAsistente.Limite(s.Decision.Limite, s.Uso.PreguntasPorDia));

        var conversacion = await db.AssistantConversations.FirstOrDefaultAsync(c => c.PublicId == request.ConversationPublicId && c.UserId == s.UserId, ct);
        if (conversacion is null) return Result.Failure<PreguntaRecibida>(ErroresDelAsistente.ConversacionNoEncontrada());

        var texto = request.Text.Leer().Trim();
        var ruta = request.ScreenRoute?.Split('?', '#')[0];
        if (ruta?.Length > 300) ruta = ruta[..300];
        var mensaje = AssistantMessage.Pregunta(conversacion, s.GuardarTexto ? texto : null, s.GuardarTexto ? texto : null, ruta, s.Decision.Nivel, reloj.UtcNow);
        db.AssistantMessages.Add(mensaje);
        await db.SaveChangesAsync(ct);
        return Result.Success(new PreguntaRecibida(mensaje.PublicId, s.Decision.Nivel, s.Decision.Limite == LimiteDelAsistente.TopeDelMes
            ? "La empresa llegó al tope del mes: el asistente sigue guiando, pero no lee informes hasta el mes siguiente." : null));
    }
}
