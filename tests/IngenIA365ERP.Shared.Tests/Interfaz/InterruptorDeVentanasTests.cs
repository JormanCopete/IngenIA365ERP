using System.Net;
using FluentAssertions;
using IngenIA365ERP.Shared.Services.Interfaz;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Sesion;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Interfaz;

/// <summary>
/// Feature 036 (T400): una ventana del piloto se abre con su versión nueva sólo si la enciende la cooperativa (llega con la política de la
/// cooperativa) o el usuario (sus preferencias). Todo lo demás es apagado y deja la versión de hoy: una API o un cliente viejo sin el
/// campo, una respuesta que falla, un código que no existe, la lista de otra cooperativa.
/// </summary>
public class InterruptorDeVentanasTests
{
    private static readonly DateTime Ahora = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);

    private readonly RelojFijo _reloj = new(Ahora);
    private readonly AlmacenEnMemoria _almacen = new();
    private readonly ServidorFalso _servidor = new();
    private readonly List<string> _delUsuario = [];
    private int _lecturasDelUsuario;
    private bool _fallaLaLecturaDelUsuario;

    private async Task<(RenovadorDeSesion Sesion, InterruptorDeVentanas Interruptor)> ConSesionAsync(Func<HttpResponseMessage> politica)
    {
        var sesion = new RenovadorDeSesion(_almacen, new FabricaDeUnSoloServidor(_servidor), _reloj);
        await sesion.AdoptarAsync(Jwt.ConVencimiento(Ahora.AddMinutes(15)), Ahora.AddMinutes(15), "refresh-1", Ahora.AddHours(12));
        _servidor.Responder = (req, _) => req.RequestUri!.AbsolutePath == "/api/sesion/politica-de-la-cooperativa"
            ? politica()
            : new HttpResponseMessage(HttpStatusCode.OK);
        var interruptor = new InterruptorDeVentanas(sesion, _ =>
        {
            _lecturasDelUsuario++;
            if (_fallaLaLecturaDelUsuario) throw new HttpRequestException("sin red");
            return Task.FromResult<IReadOnlyList<string>?>(_delUsuario.ToList());
        });
        return (sesion, interruptor);
    }

    private static Func<HttpResponseMessage> Politica(params string[] ventanas) =>
        () => ServidorFalso.Json(HttpStatusCode.OK, new { countDeviceActivity = false, ventanasNuevas = ventanas });

    [Fact]
    public async Task Apagado_ninguna_ventana_cambia()
    {
        var (_, interruptor) = await ConSesionAsync(Politica());

        foreach (var ventana in VentanasNuevas.Todas)
            (await interruptor.EncendidaAsync(ventana.Codigo)).Should().BeFalse($"{ventana.Nombre} sigue con la versión de hoy");
    }

    [Fact]
    public async Task Una_API_vieja_sin_el_campo_deja_todo_apagado()
    {
        var (sesion, interruptor) = await ConSesionAsync(() => ServidorFalso.Json(HttpStatusCode.OK, new { countDeviceActivity = true }));

        (await interruptor.EncendidaAsync("personas")).Should().BeFalse();
        sesion.VentanasNuevasDeLaCooperativa.Should().BeEmpty();
        sesion.ContarActividadDelEquipo.Should().BeTrue("lo demás de la política se sigue leyendo igual");
    }

    [Fact]
    public async Task La_cooperativa_enciende_las_suyas_y_solo_esas()
    {
        var (_, interruptor) = await ConSesionAsync(Politica("personas"));

        (await interruptor.EncendidaAsync("personas")).Should().BeTrue();
        (await interruptor.EncendidaAsync("productos")).Should().BeFalse();
    }

    [Fact]
    public async Task El_usuario_enciende_las_suyas_aunque_la_cooperativa_no()
    {
        _delUsuario.Add("productos");
        var (_, interruptor) = await ConSesionAsync(Politica());

        (await interruptor.EncendidaAsync("productos")).Should().BeTrue();
        (await interruptor.EncendidaAsync("personas")).Should().BeFalse();
    }

    [Fact]
    public async Task Un_codigo_que_no_existe_queda_apagado_aunque_venga_encendido()
    {
        _delUsuario.Add("inventada");
        var (_, interruptor) = await ConSesionAsync(Politica("otra-inventada"));

        (await interruptor.EncendidaAsync("inventada")).Should().BeFalse();
        (await interruptor.EncendidaAsync("otra-inventada")).Should().BeFalse();
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Si_la_politica_no_llega_la_cooperativa_no_enciende_nada(HttpStatusCode respuesta)
    {
        var (_, interruptor) = await ConSesionAsync(() => new HttpResponseMessage(respuesta));

        (await interruptor.EncendidaAsync("personas")).Should().BeFalse();
    }

    [Fact]
    public async Task Si_la_lista_del_usuario_no_se_puede_leer_vale_apagado_y_se_vuelve_a_pedir()
    {
        _delUsuario.Add("personas");
        _fallaLaLecturaDelUsuario = true;
        var (_, interruptor) = await ConSesionAsync(Politica());

        (await interruptor.EncendidaAsync("personas")).Should().BeFalse();

        _fallaLaLecturaDelUsuario = false;
        (await interruptor.EncendidaAsync("personas")).Should().BeTrue();
        _lecturasDelUsuario.Should().Be(2);
    }

    [Fact]
    public async Task La_lista_del_usuario_se_pide_una_vez_por_cooperativa()
    {
        _delUsuario.Add("personas");
        var (sesion, interruptor) = await ConSesionAsync(Politica());

        await interruptor.EncendidaAsync("personas");
        await interruptor.EncendidaAsync("productos");
        _lecturasDelUsuario.Should().Be(1);

        // Cambiar de cooperativa es adoptar otro token como actividad: lo de la anterior no se arrastra.
        await sesion.AdoptarAsync(Jwt.ConVencimiento(Ahora.AddMinutes(15), "ana-en-otra"), Ahora.AddMinutes(15), "refresh-2", Ahora.AddHours(12));
        _delUsuario.Clear();

        (await interruptor.EncendidaAsync("personas")).Should().BeFalse();
        _lecturasDelUsuario.Should().Be(2);
    }

    [Fact]
    public async Task Al_cambiar_de_cooperativa_las_ventanas_de_la_anterior_no_se_arrastran()
    {
        var (sesion, interruptor) = await ConSesionAsync(Politica("personas"));
        (await interruptor.EncendidaAsync("personas")).Should().BeTrue();

        _servidor.Responder = (_, _) => new HttpResponseMessage(HttpStatusCode.InternalServerError);
        await sesion.AdoptarAsync(Jwt.ConVencimiento(Ahora.AddMinutes(15), "ana-en-otra"), Ahora.AddMinutes(15), "refresh-2", Ahora.AddHours(12));

        sesion.VentanasNuevasDeLaCooperativa.Should().BeEmpty();
        (await interruptor.EncendidaAsync("personas")).Should().BeFalse("la otra cooperativa no respondió: vale apagado");
    }

    [Fact]
    public async Task Al_cerrar_sesion_se_apaga()
    {
        var (sesion, _) = await ConSesionAsync(Politica("personas"));
        await sesion.CargarPoliticaDeLaCooperativaAsync();
        sesion.VentanasNuevasDeLaCooperativa.Should().Contain("personas");

        sesion.Limpiar();

        sesion.VentanasNuevasDeLaCooperativa.Should().BeEmpty();
    }

    [Fact]
    public async Task Lo_que_el_usuario_acaba_de_guardar_vale_sin_volver_a_pedirlo()
    {
        var (_, interruptor) = await ConSesionAsync(Politica());
        (await interruptor.EncendidaAsync("productos")).Should().BeFalse();

        interruptor.Recordar(["productos", "inventada"]);

        (await interruptor.EncendidaAsync("productos")).Should().BeTrue();
        (await interruptor.DelUsuarioAsync()).Should().BeEquivalentTo(["productos"]);
        _lecturasDelUsuario.Should().Be(1);
    }
}
