using FluentAssertions;
using IngenIA365ERP.Shared.Services.Pagos;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Pagos;

/// <summary>
/// Feature 022 (T053; FR-007): el valor en pesos se lee sin la ambigüedad del <c>type=number</c>: «50.000» son cincuenta mil, no
/// cincuenta, y lo que no se entiende se dice en vez de adivinarse.
/// </summary>
public class LecturaDeValorTests
{
    [Theory]
    [InlineData("50000", 50000)]
    [InlineData("50.000", 50000)]
    [InlineData("50 000", 50000)]
    [InlineData("1.250.000", 1250000)]
    [InlineData("1,250,000", 1250000)]
    [InlineData("$ 2.000", 2000)]
    [InlineData("  7 ", 7)]
    public void En_pesos_los_separadores_son_de_miles(string escrito, int esperado)
    {
        var (valido, valor, _) = LecturaDeValor.Leer(escrito);

        valido.Should().BeTrue();
        valor.Should().Be(esperado);
    }

    [Theory]
    [InlineData("12.5")]
    [InlineData("1.234,56")]
    [InlineData("12.34.5")]
    [InlineData("abc")]
    [InlineData("1.234,567")]
    public void En_pesos_lo_que_no_es_un_entero_no_se_adivina(string escrito)
    {
        var (valido, valor, motivo) = LecturaDeValor.Leer(escrito);

        valido.Should().BeFalse();
        valor.Should().BeNull();
        motivo.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("12,5", "12.5")]
    [InlineData("12.5", "12.5")]
    [InlineData("12.500", "12500")]
    [InlineData("1.234,56", "1234.56")]
    [InlineData("1,234.56", "1234.56")]
    [InlineData("0,25", "0.25")]
    public void Con_decimales_la_coma_es_decimal_y_el_punto_de_miles_si_arma_grupos(string escrito, string esperado)
    {
        var (valido, valor, _) = LecturaDeValor.Leer(escrito, decimales: 2);

        valido.Should().BeTrue();
        valor.Should().Be(decimal.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Mas_decimales_de_los_admitidos_se_dice()
    {
        LecturaDeValor.Leer("1,234", decimales: 2).Valido.Should().BeFalse();
    }

    [Fact]
    public void Vacio_es_nulo_y_es_valido()
    {
        LecturaDeValor.Leer("   ").Should().Be((true, (decimal?)null, (string?)null));
    }

    [Fact]
    public void El_negativo_solo_si_se_admite()
    {
        LecturaDeValor.Leer("-5.000").Valido.Should().BeFalse();
        LecturaDeValor.Leer("-5.000", permiteNegativos: true).Valor.Should().Be(-5000m);
    }

    [Theory]
    [InlineData(50000, 0, "50.000")]
    [InlineData(1234.5, 2, "1.234,50")]
    public void Se_muestra_con_los_miles_de_Colombia(decimal valor, int decimales, string esperado)
    {
        LecturaDeValor.Mostrar(valor, decimales).Should().Be(esperado);
    }

    [Theory]
    [InlineData(46782, "46.782")]
    [InlineData(46782.35, "46.782,35")]
    [InlineData(0.5, "0,50")]
    public void Un_monto_del_cobro_muestra_sus_centavos_solo_si_los_tiene(decimal valor, string esperado)
    {
        // 2026-11-12: con «N0» un total de 46.782,35 se veía 46.782 y lo escrito nunca cuadraba.
        LecturaDeValor.MostrarMonto(valor).Should().Be(esperado);
    }

    [Fact]
    public void Un_monto_del_cobro_se_escribe_con_sus_centavos()
    {
        LecturaDeValor.Leer("46.782,35", LecturaDeValor.DecimalesDeMonto).Valor.Should().Be(46782.35m);
        LecturaDeValor.Leer("46.782", LecturaDeValor.DecimalesDeMonto).Valor.Should().Be(46782m, "el punto con tres dígitos sigue siendo de miles");
        LecturaDeValor.Leer("50000", LecturaDeValor.DecimalesDeMonto).Valor.Should().Be(50000m);
    }

    // ---- 036 (decisión del dueño, 2026-12-14): en una cantidad, sólo «0.xxx» tiene punto decimal ----

    [Theory]
    [InlineData("0.125", "0.125")]
    [InlineData("0,125", "0.125")]
    [InlineData("00.125", "0.125")]
    [InlineData("0.5", "0.5")]
    [InlineData(".125", "0.125")]
    [InlineData("0.000125", "0.000125")]
    [InlineData("0.000", "0")]
    public void En_una_cantidad_lo_que_empieza_por_cero_tiene_punto_decimal(string escrito, string esperado)
    {
        var (valido, valor, _) = LecturaDeValor.Leer(escrito, decimales: 6, cantidad: true);

        valido.Should().BeTrue();
        valor.Should().Be(decimal.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("15.680", "15680")]
    [InlineData("1.500", "1500")]
    [InlineData("1,5", "1.5")]
    [InlineData("12.5", "12.5")]
    [InlineData("1.234.567", "1234567")]
    [InlineData("1.500,25", "1500.25")]
    [InlineData("1,234.56", "1234.56")]
    [InlineData("1500", "1500")]
    public void En_una_cantidad_lo_demas_se_lee_como_hasta_hoy(string escrito, string esperado)
    {
        // El pedido del 2026-12-10 para Compras sigue: «15.680» es quince mil seiscientos ochenta y los decimales van con coma.
        var esperadoDecimal = decimal.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture);

        LecturaDeValor.Leer(escrito, decimales: 4, cantidad: true).Valor.Should().Be(esperadoDecimal);
        LecturaDeValor.Leer(escrito, decimales: 4).Valor.Should().Be(esperadoDecimal, "fuera del cero, cantidad y dinero leen igual");
    }

    [Theory]
    [InlineData("0.125.000")]
    [InlineData("0,125,000")]
    [InlineData("0.125,5")]
    [InlineData("0,125.5")]
    public void En_una_cantidad_un_cero_con_puntos_de_miles_no_se_adivina(string escrito)
    {
        var (valido, valor, motivo) = LecturaDeValor.Leer(escrito, decimales: 4, cantidad: true);

        valido.Should().BeFalse();
        valor.Should().BeNull();
        motivo.Should().Contain("empieza por cero");
    }

    [Fact]
    public void En_una_cantidad_el_negativo_y_los_decimales_siguen_sus_reglas()
    {
        LecturaDeValor.Leer("-0.125", decimales: 4, permiteNegativos: true, cantidad: true).Valor.Should().Be(-0.125m);
        LecturaDeValor.Leer("-0.125", decimales: 4, cantidad: true).Valido.Should().BeFalse();
        LecturaDeValor.Leer("0.125", decimales: 2, cantidad: true).Motivo.Should().Be("Admite hasta 2 decimales.", "no se vuelve 125");
        LecturaDeValor.Leer("0.125", cantidad: true).Motivo.Should().Be("Esta cantidad es entera: escríbala sin decimales.");
        LecturaDeValor.Leer("12.5", cantidad: true).Motivo.Should().Be("Esta cantidad es entera: escríbala sin decimales.");
        LecturaDeValor.Leer("1.500", cantidad: true).Valor.Should().Be(1500m);
    }

    [Theory]
    [InlineData(0.125, 6)]
    [InlineData(0.125, 4)]
    [InlineData(1500, 4)]
    [InlineData(15680, 4)]
    [InlineData(1234567, 4)]
    [InlineData(1.5, 4)]
    [InlineData(1500.25, 4)]
    [InlineData(0.000001, 6)]
    public void Una_cantidad_que_se_muestra_se_vuelve_a_leer_igual(decimal valor, int decimales)
    {
        // El campo relee lo que se ve si se toca: con decimales («0,1250») o sin ellos si es entera («1.500»). La pantalla nunca muestra
        // «0.xxx» con punto, así que lo que se ve no cambia de valor al releerlo.
        var conDecimales = LecturaDeValor.Mostrar(valor, decimales);
        LecturaDeValor.Leer(conDecimales, decimales, cantidad: true).Valor.Should().Be(valor, $"«{conDecimales}»");
        if (valor == decimal.Truncate(valor))
        {
            var entera = LecturaDeValor.Mostrar(valor);
            LecturaDeValor.Leer(entera, decimales, cantidad: true).Valor.Should().Be(valor, $"«{entera}»");
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void En_dinero_el_cero_con_punto_sigue_siendo_de_miles(int decimales)
    {
        // La decisión del 2026-12-14 es sólo para las cantidades: el dinero no cambia.
        LecturaDeValor.Leer("0.125", decimales).Valor.Should().Be(125m);
    }
}
