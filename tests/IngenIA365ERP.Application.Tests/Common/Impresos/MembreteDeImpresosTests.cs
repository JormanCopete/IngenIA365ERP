using FluentAssertions;
using IngenIA365ERP.Application.Common.Impresos;
using IngenIA365ERP.Application.ElectronicInvoicing.Canonical;
using IngenIA365ERP.Application.ElectronicInvoicing.Catalogs;

namespace IngenIA365ERP.Application.Tests.Common.Impresos;

/// <summary>
/// 2026-12-03 (pedido del dueño): la condición tributaria en palabras y el pie del software que llevan la factura y la tirilla. La del documento
/// electrónico sale de lo sellado en su emisor, así que tiene que decir lo mismo que la de los parámetros con las mismas marcas.
/// </summary>
public class MembreteDeImpresosTests
{
    private static readonly DateOnly Fecha = new(2026, 12, 3);

    [Fact]
    public void Sin_marcas_dice_lo_que_no_es()
    {
        MembreteDeImpresos.CondicionTributaria(true, false, false, false).Should().Equal(
            "Responsable de IVA", "No somos grandes contribuyentes - No somos autorretenedores");
    }

    [Fact]
    public void Con_marcas_dice_lo_que_es()
    {
        MembreteDeImpresos.CondicionTributaria(false, true, true, true).Should().Equal(
            "No responsable de IVA", "Somos grandes contribuyentes - Somos autorretenedores", "Agente de retención de IVA");
    }

    [Theory]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, false, true)]
    [InlineData(false, false, true, false)]
    public void La_del_emisor_sellado_dice_lo_mismo_que_la_de_los_parametros(bool responsable, bool gran, bool autor, bool agente)
    {
        var catalogo = CatalogoDian.Embebido;
        var emisor = new ParteCanonica
        {
            TaxId = "900123456",
            Name = "COOPERATIVA",
            Responsibilities = catalogo.ResponsabilidadesDe(new MarcasTributarias(gran, autor, agente, false), Fecha),
            TaxSchemeCode = catalogo.EsquemaTributarioDe(responsable, Fecha) ?? string.Empty,
        };

        MembreteDeImpresos.CondicionTributaria(emisor, Fecha, catalogo).Should().Equal(
            MembreteDeImpresos.CondicionTributaria(responsable, gran, autor, agente));
    }

    [Fact]
    public void El_pie_del_software_sale_con_lo_que_haya()
    {
        MembreteDeImpresos.PieDelSoftware(null, null, null).Should().BeNull();
        MembreteDeImpresos.PieDelSoftware("ERP", "Fabricante", "900").Should().Be("Software ERP · Fabricante y proveedor tecnológico: Fabricante NIT 900");
        MembreteDeImpresos.PieDelSoftware(" ERP ", null, null).Should().Be("Software ERP");
    }

    [Fact]
    public void El_logotipo_va_como_data_uri_y_sin_logotipo_no_hay()
    {
        DatosDelMembrete.Vacio.LogotipoDataUri.Should().BeNull();
        (DatosDelMembrete.Vacio with { Logotipo = [1, 2, 3], TipoDelLogotipo = "image/jpeg" }).LogotipoDataUri.Should().Be("data:image/jpeg;base64,AQID");
        (DatosDelMembrete.Vacio with { Ciudad = "Palmira", Departamento = "Valle del Cauca" }).Municipio.Should().Be("Palmira - Valle del Cauca");
    }
}
