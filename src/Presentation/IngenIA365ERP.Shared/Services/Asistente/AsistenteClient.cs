using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Services.Asistente;

/// <summary>
/// Cliente del asistente (feature 041, plan §3.1). La respuesta llega como un flujo de eventos y se entrega a medida que se escribe. La cabecera
/// <c>Authorization</c> la pone el handler.
/// </summary>
public sealed class AsistenteClient(HttpClient http, CentralAuthClient auth)
{
    private const string Base = "/api/assistant";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>La pide el botón de la barra por su cuenta: no cuenta como actividad de la persona.</summary>
    public Task<ResultadoDeInventario<EstadoDelAsistente>> EstadoAsync(CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<EstadoDelAsistente>(http, auth, HttpMethod.Get, $"{Base}/status", null, null, ct, deFondo: true);

    public Task<ResultadoDeInventario<List<ResumenDeConversacion>>> ConversacionesAsync(CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<List<ResumenDeConversacion>>(http, auth, HttpMethod.Get, $"{Base}/conversations", null, null, ct);

    public Task<ResultadoDeInventario<ConversacionDelAsistente>> AbrirAsync(Guid conversacion, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<ConversacionDelAsistente>(http, auth, HttpMethod.Get, $"{Base}/conversations/{conversacion}", null, null, ct);

    public Task<ResultadoDeInventario<ConversacionNueva>> EmpezarAsync(ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<ConversacionNueva>(http, auth, HttpMethod.Post, $"{Base}/conversations", null, clave, ct);

    public Task<ResultadoDeInventario<object>> BorrarAsync(Guid conversacion, ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<object>(http, auth, HttpMethod.Delete, $"{Base}/conversations/{conversacion}", null, clave, ct);

    public Task<ResultadoDeInventario<object>> CalificarAsync(Guid mensaje, bool util, string? comentario, ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<object>(http, auth, HttpMethod.Post, $"{Base}/messages/{mensaje}/rating", new { useful = util, comment = comentario }, clave, ct);

    public Task<ResultadoDeInventario<ConsumoDelAsistente>> ConsumoAsync(int ano, int mes, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<ConsumoDelAsistente>(http, auth, HttpMethod.Get, $"{Base}/usage?year={ano}&month={mes}", null, null, ct);

    public Task<ResultadoDeInventario<List<ParametroDelAsistente>>> ParametrosAsync(CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<List<ParametroDelAsistente>>(http, auth, HttpMethod.Get, $"{Base}/settings", null, null, ct);

    public Task<ResultadoDeInventario<object>> CambiarParametroAsync(string clave, string valor, string motivo, ClaveDeOperacion operacion, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<object>(http, auth, HttpMethod.Post, $"{Base}/settings/{Uri.EscapeDataString(clave)}", new { value = valor, reason = motivo }, operacion, ct);

    /// <summary>
    /// Pregunta y va entregando la respuesta. Un fallo —de red, de tope, del proveedor— llega como un evento <c>error</c>, nunca como excepción. Al
    /// cancelar, el servidor guarda lo escrito hasta ahí.
    /// </summary>
    public async IAsyncEnumerable<EventoDelPanel> PreguntarAsync(
        Guid conversacion, string texto, PantallaDeLaPregunta pantalla, ClaveDeOperacion clave, [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Post, $"{Base}/conversations/{conversacion}/messages");
        var cuerpo = new { text = texto, screen = pantalla };
        peticion.Content = JsonContent.Create(cuerpo);
        clave.Aplicar(peticion, new { conversacion, texto });

        HttpResponseMessage? respuesta = null;
        EventoDelPanel? fallo = null;
        try
        {
            respuesta = await http.SendAsync(peticion, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                var r = await ResultadoDeInventario<object>.DesdeAsync(respuesta, ct);
                fallo = EventoDelPanel.DeError(r.ErrorCode, r.ErrorMessage);
            }
        }
        catch (HttpRequestException)
        {
            fallo = EventoDelPanel.DeError(null, null);
        }
        using (respuesta)
        {
            if (fallo is not null || respuesta is null)
            {
                yield return fallo ?? EventoDelPanel.DeError(null, null);
                yield break;
            }

            await using var flujo = await respuesta.Content.ReadAsStreamAsync(ct);
            await using var eventos = SseParser.Create(flujo).EnumerateAsync(ct).GetAsyncEnumerator(ct);
            var termino = false;
            while (!termino)
            {
                EventoDelPanel? evento;
                try
                {
                    evento = await eventos.MoveNextAsync() ? Leer(eventos.Current) : EventoDelPanel.DeError(null, "La respuesta se cortó. Vuelva a preguntar.");
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException)
                {
                    evento = EventoDelPanel.DeError(null, "Se perdió la conexión mientras se escribía la respuesta. Vuelva a intentar.");
                }
                if (evento is null) continue;
                termino = evento.Nombre is EventoDelPanel.Fin or EventoDelPanel.Error;
                // Con código, el servidor ya cerró esa pregunta: la próxima es otra. Sin código se perdió la conexión, y repetir con la misma
                // clave devuelve la respuesta que haya quedado guardada.
                if (evento.Nombre == EventoDelPanel.Fin || evento is { Nombre: EventoDelPanel.Error, Codigo: not null }) clave.Exito();
                yield return evento;
            }
        }
    }

    private static EventoDelPanel? Leer(SseItem<string> item)
    {
        if (string.IsNullOrWhiteSpace(item.Data)) return null;
        return JsonSerializer.Deserialize<EventoDelPanel>(item.Data, Json) is { } e ? e with { Nombre = item.EventType } : null;
    }
}

/// <summary>Un evento del flujo; según <see cref="Nombre"/> trae unos campos u otros.</summary>
public sealed record EventoDelPanel
{
    public const string Estado = "estado", Escrito = "texto", DeFuente = "fuente", Fin = "fin", Error = "error";

    public string Nombre { get; init; } = "";
    public string? Texto { get; init; }
    public bool Reinicia { get; init; }
    public FuenteDeLaRespuesta? Fuente { get; init; }
    public Guid? MensajePublicId { get; init; }
    public bool Dudosa { get; init; }
    public bool Cortada { get; init; }
    public List<FuenteDeLaRespuesta>? Fuentes { get; init; }
    public string? Aviso { get; init; }
    public string? Codigo { get; init; }
    public string? Mensaje { get; init; }

    public static EventoDelPanel DeError(string? codigo, string? mensaje) =>
        new() { Nombre = Error, Codigo = codigo, Mensaje = mensaje ?? "El asistente no está disponible en este momento. El manual sigue abierto en «¿Cómo se hace?»." };
}

public sealed record EstadoDelAsistente(bool Encendido, bool Disponible, int Nivel, int PreguntasRestantes, bool GuardaTexto, string? Aviso);
public sealed record ResumenDeConversacion(Guid PublicId, string Titulo, DateTime UltimoMensaje, int Mensajes);
public sealed record ConversacionNueva(Guid ConversationPublicId);
public sealed record ConversacionDelAsistente(Guid PublicId, string? Titulo, List<MensajeDeLaConversacion> Mensajes);
public sealed record MensajeDeLaConversacion(
    Guid PublicId, bool DeLaPersona, string? Texto, DateTime Cuando, List<FuenteDeLaRespuesta> Fuentes, bool Dudosa, bool Cortada, bool? Util);
public sealed record FuenteDeLaRespuesta(string Tipo, string Titulo, string? Ruta);

public sealed record ConsumoDelAsistente(
    int Preguntas, int Usuarios, decimal CostoUsd, decimal? TopeUsd, bool CercaDelTope, int Utiles, int NoUtiles, int Dudosas, int SinRespuesta, int? MilisegundosAlPrimerTexto,
    List<ConsumoDelDia> Dias, List<PantallaQuePregunta> Pantallas, List<ComentarioDeRespuesta> Comentarios);
public sealed record ConsumoDelDia(DateOnly Dia, int Preguntas, int Usuarios, decimal CostoUsd);
public sealed record PantallaQuePregunta(string Ruta, int Preguntas, int NoUtiles);
public sealed record ComentarioDeRespuesta(DateTime Cuando, string? Ruta, string Comentario);

public sealed record ParametroDelAsistente(string Key, string Description, string Type, List<string>? AllowedValues, string DefaultValue, ValorDelParametro Current);
public sealed record ValorDelParametro(string Value, string Source, DateOnly? ValidFrom);
