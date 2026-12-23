using System.Net;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Personas;
using IngenIA365ERP.Shared.Services.Adjuntos;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Cartera;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.JSInterop;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Personas;

/// <summary>
/// Feature 039: las autorizaciones de tratamiento de datos donde se necesitan. No hay nada marcado por defecto, la persona nueva la lleva en su alta y el soporte
/// se sube después, y si algo falla el alta no se pierde: queda qué pasó y se reintenta.
/// </summary>
public class EstadoDeAutorizacionesTests
{
    private static readonly Guid Ana = Guid.Parse("8d1f0c3e-0000-4000-8000-000000000001");
    private static readonly Guid Politica = Guid.Parse("8d1f0c3e-0000-4000-8000-000000000002");

    private readonly ServidorDeCartera _servidor = new();
    private readonly NotificacionesGrabadas _avisos = new() { Advertencias = [] };
    private readonly List<string> _cuerpos = [];
    private readonly EstadoDeAutorizaciones _estado;

    private string[] _permisos = [EstadoDeAutorizaciones.PermisoDeRegistrar];
    private bool _hayPolitica = true;
    private bool _exigeSoporte;
    private string _tratamiento = "Missing";
    private bool _registroFalla;

    public EstadoDeAutorizacionesTests()
    {
        _servidor.Responder = Responder;
        var (http, auth) = _servidor.Sesion();
        _estado = new EstadoDeAutorizaciones(new ConfiguracionDeCarteraClient(http, auth), new PersonasClient(http, auth),
            new AdjuntosClient(http, auth, new SinNavegador()), new PermisosDelUsuario(http, auth, new EstadoDeAutenticacionFalso { Claims = [("active_tenant_id", "x")] }, _avisos), _avisos);
    }

    private HttpResponseMessage Responder(HttpRequestMessage req)
    {
        if (req.Method == HttpMethod.Post) _cuerpos.Add(req.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
        return (req.Method.Method, req.RequestUri!.AbsolutePath) switch
        {
            ("GET", "/api/admin/permissions/mine") => ServidorDeCartera.Json(HttpStatusCode.OK, new { isGlobalMasterAdmin = false, permissions = _permisos }),
            ("GET", "/api/compliance/habeas-data/policies/current") => _hayPolitica
                ? ServidorDeCartera.Json(HttpStatusCode.OK, new { policyVersionPublicId = Politica, version = 3, title = "Aviso", text = "Texto", publishedAt = DateTime.UnixEpoch })
                : ServidorDeCartera.Json(HttpStatusCode.NotFound, new { code = "Compliance.HabeasData.NoCurrentPolicy", message = "No hay." }),
            ("GET", "/api/compliance/habeas-data/authorizations/status") => ServidorDeCartera.Json(HttpStatusCode.OK, new
            {
                personPublicId = Ana,
                personName = "ANA PEREZ",
                policy = _hayPolitica ? new { publicId = Politica, version = 3, title = "Aviso", text = "Texto" } : null,
                items = new[] { new { purpose = 1, contactChannel = (int?)null, status = _tratamiento, hasEvidence = false, requiresEvidence = _exigeSoporte, decidedAt = (DateTime?)null } },
            }),
            ("POST", var ruta) when ruta.StartsWith("/api/compliance/habeas-data/authorizations", StringComparison.Ordinal) => _registroFalla
                ? ServidorDeCartera.Json(HttpStatusCode.UnprocessableEntity, new { code = "X", message = "No se pudo." })
                : ServidorDeCartera.Json(HttpStatusCode.OK, new { publicId = Guid.NewGuid(), recorded = new[] { new { purpose = 1 } }, omitted = Array.Empty<object>() }),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    [Fact]
    public async Task Una_persona_nueva_abre_sin_nada_marcado_y_exige_elegir()
    {
        await _estado.AbrirNuevaAsync();

        _estado.Eleccion.Should().Be(EleccionDeAutorizacion.Ninguna, "autorizar es un acto explícito");
        _estado.Opcion.Should().BeNull();
        _estado.PuedeElegir.Should().BeTrue();
        _estado.FaltaElegir().Should().Contain("Omitir por ahora");
        _estado.ParaElAlta("Asociados").Should().BeNull();
    }

    [Theory]
    [InlineData(EleccionDeAutorizacion.Todas, true)]
    [InlineData(EleccionDeAutorizacion.SoloTratamiento, false)]
    public async Task La_eleccion_de_una_persona_nueva_viaja_con_su_alta(EleccionDeAutorizacion eleccion, bool todas)
    {
        await _estado.AbrirNuevaAsync();
        _estado.Eleccion = eleccion;

        _estado.FaltaElegir().Should().BeNull();
        _estado.ParaElAlta("Asociados").Should().Be(new AutorizacionAlCrearDto("Accepted", Politica, "Asociados", todas));
        _estado.QuedaPorRegistrar.Should().BeFalse("sin soporte no queda nada para después del alta");
        _estado.QuedaSinAutorizacion.Should().BeFalse();
    }

    [Fact]
    public async Task Omitir_deja_el_alta_normal_y_avisa()
    {
        await _estado.AbrirNuevaAsync();
        _estado.Eleccion = EleccionDeAutorizacion.Omitir;

        _estado.FaltaElegir().Should().BeNull();
        _estado.ParaElAlta("Asociados").Should().BeNull();
        _estado.QuedaPorRegistrar.Should().BeFalse();
        _estado.QuedaSinAutorizacion.Should().BeTrue();
    }

    [Fact]
    public async Task Sin_politica_publicada_lo_dice_y_no_exige_elegir()
    {
        _hayPolitica = false;
        await _estado.AbrirNuevaAsync();

        _estado.SinPolitica.Should().BeTrue();
        _estado.PuedeElegir.Should().BeFalse();
        _estado.FaltaElegir().Should().BeNull();
        _estado.QuedaSinAutorizacion.Should().BeTrue();
    }

    [Fact]
    public async Task Con_el_soporte_elegido_queda_una_segunda_parte_y_si_falla_dice_que_paso()
    {
        await _estado.AbrirNuevaAsync();
        _estado.Eleccion = EleccionDeAutorizacion.Todas;
        _estado.PuedeAdjuntar.Should().BeTrue();
        await _estado.ElegirSoporteAsync(new ArchivoElegido("k", "firmado.pdf", "application/pdf", 10, "00"));
        _estado.QuedaPorRegistrar.Should().BeTrue();

        (await _estado.RegistrarAsync(Ana)).Should().BeFalse("el servidor no autorizó la subida");

        _estado.Error.Should().Contain("El soporte no se pudo subir");
        _estado.Eleccion.Should().Be(EleccionDeAutorizacion.Todas, "se reintenta sin volver a elegir");
        _servidor.Vistas.Should().NotContain(v => v.Ruta.Contains("habeas-data/authorizations", StringComparison.Ordinal), "sin el soporte no se registra a medias");
    }

    [Fact]
    public async Task De_una_persona_existente_registra_lo_elegido_y_conserva_la_clave_al_reintentar()
    {
        await _estado.AbrirAsync(Ana);
        _estado.Estado!.PersonName.Should().Be("ANA PEREZ");
        _estado.Eleccion = EleccionDeAutorizacion.SoloTratamiento;
        _registroFalla = true;

        (await _estado.RegistrarAsync(Ana)).Should().BeFalse();
        _estado.Error.Should().Be("No se pudo.");
        _registroFalla = false;
        (await _estado.RegistrarAsync(Ana)).Should().BeTrue();

        var claves = _servidor.Vistas.Where(v => v.Metodo == "POST").Select(v => v.Clave).ToList();
        claves.Should().HaveCount(2);
        claves.Distinct().Should().ContainSingle("reintentar lo mismo no registra dos veces").Which.Should().NotBeNullOrEmpty();
        JsonDocument.Parse(_cuerpos[^1]).RootElement.GetProperty("purpose").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task Si_la_cooperativa_exige_soporte_no_registra_sin_el()
    {
        _exigeSoporte = true;
        await _estado.AbrirAsync(Ana);
        _estado.Eleccion = EleccionDeAutorizacion.SoloTratamiento;

        (await _estado.RegistrarAsync(Ana)).Should().BeFalse();

        _estado.Error.Should().Contain("exige el soporte firmado");
        _cuerpos.Should().BeEmpty();
    }

    [Fact]
    public async Task Con_el_tratamiento_vigente_no_exige_elegir_ni_avisa()
    {
        _tratamiento = "Active";
        await _estado.AbrirAsync(Ana);

        _estado.FaltaElegir().Should().BeNull();
        _estado.QuedaSinAutorizacion.Should().BeFalse();
    }

    [Fact]
    public async Task Quien_solo_consulta_ve_el_estado_y_no_puede_registrar()
    {
        _permisos = [EstadoDeAutorizaciones.PermisoDeVer];
        await _estado.AbrirAsync(Ana);

        _estado.Estado.Should().NotBeNull();
        _estado.PuedeElegir.Should().BeFalse();
        _estado.FaltaElegir().Should().BeNull("a quien no puede registrar no se le exige");
        _estado.QuedaSinAutorizacion.Should().BeTrue();
    }

    [Fact]
    public async Task Quien_no_tiene_ninguno_de_los_dos_permisos_no_consulta_el_estado()
    {
        _permisos = [];
        await _estado.AbrirAsync(Ana);

        _estado.PuedeVer.Should().BeFalse();
        _estado.FaltaElegir().Should().BeNull();
        _servidor.Vistas.Should().NotContain(v => v.Ruta.Contains("authorizations/status", StringComparison.Ordinal));
    }

    [Fact]
    public void La_persona_que_falta_sale_solo_del_error_de_autorizacion()
    {
        var data = JsonSerializer.SerializeToElement(new { personPublicId = Ana });

        AutorizacionFaltante.De(new ResultadoDeInventario<string>(false, null, AutorizacionFaltante.Codigo, "Falta.", 422, data)).Should().Be(Ana);
        AutorizacionFaltante.De(new ResultadoDeInventario<string>(false, null, "Otro", "Otro.", 422, data)).Should().BeNull();
    }

    /// <summary>El navegador de las pruebas: soltar un archivo no hace nada.</summary>
    private sealed class SinNavegador : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => new(default(TValue)!);
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => new(default(TValue)!);
    }
}
