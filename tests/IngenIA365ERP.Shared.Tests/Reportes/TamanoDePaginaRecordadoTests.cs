using FluentAssertions;
using IngenIA365ERP.Shared.Components.Reportes;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Reportes;

/// <summary>
/// 2026-12-21 (libro auxiliar con miles de movimientos): las tablas de informe se ven por páginas de 10, 20, 50 o 100 líneas, 20 de
/// entrada, y el tamaño elegido se recuerda por usuario con la misma clave que las tablas del kit.
/// </summary>
public class TamanoDePaginaRecordadoTests
{
    [Theory]
    [InlineData("10", 10)]
    [InlineData("100", 100)]
    [InlineData(null, 20)]
    [InlineData("", 20)]
    [InlineData("33", 20)]
    [InlineData("-10", 20)]
    [InlineData("1e3", 20)]
    public void Solo_vale_un_tamano_de_los_que_se_ofrecen(string? guardado, int tamano) =>
        TamanoDePaginaRecordado.Interpretar(guardado).Should().Be(tamano);

    [Fact]
    public void Se_ofrecen_10_20_50_y_100_y_de_entrada_20()
    {
        TamanoDePaginaRecordado.Tamanos.Should().Equal(10, 20, 50, 100);
        TamanoDePaginaRecordado.PorDefecto.Should().Be(20);
    }

    [Fact]
    public void La_clave_es_por_usuario_y_la_misma_de_las_tablas_del_kit() =>
        TamanoDePaginaRecordado.ClaveDe("u-1").Should().Be("erp-kit-tamano-de-pagina:u-1");

    [Theory]
    [InlineData(0, 20, 1)]
    [InlineData(20, 20, 1)]
    [InlineData(21, 20, 2)]
    [InlineData(45, 10, 5)]
    public void Las_paginas_se_cuentan_con_al_menos_una(int total, int tamano, int paginas) =>
        TamanoDePaginaRecordado.PaginasDe(total, tamano).Should().Be(paginas);
}
