using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (2026-12-16): la lista que va dentro de las líneas, un select del navegador con el marco del kit. Cubre los dos casos en que
/// una lista se queda vieja: las opciones que cambian por dentro de la misma lista, y la pantalla que no acepta lo elegido.
/// </summary>
public class CampoListaDeLineaTests : PruebaDelKit
{
    private static List<OpcionDeLista<string?>> Unidades() => [new("und", "UND"), new("caja", "CAJA")];

    private static IEnumerable<string> Textos(IRenderedComponent<CampoListaDeLinea<string?>> cut) => cut.FindAll("option").Select(o => o.TextContent);

    [Fact]
    public void Muestra_lo_elegido_y_avisa_lo_que_se_elige()
    {
        string? elegido = "caja";
        var cut = Render<CampoListaDeLinea<string?>>(p => p.Add(c => c.Opciones, Unidades()).Add(c => c.Valor, elegido).Add(c => c.Obligatorio, true)
            .Add(c => c.ValorChanged, v => { elegido = v; }));

        cut.Find("select").GetAttribute("value").Should().Be("caja");
        Textos(cut).Should().Equal("UND", "CAJA");
        cut.Find("select").Change("und");
        elegido.Should().Be("und");
    }

    [Fact]
    public void Si_la_pantalla_no_acepta_lo_elegido_sigue_mostrando_lo_anterior()
    {
        var avisos = 0;
        var cut = Render<CampoListaDeLinea<string?>>(p => p.Add(c => c.Opciones, Unidades()).Add(c => c.Valor, "und").Add(c => c.ValorChanged, _ => { avisos++; }));

        cut.Find("select").Change("caja");

        avisos.Should().Be(1);
        cut.Find("select").GetAttribute("value").Should().Be("und");
    }

    [Fact]
    public void Las_opciones_que_cambian_por_dentro_de_la_misma_lista_se_ven()
    {
        var opciones = Unidades();
        var cut = Render<CampoListaDeLinea<string?>>(p => p.Add(c => c.Opciones, opciones).Add(c => c.Valor, "und").Add(c => c.Obligatorio, true));

        opciones.Add(new("bulto", "BULTO"));
        cut.Render(p => p.Add(c => c.Valor, "bulto"));

        Textos(cut).Should().Equal("UND", "CAJA", "BULTO");
        cut.Find("select").GetAttribute("value").Should().Be("bulto");
    }

    [Fact]
    public void Lo_que_no_es_obligatorio_se_puede_dejar_vacio()
    {
        string? elegido = "und";
        var cut = Render<CampoListaDeLinea<string?>>(p => p.Add(c => c.Opciones, Unidades()).Add(c => c.Valor, elegido).Add(c => c.Placeholder, "—")
            .Add(c => c.ValorChanged, v => { elegido = v; }));

        Textos(cut).Should().Equal("—", "UND", "CAJA");
        cut.Find("select").Change("");
        elegido.Should().BeNull();
    }

    [Fact]
    public void Sin_nada_elegido_lo_pide_y_lo_obligatorio_no_se_puede_dejar_asi()
    {
        var cut = Render<CampoListaDeLinea<string?>>(p => p.Add(c => c.Opciones, Unidades()).Add(c => c.Obligatorio, true));

        Textos(cut).Should().Equal("Elija…", "UND", "CAJA");
        cut.FindAll("option")[0].HasAttribute("disabled").Should().BeTrue();
    }

    [Fact]
    public void Cargando_lo_dice_y_no_se_abre()
    {
        var cut = Render<CampoListaDeLinea<string?>>(p => p.Add(c => c.Cargando, true).Add(c => c.Valor, "und"));

        Textos(cut).Should().Equal("Cargando…");
        cut.Find("select").HasAttribute("disabled").Should().BeTrue();
    }

    [Fact]
    public void De_solo_lectura_se_lee_y_no_se_elige()
    {
        var cut = Render<CampoListaDeLinea<string?>>(p => p.Add(c => c.Opciones, Unidades()).Add(c => c.Valor, "caja").Add(c => c.SoloLectura, true));

        cut.FindAll("select").Should().BeEmpty();
        cut.Find("input[readonly]").GetAttribute("value").Should().Be("CAJA");
    }

    [Fact]
    public void Fuera_del_recorrido_Enter_y_Tab_pasan_de_largo()
    {
        Render<CampoListaDeLinea<string?>>(p => p.Add(c => c.Opciones, Unidades()).Add(c => c.FueraDelRecorrido, true)).Find("select").GetAttribute("tabindex").Should().Be("-1");
        Render<CampoListaDeLinea<string?>>(p => p.Add(c => c.Opciones, Unidades())).Find("select").HasAttribute("tabindex").Should().BeFalse();
    }
}
