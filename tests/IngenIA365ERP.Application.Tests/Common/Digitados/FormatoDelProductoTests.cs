using FluentAssertions;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Shared.Configuration;
using IngenIA365ERP.Shared.Services.Pagos;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Common.Digitados;

/// <summary>2026-12-21: un solo formato de valores, «1,234,567.89», igual en el servidor y en la pantalla, con las fechas de Colombia.</summary>
public class FormatoDelProductoTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Los_valores_van_con_coma_de_miles_y_punto_decimal(bool servidor)
    {
        var c = servidor ? FormatoDelProducto.Cultura : CulturaDelProducto.Cultura;

        1234567.89m.ToString("N2", c).Should().Be("1,234,567.89");
        (-1234.5m).ToString("#,##0.##", c).Should().Be("-1,234.5");
        1234567.89m.ToString("C2", c).Should().Contain("1,234,567.89").And.Contain("$");
        0.2682m.ToString("P2", c).Should().Contain("26.82");
        new DateTime(2026, 12, 31).ToString("d 'de' MMMM 'de' yyyy", c).Should().Be("31 de diciembre de 2026");
        c.IsReadOnly.Should().BeTrue();
    }

    [Fact]
    public void El_servidor_y_la_pantalla_usan_el_mismo()
    {
        CulturaDelProducto.Cultura.Name.Should().Be(FormatoDelProducto.Cultura.Name);
        CulturaDelProducto.Cultura.NumberFormat.Should().BeEquivalentTo(FormatoDelProducto.Cultura.NumberFormat);
    }

    [Fact]
    public void Lo_que_se_muestra_se_puede_volver_a_leer()
    {
        LecturaDeValor.Leer(LecturaDeValor.Mostrar(1234567.89m, 2), 2).Valor.Should().Be(1234567.89m);
        LecturaDeValor.Leer(LecturaDeValor.ParaEditar(1234.5m, 2), 2).Valor.Should().Be(1234.5m);
    }

    [Fact]
    public void Las_cedulas_conservan_sus_puntos() => FormatoDelProducto.NumeroDeDocumento(31234567).Should().Be("31.234.567");
}
