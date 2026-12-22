using IngenIA365ERP.Domain.Common;

namespace IngenIA365ERP.Domain.Entities.Assistant;

// Feature 041 (plan §4): las conversaciones del asistente en la base de la cooperativa. El texto nunca se copia a la auditoría general
// (FR-072): las entidades van con [SinDiffDeAuditoria] y sus comandos llevan el texto en TextoPrivado.

/// <summary>Quién escribió un mensaje.</summary>
public enum AssistantRole { User = 1, Assistant = 2 }

/// <summary>Cómo terminó una respuesta.</summary>
public enum AssistantStopReason { None = 0, Completed = 1, Cancelled = 2, MaxTokens = 3, Refused = 4, Failed = 5 }

/// <summary>Calificación de una respuesta.</summary>
public enum AssistantRating { Useful = 1, NotUseful = 2 }

/// <summary>
/// Una conversación (<c>COR_AssistantConversations</c>). Sólo la ve su dueño. <see cref="IdentityMapJson"/> es la tabla de equivalencias del
/// enmascaramiento («Persona 1» → el nombre real): vive sólo aquí y se borra con el texto.
/// </summary>
[SinDiffDeAuditoria]
public class AssistantConversation : AuditableEntity
{
    public const int LargoDelTitulo = 120;

    public int UserId { get; private set; }
    public string? Title { get; private set; }
    public DateTime LastMessageAt { get; private set; }
    public int MessageCount { get; private set; }
    public string? IdentityMapJson { get; private set; }
    public DateTime? TextPurgedAt { get; private set; }

    public ICollection<AssistantMessage> Messages { get; init; } = [];

    private AssistantConversation() { }

    public static AssistantConversation Nueva(int userId, DateTime cuando) => new() { UserId = userId, LastMessageAt = cuando };

    /// <summary>Toma la siguiente secuencia y, con la primera pregunta, su título.</summary>
    public int SiguienteSecuencia(DateTime cuando, string? titulo)
    {
        LastMessageAt = cuando;
        if (Title is null && !string.IsNullOrWhiteSpace(titulo))
        {
            var limpio = string.Join(' ', titulo.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            Title = limpio.Length <= LargoDelTitulo ? limpio : limpio[..(LargoDelTitulo - 1)] + "…";
        }
        return ++MessageCount;
    }

    public void GuardarEquivalencias(string? json) => IdentityMapJson = json;

    /// <summary>Borra lo que diga de quién o de qué se habló; las cifras de uso quedan en los mensajes.</summary>
    public void DepurarTexto(DateTime cuando)
    {
        Title = null;
        IdentityMapJson = null;
        TextPurgedAt ??= cuando;
    }
}

/// <summary>
/// Un mensaje (<c>COR_AssistantMessages</c>): sólo se anexa. <see cref="ReadingsJson"/> guarda qué consultas leyó el asistente (vista y
/// filtros), nunca su contenido. El único cambio que admite es vaciar su texto al vencer la retención.
/// </summary>
[SinDiffDeAuditoria]
public class AssistantMessage : AuditableEntity
{
    public int ConversationId { get; private set; }
    public AssistantConversation? Conversation { get; private set; }

    public int Sequence { get; private set; }
    public AssistantRole Role { get; private set; }
    public string? Text { get; private set; }

    /// <summary>La pantalla desde la que se preguntó: sólo la ruta, sin su consulta.</summary>
    public string? ScreenRoute { get; private set; }

    /// <summary>En una respuesta, el mensaje del usuario que contesta. Uno solo por pregunta.</summary>
    public int? ReplyToMessageId { get; private set; }

    public int Level { get; private set; }
    public string? SourcesJson { get; private set; }
    public string? ReadingsJson { get; private set; }
    public string? Model { get; private set; }
    public AssistantStopReason StopReason { get; private set; }

    /// <summary>Alguna cifra de la respuesta no aparece en lo que el asistente leyó (FR-036).</summary>
    public bool IsDoubtful { get; private set; }

    public int InputTokens { get; private set; }
    public int CacheWriteTokens { get; private set; }
    public int CacheReadTokens { get; private set; }
    public int OutputTokens { get; private set; }
    public decimal CostUsd { get; private set; }
    public int DurationMs { get; private set; }
    public int? FirstTextMs { get; private set; }

    private AssistantMessage() { }

    public static AssistantMessage Pregunta(AssistantConversation conversacion, string? texto, string? tituloDesde, string? pantalla, int nivel, DateTime cuando) => new()
    {
        Conversation = conversacion, Sequence = conversacion.SiguienteSecuencia(cuando, tituloDesde), Role = AssistantRole.User,
        Text = texto, ScreenRoute = pantalla, Level = nivel, CreatedAt = cuando,
    };

    public static AssistantMessage Respuesta(AssistantConversation conversacion, AssistantMessage pregunta, DatosDeRespuesta d, DateTime cuando) => new()
    {
        Conversation = conversacion, Sequence = conversacion.SiguienteSecuencia(cuando, null), Role = AssistantRole.Assistant,
        ReplyToMessageId = pregunta.Id, ScreenRoute = pregunta.ScreenRoute, Level = d.Nivel, Text = d.Texto,
        SourcesJson = d.FuentesJson, ReadingsJson = d.LecturasJson, Model = d.Modelo, StopReason = d.Motivo, IsDoubtful = d.Dudosa,
        InputTokens = d.Consumo.Entrada, CacheWriteTokens = d.Consumo.EscrituraDeCache, CacheReadTokens = d.Consumo.LecturaDeCache,
        OutputTokens = d.Consumo.Salida, CostUsd = d.CostoUsd, DurationMs = d.DuracionMs, FirstTextMs = d.PrimerTextoMs, CreatedAt = cuando,
    };

    public void DepurarTexto() => Text = null;
}

/// <summary>Lo que se guarda de una respuesta terminada.</summary>
public sealed record DatosDeRespuesta(
    string? Texto, int Nivel, string? FuentesJson, string? LecturasJson, string Modelo, AssistantStopReason Motivo, bool Dudosa,
    IngenIA365ERP.Domain.Assistant.ConsumoDelModelo Consumo, decimal CostoUsd, int DuracionMs, int? PrimerTextoMs);

/// <summary>La calificación de una respuesta (<c>COR_AssistantFeedback</c>); una por mensaje, la última vale.</summary>
[SinDiffDeAuditoria]
public class AssistantFeedback : AuditableEntity
{
    public int MessageId { get; private set; }
    public AssistantMessage? Message { get; private set; }
    public AssistantRating Rating { get; private set; }
    public string? Comment { get; private set; }

    private AssistantFeedback() { }

    public static AssistantFeedback Nueva(int messageId, AssistantRating calificacion, string? comentario)
    {
        var f = new AssistantFeedback { MessageId = messageId };
        f.Calificar(calificacion, comentario);
        return f;
    }

    public void Calificar(AssistantRating calificacion, string? comentario)
    {
        Rating = calificacion;
        Comment = string.IsNullOrWhiteSpace(comentario) ? null : comentario.Trim();
    }

    public void DepurarTexto() => Comment = null;
}
