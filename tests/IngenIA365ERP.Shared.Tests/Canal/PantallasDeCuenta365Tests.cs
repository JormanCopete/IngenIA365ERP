using System.Net;
using System.Text.Json;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Canal;
using IngenIA365ERP.Shared.Pages.Canal;
using IngenIA365ERP.Shared.Pages.Security;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Canal;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Cartera;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Canal;

/// <summary>
/// Feature 039 (T025, T026): las pantallas de las opciones de Cuenta365 sobre un servidor de mentira. Nada se manda hasta «Guardar», va la
/// lista entera con su clave, y quien sólo puede ver no tiene con qué cambiar.
/// </summary>
public sealed class PantallasDeCuenta365Tests : PruebaDelKit
{
    private static readonly Guid Cooperativa = Guid.NewGuid();
    private static readonly Guid DePlataforma = Guid.NewGuid();
    private readonly ServidorDeCartera _servidor;
    private readonly List<(string Metodo, string Ruta, string Cuerpo)> _escrituras = [];
    private bool _maestro = true;
    private string[] _permisos = [];

    public PantallasDeCuenta365Tests() : base(Registrar)
    {
        _servidor = Services.GetRequiredService<ServidorDeCartera>();
        _servidor.Responder = Responder;
    }

    [Fact]
    public void La_empresa_mueve_una_opcion_y_guarda_la_lista_entera()
    {
        var c = Render<Opciones>();
        c.WaitForAssertion(() => c.FindAll("tbody tr.clicable").Should().HaveCount(3));
        Boton(c, "Guardar").HasAttribute("disabled").Should().BeTrue("no hay cambios");

        c.FindAll("tbody tr.clicable")[2].Click();
        Boton(c, "Subir").Click();

        c.FindAll("tbody tr.clicable")[1].TextContent.Should().Contain("Nuestra página");
        c.Markup.Should().Contain("Hay cambios sin guardar");
        _escrituras.Should().BeEmpty("nada se manda hasta Guardar");

        Boton(c, "Guardar").Click();
        c.WaitForAssertion(() => _escrituras.Should().ContainSingle());
        var (metodo, ruta, cuerpo) = _escrituras.Single();
        (metodo, ruta).Should().Be(("PUT", "/api/channel/options"));
        _servidor.Vistas.Single(v => v.Metodo == "PUT").Clave.Should().NotBeNullOrEmpty("toda escritura lleva su clave");
        using var json = JsonDocument.Parse(cuerpo);
        json.RootElement.GetProperty("options").EnumerateArray().Select(o => o.GetProperty("kind").GetString()).Should().Equal("System", "Link", "System");
        c.WaitForAssertion(() => c.Markup.Should().NotContain("Hay cambios sin guardar"));
    }

    [Fact]
    public void Dice_lo_que_le_falta_a_una_opcion_para_verse()
    {
        var c = Render<Opciones>();
        c.WaitForAssertion(() => c.Markup.Should().Contain("No se muestra. Publique un destino de pago."));
    }

    [Fact]
    public void Quien_solo_puede_ver_no_tiene_con_que_cambiar()
    {
        _maestro = false;
        _permisos = ["Channel.Options.View"];
        var c = Render<Opciones>();
        c.WaitForAssertion(() => c.FindAll("tbody tr.clicable").Should().HaveCount(3));

        c.FindAll("button").Select(b => b.TextContent.Trim()).Should().NotContain(["Guardar", "Editar", "Agregar enlace"]);
    }

    [Fact]
    public void Sin_permiso_no_se_pide_nada()
    {
        _maestro = false;
        var c = Render<Opciones>();
        c.WaitForAssertion(() => _servidor.Vistas.Should().NotBeEmpty());
        _servidor.Vistas.Should().NotContain(v => v.Ruta.Contains("/options", StringComparison.Ordinal));
    }

    [Fact]
    public async Task El_maestro_quita_una_opcion_del_plan_con_motivo()
    {
        var c = Render<DisponibilidadDeOpciones>();
        await c.InvokeAsync(() => c.FindComponent<IngenIA365ERP.Shared.Components.Kit.CampoLista<IngenIA365ERP.Shared.Components.Kit.OpcionDeLista<Guid?>, Guid?>>()
            .Instance.ValorChanged.InvokeAsync(Cooperativa));
        c.WaitForAssertion(() => c.FindAll("tbody tr.clicable").Should().ContainSingle());

        c.Find("tbody tr.clicable").Click();
        Boton(c, "Quitar del plan").Click();
        c.WaitForAssertion(() => Boton(c, "Confirmar"));
        Boton(c, "Confirmar").Click();
        c.WaitForAssertion(() => c.Markup.Should().Contain("Diga el motivo del cambio."));
        _escrituras.Should().BeEmpty();

        await c.InvokeAsync(() => c.FindComponent<IngenIA365ERP.Shared.Components.Kit.CampoTexto>().Instance.ValorChanged.InvokeAsync("Terminó su plan"));
        Boton(c, "Confirmar").Click();
        c.WaitForAssertion(() => _escrituras.Should().ContainSingle());
        _escrituras.Single().Ruta.Should().Be($"/api/saas/tenants/{Cooperativa}/channel-options/pay");
        using var json = JsonDocument.Parse(_escrituras.Single().Cuerpo);
        json.RootElement.GetProperty("available").GetBoolean().Should().BeFalse();
        json.RootElement.GetProperty("reason").GetString().Should().Be("Terminó su plan");
    }

    [Fact]
    public void El_maestro_guarda_un_enlace_de_la_zona_publica_sin_cambiarle_el_identificador()
    {
        var c = Render<ZonasDeLaPlataforma>();
        c.WaitForAssertion(() => c.FindAll("tbody tr.clicable").Should().ContainSingle());
        c.Find("tbody").TextContent.Should().Contain("Pública").And.Contain("Conózcanos").And.Contain("Información");

        c.Find("tbody tr.clicable").Click();
        Boton(c, "Editar").Click();
        c.WaitForAssertion(() => Boton(c, "Guardar"));
        Boton(c, "Guardar").Click();

        c.WaitForAssertion(() => _escrituras.Should().ContainSingle());
        _escrituras.Single().Ruta.Should().Be($"/api/saas/channel-platform-options/{DePlataforma}");
        using var json = JsonDocument.Parse(_escrituras.Single().Cuerpo);
        json.RootElement.GetProperty("zone").GetString().Should().Be("Public");
        json.RootElement.GetProperty("kind").GetString().Should().Be("Link");
        json.RootElement.GetProperty("sortOrder").GetInt32().Should().Be(4);
    }

    [Fact]
    public void El_maestro_agrega_una_funcion_a_la_zona_personal()
    {
        var c = Render<ZonasDeLaPlataforma>();
        c.WaitForAssertion(() => c.FindAll("tbody tr.clicable").Should().ContainSingle());

        Boton(c, "Agregar función").Click();
        c.WaitForAssertion(() => c.Markup.Should().Contain("Ninguna empresa los ve."));
        Boton(c, "Guardar").Click();

        c.WaitForAssertion(() => _escrituras.Should().ContainSingle());
        using var json = JsonDocument.Parse(_escrituras.Single().Cuerpo);
        json.RootElement.GetProperty("zone").GetString().Should().Be("Personal");
        json.RootElement.GetProperty("kind").GetString().Should().Be("System");
        json.RootElement.GetProperty("code").GetString().Should().Be("finances");
        json.RootElement.GetProperty("name").GetString().Should().Be("Mis finanzas");
    }

    [Fact]
    public void El_maestro_publica_la_version_que_sigue_y_se_le_dice_lo_que_falta()
    {
        var c = Render<TextosLegalesDeLaPlataforma>();
        c.WaitForAssertion(() => c.FindAll("tbody tr.clicable").Should().ContainSingle());
        c.Markup.Should().Contain("El registro gratuito está cerrado.").And.Contain("Falta publicar: política de tratamiento de datos.");

        Boton(c, "Publicar términos y condiciones").Click();
        c.WaitForAssertion(() => c.Markup.Should().Contain("Publicar términos y condiciones, versión 3"));
        Boton(c, "Publicar").Click();

        c.WaitForAssertion(() => _escrituras.Should().ContainSingle());
        _escrituras.Single().Ruta.Should().Be("/api/saas/channel-platform-legal-texts/Terms/3");
        using var json = JsonDocument.Parse(_escrituras.Single().Cuerpo);
        json.RootElement.GetProperty("content").GetString().Should().Be("Texto dos", "parte del vigente");
    }

    [Fact]
    public void Quien_no_es_el_maestro_no_ve_la_pantalla_de_la_plataforma()
    {
        _maestro = false;
        var c = Render<MasterCuenta365>();
        c.WaitForAssertion(() => c.Markup.Should().Contain("Sólo el administrador de la plataforma"));
        _servidor.Vistas.Should().NotContain(v => v.Ruta.Contains("/api/saas/", StringComparison.Ordinal));
    }

    private static AngleSharp.Dom.IElement Boton<T>(IRenderedComponent<T> c, string texto) where T : IComponent =>
        c.FindAll("button").First(b => b.TextContent.Trim() == texto);

    private HttpResponseMessage Responder(HttpRequestMessage req)
    {
        var ruta = req.RequestUri!.AbsolutePath;
        if (req.Method != HttpMethod.Get)
        {
            _escrituras.Add((req.Method.Method, ruta, req.Content!.ReadAsStringAsync().GetAwaiter().GetResult()));
            return ruta == "/api/channel/options" ? DeLaEmpresa() : new HttpResponseMessage(HttpStatusCode.NoContent);
        }
        return ruta switch
        {
            "/api/admin/permissions/mine" => ServidorDeCartera.Json(HttpStatusCode.OK, new { isGlobalMasterAdmin = _maestro, permissions = _permisos }),
            "/api/channel/options" => DeLaEmpresa(),
            "/api/saas/channel-platform-options" or "/api/saas/channel-platform-options/" => ServidorDeCartera.Json(HttpStatusCode.OK, new[]
            {
                new { publicId = DePlataforma, zone = 1, kind = 2, name = "Conózcanos", icon = "info", url = "https://cuenta.example", content = (string?)null, sortOrder = 4, isActive = true },
            }),
            "/api/saas/channel-platform-legal-texts" => ServidorDeCartera.Json(HttpStatusCode.OK, new[]
            {
                new { kind = 1, version = 2, content = "Texto dos", publishedAt = new DateTime(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc), publishedBy = "maestro@plataforma.test" },
            }),
            _ when ruta.EndsWith("/channel-options", StringComparison.Ordinal) => ServidorDeCartera.Json(HttpStatusCode.OK, new[]
            {
                new { code = "pay", name = "Pagar en línea", description = "Pago por la pasarela.", isAvailable = true, changedAt = (DateTime?)null, changedBy = (string?)null, reason = (string?)null },
            }),
            _ => ServidorDeCartera.Json(HttpStatusCode.OK, new
            {
                items = new[] { new { publicId = Cooperativa, name = "Entidad Uno", planType = "Basic", isActive = true, isSuspended = false, branchCount = 1 } },
                totalCount = 1, page = 1, pageSize = 50,
            }),
        };
    }

    private static HttpResponseMessage DeLaEmpresa() => ServidorDeCartera.Json(HttpStatusCode.OK, new object[]
    {
        Api(ListaDeOpcionesTests.DelCatalogo("products", "Mis productos", rapida: true)),
        Api(ListaDeOpcionesTests.DelCatalogo("pay", "Pagar en línea", falta: "Publique un destino de pago.")),
        Api(ListaDeOpcionesTests.Enlace(Guid.NewGuid(), "Nuestra página")),
    });

    /// <summary>Como sale de la API: en camelCase.</summary>
    private static JsonElement Api(OpcionDeEmpresaDto opcion) => JsonSerializer.SerializeToElement(opcion, JsonSerializerOptions.Web);

    private static void Registrar(IServiceCollection servicios)
    {
        var servidor = new ServidorDeCartera();
        var avisos = new NotificacionesGrabadas();
        var (http, auth) = servidor.Sesion();
        var estado = new EstadoDeAutenticacionFalso { Claims = [("active_tenant_id", "coop-1")] };
        servicios.AddSingleton(servidor);
        servicios.AddSingleton<INotificationService>(avisos);
        servicios.AddSingleton(new CanalAdminClient(http, auth));
        servicios.AddSingleton(new Cuenta365Client(http, auth));
        servicios.AddSingleton(new CooperativasClient(http, auth));
        servicios.AddSingleton(new PermisosDelUsuario(http, auth, estado, avisos));
    }
}
