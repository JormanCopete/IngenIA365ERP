using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T314 y T322): el diálogo del kit. Cinco tamaños y ningún otro ancho; el contenido sólo existe mientras está
/// abierto; espera y error a la vista; se cierra con la equis salvo cuando no se puede.
/// </summary>
public class DialogoTests : PruebaDelKit
{
    [Theory]
    [InlineData(TamanoDeDialogo.S, "560px")]
    [InlineData(TamanoDeDialogo.M, "720px")]
    [InlineData(TamanoDeDialogo.L, "900px")]
    [InlineData(TamanoDeDialogo.XL, "1100px")]
    [InlineData(TamanoDeDialogo.Completo, "100%")]
    public void Cada_tamano_tiene_su_ancho_y_el_dialogo_lo_lleva(TamanoDeDialogo tamano, string ancho)
    {
        MedidasDelKit.AnchoDe(tamano).Should().Be(ancho);

        var cut = Render<Dialogo>(p => p.Add(d => d.Visible, true).Add(d => d.Titulo, "Ficha").Add(d => d.Tamano, tamano));

        cut.Find(".e-dialog").ClassList.Should().Contain("kit-dialogo").And.Contain("kit-dialogo-" + tamano.ToString().ToLowerInvariant());
        // El ancho lo aplica el JavaScript de Syncfusion, que aquí no corre: se mira lo que el kit le pasa.
        cut.FindComponent<Syncfusion.Blazor.Popups.SfDialog>().Instance.Width.Should().Be(ancho);
    }

    [Fact]
    public void Abierto_muestra_titulo_contenido_y_pie()
    {
        var cut = Render<Dialogo>(p => p
            .Add(d => d.Visible, true)
            .Add(d => d.Titulo, "Nuevo banco")
            .AddChildContent("<p class='contenido'>Los datos del banco</p>")
            .Add(d => d.Pie, (RenderFragment)(b => b.AddMarkupContent(0, "<span class='accion'>Guardar</span>"))));

        cut.Find(".kit-dialogo-titulo").TextContent.Should().Be("Nuevo banco");
        cut.Find(".contenido").TextContent.Should().Be("Los datos del banco");
        cut.Find(".kit-dialogo-pie .accion").TextContent.Should().Be("Guardar");
        cut.FindAll(".e-dlg-closeicon-btn").Should().NotBeEmpty("se cierra con la equis");
    }

    [Fact]
    public void Cerrado_no_pinta_su_contenido()
    {
        var cut = Render<Dialogo>(p => p.Add(d => d.Visible, false).Add(d => d.Titulo, "Nuevo banco").AddChildContent("<p class='contenido'>x</p>"));

        cut.FindAll(".contenido").Should().BeEmpty();
    }

    [Fact]
    public void Mientras_espera_el_contenido_lleva_el_indicador_y_el_error_se_dice_arriba()
    {
        var cut = Render<Dialogo>(p => p
            .Add(d => d.Visible, true)
            .Add(d => d.Titulo, "Nuevo banco")
            .Add(d => d.Cargando, true)
            .Add(d => d.Error, "No se pudo guardar: el código ya existe")
            .AddChildContent("<p class='contenido'>x</p>"));

        cut.Find(".zona-cargable").ClassList.Should().Contain("esta-cargando");
        var error = cut.Find(".kit-dialogo-error");
        error.TextContent.Should().Be("No se pudo guardar: el código ya existe");
        error.GetAttribute("role").Should().Be("alert");
    }

    [Fact]
    public void Avisa_que_se_cerro_una_vez_y_sin_el_evento_de_Syncfusion()
    {
        // T421: el evento Closed llega unos 400 ms tarde y cierra el diálogo que se volvió a abrir en ese rato.
        var cierres = 0;
        var cut = Render<Dialogo>(p => p.Add(d => d.Visible, true).Add(d => d.Titulo, "Cuotas").Add(d => d.AlCerrar, () => cierres++));
        cut.FindComponents<Syncfusion.Blazor.Popups.DialogEvents>().Should().BeEmpty("sin AlAbrir no se suscribe a nada");

        cut.Render(p => p.Add(d => d.Titulo, "Cuotas pendientes"));
        cierres.Should().Be(0);
        cut.Render(p => p.Add(d => d.Visible, false));
        cut.Render(p => p.Add(d => d.Titulo, "Plan"));
        cierres.Should().Be(1);

        cut.Render(p => p.Add(d => d.Visible, true));
        cut.Find(".e-dlg-closeicon-btn").Click();
        cierres.Should().Be(2, "con la equis también");
    }

    [Fact]
    public void Con_AlAbrir_se_suscribe_solo_a_la_apertura()
    {
        var cut = Render<Dialogo>(p => p.Add(d => d.Visible, true).Add(d => d.Titulo, "Ficha").Add(d => d.AlAbrir, () => { }));

        var eventos = cut.FindComponent<Syncfusion.Blazor.Popups.DialogEvents>().Instance;
        eventos.Opened.HasDelegate.Should().BeTrue();
        eventos.Closed.HasDelegate.Should().BeFalse();
    }

    [Fact]
    public void Sin_pie_no_hay_pie_y_si_no_es_cerrable_no_hay_equis()
    {
        var cut = Render<Dialogo>(p => p.Add(d => d.Visible, true).Add(d => d.Titulo, "Firmando").Add(d => d.Cerrable, false));

        cut.FindAll(".kit-dialogo-pie").Should().BeEmpty();
        cut.FindAll(".e-dlg-closeicon-btn").Should().BeEmpty();
    }
}
