using System.Net;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.API.Assistant;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace IngenIA365ERP.API.IntegrationTests.Asistente;

/// <summary>El host de siempre con el modelo simulado, y las lecturas del asistente hacia el mismo servidor de prueba.</summary>
public sealed class ApiConAsistenteFixture : CentralIdentityApiFixture
{
    protected override void ConfigurarHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Asistente:Proveedor", "Simulado");
        builder.ConfigureTestServices(services => services.AddHttpClient(EjecutorDeLecturasDelUsuario.Cliente)
            .ConfigurePrimaryHttpMessageHandler(sp => ((TestServer)sp.GetRequiredService<IServer>()).CreateHandler()));
    }
}

[CollectionDefinition(Nombre)]
public sealed class AsistenteCollection : ICollectionFixture<ApiConAsistenteFixture>
{
    public const string Nombre = "Asistente e2e";
}

/// <summary>Poner el asistente a funcionar en una cooperativa, como lo harían la plataforma y su administrador. También lo usa el recorrido del navegador.</summary>
public static class AsistenteE2E
{
    public static async Task AceptarYHabilitarAsync(CentralIdentityApiFixture fx, HttpClient http, Guid cooperativa)
    {
        var maestro = await InventarioE2E.TokenMaestroAsync(fx, http);
        var plataforma = await InventarioE2E.GetAsync(http, maestro, "/api/saas/assistant/?year=2026&month=12");
        await ExitoAsync(await InventarioE2E.MandarAsync(http, maestro, HttpMethod.Post, $"/api/saas/assistant/tenants/{cooperativa}/acceptances", new
        {
            textVersion = plataforma.GetProperty("versionDelTexto").GetString(), acceptedBy = "Quien representa", acceptedByRole = "Gerencia",
            acceptedOn = DateTime.UtcNow.AddHours(-5).ToString("yyyy-MM-dd"),
        }));
        await ExitoAsync(await InventarioE2E.MandarAsync(http, maestro, HttpMethod.Put, $"/api/saas/tenants/{cooperativa}/modules/AST", new { enabled = true, reason = "e2e" }));
        await fx.CorrerTareaAsync(cooperativa, "modulos.aprovisionar");
    }

    public static async Task EncenderAsync(HttpClient http, string tokenAdmin) => await ExitoAsync(await InventarioE2E.MandarAsync(http, tokenAdmin, HttpMethod.Post,
        "/api/assistant/settings/Asistente.Encendido", new { value = "true", reason = "e2e" }));

    public static async Task ExitoAsync(HttpResponseMessage r) => r.IsSuccessStatusCode.Should().BeTrue($"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
}

/// <summary>
/// Feature 041 (A1): de la aceptación a la respuesta, por la API y contra bases reales. El módulo no se enciende sin aceptación; la respuesta llega
/// por eventos; la lectura de un informe pasa por la ruta real con la sesión de quien pregunta.
/// </summary>
[Collection(AsistenteCollection.Nombre)]
public class AsistenteE2ETests(ApiConAsistenteFixture fx)
{
    [Fact]
    public async Task De_la_aceptacion_a_la_explicacion_de_un_informe()
    {
        var coop = await InventarioE2E.CooperativaAisladaAsync(fx, "asistente");
        using var http = fx.CreateClient();
        var maestro = await InventarioE2E.TokenMaestroAsync(fx, http);
        var modulo = $"/api/saas/tenants/{coop.TenantPublicId}/modules/AST";

        // Sin módulo no hay asistente, y sin aceptación no hay módulo.
        (await InventarioE2E.MandarAsync(http, coop.TokenAdmin, HttpMethod.Get, "/api/assistant/status", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var sinAceptar = await InventarioE2E.MandarAsync(http, maestro, HttpMethod.Put, modulo, new { enabled = true, reason = "e2e" });
        (await InventarioE2E.CodigoDeErrorAsync(sinAceptar)).Should().Be("Assistant.AcceptanceRequired");

        await AsistenteE2E.AceptarYHabilitarAsync(fx, http, coop.TenantPublicId);

        // Habilitado pero apagado: el botón no se muestra y no recibe preguntas. La empresa lo enciende.
        (await InventarioE2E.GetAsync(http, coop.TokenAdmin, "/api/assistant/status")).GetProperty("encendido").GetBoolean().Should().BeFalse();
        await AsistenteE2E.EncenderAsync(http, coop.TokenAdmin);
        var estado = await InventarioE2E.GetAsync(http, coop.TokenAdmin, "/api/assistant/status");
        estado.GetProperty("encendido").GetBoolean().Should().BeTrue();
        estado.GetProperty("disponible").GetBoolean().Should().BeTrue();

        var alta = await InventarioE2E.MandarAsync(http, coop.TokenAdmin, HttpMethod.Post, "/api/assistant/conversations", null);
        await AsistenteE2E.ExitoAsync(alta);
        var conversacion = (await InventarioE2E.LeerAsync(alta)).GetProperty("conversationPublicId").GetGuid();

        var guia = await PreguntarAsync(http, coop.TokenAdmin, conversacion, "¿cómo anulo un recibo?", null);
        guia[^1].Evento.Should().Be("fin");
        guia.Should().Contain(e => e.Evento == "texto");

        var hoy = DateTime.UtcNow.AddHours(-5).ToString("yyyy-MM-dd");
        var informe = await PreguntarAsync(http, coop.TokenAdmin, conversacion, "Explíqueme este informe",
            $"/api/reports/accounting/trial-balance?from={hoy[..8]}01&to={hoy}&format=json");
        informe[^1].Datos.GetProperty("texto").GetString().Should().Contain("DATOS DEL INFORME").And.Contain("Balance de prueba");
        informe.Should().Contain(e => e.Evento == "fuente");

        // Queda el historial propio, el consumo de la empresa y el de la plataforma.
        (await InventarioE2E.GetAsync(http, coop.TokenAdmin, $"/api/assistant/conversations/{conversacion}")).GetProperty("mensajes").GetArrayLength().Should().Be(4);
        await AsistenteE2E.ExitoAsync(await InventarioE2E.MandarAsync(http, coop.TokenAdmin, HttpMethod.Post,
            $"/api/assistant/messages/{informe[^1].Datos.GetProperty("mensajePublicId").GetGuid()}/rating", new { useful = false, comment = "faltó el detalle" }));
        var uso = await InventarioE2E.GetAsync(http, coop.TokenAdmin, $"/api/assistant/usage?year={hoy[..4]}&month={int.Parse(hoy[5..7])}");
        uso.GetProperty("preguntas").GetInt32().Should().Be(2);
        uso.GetProperty("costoUsd").GetDecimal().Should().BeGreaterThan(0);
        uso.GetProperty("comentarios").GetArrayLength().Should().Be(1);
        var consumo = (await InventarioE2E.GetAsync(http, maestro, $"/api/saas/assistant/?year={hoy[..4]}&month={int.Parse(hoy[5..7])}")).GetProperty("cooperativas")
            .EnumerateArray().Single(c => c.GetProperty("publicId").GetGuid() == coop.TenantPublicId);
        consumo.GetProperty("preguntas").GetInt32().Should().Be(2);

        await AsistenteE2E.ExitoAsync(await InventarioE2E.MandarAsync(http, coop.TokenAdmin, HttpMethod.Delete, $"/api/assistant/conversations/{conversacion}", null));
        (await InventarioE2E.GetAsync(http, coop.TokenAdmin, "/api/assistant/conversations")).GetArrayLength().Should().Be(0);
        await fx.CorrerTareaAsync(coop.TenantPublicId, "asistente.mantenimiento");
    }

    private static async Task<List<(string Evento, JsonElement Datos)>> PreguntarAsync(HttpClient http, string token, Guid conversacion, string texto, string? consulta)
    {
        var r = await InventarioE2E.MandarAsync(http, token, HttpMethod.Post, $"/api/assistant/conversations/{conversacion}/messages",
            new { text = texto, screen = new { route = "/contabilidad/informes", title = "Informes", query = consulta } });
        await AsistenteE2E.ExitoAsync(r);
        r.Content.Headers.ContentType!.MediaType.Should().Be("text/event-stream");
        return (await r.Content.ReadAsStringAsync()).Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select(b =>
        {
            var lineas = b.Split('\n');
            return (lineas.Single(l => l.StartsWith("event:"))[6..].Trim(), JsonSerializer.Deserialize<JsonElement>(lineas.Single(l => l.StartsWith("data:"))[5..]));
        }).ToList();
    }
}
