using System.Net;
using System.Text;
using FluentAssertions;
using IngenIA365ERP.Shared.Services.Asistente;
using IngenIA365ERP.Shared.Services.Http;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Asistente;

/// <summary>Feature 041 (plan §3.1): el flujo de eventos y los fallos llegan siempre como eventos.</summary>
public class AsistenteClientTests
{
    private readonly ClaveDeOperacion _clave = new();
    private readonly List<string?> _claves = [];

    private async Task<List<EventoDelPanel>> PreguntarAsync(HttpStatusCode estado, string cuerpo, string tipo = "text/event-stream")
    {
        using var http = new HttpClient(new Respuesta(estado, cuerpo, tipo, _claves)) { BaseAddress = new Uri("https://api.test") };
        var eventos = new List<EventoDelPanel>();
        await foreach (var e in new AsistenteClient(http, null!).PreguntarAsync(Guid.Empty, "¿cómo?", new("/x", null, null, null), _clave)) eventos.Add(e);
        return eventos;
    }

    private const string Flujo = """
        event: estado
        data: {"texto":"Buscando…","nombre":"estado"}

        event: texto
        data: {"texto":"Pulse","reinicia":false,"nombre":"texto"}

        event: fuente
        data: {"fuente":{"tipo":"guia","titulo":"Anular","ruta":"/manual/anular"},"nombre":"fuente"}

        event: fin
        data: {"mensajePublicId":"11111111-1111-1111-1111-111111111111","texto":"Pulse Anular.","dudosa":true,"cortada":false,"fuentes":[],"nombre":"fin"}


        """;

    [Fact]
    public async Task Lee_los_eventos_en_orden()
    {
        var e = await PreguntarAsync(HttpStatusCode.OK, Flujo);
        e.Select(x => x.Nombre).Should().Equal("estado", "texto", "fuente", "fin");
        e[2].Fuente!.Titulo.Should().Be("Anular");
        e[3].Dudosa.Should().BeTrue();
    }

    [Fact]
    public async Task Un_rechazo_trae_el_mensaje_del_servidor()
    {
        var e = await PreguntarAsync(HttpStatusCode.TooManyRequests, """{"code":"Assistant.Limit.Daily","message":"Ya hizo sus preguntas de hoy."}""", "application/json");
        e.Should().ContainSingle().Which.Mensaje.Should().Be("Ya hizo sus preguntas de hoy.");
    }

    [Fact]
    public async Task Si_el_flujo_se_corta_repite_con_la_misma_clave()
    {
        (await PreguntarAsync(HttpStatusCode.OK, "event: texto\ndata: {\"texto\":\"Pul\"}\n\n"))[^1].Nombre.Should().Be("error");
        await PreguntarAsync(HttpStatusCode.OK, Flujo);
        await PreguntarAsync(HttpStatusCode.OK, Flujo);
        _claves[0].Should().NotBeNull().And.Be(_claves[1], "repetir recupera la respuesta guardada");
        _claves[2].Should().NotBe(_claves[1], "tras una respuesta, preguntar lo mismo es otra pregunta");
    }

    private sealed class Respuesta(HttpStatusCode estado, string cuerpo, string tipo, List<string?> claves) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            claves.Add(request.Headers.TryGetValues("Idempotency-Key", out var v) ? v.Single() : null);
            return Task.FromResult(new HttpResponseMessage(estado) { Content = new StringContent(cuerpo, Encoding.UTF8, tipo), RequestMessage = request });
        }
    }
}
