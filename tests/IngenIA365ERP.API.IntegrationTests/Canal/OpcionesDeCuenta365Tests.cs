using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Inventory;

namespace IngenIA365ERP.API.IntegrationTests.CanalDigital;

/// <summary>
/// Feature 039, T030 (contracts/opciones.md): las tres capas contra las bases de verdad. La disponibilidad vive en la base administrativa y lo
/// que encendió la empresa en la suya; lo que publica el ERP al canal es el resultado de las dos y de lo que le falta a cada opción.
/// </summary>
[Collection("Identidad central compartida")]
public sealed class OpcionesDeCuenta365Tests(CentralIdentityApiFixture fx)
{
    [Fact]
    public async Task Lo_que_ve_el_asociado_sale_de_la_plataforma_de_la_empresa_y_de_lo_que_falta()
    {
        using var http = fx.CreateClient();
        var coop = await InventarioE2E.CooperativaAisladaAsync(fx, "cuenta365");
        var t = coop.TokenAdmin;
        await EncenderElCanalAsync(http, t);

        // Sin tocar nada: las seis de siempre, encendidas; sin conceptos publicados, el asociado sólo ve sus pagos.
        var deEntrada = await OpcionesAsync(http, t);
        deEntrada.Select(o => o.GetProperty("code").GetString()).Should().Equal("products", "pay", "payments", "documents", "credit", "vehicle-services");
        deEntrada.Should().OnlyContain(o => o.GetProperty("isEnabled").GetBoolean() && o.GetProperty("isAvailable").GetBoolean());
        deEntrada[0].GetProperty("missing").GetString().Should().NotBeNullOrEmpty();
        (await PublicadasAsync(http, coop.TenantPublicId)).Select(Codigo).Should().Equal("payments");

        // La empresa cambia el nombre de una, agrega un enlace de primero y guarda la lista entera.
        var guardadas = (await InventarioE2E.ExitoAsync(http, t, HttpMethod.Put, "/api/channel/options", new
        {
            options = new object[]
            {
                new { kind = "Link", name = "Nuestra página", icon = "building", url = "https://entidad.example/inicio", isEnabled = true, quickAccess = true },
                new { code = "payments", kind = "System", name = "Mis recibos", isEnabled = true, quickAccess = true },
                new { code = "products", kind = "System", isEnabled = false, quickAccess = false },
            },
        })).EnumerateArray().ToList();
        var enlace = guardadas[0].GetProperty("publicId").GetGuid();
        var publicadas = await PublicadasAsync(http, coop.TenantPublicId);
        publicadas.Select(Codigo).Should().Equal($"c-{enlace:D}", "payments");
        publicadas[0].GetProperty("url").GetString().Should().Be("https://entidad.example/inicio");
        publicadas[0].GetProperty("kind").GetString().Should().Be("Link");
        publicadas[1].GetProperty("name").GetString().Should().Be("Mis recibos");

        // La plataforma la quita del plan: el asociado deja de verla y la empresa no pierde lo que había puesto.
        var maestro = await InventarioE2E.TokenMaestroAsync(fx, http);
        var ruta = $"/api/saas/tenants/{coop.TenantPublicId}/channel-options";
        var ajeno = await InventarioE2E.EnviarAsync(http, t, HttpMethod.Put, $"{ruta}/payments", new { available = false, reason = "No es suyo" });
        ajeno.IsSuccessStatusCode.Should().BeFalse("el administrador de la cooperativa no decide su plan");
        (await InventarioE2E.CodigoDeErrorAsync(ajeno)).Should().Be("Saas.NotMasterAdmin");
        (await PublicadasAsync(http, coop.TenantPublicId)).Select(Codigo).Should().Contain("payments", "el rechazo no cambió nada");
        (await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Put, $"{ruta}/payments", new { available = false, reason = "Cambio de plan" })).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await PublicadasAsync(http, coop.TenantPublicId)).Select(Codigo).Should().Equal($"c-{enlace:D}");
        var pagos = (await OpcionesAsync(http, t)).Single(o => o.GetProperty("code").GetString() == "payments");
        pagos.GetProperty("isAvailable").GetBoolean().Should().BeFalse();
        pagos.GetProperty("isEnabled").GetBoolean().Should().BeTrue();

        (await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Put, $"{ruta}/payments", new { available = true, reason = "Volvió al plan" })).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await PublicadasAsync(http, coop.TenantPublicId)).Last().GetProperty("name").GetString().Should().Be("Mis recibos", "vuelve como estaba");
    }

    [Fact]
    public async Task Un_enlace_que_no_es_https_no_se_guarda()
    {
        using var http = fx.CreateClient();
        var coop = await InventarioE2E.CooperativaAisladaAsync(fx, "cuenta365");

        var r = await InventarioE2E.EnviarAsync(http, coop.TokenAdmin, HttpMethod.Put, "/api/channel/options", new
        {
            options = new[] { new { kind = "Link", name = "Trampa", icon = "link", url = "javascript:alert(1)", isEnabled = true, quickAccess = false } },
        });

        ((int)r.StatusCode).Should().BeInRange(400, 422, await r.Content.ReadAsStringAsync());
        (await OpcionesAsync(http, coop.TokenAdmin)).Should().NotContain(o => o.GetProperty("name").GetString() == "Trampa");
    }

    [Fact]
    public async Task Las_zonas_de_la_plataforma_se_publican_sin_datos_de_nadie_y_se_retiran()
    {
        using var http = fx.CreateClient();
        var maestro = await InventarioE2E.TokenMaestroAsync(fx, http);
        var id = Guid.NewGuid();
        var ruta = $"/api/saas/channel-platform-options/{id}";
        object Pagina(string nombre) => new { zone = "Public", kind = "Page", name = nombre, icon = "info", content = "# Quiénes somos", sortOrder = 1, isActive = true };

        (await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Put, ruta, Pagina("Quiénes somos"))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Put, ruta, Pagina("Conózcanos"))).StatusCode.Should().Be(HttpStatusCode.NoContent, "el mismo identificador la cambia");

        var zonas = await ServicioAsync(http, "/api/canal/v1/platform");
        var mia = zonas.GetProperty("public").EnumerateArray().Single(o => Codigo(o) == $"c-{id:D}");
        mia.GetProperty("name").GetString().Should().Be("Conózcanos");
        mia.GetProperty("content").GetString().Should().Be("# Quiénes somos");
        zonas.GetProperty("personal").EnumerateArray().Should().NotContain(o => Codigo(o) == $"c-{id:D}");

        (await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Delete, ruta, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ServicioAsync(http, "/api/canal/v1/platform")).GetProperty("public").EnumerateArray().Should().NotContain(o => Codigo(o) == $"c-{id:D}");
    }

    [Fact]
    public async Task Las_finanzas_y_los_textos_de_la_plataforma_llegan_al_canal()
    {
        using var http = fx.CreateClient();
        var maestro = await InventarioE2E.TokenMaestroAsync(fx, http);
        object Finanzas() => new { zone = "Personal", kind = "System", code = "finances", name = "Mis finanzas", icon = "chart", sortOrder = 1, isActive = true };
        var id = Guid.NewGuid();

        (await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Put, $"/api/saas/channel-platform-options/{id}", Finanzas())).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        var repetida = await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Put, $"/api/saas/channel-platform-options/{Guid.NewGuid()}", Finanzas());
        (await InventarioE2E.CodigoDeErrorAsync(repetida)).Should().Be("Channel.Option.Duplicate");

        const string textos = "/api/saas/channel-platform-legal-texts";
        (await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Put, $"{textos}/Terms/1", new { content = "Términos de prueba." })).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Put, $"{textos}/Terms/1", new { content = "Términos de prueba." })).StatusCode
            .Should().Be(HttpStatusCode.NoContent, "repetir el envío no publica otra versión");
        (await InventarioE2E.CodigoDeErrorAsync(await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Put, $"{textos}/Terms/1", new { content = "Otro." })))
            .Should().Be("Channel.PlatformLegalText.VersionTaken");

        var plataforma = await ServicioAsync(http, "/api/canal/v1/platform");
        plataforma.GetProperty("personal").EnumerateArray().Select(Codigo).Should().Contain("finances");
        var vigente = plataforma.GetProperty("legalTexts").EnumerateArray().Single();
        vigente.GetProperty("kind").GetString().Should().Be("Terms");
        vigente.GetProperty("version").GetInt32().Should().Be(1);

        (await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Delete, $"/api/saas/channel-platform-options/{id}", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ServicioAsync(http, "/api/canal/v1/platform")).GetProperty("personal").EnumerateArray().Select(Codigo).Should().NotContain("finances");
        (await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Put, $"/api/saas/channel-platform-options/{Guid.NewGuid()}", Finanzas())).StatusCode
            .Should().Be(HttpStatusCode.NoContent, "lo retirado no ocupa el código");
    }

    private static string? Codigo(JsonElement opcion) => opcion.GetProperty("code").GetString();

    private static async Task<List<JsonElement>> OpcionesAsync(HttpClient http, string token) =>
        [.. (await InventarioE2E.GetAsync(http, token, "/api/channel/options")).EnumerateArray()];

    private async Task<List<JsonElement>> PublicadasAsync(HttpClient http, Guid cooperativa) =>
        [.. (await ServicioAsync(http, "/api/canal/v1/tenants")).EnumerateArray().Single(c => c.GetProperty("tenantPublicId").GetGuid() == cooperativa)
            .GetProperty("options").EnumerateArray()];

    private async Task<JsonElement> ServicioAsync(HttpClient http, string ruta)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Get, ruta);
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CanalE2E.Token(fx, "platform"));
        var r = await http.SendAsync(peticion);
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return await InventarioE2E.LeerAsync(r);
    }

    private static async Task EncenderElCanalAsync(HttpClient http, string token)
    {
        await InventarioE2E.ExitoAsync(http, token, HttpMethod.Put, "/api/channel/settings", new
        {
            displayName = "Entidad de pruebas", primaryColor = "#1F4E79", paymentSessionMinutes = 15, requireOtpToPay = false, inactivityMinutes = 5,
            enablementPolicy = "Manual", allowNonAssociates = true, smsEnabled = false, dueReminderDays = 3, surplusPolicy = "AdvanceElseCreditBalance",
        });
        foreach (var tipo in new[] { "Terms", "DataPolicy" })
            await InventarioE2E.ExitoAsync(http, token, HttpMethod.Post, "/api/channel/legal-texts", new { kind = tipo, content = $"Texto de prueba de {tipo}." });
        await InventarioE2E.ExitoAsync(http, token, HttpMethod.Post, "/api/channel/settings/enable");
    }
}
