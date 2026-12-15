using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Componentes;

/// <summary>Feature 036 (2026-12-15): con un valor sin entender o fuera de sus topes, el formulario no se guarda y dice por qué.</summary>
public class ValoresDelFormularioTests : BunitContext
{
    private readonly NotificacionesGrabadas _avisos = new() { Advertencias = [] };

    public ValoresDelFormularioTests()
    {
        Services.AddSingleton<INotificationService>(_avisos);
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<ValoresDelFormulario> Formulario(Action<decimal?> recibir, decimal? minimo = null, decimal? maximo = null, bool conCampo = true) =>
        Render<ValoresDelFormulario>(p => Contenido(p, recibir, minimo, maximo, conCampo));

    private void Contenido(ComponentParameterCollectionBuilder<ValoresDelFormulario> p, Action<decimal?> recibir, decimal? minimo, decimal? maximo, bool conCampo)
    {
        if (conCampo)
            p.AddChildContent<CampoDinero>(c => c.Add(x => x.Minimo, minimo).Add(x => x.Maximo, maximo)
                .Add(x => x.ValorChanged, EventCallback.Factory.Create<decimal?>(this, recibir)));
        else p.AddChildContent("<p>sin campo</p>");
    }

    [Fact]
    public async Task Con_algo_sin_entender_no_se_guarda_y_al_corregirlo_si()
    {
        decimal? recibido = null;
        var cut = Formulario(v => recibido = v);

        cut.Find("input").Change("950.000");

        cut.Find("[role=alert]").TextContent.Should().Contain("escriba 950000", "el motivo se ve sin pasar el ratón");
        (await cut.InvokeAsync(() => cut.Instance.FaltaCorregirAsync())).Should().BeTrue();
        _avisos.Advertencias.Should().ContainSingle().Which.Should().Contain("No se guardó").And.Contain("escriba 950000");
        recibido.Should().BeNull();

        cut.Find("input").Change("950000");

        cut.FindAll("[role=alert]").Should().BeEmpty();
        (await cut.InvokeAsync(() => cut.Instance.FaltaCorregirAsync())).Should().BeFalse();
        recibido.Should().Be(950000m);
    }

    [Theory]
    [InlineData("0.25", "El valor mínimo es 0,5.")]
    [InlineData("100.01", "El valor máximo es 100.")]
    public async Task Fuera_de_los_topes_no_se_acepta_ni_se_cambia_por_el_tope(string escrito, string motivo)
    {
        var avisos = 0;
        var cut = Formulario(_ => avisos++, 0.5m, 100m);

        cut.Find("input").Change(escrito);

        avisos.Should().Be(0);
        cut.Find("input").GetAttribute("value").Should().Be(escrito);
        cut.Find("[role=alert]").TextContent.Should().Be(motivo);
        (await cut.InvokeAsync(() => cut.Instance.FaltaCorregirAsync())).Should().BeTrue();
    }

    [Fact]
    public async Task Un_campo_que_se_quita_de_la_pantalla_deja_de_impedir_que_se_guarde()
    {
        var cut = Formulario(_ => { });
        cut.Find("input").Change("abc");

        cut.Render(p => Contenido(p, _ => { }, null, null, conCampo: false));

        (await cut.InvokeAsync(() => cut.Instance.FaltaCorregirAsync())).Should().BeFalse();
    }
}
