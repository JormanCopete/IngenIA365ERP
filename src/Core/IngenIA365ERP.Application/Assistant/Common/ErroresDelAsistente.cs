using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Assistant;

namespace IngenIA365ERP.Application.Assistant.Common;

/// <summary>Los errores del asistente, en palabras de quien lo usa (feature 041, FR-054).</summary>
public static class ErroresDelAsistente
{
    public static Error Apagado() => new("Assistant.Off", "El asistente está apagado en esta empresa. Lo enciende quien administra el sistema en Administración › Asistente.");
    public static Error NoDisponible() => new("Assistant.Unavailable", "El asistente no está disponible en este momento. El manual sigue abierto en «¿Cómo se hace?».");
    public static Error ConversacionNoEncontrada() => new("Assistant.Conversation.NotFound", "Esa conversación no existe o no es suya.");
    public static Error MensajeNoEncontrado() => new("Assistant.Message.NotFound", "Esa respuesta no existe o no es suya.");
    public static Error SinUsuario() => new("Assistant.UserRequired", "El asistente necesita un usuario de esta empresa.");

    public static Error AceptacionRequerida(string version) => new("Assistant.AcceptanceRequired",
        $"Para habilitar el asistente, la cooperativa debe aceptar antes el tratamiento de datos (texto versión {version}). Regístrelo en Plataforma › Asistente.");

    public static Error Limite(LimiteDelAsistente limite, int preguntasPorDia) => limite switch
    {
        LimiteDelAsistente.PreguntasDelDia => new("Assistant.Limit.Daily", $"Ya hizo sus {preguntasPorDia} preguntas de hoy. Mañana puede seguir; el manual está en «¿Cómo se hace?»."),
        LimiteDelAsistente.TopeDelMes => new("Assistant.Limit.Monthly", "El asistente llegó al tope de gasto del mes de esta empresa. Quien administra el sistema puede subirlo en Administración › Asistente."),
        _ => new("Assistant.Limit.Platform", "El asistente llegó al tope de uso del mes. Avise a soporte; el manual está en «¿Cómo se hace?»."),
    };
}

public static class PermisosDelAsistente
{
    public const string Use = "Assistant.Use";
    public const string ReadData = "Assistant.ReadData";
    public const string Admin = "Assistant.Admin";
}

/// <summary>Lo que la plataforma fija por configuración (sección <c>Asistente</c>).</summary>
public sealed class LimitesDeLaPlataforma
{
    /// <summary>El tope de gasto del mes sumando todas las cooperativas (FR-064); nulo, sólo rige el de la consola del proveedor.</summary>
    public decimal? TopeGlobalMensualUsd { get; init; }
}
