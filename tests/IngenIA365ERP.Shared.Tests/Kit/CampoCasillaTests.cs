using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T320 y T322): la casilla y el interruptor, con el rótulo al lado.
/// </summary>
public class CampoCasillaTests : PruebaDelKit
{
    [Fact]
    public void La_casilla_lleva_su_rotulo_al_lado_y_cambia_el_valor()
    {
        bool? valor = null;
        var cut = Render<CampoCasilla>(p => p.Add(c => c.Etiqueta, "Incluir inactivos").Add(c => c.ValorChanged, v => valor = v));

        cut.Find(".kit-campo").ClassList.Should().Contain("kit-campo-lateral");
        cut.Markup.Should().Contain("Incluir inactivos");
        cut.Find("input[type=checkbox]").Click();
        valor.Should().BeTrue();
    }

    [Fact]
    public void El_interruptor_cambia_tambien_con_un_clic_en_su_rotulo_salvo_si_esta_deshabilitado()
    {
        var cambios = new List<bool>();
        var cut = Render<CampoInterruptor>(p => p.Add(c => c.Etiqueta, "Módulo encendido").Add(c => c.ValorChanged, v => cambios.Add(v)));

        cut.Find(".kit-interruptor-rotulo").Click();
        cambios.Should().Equal(true);

        cut.Render(p => p.Add(c => c.Deshabilitado, true));
        cut.Find(".kit-interruptor-rotulo").Click();
        cambios.Should().Equal(true);
    }
}
