using FluentAssertions;
using IngenIA365ERP.Shared.Components.Cartera;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Cartera;

/// <summary>2026-12-17: lo que la versión con el kit muestra de un valor propuesto es lo que se imprime.</summary>
public sealed class CamposDeLosDocumentosParaFirmaTests
{
    [Theory]
    [InlineData("150000", "150000"), InlineData("150000.50", "150000.50"), InlineData("12,5", "12.5"), InlineData("1.500.000", "1500000")]
    [InlineData("-3", "-3"), InlineData("", null), InlineData(null, null), InlineData("abc", null)]
    public void Un_numero_se_lee_con_el_punto_o_la_coma_decimal(string? texto, string? valor) =>
        EstadoDeLosDocumentosParaFirma.Numero(texto).Should().Be(valor is null ? null : decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture));

    [Theory]
    [InlineData(null, true), InlineData("30", true), InlineData("12,5", true), InlineData("12.5", true), InlineData("150.000", false), InlineData("abc", false)]
    public void Un_numero_que_se_veria_distinto_va_como_texto(string? propuesto, bool igual) =>
        EstadoDeLosDocumentosParaFirma.SeVeComoSeImprime(propuesto).Should().Be(igual);

    [Theory]
    [InlineData("2026-12-05"), InlineData("05/12/2026"), InlineData("5/12/2026")]
    public void Una_fecha_se_lee_dia_mes_ano(string texto) => EstadoDeLosDocumentosParaFirma.Fecha(texto).Should().Be(new DateOnly(2026, 12, 5));
}
