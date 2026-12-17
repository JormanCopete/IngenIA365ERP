using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Contabilidad;
using IngenIA365ERP.Shared.Components.Contabilidad.ComprobanteConElKit;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Tests.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>Feature 036 (T436): la consulta de un comprobante filtra y ordena igual con la tabla de hoy y con la del kit: es la misma clase.</summary>
public class EstadoDeLaConsultaTests : PruebaDelKit
{
    private static LineaDeComprobanteDto Linea(int numero, string cuenta, string? tercero, decimal debito, decimal credito) =>
        new(numero, Guid.NewGuid(), cuenta, $"Cuenta {cuenta}", Guid.NewGuid(), "PRINCIPAL", null, null,
            tercero is null ? null : Guid.NewGuid(), tercero, tercero is null ? null : "1061", null, null, debito, credito, null, null);

    private static readonly LineaDeComprobanteDto[] Lineas =
        [Linea(1, "5105", "Zoila", 100m, 0m), Linea(2, "1105", null, 0m, 300m), Linea(3, "5110", "Ángela", 200m, 0m)];

    private readonly EstadoDeLaConsulta _estado = new();

    private IEnumerable<int> Numeros => _estado.Visibles(Lineas).Select(l => l.LineNumber);

    [Fact]
    public void El_titulo_ordena_ascendente_descendente_y_como_vino()
    {
        _estado.Ordenar("debito");
        _estado.Orden.Should().Be("debito");
        Numeros.Should().Equal(2, 1, 3);
        _estado.Ordenar("debito");
        _estado.Descendente.Should().BeTrue();
        Numeros.Should().Equal(3, 1, 2);
        _estado.Ordenar("debito");
        _estado.Orden.Should().BeNull();
        Numeros.Should().Equal(1, 2, 3);
    }

    [Fact]
    public void Los_textos_se_ordenan_sin_tildes_y_los_vacios_al_final()
    {
        _estado.Ordenar("tercero");
        Numeros.Should().Equal(3, 1, 2);
    }

    [Fact]
    public void El_filtro_se_dice_y_se_quita()
    {
        _estado.Filtrar("cuenta", "51");
        Numeros.Should().Equal(1, 3);
        _estado.HayFiltro.Should().BeTrue();
        _estado.TextoDelFiltro.Should().Contain("«51»");
        _estado.Limpiar();
        _estado.HayFiltro.Should().BeFalse();
        Numeros.Should().Equal(1, 2, 3);
    }

    [Fact]
    public void Las_dos_tablas_muestran_las_mismas_lineas_con_el_mismo_filtro()
    {
        var hoy = Render<ConsultaDeLineas>(p => p.Add(c => c.Lineas, Lineas));
        var kit = Render<ConsultaDelComprobante>(p => p.Add(c => c.Lineas, Lineas));
        hoy.FindAll("thead input")[1].Input("51");
        kit.FindAll("thead input")[1].Input("51");

        kit.FindAll("tbody tr").Select(f => f.QuerySelector("td")!.TextContent.Trim())
            .Should().Equal(hoy.FindAll("tbody tr").Select(f => f.QuerySelector("td")!.TextContent.Trim()));
        kit.FindAll("tbody tr").Should().HaveCount(2);
    }
}
