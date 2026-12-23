using System.Net;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Lending;
using IngenIA365ERP.API.IntegrationTests.Receipts;

namespace IngenIA365ERP.API.IntegrationTests.Core;

/// <summary>
/// Feature 036 (T400): el interruptor de las ventanas nuevas por cooperativa, por HTTP. El parámetro <c>Interfaz.VentanasNuevas</c> lo crea
/// el sembrador vacío (apagado); quien administra parámetros lo cambia y un código que no exista se rechaza; y la lista llega con
/// <c>/api/sesion/politica-de-la-cooperativa</c> a cualquier usuario de la cooperativa, también a uno cuyo rol no tiene permiso de
/// parámetros (para él <c>/api/admin/parametros</c> no existe). Corre en una cooperativa aislada porque cambia un parámetro.
/// </summary>
[Collection(CarteraCollection.Nombre)]
public sealed class VentanasNuevasTests(CentralIdentityApiFixture fx)
{
    private const string Politica = "/api/sesion/politica-de-la-cooperativa";

    [Fact]
    public async Task Un_rol_sin_permiso_de_parametros_recibe_las_ventanas_que_enciende_la_cooperativa()
    {
        var coop = await CarteraE2E.CooperativaAisladaAsync(fx, "ventanasnuevas");
        using var http = fx.CreateClient();
        var admin = coop.TokenAdmin;
        var cajero = await UsuarioSoloConSuRolAsync(http, coop, "VENNUE");

        // Sin permiso de parámetros: la lista de parámetros no es para él (el mensaje dice sus permisos si fallara).
        var parametrosDelCajero = await CarteraE2E.EnviarAsync(http, cajero, HttpMethod.Get, "/api/admin/parametros", null);
        var permisos = await (await CarteraE2E.EnviarAsync(http, cajero, HttpMethod.Get, "/api/admin/permissions/mine", null)).Content.ReadAsStringAsync();
        parametrosDelCajero.StatusCode.Should().BeOneOf(new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound }, $"sus permisos: {permisos}");

        // Apagado de fábrica: el sembrador deja la fila vacía y la política trae la lista vacía.
        var parametro = (await CarteraE2E.GetAsync(http, admin, "/api/admin/parametros?modulo=COR")).EnumerateArray()
            .Single(p => p.GetProperty("clave").GetString() == "Interfaz.VentanasNuevas");
        (parametro.GetProperty("valor").GetString() ?? "").Should().BeEmpty();
        (await VentanasDeLaPoliticaAsync(http, cajero)).Should().BeEmpty();

        // Un código que no existe se rechaza y no se guarda.
        var malo = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Put, $"/api/admin/parametros/{parametro.GetProperty("publicId").GetGuid()}",
            new { valor = "personas, cartera" });
        malo.IsSuccessStatusCode.Should().BeFalse();
        (await malo.Content.ReadAsStringAsync()).Should().Contain("Validation.VentanasNuevas");

        // Encendido: el cajero, sin permiso de parámetros, lo recibe con su política.
        var bueno = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Put, $"/api/admin/parametros/{parametro.GetProperty("publicId").GetGuid()}",
            new { valor = "Personas, productos" });
        bueno.IsSuccessStatusCode.Should().BeTrue(await bueno.Content.ReadAsStringAsync());
        (await VentanasDeLaPoliticaAsync(http, cajero)).Should().Equal("personas", "productos");

        // Regresar es apagar.
        var apagado = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Put, $"/api/admin/parametros/{parametro.GetProperty("publicId").GetGuid()}",
            new { valor = "" });
        apagado.IsSuccessStatusCode.Should().BeTrue(await apagado.Content.ReadAsStringAsync());
        (await VentanasDeLaPoliticaAsync(http, cajero)).Should().BeEmpty();
    }

    [Fact]
    public async Task Las_ventanas_del_usuario_se_guardan_y_se_leen_en_sus_preferencias()
    {
        var coop = await CarteraE2E.CooperativaAisladaAsync(fx, "ventanasnuevas");
        using var http = fx.CreateClient();
        var usuario = await UsuarioSoloConSuRolAsync(http, coop, "VENUSU");

        (await VentanasDeLasPreferenciasAsync(http, usuario)).Should().BeEmpty("sin fila, ninguna");

        var malo = await CarteraE2E.ConClaveAsync(http, usuario, HttpMethod.Put, "/api/profile/preferencias",
            new { preferencias = new Dictionary<string, string> { ["ui.ventanas-nuevas"] = "[\"otra\"]" } });
        malo.IsSuccessStatusCode.Should().BeFalse();

        var bueno = await CarteraE2E.ConClaveAsync(http, usuario, HttpMethod.Put, "/api/profile/preferencias",
            new { preferencias = new Dictionary<string, string> { ["ui.ventanas-nuevas"] = "[\"productos\"]" } });
        bueno.IsSuccessStatusCode.Should().BeTrue(await bueno.Content.ReadAsStringAsync());
        (await VentanasDeLasPreferenciasAsync(http, usuario)).Should().Equal("productos");
    }

    /// <summary>
    /// Un usuario con sólo un rol propio que no administra parámetros. La invitación le da un rol integrado que ve todo <c>*.View</c>
    /// (también los parámetros), y aquí se le quita, como en <c>TableroEInformesAvanzadosTests</c>.
    /// </summary>
    private async Task<string> UsuarioSoloConSuRolAsync(HttpClient http, CarteraE2E.CooperativaAislada coop, string rol)
    {
        var (token, usuario) = await ListaDeGoNoGoTests.UsuarioConPermisosAsync(fx, http, coop, rol, "Platform.GoLive.View");
        var detalle = await CarteraE2E.GetAsync(http, coop.TokenAdmin, $"/api/admin/users/{usuario}");
        foreach (var r in detalle.GetProperty("roles").EnumerateArray().Where(r => r.GetProperty("code").GetString() != rol))
        {
            var quitar = await CarteraE2E.EnviarAsync(http, coop.TokenAdmin, HttpMethod.Delete, $"/api/admin/users/{usuario}/roles/{r.GetProperty("publicId").GetGuid()}", null);
            quitar.IsSuccessStatusCode.Should().BeTrue(await quitar.Content.ReadAsStringAsync());
        }
        return token;
    }

    private static async Task<List<string>> VentanasDeLaPoliticaAsync(HttpClient http, string token)
    {
        var politica = await CarteraE2E.GetAsync(http, token, Politica);
        politica.TryGetProperty("ventanasNuevas", out var ventanas).Should().BeTrue("el campo va siempre, aunque esté vacío");
        return ventanas.EnumerateArray().Select(v => v.GetString()!).ToList();
    }

    private static async Task<List<string>> VentanasDeLasPreferenciasAsync(HttpClient http, string token)
    {
        var preferencias = await CarteraE2E.GetAsync(http, token, "/api/profile/preferencias");
        return preferencias.TryGetProperty("ventanasNuevas", out var ventanas) && ventanas.ValueKind == JsonValueKind.Array
            ? ventanas.EnumerateArray().Select(v => v.GetString()!).ToList()
            : [];
    }
}
