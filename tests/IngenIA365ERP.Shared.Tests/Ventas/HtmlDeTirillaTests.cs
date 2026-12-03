using FluentAssertions;
using IngenIA365ERP.Shared.Services.Ventas;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Ventas;

/// <summary>
/// T639 (contracts/api.md §20.2 <c>TicketDto</c>): la tirilla impresa. Se imprime al ancho del formato; la copia lleva «COPIA»; el
/// texto que viene de la base se codifica; de la tarjeta sólo salen los últimos cuatro dígitos; el pie de pruebas se imprime. (nuevo)
/// </summary>
public class HtmlDeTirillaTests
{
    private static TirillaDto Tirilla(int formato = 80, bool copia = false, string cliente = "Consumidor final") => new(
        formato, copia,
        new EncabezadoDeTirillaDto("Cooperativa Florida", "900123456", "Sede centro", "Calle 1", null, "Responsable de IVA"),
        new DocumentoDeTirillaDto("Documento equivalente POS", "POS", 15, new DateTime(2026, 9, 27, 15, 0, 0, DateTimeKind.Utc), "C1", "Cajero Uno", null),
        new TerceroDeTirillaDto(cliente, "CC", "222222222222"),
        [new LineaDeTirillaDto("ARZ-1", "Arroz 500 g", 3m, "UND", 4500m, 0m, 13500m, "G")],
        [new ImpuestoDeTirillaDto("IVA 19 %", 11345m, 2155m)],
        [],
        new TotalesDeTirillaDto(11345m, 0m, 2155m, 13500m, 13500m),
        [new PagoDeTirillaDto("Efectivo", 10000m, null, null), new PagoDeTirillaDto("Visa", 3500m, "123456", "4242")],
        0m, null, ["SIN VALIDEZ FISCAL"]);

    [Theory]
    [InlineData(58, "size:58mm")]
    [InlineData(80, "size:80mm")]
    [InlineData(216, "size:190mm")]
    public void Se_imprime_al_ancho_del_formato(int formato, string esperado) =>
        HtmlDeTirilla.Documento(Tirilla(formato)).Should().Contain(esperado);

    [Fact]
    public void La_copia_lo_dice_y_la_primera_entrega_no()
    {
        HtmlDeTirilla.Cuerpo(Tirilla(copia: true)).Should().Contain("COPIA");
        HtmlDeTirilla.Cuerpo(Tirilla(copia: false)).Should().NotContain("COPIA");
    }

    [Fact]
    public void El_texto_se_codifica()
    {
        var html = HtmlDeTirilla.Cuerpo(Tirilla(cliente: "<script>alert(1)</script>"));

        html.Should().NotContain("<script>").And.Contain("&lt;script&gt;");
    }

    [Fact]
    public void De_la_tarjeta_solo_salen_los_ultimos_cuatro_y_el_pie_se_imprime()
    {
        var html = HtmlDeTirilla.Cuerpo(Tirilla());

        html.Should().Contain("****4242").And.Contain("SIN VALIDEZ FISCAL").And.Contain("POS15");
    }

    [Fact]
    public void Los_campos_adicionales_que_se_imprimen_salen_en_la_tirilla()
    {
        var html = HtmlDeTirilla.Cuerpo(Tirilla() with { Notes = ["Placa: ABC123"] });

        html.Should().Contain("Placa: ABC123");
        HtmlDeTirilla.Cuerpo(Tirilla()).Should().NotContain("Placa");
    }
    /// <summary>2026-12-03 (pedido del dueño): la tirilla trae lo que lee el cliente —logotipo, teléfono, forma de pago, detalle de valores,
    /// información tributaria, total de ítems y quién fabricó el software— y un logotipo que no es imagen no sale.</summary>
    [Fact]
    public void La_tirilla_completa_trae_el_membrete_y_el_detalle_de_valores()
    {
        var t = Tirilla() with
        {
            Header = Tirilla().Header with
            {
                Phone = "2855504", City = "Palmira - Valle del Cauca", LogoDataUri = "data:image/png;base64,AAAA",
                TaxConditions = ["No somos grandes contribuyentes - No somos autorretenedores"], SoftwareFooter = "Software X · Fabricante Y NIT 1",
            },
            Document = Tirilla().Document with { PaymentForm = "Contado" },
            Taxes = [new ImpuestoDeTirillaDto("IVA 19 %", 11345m, 2155m, 19m)],
            Totals = Tirilla().Totals with { Taxable = 11345m, NonTaxable = 0m },
        };

        var html = HtmlDeTirilla.Cuerpo(t);

        html.Should().Contain("data:image/png;base64,AAAA").And.Contain("Tel. 2855504").And.Contain("Palmira - Valle del Cauca")
            .And.Contain("No somos autorretenedores").And.Contain("Forma de pago: Contado").And.Contain("Detalle de valores")
            .And.Contain("Información tributaria").And.Contain("Total ítems: 1").And.Contain("Fabricante Y NIT 1");
        HtmlDeTirilla.Cuerpo(t with { Header = t.Header with { LogoDataUri = "javascript:alert(1)" } }).Should().NotContain("javascript:");
    }
}
