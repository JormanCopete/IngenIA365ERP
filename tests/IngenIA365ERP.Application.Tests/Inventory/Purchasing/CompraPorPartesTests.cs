using IngenIA365ERP.Application.Common.FacturasElectronicas;
using FluentAssertions;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Purchasing;
using IngenIA365ERP.Application.Inventory.Purchasing.Common;
using IngenIA365ERP.Domain.Entities.Inventory.Purchasing;
using IngenIA365ERP.Domain.Enums.Inventory;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Tests.Inventory.Purchasing;

/// <summary>
/// 2026-12-11 (decisión del dueño): la compra se hace por partes o completa. La recepción es del almacén —cuenta y valida qué llegó, no
/// pregunta por el IVA, y lo leído sin precio entra al último costo de compra (provisional: lo corrige la factura)—; la factura del proveedor
/// se puede registrar antes que la recepción (el borrador guarda la mercancía sin recepción con un aviso, la confirmación la sigue rechazando)
/// y «recibir y confirmar» recibe lo que falta y la confirma en una sola transacción; y la equivalencia de una línea del XML sin código del
/// proveedor se recuerda por su descripción.
/// </summary>
public class CompraPorPartesTests
{
    private static ConfirmInventoryDocumentCommandHandler Confirmar(ComprasDePrueba c) =>
        new(c.C.Db, c.Confirmacion(), new ReglasDeConfirmacionDeCompra(c.C.Db, c.K.Vista(), c.Calculo(), c.K.Lector(), c.Alertas));

    private static SaveInventoryDraftLine SinPrecio(ComprasDePrueba c, Guid producto, decimal cantidad) =>
        new(null, producto, c.Base(producto), cantidad);

    // --------------------------------------------------------------------------------- la recepción --

    [Fact]
    public async Task Lo_que_el_almacen_recibe_sin_precio_entra_con_el_ultimo_costo_de_compra()
    {
        var c = await ComprasDePrueba.CrearAsync();
        await c.ConfirmadoAsync(c.Recepcion(lineas: [c.Linea(c.P3, 10m, 1_000m, descuento: 500m)]));

        var r = await c.GuardarAsync(c.Recepcion(remision: "REM-78", lineas: [SinPrecio(c, c.P3, 4m)]));

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        (await c.LineasAsync(r.Value.PublicId)).Single().UnitPrice.Should().Be(950m, "el neto por unidad de la última compra: (10 × 1.000 − 500) / 10");
    }

    [Fact]
    public async Task Sin_compras_anteriores_lo_recibido_sin_precio_entra_en_cero_y_se_confirma()
    {
        var c = await ComprasDePrueba.CrearAsync();

        var recepcion = await c.ConfirmadoAsync(c.Recepcion(lineas: [SinPrecio(c, c.P3, 4m)]));

        c.Documento(recepcion.PublicId).Status.Should().Be(DocumentStatus.Confirmed);
        (await c.LineasAsync(recepcion.PublicId)).Single().UnitPrice.Should().Be(0m);
    }

    [Fact]
    public async Task La_recepcion_no_pregunta_por_el_IVA_del_proveedor()
    {
        var c = await ComprasDePrueba.CrearAsync();
        c.ProveedorA.IsVatResponsible = false;
        await c.C.Db.SaveChangesAsync();
        var borrador = c.Recepcion(lineas: [c.Linea(c.P3, 10m, 1_000m)]);

        var calculo = await c.Guardar().Handle(new CalcularBorradorDeCompraQuery(null, borrador), default);
        calculo.IsSuccess.Should().BeTrue();
        calculo.Value.Warnings.Should().NotContain(a => a.Code == ErroresDeCompras.SupplierNotVatResponsibleCode);

        var guardado = await c.GuardarAsync(borrador);
        guardado.Value.Warnings.Should().NotContain(a => a.Code == ErroresDeCompras.SupplierNotVatResponsibleCode);
        var r = await Confirmar(c).Handle(
            new ConfirmInventoryDocumentCommand(guardado.Value.PublicId, DocumentClassGroup.Purchases) { AcknowledgeWithoutVat = false }, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        c.Documento(guardado.Value.PublicId).Status.Should().Be(DocumentStatus.Confirmed);
    }

    [Fact]
    public async Task La_recepcion_que_leyo_el_XML_recuerda_la_equivalencia_marcada()
    {
        var c = await ComprasDePrueba.CrearAsync();
        var guardado = await c.GuardarAsync(c.Recepcion(lineas: [c.Linea(c.P1, 3m, 15_600m, c.Docena)]));

        var r = await Confirmar(c).Handle(new ConfirmInventoryDocumentCommand(guardado.Value.PublicId, DocumentClassGroup.Purchases)
        {
            AcknowledgeWithoutVat = false,
            PurchaseXml = new(0m, 0m, 0m, 0m, null, [new DirectPurchaseXmlLineRequest(c.P1, c.Docena, "TOR-12", "DZN", true, false)]),
        }, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        var equivalencia = await c.C.Db.SupplierItemCodes.SingleAsync();
        (equivalencia.ItemCode, equivalencia.ProductId).Should().Be(("TOR-12", c.K.ProductoId(c.P1)));
    }

    // ----------------------------------------------------------------------- la factura antes que la recepción --

    [Fact]
    public async Task La_factura_guarda_la_mercancia_sin_recepcion_con_un_aviso_pero_no_la_confirma()
    {
        var c = await ComprasDePrueba.CrearAsync();

        var guardada = await c.GuardarAsync(c.Factura(ComprasDePrueba.Documento("8001"), lineas: [c.Linea(c.P3, 10m, 1_000m)]));

        guardada.IsSuccess.Should().BeTrue(guardada.IsFailure ? $"{guardada.Error.Code}: {guardada.Error.Message}" : null);
        guardada.Value.Warnings.Should().Contain(a => a.Code == "Inventory.Purchase.GoodsWithoutReceipt");
        var r = await c.ConfirmarAsync(guardada.Value.PublicId);
        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be("Inventory.Purchase.GoodsWithoutReceipt");
        c.Documento(guardada.Value.PublicId).Status.Should().Be(DocumentStatus.Draft);
    }

    [Fact]
    public async Task Recibir_y_confirmar_recibe_solo_lo_que_falta_y_confirma_la_factura_enlazada()
    {
        var c = await ComprasDePrueba.CrearAsync();
        var anterior = await c.RecepcionDeTresDocenasAsync();
        var lineaAnterior = (await c.LineasAsync(anterior.PublicId)).Single();
        var flete = await c.ServicioAsync();
        var factura = c.Factura(ComprasDePrueba.Documento("8002"), lineas:
        [
            new SaveInventoryDraftLine(null, Guid.Empty, Guid.Empty, 3m, UnitPrice: 15_600m, ReceiptLinePublicId: lineaAnterior.PublicId),
            c.Linea(c.P3, 10m, 1_000m, descuento: 1_000m),
            c.Linea(flete, 1m, 20_000m),
        ]);

        var r = await c.RecibirYConfirmarHandler().Handle(
            new ReceiveAndConfirmSupplierInvoiceCommand(null, factura, c.Tipo("REC"), c.K.Principal.PublicId), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        r.Value.Status.Should().Be(DocumentStatus.Confirmed);
        r.Value.SupplierInvoice.Status.Should().Be(DocumentStatus.Confirmed);
        var recibida = c.Documento(r.Value.Receipt.PublicId);
        recibida.ExternalReference.Should().Be("FV8002");
        var lineasRecibidas = await c.LineasAsync(recibida.PublicId);
        lineasRecibidas.Should().ContainSingle("sólo P3 no tenía recepción: P1 ya la tenía y el flete es un servicio");
        (lineasRecibidas[0].ProductId, lineasRecibidas[0].Quantity, lineasRecibidas[0].UnitPrice, lineasRecibidas[0].DiscountAmount)
            .Should().Be((c.K.ProductoId(c.P3), 10m, 1_000m, 1_000m));
        (await c.C.Db.KardexEntries.SingleAsync(k => k.DocumentId == recibida.Id)).UnitCost.Should().Be(900m);

        var deLaFactura = c.Documento(r.Value.SupplierInvoice.PublicId);
        var enlaces = await c.C.Db.DocumentLinks.Where(l => l.TargetDocumentId == deLaFactura.Id && l.Kind == DocumentLinkKind.InvoiceOfReceipt)
            .Select(l => l.SourceDocumentId).ToListAsync();
        enlaces.Should().BeEquivalentTo([c.Documento(anterior.PublicId).Id, recibida.Id]);
        c.MensajesDe(recibida.PublicId).Should().Equal("CompraRecibida");
        c.MensajesDe(deLaFactura.PublicId).Should().Equal("FacturaProveedorRegistrada");
    }

    [Fact]
    public async Task Recibir_y_confirmar_actualiza_el_borrador_guardado_de_la_factura()
    {
        var c = await ComprasDePrueba.CrearAsync();
        var factura = c.Factura(ComprasDePrueba.Documento("8003"), lineas: [c.Linea(c.P3, 10m, 1_000m)]);
        var borrador = await c.GuardarAsync(factura);
        var linea = (await c.LineasAsync(borrador.Value.PublicId)).Single();

        var r = await c.RecibirYConfirmarHandler().Handle(new ReceiveAndConfirmSupplierInvoiceCommand(borrador.Value.PublicId,
            factura with { Lines = [c.Linea(c.P3, 12m, 1_000m) with { LinePublicId = linea.PublicId }] }, c.Tipo("REC"), c.K.Principal.PublicId), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        r.Value.SupplierInvoice.PublicId.Should().Be(borrador.Value.PublicId);
        c.C.Db.ChangeTracker.Clear();
        c.Documento(borrador.Value.PublicId).Status.Should().Be(DocumentStatus.Confirmed);
        (await c.LineasAsync(r.Value.Receipt.PublicId)).Single().Quantity.Should().Be(12m);
    }

    [Fact]
    public async Task Recibir_y_confirmar_sin_mercancia_por_recibir_responde_que_no_hay_nada()
    {
        var c = await ComprasDePrueba.CrearAsync();
        var recepcion = await c.RecepcionDeTresDocenasAsync();
        var factura = await c.FacturaContraAsync(recepcion, ComprasDePrueba.Documento("8004"));

        var r = await c.RecibirYConfirmarHandler().Handle(
            new ReceiveAndConfirmSupplierInvoiceCommand(null, factura, c.Tipo("REC"), c.K.Principal.PublicId), default);

        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be("Inventory.Purchase.NothingToReceive");
    }

    [Fact]
    public async Task Recibir_y_confirmar_que_falla_no_deja_nada_guardado()
    {
        var c = await ComprasDePrueba.CrearAsync();
        c.ProveedorA.IsVatResponsible = false;
        await c.C.Db.SaveChangesAsync();
        var factura = c.Factura(ComprasDePrueba.Documento("8005"), lineas: [c.Linea(c.P3, 10m, 1_000m)]);

        var sinAceptar = await c.RecibirYConfirmarHandler().Handle(
            new ReceiveAndConfirmSupplierInvoiceCommand(null, factura, c.Tipo("REC"), c.K.Principal.PublicId), default);

        sinAceptar.IsFailure.Should().BeTrue();
        sinAceptar.Error.Code.Should().Be(ErroresDeCompras.SupplierNotVatResponsibleCode);
        // Todo se revisa antes de confirmar: nada queda confirmado ni en el kardex (con la base real, la transacción deshace también los borradores).
        c.C.Db.ChangeTracker.Clear();
        (await c.C.Db.InventoryDocuments.CountAsync(d => d.Status != DocumentStatus.Draft)).Should().Be(0);
        (await c.C.Db.KardexEntries.CountAsync()).Should().Be(0);

        // Otro número: en InMemory el borrador fallido no se deshace y el mismo número sería un duplicado.
        var aceptada = await c.RecibirYConfirmarHandler().Handle(new ReceiveAndConfirmSupplierInvoiceCommand(null,
            factura with { Supplier = ComprasDePrueba.Documento("8015") }, c.Tipo("REC"), c.K.Principal.PublicId, AcknowledgeWithoutVat: true), default);

        aceptada.IsSuccess.Should().BeTrue(aceptada.IsFailure ? $"{aceptada.Error.Code}: {aceptada.Error.Message}" : null);
    }

    [Fact]
    public async Task Recibir_y_confirmar_rechaza_un_tipo_que_no_es_de_recepcion()
    {
        var c = await ComprasDePrueba.CrearAsync();
        var factura = c.Factura(ComprasDePrueba.Documento("8006"), lineas: [c.Linea(c.P3, 10m, 1_000m)]);

        var r = await c.RecibirYConfirmarHandler().Handle(
            new ReceiveAndConfirmSupplierInvoiceCommand(null, factura, c.Tipo("FCP"), c.K.Principal.PublicId), default);

        r.IsFailure.Should().BeTrue();
        (await c.C.Db.InventoryDocuments.CountAsync()).Should().Be(0);
    }

    // ------------------------------------------------------------------- la equivalencia por la descripción --

    [Fact]
    public void La_clave_de_la_descripcion_ignora_tildes_mayusculas_y_signos_y_cabe_en_la_columna()
    {
        SupplierItemCode.ClaveDeDescripcion("  Tornillo  hexagonal ½\" (caja x 100) ").Should()
            .Be(SupplierItemCode.ClaveDeDescripcion("TORNILLO HEXAGONAL ½ CAJA X 100"));
        SupplierItemCode.ClaveDeDescripcion("Válvula eléctrica").Should().Be("DESC·VALVULA ELECTRICA");
        SupplierItemCode.ClaveDeDescripcion("   ").Should().BeNull();
        SupplierItemCode.ClaveDeLinea(" abc-1 ", "Válvula").Should().Be(SupplierItemCode.Normalizar("abc-1"));

        var larga = string.Concat(Enumerable.Repeat("Repuesto para motor diésel de cuatro tiempos ", 4));
        var clave = SupplierItemCode.ClaveDeDescripcion(larga)!;
        clave.Length.Should().BeLessThanOrEqualTo(SupplierItemCode.LargoDelCodigo);
        clave.Should().NotBe(SupplierItemCode.ClaveDeDescripcion(larga + " X"), "dos descripciones largas distintas no comparten clave");
    }

    [Fact]
    public async Task Sin_codigo_del_proveedor_la_equivalencia_se_recuerda_y_se_reconoce_por_la_descripcion()
    {
        var c = await ComprasDePrueba.CrearAsync();
        var recepcion = await c.RecepcionDeTresDocenasAsync();
        var factura = await c.GuardarAsync(await c.FacturaContraAsync(recepcion, ComprasDePrueba.Documento("8007")));

        var r = await Confirmar(c).Handle(new ConfirmInventoryDocumentCommand(factura.Value.PublicId, DocumentClassGroup.Purchases)
        {
            PurchaseXml = new(46_800m, 0m, 0m, 0m, "Sin diferencias",
                [new DirectPurchaseXmlLineRequest(c.P1, c.Docena, null, "DZN", true, false, "Tornillo hexagonal ½ (docena)")]),
        }, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        (await c.C.Db.SupplierItemCodes.SingleAsync()).ItemCode.Should().Be(SupplierItemCode.ClaveDeDescripcion("Tornillo hexagonal ½ (docena)"));

        var s = await EquivalenciasDelProveedor.SugerirAsync(c.C.Db, c.ProveedorA.Id,
            [new LineaLeida(null, null, "TORNILLO HEXAGONAL ½ DOCENA", 1m, null, 1_000m, 0m, [])], default);

        s[0]!.ProductPublicId.Should().Be(c.P1);
        s[0]!.MatchedBy.Should().Be(FormasDeEmparejar.Equivalencia);
    }
}
