using System.Net;
using FluentAssertions;
using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Inventario;

/// <summary>
/// 2026-12-10 (pedido del dueño): la recepción, la factura del proveedor y la compra directa se digitan igual. Lo que no depende de la
/// pantalla —sumar el mismo producto, el descuento de la orden, las notas con la nota aclaratoria— y las dos rutas nuevas del cliente: el
/// cálculo en vivo (una consulta: sin clave) y confirmar con la aceptación sin IVA y el XML (una escritura: con clave). (nuevo)
/// </summary>
public class CompraEnPantallaClientTests
{
    private readonly ServidorDeIntegracion _servidor = new();
    private readonly ComprasClient _compras;

    public CompraEnPantallaClientTests()
    {
        var (http, auth) = _servidor.ConSesion();
        _compras = new ComprasClient(http, auth);
    }

    // ------------------------------------------------------------------------------------------------ cliente --

    [Fact]
    public async Task El_calculo_en_vivo_va_por_su_ruta_sin_clave_y_lee_los_totales()
    {
        _servidor.Responder = _ => ServidorDeIntegracion.Json(HttpStatusCode.OK, new
        {
            totals = new { subtotal = 10_000m, discountTotal = 0m, taxTotal = 1_900m, withholdingTotal = 250m, total = 11_900m, amountDue = 11_650m },
            taxLines = new[] { new { lineNumber = 1, kind = 1, rate = 0.19m, @base = 10_000m, amount = 1_900m } },
            warnings = new[] { new { code = "Inventory.Purchase.SupplierNotVatResponsible", message = "va sin IVA" } },
        });
        var borrador = Guid.NewGuid();
        var pedido = new BorradorDeCompraRequest(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), null, null, null, null,
            [new LineaDeCompraRequest(null, Guid.NewGuid(), Guid.NewGuid(), 15_680m, 1_000m)]);

        var r = await _compras.CalcularAsync(borrador, pedido);

        r.IsSuccess.Should().BeTrue(r.ErrorMessage);
        (r.Value!.Totals.TaxTotal, r.Value.Totals.AmountDue).Should().Be((1_900m, 11_650m));
        r.Value.Warnings.Should().ContainSingle(a => a.Code == "Inventory.Purchase.SupplierNotVatResponsible");
        var vista = _servidor.Vistas.Single();
        (vista.Metodo, vista.Ruta).Should().Be(("POST", "/api/inventory/purchases/calculate"));
        vista.Cuerpo.Should().Contain($"\"documentPublicId\":\"{borrador}\"").And.Contain("\"quantity\":15680");
        vista.Clave.Should().BeNull("calcular es una consulta");
        vista.Authorization.Should().BeNull();
    }

    [Fact]
    public async Task Confirmar_desde_el_borrador_manda_la_aceptacion_sin_IVA_y_el_XML_con_clave()
    {
        _servidor.Responder = _ => ServidorDeIntegracion.Json(HttpStatusCode.OK, new { publicId = Guid.NewGuid(), status = 2, displayNumber = "FCP9" });
        var factura = Guid.NewGuid();
        var producto = Guid.NewGuid();
        var xml = new XmlDeCompraRequest(46_800m, 0m, 0m, 0m, "flete aparte",
            [new LineaXmlDeCompraRequest(producto, Guid.NewGuid(), "ABC-1", "DZN", true, false)]);

        var r = await _compras.ConfirmarCompraAsync(ComprasClient.Rutas.Facturas, factura, [1, 2], true, xml, new ClaveDeOperacion());

        r.IsSuccess.Should().BeTrue(r.ErrorMessage);
        var vista = _servidor.Vistas.Single();
        (vista.Metodo, vista.Ruta).Should().Be(("POST", $"/api/inventory/purchases/supplier-invoices/{factura}/confirm"));
        vista.Cuerpo.Should().Contain("\"acknowledgeWithoutVat\":true").And.Contain("\"clarificationNote\":\"flete aparte\"")
            .And.Contain($"\"productPublicId\":\"{producto}\"").And.Contain("\"rowVersion\":\"AQI=\"");
        vista.Clave.Should().NotBeNullOrWhiteSpace();
    }

    // ------------------------------------------------------------------------------------------------- reglas --

    [Fact]
    public void El_mismo_producto_y_unidad_suma_salvo_con_lote_con_origen_o_del_XML()
    {
        var producto = Guid.NewGuid();
        var unidad = Guid.NewGuid();
        var lineas = new List<LineaDeCompraEnPantalla>
        {
            new() { ProductPublicId = producto, UnitPublicId = unidad, OrderLinePublicId = Guid.NewGuid() },
            new() { ProductPublicId = producto, UnitPublicId = unidad, DelXml = true },
            new() { ProductPublicId = producto, UnitPublicId = unidad },
        };

        ReglasDeLineasDeCompra.IndiceParaSumar(lineas, producto, unidad, controlaLoteOSerie: false).Should().Be(2);
        ReglasDeLineasDeCompra.IndiceParaSumar(lineas, producto, Guid.NewGuid(), controlaLoteOSerie: false).Should().Be(-1, "otra unidad es otra línea");
        ReglasDeLineasDeCompra.IndiceParaSumar(lineas, producto, unidad, controlaLoteOSerie: true).Should().Be(-1, "cada lote o serie va en su línea");
    }

    [Fact]
    public void El_descuento_de_la_orden_sigue_a_la_cantidad_hasta_que_la_persona_lo_cambia()
    {
        var l = new LineaDeCompraEnPantalla { OrderLinePublicId = Guid.NewGuid(), Cantidad = 10m, Precio = 1_000m, TasaDeLaOrden = 0.1m, DescuentoDeLaOrden = true };

        ReglasDeLineasDeCompra.CambiarCantidad(l, 5m);
        l.Descuento.Should().Be(500m);
        ReglasDeLineasDeCompra.DescuentoAEnviar(l).Should().BeNull("el de la orden lo deriva el servidor");

        ReglasDeLineasDeCompra.CambiarDescuento(l, 0m);
        ReglasDeLineasDeCompra.DescuentoAEnviar(l).Should().Be(0m, "un cero escrito quita el de la orden");
        ReglasDeLineasDeCompra.CambiarCantidad(l, 8m);
        l.Descuento.Should().Be(0m);

        var sinOrden = new LineaDeCompraEnPantalla { Cantidad = 2m, Precio = 15_680m };
        ReglasDeLineasDeCompra.DescuentoAEnviar(sinOrden).Should().BeNull();
        sinOrden.Subtotal.Should().Be(31_360m);
    }

    [Fact]
    public void La_unidad_se_elige_solo_sin_origen_y_con_mas_de_una()
    {
        var unidades = new List<UnidadDeLineaDeCompra> { new(Guid.NewGuid(), "UND", "94"), new(Guid.NewGuid(), "DOC", "DZN") };

        new LineaDeCompraEnPantalla { Unidades = unidades }.PuedeCambiarUnidad.Should().BeTrue();
        new LineaDeCompraEnPantalla { Unidades = unidades, ReceiptLinePublicId = Guid.NewGuid() }.PuedeCambiarUnidad.Should().BeFalse();
        new LineaDeCompraEnPantalla { Unidades = [unidades[0]] }.PuedeCambiarUnidad.Should().BeFalse();
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("Entrega parcial", null, "Entrega parcial")]
    [InlineData(null, "Cobró flete", "Nota aclaratoria: Cobró flete")]
    [InlineData("Entrega parcial", "Cobró flete", "Entrega parcial · Nota aclaratoria: Cobró flete")]
    public void La_nota_aclaratoria_va_al_final_de_las_notas_y_se_separa_al_volver(string? notas, string? nota, string? unidas)
    {
        ReglasDeLineasDeCompra.UnirNotas(notas, nota).Should().Be(unidas);
        ReglasDeLineasDeCompra.SepararNotas(unidas).Should().Be((notas, nota));
    }

    [Fact]
    public void Los_renglones_de_un_calculo_parcial_se_numeran_como_en_la_pantalla()
    {
        var renglones = new List<RenglonDeImpuestoDto>
        {
            new(1, 1, "IVA19", 0.19m, null, 100m, 19m, 1, null, "{}"),
            new(2, 1, "IVA19", 0.19m, null, 200m, 38m, 1, null, "{}"),
            new(null, 3, "RFCOMP", 0.025m, null, 300m, 7.5m, 1, null, "{}"),
        };

        ReglasDeLineasDeCompra.Renumerar(renglones, [0, 3]).Select(r => r.LineNumber).Should().Equal(1, 4, null);
    }
}
