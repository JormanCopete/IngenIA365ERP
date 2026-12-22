using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T317 y T322): el dinero y la cantidad, con el motor que cerró la etapa 0 (CampoDeValor con LecturaDeValor). Lo que no se
/// entiende se dice bajo el campo y no cambia el valor.
/// </summary>
public class CampoDineroTests : PruebaDelKit
{
    [Theory]
    [InlineData("50000", 50000)]
    [InlineData("50 000", 50000)]
    [InlineData("46.782,35", 46782.35)]
    public void El_dinero_se_lee_como_lo_escriba_la_persona(string escrito, double esperado)
    {
        decimal? valor = null;
        var cut = Render<CampoDinero>(p => p.Add(c => c.Etiqueta, "Valor").Add(c => c.ValorChanged, v => valor = v));

        cut.Find("input").Change(escrito);

        valor.Should().Be((decimal)esperado);
        cut.Find("label").GetAttribute("for").Should().Be(cut.Find("input").Id);
    }

    [Fact]
    public void El_dinero_que_no_se_entiende_se_dice_debajo_y_al_corregirlo_se_quita()
    {
        var avisos = 0;
        var cut = Render<CampoDinero>(p => p.Add(c => c.SinCentavos, true).Add(c => c.ValorChanged, _ => avisos++));

        cut.Find("input").Change("12,5");

        avisos.Should().Be(0);
        cut.Find(".kit-campo-error").TextContent.Should().NotBeNullOrWhiteSpace();
        cut.Find(".kit-campo").ClassList.Should().Contain("kit-con-error");
        cut.Find("input").GetAttribute("aria-invalid").Should().Be("true");

        cut.Find("input").Change("12.500");

        avisos.Should().Be(0);
        cut.Find(".kit-campo-error").TextContent.Should().Contain("escriba 12500");

        cut.Find("input").Change("12500");

        avisos.Should().Be(1);
        cut.FindAll(".kit-campo-error").Should().BeEmpty();
        cut.Find("input").GetAttribute("value").Should().Be("12500");
    }

    [Fact]
    public void El_error_de_la_pantalla_tambien_se_dice_en_el_dinero()
    {
        var cut = Render<CampoDinero>(p => p.Add(c => c.Valor, 0m).Add(c => c.Error, "El valor debe ser mayor que cero"));

        cut.Find(".kit-campo-error").TextContent.Should().Be("El valor debe ser mayor que cero");
        cut.Find("input").GetAttribute("aria-invalid").Should().Be("true");
    }

    [Fact]
    public void La_cantidad_admite_los_decimales_de_su_unidad()
    {
        decimal? valor = null;
        var cut = Render<CampoCantidad>(p => p.Add(c => c.Decimales, 3).Add(c => c.ValorChanged, v => valor = v));

        cut.Find("input").Change("2,5");

        valor.Should().Be(2.5m);
        cut.Find("input").GetAttribute("value").Should().Be("2.500");
    }

    [Theory]
    [InlineData("0.125", 0.125, "0.125000")]
    [InlineData("1.500", 1.5, "1.500000")]
    [InlineData("1500", 1500, "1500")]
    public void En_la_cantidad_el_punto_es_decimal(string escrito, decimal esperado, string mostrado)
    {
        // 036 (decisión del dueño, 2026-12-15).
        decimal? valor = null;
        var cut = Render<CampoCantidad>(p => p.Add(c => c.Decimales, 6).Add(c => c.ValorChanged, v => valor = v));

        cut.Find("input").Change(escrito);

        valor.Should().Be(esperado);
        cut.Find("input").GetAttribute("value").Should().Be(mostrado);
    }

    [Fact]
    public void En_el_dinero_el_punto_tambien_es_decimal()
    {
        decimal? valor = null;
        var cut = Render<CampoDinero>(p => p.Add(c => c.ValorChanged, v => valor = v));

        cut.Find("input").Change("15.68");
        valor.Should().Be(15.68m);

        cut.Find("input").Change("50.000");
        valor.Should().Be(15.68m, "«50.000» no es cincuenta ni cincuenta mil: no se acepta");
        cut.Find(".kit-campo-error").TextContent.Should().Contain("escriba 50000");
    }

    [Fact]
    public void Lo_que_se_puede_editar_va_sin_puntos_de_miles_y_lo_que_no_con_ellos()
    {
        var cut = Render<CampoDinero>(p => p.Add(c => c.Valor, 1250000m));
        cut.Find("input").GetAttribute("value").Should().Be("1250000");

        cut.Render(p => p.Add(c => c.Deshabilitado, true));
        cut.Find("input").GetAttribute("value").Should().Be("1,250,000");

        cut.Render(p => p.Add(c => c.Deshabilitado, false));
        cut.Find("input").GetAttribute("value").Should().Be("1250000");
    }
}
