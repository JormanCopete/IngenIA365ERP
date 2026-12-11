using FluentAssertions;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Purchasing;
using IngenIA365ERP.Application.Inventory.Purchasing.Common;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Inventory.Parameters;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Tests.Inventory.Purchasing;

/// <summary>
/// 2026-12-10 (pedido del dueño): la recepción y la factura del proveedor se digitan como la compra directa. Lo que eso pide al servidor: los
/// impuestos y los totales mientras se digita sin guardar nada (<see cref="CalcularBorradorDeCompraQuery"/>), y confirmar desde el borrador
/// con lo mismo que la compra directa —la aceptación del proveedor sin IVA y el control del XML— sin cambiar las demás rutas
/// (<see cref="ReglasDeConfirmacionDeCompra"/>).
/// </summary>
public class CompraEnPantallaTests
{
    private const string Codigo = "ABC-1";

    private static ConfirmInventoryDocumentCommandHandler Confirmar(ComprasDePrueba c) =>
        new(c.C.Db, c.Confirmacion(), new ReglasDeConfirmacionDeCompra(c.C.Db, c.K.Vista(), c.Calculo(), c.K.Lector(), c.Alertas));

    private static Task<Result<CalculoDeCompraDto>> CalcularAsync(ComprasDePrueba c, SaveInventoryDraftRequest borrador, Guid? documento = null) =>
        c.Guardar().Handle(new CalcularBorradorDeCompraQuery(documento, borrador), default);

    private static async Task<Guid> BorradorAsync(ComprasDePrueba c, SaveInventoryDraftRequest borrador)
    {
        var r = await c.GuardarAsync(borrador);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        return r.Value.PublicId;
    }

    // --------------------------------------------------------------------------------------------- en vivo --

    [Fact]
    public async Task El_calculo_en_vivo_da_los_impuestos_y_el_total_sin_guardar_nada()
    {
        var c = await ComprasDePrueba.CrearAsync();

        var r = await CalcularAsync(c, c.Recepcion(lineas: [c.Linea(c.P3, 10m, 1_000m)]));

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        (r.Value.Totals.Subtotal, r.Value.Totals.TaxTotal, r.Value.Totals.Total).Should().Be((10_000m, 1_900m, 11_900m));
        r.Value.TaxLines.Should().Contain(t => t.Amount == 1_900m);
        r.Value.Warnings.Should().NotContain(a => a.Code == ErroresDeCompras.SupplierNotVatResponsibleCode);
        c.C.Db.ChangeTracker.Clear();
        (await c.C.Db.InventoryDocuments.CountAsync()).Should().Be(0, "calcular no guarda");
    }

    [Fact]
    public async Task El_calculo_en_vivo_de_la_factura_avisa_que_el_proveedor_no_es_responsable_de_IVA()
    {
        var c = await ComprasDePrueba.CrearAsync();
        var recepcion = await c.ConfirmadoAsync(c.Recepcion(lineas: [c.Linea(c.P3, 10m, 1_000m)]));
        c.ProveedorA.IsVatResponsible = false;
        await c.C.Db.SaveChangesAsync();

        // 2026-12-11: la recepción ya no pregunta por el IVA (CompraPorPartesTests); lo pregunta la factura.
        var r = await CalcularAsync(c, await c.FacturaContraAsync(recepcion, ComprasDePrueba.Documento("7010")));

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        r.Value.Totals.TaxTotal.Should().Be(0m);
        r.Value.Warnings.Should().Contain(a => a.Code == ErroresDeCompras.SupplierNotVatResponsibleCode);
    }

    [Fact]
    public async Task Sobre_un_borrador_guardado_calcula_lo_que_daria_sin_cambiarlo()
    {
        var c = await ComprasDePrueba.CrearAsync();
        var id = await BorradorAsync(c, c.Recepcion(lineas: [c.Linea(c.P3, 10m, 1_000m)]));
        var linea = (await c.LineasAsync(id)).Single();

        var r = await CalcularAsync(c, c.Recepcion(lineas: [c.Linea(c.P3, 20m, 1_000m) with { LinePublicId = linea.PublicId }]), id);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        r.Value.Totals.Total.Should().Be(23_800m);
        c.C.Db.ChangeTracker.Clear();
        c.Documento(id).Total.Should().Be(11_900m, "el borrador guardado no cambia");
        (await c.LineasAsync(id)).Single().Quantity.Should().Be(10m);
    }

    // ------------------------------------------------------------------------------- confirmar el borrador --

    [Fact]
    public async Task La_factura_del_proveedor_sin_IVA_no_se_confirma_sin_que_quien_compra_lo_acepte()
    {
        var c = await ComprasDePrueba.CrearAsync();
        var recepcion = await c.ConfirmadoAsync(c.Recepcion(lineas: [c.Linea(c.P3, 10m, 1_000m)]));
        c.ProveedorA.IsVatResponsible = false;
        await c.C.Db.SaveChangesAsync();
        var id = await BorradorAsync(c, await c.FacturaContraAsync(recepcion, ComprasDePrueba.Documento("7011")));

        var sinAceptar = await Confirmar(c).Handle(new ConfirmInventoryDocumentCommand(id, DocumentClassGroup.Purchases) { AcknowledgeWithoutVat = false }, default);

        sinAceptar.IsFailure.Should().BeTrue();
        sinAceptar.Error.Code.Should().Be(ErroresDeCompras.SupplierNotVatResponsibleCode);
        c.Documento(id).Status.Should().Be(DocumentStatus.Draft);

        var aceptada = await Confirmar(c).Handle(new ConfirmInventoryDocumentCommand(id, DocumentClassGroup.Purchases) { AcknowledgeWithoutVat = true }, default);

        aceptada.IsSuccess.Should().BeTrue(aceptada.IsFailure ? $"{aceptada.Error.Code}: {aceptada.Error.Message}" : null);
        c.Documento(id).Status.Should().Be(DocumentStatus.Confirmed);
    }

    [Fact]
    public async Task Sin_la_marca_de_la_pantalla_la_confirmacion_no_cambia()
    {
        var c = await ComprasDePrueba.CrearAsync();
        c.ProveedorA.IsVatResponsible = false;
        await c.C.Db.SaveChangesAsync();
        var id = await BorradorAsync(c, c.Recepcion(lineas: [c.Linea(c.P3, 10m, 1_000m)]));

        var r = await Confirmar(c).Handle(new ConfirmInventoryDocumentCommand(id, DocumentClassGroup.Purchases), default);

        r.IsSuccess.Should().BeTrue("las demás rutas y la aprobación no mandan la marca: nulo no se mira");
    }

    [Fact]
    public async Task La_factura_que_no_cuadra_con_el_XML_pide_la_nota_y_con_ella_recuerda_la_equivalencia()
    {
        var c = await ComprasDePrueba.CrearAsync();
        var recepcion = await c.RecepcionDeTresDocenasAsync();
        var id = await BorradorAsync(c, await c.FacturaContraAsync(recepcion, ComprasDePrueba.Documento("7001")));
        DirectPurchaseXmlRequest Xml(string? nota) =>
            new(50_000m, 0m, 0m, 0m, nota, [new DirectPurchaseXmlLineRequest(c.P1, c.Docena, Codigo, "DZN", true, false)]);

        var sinNota = await Confirmar(c).Handle(new ConfirmInventoryDocumentCommand(id, DocumentClassGroup.Purchases) { PurchaseXml = Xml(null) }, default);

        sinNota.IsFailure.Should().BeTrue();
        sinNota.Error.Code.Should().Be(ErroresDeCompras.XmlClarificationRequiredCode);
        c.Documento(id).Status.Should().Be(DocumentStatus.Draft);
        (await c.C.Db.SupplierItemCodes.CountAsync()).Should().Be(0);

        var conNota = await Confirmar(c).Handle(
            new ConfirmInventoryDocumentCommand(id, DocumentClassGroup.Purchases) { PurchaseXml = Xml("El proveedor cobró un flete aparte") }, default);

        conNota.IsSuccess.Should().BeTrue(conNota.IsFailure ? $"{conNota.Error.Code}: {conNota.Error.Message}" : null);
        c.Documento(id).Status.Should().Be(DocumentStatus.Confirmed);
        var equivalencia = await c.C.Db.SupplierItemCodes.SingleAsync();
        (equivalencia.ItemCode, equivalencia.ProductId).Should().Be((Codigo, c.K.ProductoId(c.P1)));
    }

    [Fact]
    public async Task La_factura_que_cuadra_con_el_XML_dentro_de_la_tolerancia_confirma_sin_nota()
    {
        var c = await ComprasDePrueba.CrearAsync();
        c.Parametro(ParametrosDeInventario.Modulo, ParametrosDeInventario.ComprasToleranciaFrenteAlXml, "5");
        var recepcion = await c.RecepcionDeTresDocenasAsync();
        var id = await BorradorAsync(c, await c.FacturaContraAsync(recepcion, ComprasDePrueba.Documento("7002")));

        var r = await Confirmar(c).Handle(new ConfirmInventoryDocumentCommand(id, DocumentClassGroup.Purchases)
        {
            PurchaseXml = new(46_803m, 0m, 0m, 0m, null, [new DirectPurchaseXmlLineRequest(c.P1, c.Docena, Codigo, "DZN", false, false)]),
        }, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        (await c.C.Db.SupplierItemCodes.CountAsync()).Should().Be(0, "no se marcó recordar");
    }

    // ---------------------------------------------------------------------------------- abrir el borrador --

    [Fact]
    public async Task El_borrador_abierto_de_la_factura_dice_que_el_proveedor_no_es_responsable_de_IVA()
    {
        var c = await ComprasDePrueba.CrearAsync();
        var recepcion = await c.ConfirmadoAsync(c.Recepcion(lineas: [c.Linea(c.P3, 10m, 1_000m)]));
        c.ProveedorA.IsVatResponsible = false;
        await c.C.Db.SaveChangesAsync();
        var id = await BorradorAsync(c, await c.FacturaContraAsync(recepcion, ComprasDePrueba.Documento("7012")));

        var detalle = await new GetPurchaseDocumentQueryHandler(c.C.Db, c.K.Vista(), c.Vinculos(), c.Calculo(), c.Pendientes())
            .Handle(new GetPurchaseDocumentQuery(id), default);

        detalle.IsSuccess.Should().BeTrue();
        detalle.Value.Document.Warnings.Should().Contain(a => a.Code == ErroresDeCompras.SupplierNotVatResponsibleCode);
    }
}
