using FluentAssertions;
using IngenIA365ERP.Application.Common.Digitados;
using IngenIA365ERP.Shared.Services.Pagos;

namespace IngenIA365ERP.Application.Tests.Common.Digitados;

/// <summary>
/// El servidor lee los pesos digitados igual que la pantalla: los mismos textos, por <c>LecturaDeValor</c> (el archivo de Shared, enlazado en este
/// proyecto) y por <see cref="PesosDigitados"/>. Si una de las dos cambia sola, esta prueba lo dice.
/// </summary>
public sealed class PesosDigitadosTests
{
    [Theory]
    [InlineData(null), InlineData(""), InlineData("  "), InlineData("$"), InlineData("0"), InlineData("150000"), InlineData("$ 150000")]
    [InlineData("150000.50"), InlineData("150000,50"), InlineData("150000.5"), InlineData("150000."), InlineData(".5"), InlineData("+5")]
    [InlineData("150.000"), InlineData("150,000"), InlineData("1.500"), InlineData("0.125"), InlineData("1234.567"), InlineData("1.50000")]
    [InlineData("1.500.000"), InlineData("1,500,000"), InlineData("1.234,56"), InlineData("1,234.56"), InlineData("1.234,567"), InlineData("50 000")]
    [InlineData("1.50.000"), InlineData("1.500,000.5"), InlineData("012.345.678"), InlineData("-5"), InlineData("abc"), InlineData("1e5"), InlineData(".,")]
    [InlineData("99999999999999999999999999999999")]
    public void Lee_lo_mismo_que_la_pantalla(string? texto)
    {
        var pantalla = LecturaDeValor.Leer(texto, LecturaDeValor.DecimalesDeMonto);

        var servidor = PesosDigitados.Leer(texto);

        servidor.Valor.Should().Be(pantalla.Valor);
        servidor.Motivo.Should().Be(pantalla.Motivo);
    }
}
