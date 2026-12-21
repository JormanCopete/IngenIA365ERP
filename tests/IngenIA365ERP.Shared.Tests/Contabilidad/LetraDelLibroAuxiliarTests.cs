using FluentAssertions;
using IngenIA365ERP.Shared.Services.Contabilidad;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>2026-12-21: A− y A+ recorren los cuatro tamaños sin salirse, y un código que no existe vale por el normal.</summary>
public class LetraDelLibroAuxiliarTests
{
    [Theory]
    [InlineData("normal", -1, "pequena")]
    [InlineData("normal", 1, "grande")]
    [InlineData("grande", 1, "muy-grande")]
    [InlineData("pequena", -1, null)]
    [InlineData("muy-grande", 1, null)]
    [InlineData("otra", 1, "grande")]
    public void El_vecino_no_se_sale_de_los_extremos(string letra, int paso, string? esperado) =>
        LetraDelLibroAuxiliar.Vecino(letra, paso).Should().Be(esperado);

    [Fact]
    public void Un_codigo_desconocido_es_el_normal()
    {
        LetraDelLibroAuxiliar.Clase("x\" y").Should().Be("letra-libro-normal");
        LetraDelLibroAuxiliar.Normalizar(null).Should().Be("normal");
        LetraDelLibroAuxiliar.Nombre("muy-grande").Should().Be("Muy grande");
    }
}
