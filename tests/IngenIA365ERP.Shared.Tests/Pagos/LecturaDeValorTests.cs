using System.Globalization;
using FluentAssertions;
using IngenIA365ERP.Shared.Services.Pagos;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Pagos;

/// <summary>
/// Feature 022 (T053; FR-007) y 036 (decisión del dueño, 2026-12-15): el punto es siempre decimal, en cantidades y en dinero, igual que la
/// coma; los miles se escriben sin separar. Lo que no cabe o no se entiende se dice en vez de adivinarse.
/// </summary>
public class LecturaDeValorTests
{
    private static decimal D(string s) => decimal.Parse(s, CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("1.500", "1.5")]
    [InlineData("15.680", "15.68")]
    [InlineData("0.125", "0.125")]
    [InlineData("00.125", "0.125")]
    [InlineData(".125", "0.125")]
    [InlineData("1,5", "1.5")]
    [InlineData("1,500", "1.5")]
    [InlineData("12.5", "12.5")]
    [InlineData("50.000", "50")]
    [InlineData("0.000", "0")]
    [InlineData("5.", "5")]
    public void Un_solo_separador_es_el_decimal(string escrito, string esperado)
    {
        // Cantidad y dinero leen igual.
        LecturaDeValor.Leer(escrito, decimales: 4, cantidad: true).Should().Be((true, (decimal?)D(esperado), (string?)null));
        LecturaDeValor.Leer(escrito, decimales: 4).Should().Be((true, (decimal?)D(esperado), (string?)null));
    }

    [Theory]
    [InlineData("50000", 50000)]
    [InlineData("50 000", 50000)]
    [InlineData("50\u00A0000", 50000)]
    [InlineData("$ 2000", 2000)]
    [InlineData("  7 ", 7)]
    [InlineData("1.250.000", 1250000)]
    [InlineData("1,250,000", 1250000)]
    [InlineData("1 250 000", 1250000)]
    public void Los_miles_van_sin_separar_o_de_forma_que_no_haya_otra_lectura(string escrito, int esperado)
    {
        LecturaDeValor.Leer(escrito).Valor.Should().Be(esperado);
        LecturaDeValor.Leer(escrito, decimales: 4, cantidad: true).Valor.Should().Be(esperado);
    }

    [Theory]
    [InlineData("1.234,56", "1234.56")]
    [InlineData("1,234.56", "1234.56")]
    [InlineData("1.234.567,8", "1234567.8")]
    [InlineData("50 000,5", "50000.5")]
    [InlineData("46.782,35", "46782.35")]
    public void Con_varios_separadores_el_ultimo_es_el_decimal(string escrito, string esperado)
    {
        LecturaDeValor.Leer(escrito, decimales: 2).Valor.Should().Be(D(esperado));
    }

    [Theory]
    [InlineData("50.000", 0, "El punto es el decimal y aquí no van decimales: si son miles, escriba 50000.")]
    [InlineData("50.000", 2, "El punto es el decimal y aquí caben 2: si son miles, escriba 50000.")]
    [InlineData("1,500", 2, "La coma es el decimal y aquí caben 2: si son miles, escriba 1500.")]
    [InlineData("12.5", 0, "En pesos no hay decimales: escriba el valor entero (50000).")]
    [InlineData("1.234,56", 0, "En pesos no hay decimales: escriba el valor entero (50000).")]
    [InlineData("0.125", 2, "Admite hasta 2 decimales.")]
    [InlineData("1234.567", 2, "Admite hasta 2 decimales.")]
    public void Si_no_caben_los_decimales_no_se_acepta_y_dice_que_escribir(string escrito, int decimales, string motivo)
    {
        LecturaDeValor.Leer(escrito, decimales).Should().Be((false, (decimal?)null, motivo));
    }

    [Theory]
    [InlineData("+5", true, "5")]
    [InlineData("+5", false, "5")]
    [InlineData(" + 1.5 ", true, "1.5")]
    [InlineData("$ +1,5", true, "1.5")]
    [InlineData("-5", true, "-5")]
    public void El_mas_al_inicio_es_un_valor_positivo(string escrito, bool negativos, string esperado)
    {
        LecturaDeValor.Leer(escrito, decimales: 2, permiteNegativos: negativos).Should().Be((true, (decimal?)D(esperado), (string?)null));
    }

    [Theory]
    [InlineData("+")]
    [InlineData("++5")]
    [InlineData("+-5")]
    [InlineData("-+5")]
    [InlineData("5+")]
    [InlineData("5+3")]
    public void Un_mas_en_otro_lugar_no_se_entiende(string escrito)
    {
        var (valido, valor, motivo) = LecturaDeValor.Leer(escrito, decimales: 2, permiteNegativos: true);
        (valido, valor).Should().Be((false, (decimal?)null));
        motivo.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Una_cantidad_entera_lo_dice_como_cantidad()
    {
        LecturaDeValor.Leer("12.5", cantidad: true).Motivo.Should().Be("Esta cantidad es entera: escríbala sin decimales.");
        LecturaDeValor.Leer("1.500", cantidad: true).Motivo.Should().Contain("escriba 1500");
    }

    [Theory]
    [InlineData("12.34.5")]
    [InlineData("0.125.000")]
    [InlineData("0.125,5")]
    [InlineData("1.234,567,8")]
    [InlineData("1.234 567")]
    [InlineData("12 5")]
    [InlineData("1234.567,8")]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("abc")]
    [InlineData("1e5")]
    public void Lo_que_no_se_entiende_no_se_adivina(string escrito)
    {
        var (valido, valor, motivo) = LecturaDeValor.Leer(escrito, decimales: 4);

        valido.Should().BeFalse();
        valor.Should().BeNull();
        motivo.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Nunca_sale_un_valor_de_miles_de_un_solo_separador()
    {
        // La regla de fondo, sobre todas las formas «a.bcd» y «a,bcd» de uno a tres dígitos, con cualquier número de decimales.
        foreach (var entero in new[] { 1, 9, 15, 50, 100, 999 })
            foreach (var resto in new[] { "000", "125", "500", "680", "999" })
                foreach (var separador in new[] { '.', ',' })
                    for (var decimales = 0; decimales <= 6; decimales++)
                    {
                        var escrito = $"{entero}{separador}{resto}";
                        var (valido, valor, _) = LecturaDeValor.Leer(escrito, decimales);
                        valido.Should().Be(decimales >= 3, $"«{escrito}» con {decimales} decimales");
                        if (valido) valor.Should().Be(D($"{entero}.{resto}"));
                    }
    }

    [Fact]
    public void Vacio_es_nulo_y_es_valido()
    {
        LecturaDeValor.Leer("   ").Should().Be((true, (decimal?)null, (string?)null));
    }

    [Fact]
    public void El_negativo_solo_si_se_admite()
    {
        LecturaDeValor.Leer("-5000").Valido.Should().BeFalse();
        LecturaDeValor.Leer("-5000", permiteNegativos: true).Valor.Should().Be(-5000m);
        LecturaDeValor.Leer("-0.125", decimales: 4, permiteNegativos: true, cantidad: true).Valor.Should().Be(-0.125m);
    }

    [Theory]
    [InlineData(50000, 0, "50,000")]
    [InlineData(1234.5, 2, "1,234.50")]
    public void Se_muestra_con_los_miles_de_Colombia(decimal valor, int decimales, string esperado)
    {
        LecturaDeValor.Mostrar(valor, decimales).Should().Be(esperado);
    }

    [Theory]
    [InlineData(46782, "46,782", "46782")]
    [InlineData(46782.35, "46,782.35", "46782.35")]
    [InlineData(0.5, "0.50", "0.50")]
    public void Un_monto_del_cobro_muestra_sus_centavos_solo_si_los_tiene(decimal valor, string enPantalla, string alDigitar)
    {
        // 2026-11-12: con «N0» un total de 46.782,35 se veía 46.782 y lo escrito nunca cuadraba.
        LecturaDeValor.MostrarMonto(valor).Should().Be(enPantalla);
        LecturaDeValor.MontoParaEditar(valor).Should().Be(alDigitar);
    }

    [Theory]
    [InlineData(0.125, 4)]
    [InlineData(1500, 4)]
    [InlineData(15680, 4)]
    [InlineData(1234567, 2)]
    [InlineData(1.5, 4)]
    [InlineData(50000, 0)]
    [InlineData(1500.25, 2)]
    [InlineData(-1500.25, 2)]
    [InlineData(0.000001, 6)]
    public void Lo_que_muestra_un_campo_editable_se_vuelve_a_leer_igual(decimal valor, int decimales)
    {
        var mostrado = LecturaDeValor.ParaEditar(valor, decimales);

        mostrado.Should().NotContain(",", "no separa los miles");
        LecturaDeValor.Leer(mostrado, decimales, permiteNegativos: true).Valor.Should().Be(valor, $"«{mostrado}»");
    }
}
