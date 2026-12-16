using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Recaudo;
using IngenIA365ERP.Shared.Components.Recaudo.SesionesDeCajaConElKit;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Recaudo;
using IngenIA365ERP.Shared.Tests.Inventario;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Recaudo;

/// <summary>
/// 2026-12-16: «Actualizar» en Mi caja llama a <c>CargarAsync</c> por referencia. Se pintaba antes de apagar el indicador y la pantalla, que no le pasa
/// ningún parámetro, no lo volvía a pintar: las cajas quedaban bajo «Consultando sus cajas cerradas…». Las dos versiones comparten la lógica.
/// Ninguna prueba de aquí puede pintar el componente a mano: eso taparía la falla.
/// </summary>
public class MisCajasCerradasTests : PruebaDelKit
{
    private readonly ServidorDeIntegracion _servidor;
    private readonly PuertaDeRespuestas _puerta;

    public MisCajasCerradasTests() : this(new ServidorDeIntegracion()) { }

    private MisCajasCerradasTests(ServidorDeIntegracion servidor) : this(servidor, new PuertaDeRespuestas(servidor)) { }

    private MisCajasCerradasTests(ServidorDeIntegracion servidor, PuertaDeRespuestas puerta) : base(servicios =>
    {
        servicios.AddSingleton(new SesionesClient(new HttpClient(puerta) { BaseAddress = new Uri("https://erp.pruebas") }, servidor.ConSesion().Auth));
        servicios.AddSingleton<INotificationService>(new NotificacionesGrabadas { Advertencias = [] });
    }) => (_servidor, _puerta) = (servidor, puerta);

    [Fact]
    public Task En_la_version_de_hoy_al_actualizar_se_ve_lo_nuevo_y_se_apaga_el_indicador() => AlActualizarAsync<MisCajasCerradas>();

    [Fact]
    public Task En_la_version_con_el_kit_al_actualizar_se_ve_lo_nuevo_y_se_apaga_el_indicador() => AlActualizarAsync<CajasCerradasDeHoy>();

    [Fact]
    public Task En_la_version_de_hoy_si_la_consulta_se_corta_se_apaga_el_indicador() => SiSeCortaAsync<MisCajasCerradas>();

    [Fact]
    public Task En_la_version_con_el_kit_si_la_consulta_se_corta_se_apaga_el_indicador() => SiSeCortaAsync<CajasCerradasDeHoy>();

    private async Task AlActualizarAsync<TPanel>() where TPanel : PanelDeMisCajasCerradas
    {
        var vista = Abierta<TPanel>();
        Responde("C1", "C2");

        await ActualizarAsync(vista);

        vista.Markup.Should().Contain("C2");
        Consultando(vista).Should().BeFalse("ya contestó");
    }

    private async Task SiSeCortaAsync<TPanel>() where TPanel : PanelDeMisCajasCerradas
    {
        var vista = Abierta<TPanel>();
        _servidor.Responder = _ => throw new TaskCanceledException("tiempo agotado");
        var pintadas = vista.RenderCount;

        await FluentActions.Awaiting(() => ActualizarAsync(vista)).Should().ThrowAsync<TaskCanceledException>();

        vista.RenderCount.Should().BeGreaterThan(pintadas, "se pinta por cualquier salida");
        vista.Markup.Should().Contain("C1");
        Consultando(vista).Should().BeFalse();
    }

    private IRenderedComponent<TPanel> Abierta<TPanel>() where TPanel : PanelDeMisCajasCerradas
    {
        Responde("C1");
        _puerta.Abrir();
        var vista = Render<TPanel>();
        vista.WaitForAssertion(() => vista.Markup.Should().Contain("C1"));
        Consultando(vista).Should().BeFalse();
        _puerta.Cerrar();
        return vista;
    }

    private static bool Consultando<TPanel>(IRenderedComponent<TPanel> vista) where TPanel : PanelDeMisCajasCerradas =>
        vista.Find(".zona-cargable").GetAttribute("aria-busy") == "true";

    private async Task ActualizarAsync<TPanel>(IRenderedComponent<TPanel> vista) where TPanel : PanelDeMisCajasCerradas
    {
        Task consulta = null!;
        await vista.InvokeAsync(() => { consulta = vista.Instance.CargarAsync(); });
        _puerta.Abrir();
        await consulta;
    }

    private void Responde(params string[] cajas) => _servidor.Responder = _ => ServidorDeIntegracion.Json(HttpStatusCode.OK, cajas.Select(caja => new
    {
        sessionPublicId = Guid.NewGuid(), cashBoxCode = caja, collectionPointCode = "P1", businessDate = "2026-12-16", status = 3,
        closedAt = (DateTime?)null, totalCounted = 1000, totalDifference = 0, canCorrect = true, canRequestReopening = false,
    }));
}
