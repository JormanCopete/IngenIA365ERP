using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Tablero;
using IngenIA365ERP.Shared.Services.Tablero;
using IngenIA365ERP.Shared.Tests.Inventario;
using IngenIA365ERP.Shared.Tests.Kit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Tablero;

/// <summary>
/// 2026-12-16: «Actualizar» del inicio llama a <c>ActualizarAsync</c> por referencia. Se pintaba antes de apagar el indicador, y como no recibe
/// parámetros nadie volvía a pintarlo: los pendientes quedaban bajo «Cargando…». Ninguna prueba de aquí puede pintar el componente a mano.
/// </summary>
public class PendientesDelTableroTests : PruebaDelKit
{
    private readonly ServidorDeIntegracion _servidor;
    private readonly PuertaDeRespuestas _puerta;
    private readonly IRenderedComponent<PendientesDelTablero> _vista;

    public PendientesDelTableroTests() : this(new ServidorDeIntegracion()) { }

    private PendientesDelTableroTests(ServidorDeIntegracion servidor) : this(servidor, new PuertaDeRespuestas(servidor)) { }

    private PendientesDelTableroTests(ServidorDeIntegracion servidor, PuertaDeRespuestas puerta) : base(servicios =>
        servicios.AddSingleton(new TableroClient(new HttpClient(puerta) { BaseAddress = new Uri("https://erp.pruebas") }, servidor.ConSesion().Auth)))
    {
        (_servidor, _puerta) = (servidor, puerta);
        Responde();
        _puerta.Abrir();
        _vista = Render<PendientesDelTablero>();
        _vista.WaitForAssertion(() => _vista.Markup.Should().Contain("No tiene nada pendiente."));
        Cargando.Should().BeFalse();
        _puerta.Cerrar();
    }

    [Fact]
    public async Task Al_actualizar_se_ven_los_pendientes_y_se_apaga_el_indicador()
    {
        Responde(new { codigo = "X", titulo = "Comprobantes en borrador", grupo = "Contabilidad", cantidad = 3, ruta = "/contabilidad/comprobantes" });

        await ActualizarAsync();

        _vista.Markup.Should().Contain("Comprobantes en borrador");
        Cargando.Should().BeFalse("ya contestó");
    }

    [Fact]
    public async Task Si_no_se_pueden_leer_se_dice_y_se_apaga_el_indicador()
    {
        _servidor.Responder = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        await ActualizarAsync();

        _vista.Markup.Should().Contain("No se pudieron leer los pendientes.");
        Cargando.Should().BeFalse("ya contestó");
    }

    private bool Cargando => _vista.Find(".zona-cargable").GetAttribute("aria-busy") == "true";

    private async Task ActualizarAsync()
    {
        Task actualizacion = null!;
        await _vista.InvokeAsync(() => { actualizacion = _vista.Instance.ActualizarAsync(); });
        _puerta.Abrir();
        await actualizacion;
    }

    private void Responde(params object[] pendientes) => _servidor.Responder = _ => ServidorDeIntegracion.Json(HttpStatusCode.OK, pendientes);
}
