namespace IngenIA365ERP.Application.Assistant.Orquestacion;

/// <summary>Lo que el panel recibe mientras se responde (plan §3.1). La API lo escribe como <c>text/event-stream</c>.</summary>
public abstract record EventoDelAsistente(string Nombre);

public sealed record EventoEstado(string Texto) : EventoDelAsistente("estado");

/// <param name="Reinicia">Lo escrito antes era un paso intermedio: el panel lo borra y empieza de nuevo.</param>
public sealed record EventoTexto(string Texto, bool Reinicia = false) : EventoDelAsistente("texto");

public sealed record EventoFuente(FuenteDelAsistente Fuente) : EventoDelAsistente("fuente");

/// <param name="Texto">La respuesta definitiva, con las identidades repuestas y los enlaces verificados.</param>
/// <param name="Dudosa">Cita alguna cifra que no está en lo que se leyó (FR-036).</param>
public sealed record EventoFin(Guid? MensajePublicId, string Texto, bool Dudosa, bool Cortada, IReadOnlyList<FuenteDelAsistente> Fuentes, string? Aviso) : EventoDelAsistente("fin");

public sealed record EventoError(string Codigo, string Mensaje) : EventoDelAsistente("error");
