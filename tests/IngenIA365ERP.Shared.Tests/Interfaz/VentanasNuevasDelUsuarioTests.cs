using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Identidad;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Interfaz;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using IngenIA365ERP.Shared.Tests.Sesion;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Interfaz;

/// <summary>
/// Feature 036 (T400): el interruptor por usuario en Preferencias. Mientras ninguna ventana tenga su versión nueva la sección no aparece;
/// con ventanas, una casilla por cada una: la que enciende la cooperativa sale marcada y sin poder cambiarse, y marcar otra la guarda en
/// la preferencia <c>ui.ventanas-nuevas</c> y vale desde ya.
/// </summary>
public class VentanasNuevasDelUsuarioTests : PruebaDelKit
{
    private static readonly DateTime Ahora = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
    private static readonly ServidorFalso Servidor = new();

    private readonly List<string> _guardados = [];

    public VentanasNuevasDelUsuarioTests() : base(Servicios)
    {
        Servidor.Peticiones.Clear();
        Servidor.Responder = (req, _) => (req.Method.Method, req.RequestUri!.AbsolutePath) switch
        {
            ("GET", "/api/sesion/politica-de-la-cooperativa") =>
                ServidorFalso.Json(HttpStatusCode.OK, new { countDeviceActivity = false, ventanasNuevas = new[] { "personas" } }),
            ("GET", "/api/profile/preferencias") =>
                ServidorFalso.Json(HttpStatusCode.OK, new { favoritos = Array.Empty<string>(), ventanasNuevas = Array.Empty<string>() }),
            ("PUT", "/api/profile/preferencias") => new HttpResponseMessage(HttpStatusCode.NoContent),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
        Servidor.AntesDeResponder = async req =>
        {
            if (req.Method == HttpMethod.Put && req.Content is not null) _guardados.Add(await req.Content.ReadAsStringAsync());
        };
    }

    private static void Servicios(IServiceCollection s)
    {
        var almacen = new AlmacenEnMemoria();
        var sesion = new RenovadorDeSesion(almacen, new FabricaDeUnSoloServidor(Servidor), new RelojFijo(Ahora));
        var cadena = new RenovacionDeSesionHandler(sesion) { InnerHandler = new AuthBearerHandler(almacen) { InnerHandler = Servidor } };
        var http = new HttpClient(cadena, disposeHandler: false) { BaseAddress = new Uri("https://erp.pruebas") };
        s.AddSingleton(sesion);
        s.AddSingleton(http);
        s.AddSingleton<AuthenticationStateProvider, EstadoDeAutenticacionFalso>();
        s.AddSingleton<CentralAuthClient>();
        s.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        s.AddSingleton<PreferenciasClient>();
        s.AddSingleton<InterruptorDeVentanas>();
    }

    private async Task ConSesionAsync() =>
        await Services.GetRequiredService<CentralAuthClient>()
            .AdoptSessionAsync(Jwt.ConVencimiento(Ahora.AddMinutes(15)), Ahora.AddMinutes(15), "refresh-1", Ahora.AddHours(12));

    private static readonly IReadOnlyList<VentanasNuevas.Ventana> PersonasYProductos =
        VentanasNuevas.Todas.Where(v => v.Codigo is "personas" or "productos").ToList();

    [Fact]
    public async Task Sin_ventanas_con_version_nueva_la_seccion_no_aparece_ni_pregunta_nada()
    {
        await ConSesionAsync();
        Servidor.Peticiones.Clear();

        var cut = Render<VentanasNuevasDelUsuario>(p => p.Add(c => c.Ventanas, Array.Empty<VentanasNuevas.Ventana>()));

        cut.Markup.Trim().Should().BeEmpty();
        Servidor.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public async Task Sin_decir_cuales_ofrece_las_que_ya_tienen_version_nueva()
    {
        // T416: Productos es la primera con versión nueva; T411 suma Personas.
        await ConSesionAsync();

        var cut = Render<VentanasNuevasDelUsuario>();

        cut.WaitForAssertion(() => cut.Find("[data-ventana='productos']").HasAttribute("disabled").Should().BeFalse());
        cut.Find("[data-ventana='personas']").HasAttribute("disabled").Should().BeFalse();
        cut.FindAll("[data-ventana]").Select(c => c.GetAttribute("data-ventana"))
            .Should().BeEquivalentTo(VentanasNuevas.ConVersionNueva);
    }

    [Fact]
    public async Task La_que_enciende_la_cooperativa_sale_marcada_y_sin_poder_cambiarse()
    {
        await ConSesionAsync();

        var cut = Render<VentanasNuevasDelUsuario>(p => p.Add(c => c.Ventanas, PersonasYProductos));

        cut.WaitForAssertion(() => cut.Find("[data-ventana='personas']").HasAttribute("checked").Should().BeTrue());
        cut.Find("[data-ventana='personas']").HasAttribute("disabled").Should().BeTrue();
        cut.Markup.Should().Contain("Encendida para toda la cooperativa.");
        cut.Find("[data-ventana='productos']").HasAttribute("checked").Should().BeFalse();
        cut.Find("[data-ventana='productos']").HasAttribute("disabled").Should().BeFalse();
    }

    [Fact]
    public async Task Marcar_una_la_guarda_en_la_preferencia_y_vale_desde_ya()
    {
        await ConSesionAsync();
        var interruptor = Services.GetRequiredService<InterruptorDeVentanas>();
        var cut = Render<VentanasNuevasDelUsuario>(p => p.Add(c => c.Ventanas, PersonasYProductos));
        cut.WaitForAssertion(() => cut.Find("[data-ventana='personas']").HasAttribute("checked").Should().BeTrue());

        cut.Find("[data-ventana='productos']").Click();

        cut.WaitForAssertion(() => _guardados.Should().ContainSingle());
        _guardados[0].Should().Contain("ui.ventanas-nuevas").And.Contain("productos").And.NotContain("personas");
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Guardado"));
        (await interruptor.EncendidaAsync("productos")).Should().BeTrue();
    }
}
