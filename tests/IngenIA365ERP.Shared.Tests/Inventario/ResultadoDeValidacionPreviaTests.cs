using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Inventario;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Tests.Kit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Inventario;

/// <summary>
/// 2026-12-16: lo que se ve de la validación previa de Contabilidad cuando la pantalla la pide y el borrador ya estaba guardado, así que
/// <c>Documento</c> no cambia y la pantalla no vuelve a pintar este componente. Antes, «Preguntando a Contabilidad…» se quedaba encendido y el
/// motivo del rechazo no aparecía: ninguna prueba de aquí puede pintar el componente a mano, porque eso taparía la falla.
/// </summary>
public class ResultadoDeValidacionPreviaTests : PruebaDelKit
{
    private static readonly Guid Borrador = Guid.NewGuid();
    private readonly ServidorDeIntegracion _servidor;
    private readonly Puerta _puerta;
    private readonly IRenderedComponent<ResultadoDeValidacionPrevia> _vista;

    public ResultadoDeValidacionPreviaTests() : this(new ServidorDeIntegracion()) { }

    private ResultadoDeValidacionPreviaTests(ServidorDeIntegracion servidor) : this(servidor, new Puerta(servidor)) { }

    private ResultadoDeValidacionPreviaTests(ServidorDeIntegracion servidor, Puerta puerta) : base(servicios =>
        servicios.AddSingleton(new InventarioClient(new HttpClient(puerta) { BaseAddress = new Uri("https://erp.pruebas") }, servidor.ConSesion().Auth)))
    {
        (_servidor, _puerta) = (servidor, puerta);
        _vista = Render<ResultadoDeValidacionPrevia>(p => p.Add(x => x.Documento, Borrador));
    }

    [Fact]
    public async Task El_rechazo_muestra_su_motivo_y_apaga_el_indicador()
    {
        Responde(new { applies = true, postingMode = 1, responded = true, isPostable = false, errors = new[] { Error() }, warnings = Array.Empty<object>(), elapsedMs = 42 });

        (await ValidarAsync()).Should().BeFalse();

        Texto.Should().Contain("Contabilidad no podría contabilizar este documento tal como está.").And.Contain("La cuenta 613520 exige centro de costo.");
    }

    [Fact]
    public async Task El_borrador_recien_guardado_que_llega_por_argumento_tambien_se_ve()
    {
        var recienGuardado = Guid.NewGuid();
        Responde(new { applies = true, postingMode = 1, responded = true, isPostable = false, errors = new[] { Error() }, warnings = Array.Empty<object>(), elapsedMs = 42 });

        (await ValidarAsync(recienGuardado)).Should().BeFalse();

        _servidor.Vistas.Single().Ruta.Should().Contain(recienGuardado.ToString());
        Texto.Should().Contain("La cuenta 613520 exige centro de costo.");
    }

    [Fact]
    public async Task Lo_contabilizable_se_dice_y_al_limpiar_desaparece()
    {
        Responde(new
        {
            applies = true, postingMode = 1, responded = true, isPostable = true, errors = Array.Empty<object>(),
            warnings = new[] { new { messageType = "AjusteInventarioAprobado", code = "X", message = "El tercero no tiene municipio." } }, elapsedMs = 42,
        });

        (await ValidarAsync()).Should().BeTrue();
        Texto.Should().Contain("Contabilidad lo puede contabilizar").And.Contain("El tercero no tiene municipio.");

        await _vista.InvokeAsync(_vista.Instance.Limpiar);
        Texto.Should().BeEmpty("después de confirmar no queda un mensaje viejo");
    }

    [Fact]
    public async Task Lo_que_no_pasa_a_Contabilidad_se_dice()
    {
        Responde(new { applies = false, postingMode = 3, responded = true, isPostable = (bool?)null, errors = Array.Empty<object>(), warnings = Array.Empty<object>(), elapsedMs = 1 });

        (await ValidarAsync()).Should().BeTrue();

        Texto.Should().Contain("Este documento no pasa a Contabilidad");
    }

    [Theory]
    [InlineData("Bloquear", false, "no confirmar sin la validación de Contabilidad")]
    [InlineData("ConfirmarConPendiente", true, "confirmar igual")]
    public async Task Sin_respuesta_se_dice_la_politica_de_la_cooperativa(string politica, bool sigue, string texto)
    {
        Responde(new { applies = true, postingMode = 1, responded = false, isPostable = (bool?)null, errors = Array.Empty<object>(), warnings = Array.Empty<object>(), elapsedMs = 3000 }, politica);

        (await ValidarAsync()).Should().Be(sigue);

        Texto.Should().Contain("Contabilidad no respondió a tiempo.").And.Contain(texto);
    }

    [Fact]
    public async Task Si_la_consulta_falla_se_apaga_el_indicador_y_se_puede_seguir()
    {
        _servidor.Responder = _ => throw new HttpRequestException("sin red");

        (await ValidarAsync()).Should().BeTrue("la confirmación vuelve a evaluar");

        Texto.Should().BeEmpty();
    }

    [Fact]
    public async Task Si_la_consulta_se_corta_con_un_error_el_indicador_tambien_se_apaga()
    {
        _servidor.Responder = _ => throw new TaskCanceledException("tiempo agotado");

        await FluentActions.Awaiting(() => ValidarAsync()).Should().ThrowAsync<TaskCanceledException>();

        Preguntando.Should().BeFalse();
    }

    private string Texto => _vista.Find(".zona-cargable").TextContent.Trim();

    private bool Preguntando => _vista.Find(".zona-cargable").GetAttribute("aria-busy") == "true";

    /// <summary>Como la pantalla: pide la validación y espera. Mientras Contabilidad no contesta, el indicador está encendido; al terminar, apagado.</summary>
    private async Task<bool> ValidarAsync(Guid? borrador = null)
    {
        Task<bool> validacion = null!;
        await _vista.InvokeAsync(() => { validacion = _vista.Instance.ValidarAsync(borrador); });
        Preguntando.Should().BeTrue("Contabilidad todavía no contesta");
        _puerta.Abrir();
        var sigue = await validacion;
        Preguntando.Should().BeFalse("ya contestó");
        return sigue;
    }

    private void Responde(object validacion, string politica = "Bloquear") => _servidor.Responder = peticion =>
        ServidorDeIntegracion.Json(HttpStatusCode.OK, peticion.Method == HttpMethod.Get ? new[] { Politica(politica) } : validacion);

    private static object Error() => new
    {
        messageType = "AjusteInventarioAprobado", lineNumber = 2, account = new { code = "613520", name = (string?)null }, rule = "Accounting.Line.CostCenterRequired",
        message = "La cuenta 613520 exige centro de costo.", whoFixes = new { module = "Inventario", page = "/inventario/ajustes", permission = "Inventory.Adjustments.Create" },
    };

    private static object Politica(string valor) => new
    {
        module = "INV", key = "Contabilidad.PoliticaSinRespuesta", description = "", type = "Enum", defaultValue = "Bloquear", allowedScopes = Array.Empty<int>(),
        sealedOnConfirm = false, requiresLegalSource = false, availableFrom = "I1", current = new { value = valor, source = "Company" },
        overrides = Array.Empty<object>(), scheduled = Array.Empty<object>(),
    };

    /// <summary>Detiene la respuesta hasta que la prueba la deja pasar: así se ve lo que hay en pantalla mientras tanto.</summary>
    private sealed class Puerta(HttpMessageHandler servidor) : DelegatingHandler(servidor)
    {
        private readonly TaskCompletionSource _abierta = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Abrir() => _abierta.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await _abierta.Task.WaitAsync(ct);
            return await base.SendAsync(request, ct);
        }
    }
}
