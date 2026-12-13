using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T318 y T322): la fecha y el rango, siempre día/mes/año.
/// </summary>
public class CampoFechaTests : PruebaDelKit
{
    [Fact]
    public void La_fecha_se_muestra_dia_mes_ano_y_dice_como_escribirla()
    {
        var cut = Render<CampoFecha<DateTime?>>(p => p.Add(c => c.Etiqueta, "Fecha").Add(c => c.Valor, new DateTime(2026, 12, 31)));

        var input = cut.Find("input");
        input.GetAttribute("value").Should().Be("31/12/2026");
        cut.Find("label").GetAttribute("for").Should().Be(input.Id);

        Render<CampoFecha<DateTime?>>().Find("input").GetAttribute("placeholder").Should().Be("dd/mm/aaaa");
    }

    [Fact]
    public void El_rango_muestra_las_dos_fechas()
    {
        var cut = Render<RangoDeFechas>(p => p.Add(c => c.Desde, new DateTime(2026, 12, 1)).Add(c => c.Hasta, new DateTime(2026, 12, 31)));

        var valor = cut.Find("input").GetAttribute("value");
        valor.Should().Contain("01/12/2026").And.Contain("31/12/2026");
    }
}
