using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Inventory.Contabilizacion;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Integration.Contracts.Inventory;
using IngenIA365ERP.Application.Common.Integration.FacturasDeProveedor;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Purchasing;
using IngenIA365ERP.Application.Tests.Accounting.Inventory;
using IngenIA365ERP.Application.Tests.Inventory.Catalog;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Tests.Inventory.Purchasing;

/// <summary>
/// Feature 039: devolver a un proveedor lo comprado con una factura anterior al ERP y registrar su nota crédito. Los números son los del caso del dueño, a mano:
/// <para>A-100: 8 × 8.900 − 10 % = 64.080,00; IVA 19 % 12.175,20; retención 2,5 % 1.602,00; neto 74.653,20. Se devuelven las 8.</para>
/// <para>A-101: 5 × 9.900 − 10 %; se devuelven 2: 17.820,00; IVA 3.385,80; retención 445,50; neto 20.760,30. En total, 95.413,50. (nuevo)</para>
/// </summary>
public class DevolucionDeFacturaAnteriorTests
{
    private sealed record Caso(ComprasDePrueba C, Guid P2, PriorSupplierInvoiceDto A100, PriorSupplierInvoiceDto A101);

    private static async Task<Result<PriorSupplierInvoiceDto>> AnteriorAsync(ComprasDePrueba c, string numero, Guid producto, decimal cantidad, decimal precio,
        Guid? proveedor = null, Guid? id = null, Guid? linea = null, IFacturasDeServiciosRegistradas? deServicios = null)
    {
        var iva = await c.C.Db.TaxRates.Where(t => t.Code == "IVA19").Select(t => t.PublicId).FirstAsync();
        var retencion = await c.C.Db.TaxRates.Include(t => t.TaxDefinition).Where(t => t.TaxDefinition!.Kind == TaxKind.ReteFuente && t.Rate == 0.025m).Select(t => t.PublicId).FirstAsync();
        return await new SavePriorSupplierInvoiceCommandHandler(c.C.Db, c.K.Maestros(), c.K.Cerrojo, new ConsumoDeFacturasAnteriores(c.C.Db), c.C.Reloj, deServicios)
            .Handle(new SavePriorSupplierInvoiceCommand(id, new PriorSupplierInvoiceRequest(proveedor ?? c.ProveedorA.PublicId, "A", numero, CatalogoDePrueba.Hoy.AddMonths(-3), null, null, null,
                [new PriorSupplierInvoiceLineRequest(linea, producto, c.Base(producto), cantidad, precio, 0.10m, null, iva, false, retencion)])) { OperationKey = Guid.NewGuid() }, default);
    }

    /// <summary>Las dos facturas anteriores y la existencia con que quedó cada producto en la apertura, al costo dado (el neto de su factura si no se dice).</summary>
    private static async Task<Caso> CasoAsync(decimal costo1 = 8_010m, decimal costo2 = 8_910m)
    {
        var c = await ComprasDePrueba.CrearAsync();
        var p2 = c.P3;
        await c.K.EntradaAsync(c.P1, 8m, costo1);
        await c.K.EntradaAsync(p2, 5m, costo2);
        var a100 = await AnteriorAsync(c, "100", c.P1, 8m, 8_900m);
        var a101 = await AnteriorAsync(c, "101", p2, 5m, 9_900m);
        a100.IsSuccess.Should().BeTrue(a100.IsFailure ? a100.Error.Message : null);
        a101.IsSuccess.Should().BeTrue(a101.IsFailure ? a101.Error.Message : null);
        return new Caso(c, p2, a100.Value, a101.Value);
    }

    private static SaveInventoryDraftRequest Devolver(ComprasDePrueba c, params (PriorSupplierInvoiceDto Factura, decimal Cantidad)[] lineas) =>
        new(c.Tipo("DVP"), null, c.K.Principal.PublicId, null, null, null, null, "Producto que no se vendió", null, null, null, null, null,
            lineas.Select(l => new SaveInventoryDraftLine(null, Guid.Empty, Guid.Empty, l.Cantidad) { PriorInvoiceLinePublicId = l.Factura.Lines[0].PublicId }).ToList(),
            SupplierPersonPublicId: c.ProveedorA.PublicId);

    private static async Task<SaveInventoryDraftRequest> NotaAsync(ComprasDePrueba c, Guid devolucion, Guid factura, string numero)
    {
        var propuesta = (await PropuestaAsync(c, devolucion)).Invoices.Single(i => i.InvoicePublicId == factura);
        return new SaveInventoryDraftRequest(c.Tipo("NCP"), null, null, null, null, null, (await PropuestaAsync(c, devolucion)).Reference, "Devolución de mercancía", null, null,
            null, null, null,
            propuesta.Lines.Select(l => new SaveInventoryDraftLine(null, Guid.Empty, Guid.Empty, l.Quantity, Amount: l.Amount) { PriorInvoiceLinePublicId = l.InvoiceLinePublicId }).ToList(),
            SupplierPersonPublicId: c.ProveedorA.PublicId, Supplier: ComprasDePrueba.Documento(numero, prefijo: "NC"), NoteKind: "Credit");
    }

    private static async Task<ReturnCreditProposalDto> PropuestaAsync(ComprasDePrueba c, Guid devolucion) =>
        (await new GetReturnCreditProposalQueryHandler(c.C.Db, c.K.Vista()).Handle(new GetReturnCreditProposalQuery(devolucion), default)).Value;

    private static async Task<string> EstadoAsync(ComprasDePrueba c, Guid devolucion) =>
        (await new GetReturnsCreditStatusQueryHandler(new GetReturnCreditProposalQueryHandler(c.C.Db, c.K.Vista()))
            .Handle(new GetReturnsCreditStatusQuery([devolucion]), default)).Value.Single().Status;

    private static async Task<decimal> ExistenciaAsync(ComprasDePrueba c, Guid producto) =>
        (await c.C.Db.StockBalances.SingleAsync(s => s.ProductId == c.K.ProductoId(producto))).Physical;

    private sealed class YaEstaEnServicios : IFacturasDeServiciosRegistradas
    {
        public Task<string?> DondeEstaAsync(FacturaDeProveedorBuscada factura, CancellationToken ct) => Task.FromResult<string?>("Facturas de servicios (A200)");
    }

    /// <summary>La misma factura no queda a la vez como factura anterior y como factura de servicios: cada lado le pregunta al otro.</summary>
    [Fact]
    public async Task La_factura_anterior_y_la_de_servicios_no_se_registran_las_dos()
    {
        var c = await ComprasDePrueba.CrearAsync();
        (await AnteriorAsync(c, "200", c.P1, 1m, 100m, deServicios: new YaEstaEnServicios())).Error.Code.Should().Be("Inventory.PriorInvoice.RegisteredAsService");

        (await AnteriorAsync(c, "201", c.P1, 1m, 100m)).IsSuccess.Should().BeTrue();
        var compras = new FacturasDeCompraRegistradas(c.C.Db);
        (await compras.DondeEstaAsync(new FacturaDeProveedorBuscada(c.ProveedorA.PublicId, "A201", null, EsNota: false), default)).Should().Be("Compras (como factura anterior)");
        (await compras.DondeEstaAsync(new FacturaDeProveedorBuscada(c.ProveedorB.PublicId, "A201", null, EsNota: false), default)).Should().BeNull();
        (await compras.DondeEstaAsync(new FacturaDeProveedorBuscada(c.ProveedorA.PublicId, "A201", null, EsNota: true), default)).Should().BeNull("la nota de la factura es otro documento");
    }

    [Fact]
    public async Task La_factura_anterior_calcula_descuento_iva_retencion_y_neto_y_no_mueve_nada()
    {
        var (c, _, a100, _) = await CasoAsync();
        (a100.Subtotal, a100.DiscountTotal, a100.TaxTotal, a100.WithholdingTotal, a100.AmountDue).Should().Be((71_200m, 7_120m, 12_175.20m, 1_602m, 74_653.20m));
        (a100.CrossDocumentNumber, a100.Editable).Should().Be(("A100", true));
        c.C.Db.InventoryDocuments.Should().NotContain(d => d.Class == DocumentClass.SupplierInvoice || d.Class == DocumentClass.PurchaseReceipt);
        (await ExistenciaAsync(c, c.P1)).Should().Be(8m);
    }

    [Fact]
    public async Task El_caso_del_dueno_total_en_una_factura_y_parcial_en_la_otra()
    {
        var (c, p2, a100, a101) = await CasoAsync();
        var devolucion = await c.ConfirmadoAsync(Devolver(c, (a100, 8m), (a101, 2m)));

        (await ExistenciaAsync(c, c.P1)).Should().Be(0m);
        (await ExistenciaAsync(c, p2)).Should().Be(3m);
        c.Documento(devolucion.PublicId).CostTotal.Should().Be(81_900m, "64.080 + 17.820: con el promedio igual al precio sale al costo de la factura");
        c.MensajesDe(devolucion.PublicId).Should().Equal(["DevolucionRegistrada"], "sin diferencia de costo no hay ajuste");
        (await EstadoAsync(c, devolucion.PublicId)).Should().Be("Pending");

        var propuesta = await PropuestaAsync(c, devolucion.PublicId);
        propuesta.Invoices.Should().HaveCount(2).And.OnlyContain(i => i.IsPriorInvoice && !i.Covered);
        propuesta.Invoices.Select(i => (i.Amount, i.TaxAmount, i.WithholdingAmount, i.AmountDue)).Should()
            .Equal((64_080m, 12_175.20m, 1_602m, 74_653.20m), (17_820m, 3_385.80m, 445.50m, 20_760.30m));

        var n1 = await c.ConfirmadoAsync(await NotaAsync(c, devolucion.PublicId, a100.PublicId, "1"));
        (await EstadoAsync(c, devolucion.PublicId)).Should().Be("Pending", "falta la nota de la otra factura");
        var n2 = await c.ConfirmadoAsync(await NotaAsync(c, devolucion.PublicId, a101.PublicId, "2"));
        (await EstadoAsync(c, devolucion.PublicId)).Should().Be("Covered");
        (c.Documento(n1.PublicId).AmountDue + c.Documento(n2.PublicId).AmountDue).Should().Be(95_413.50m);

        // La retención sale en proporción, aunque 17.820 esté muy por debajo de la base mínima.
        c.Documento(n2.PublicId).WithholdingTotal.Should().Be(445.50m);
        var aTesoreria = JsonNode.Parse(c.ContenidoDe(n1.PublicId, "NotaDeProveedorPorPagar"))!;
        (aTesoreria["invoiceCrossNumber"]!.GetValue<string>(), aTesoreria["isPriorInvoice"]!.GetValue<bool>(), aTesoreria["amountDue"]!.GetValue<decimal>())
            .Should().Be(("A100", true, 74_653.20m));
        var aContabilidad = JsonNode.Parse(c.ContenidoDe(n1.PublicId, "FacturaProveedorRegistrada"))!;
        aContabilidad["supplierDocument"]!["correctedDocumentNumber"]!.GetValue<string>().Should().Be("A100");
    }

    /// <summary>
    /// El asiento de la devolución y sus dos notas, con los mensajes reales y la matriz del escenario contable (se traducen los códigos de grupo, bodega y
    /// tarifa a los suyos): la mercancía por facturar queda en cero y el proveedor queda debiendo el neto, cada nota con el cruce de su factura.
    /// </summary>
    [Fact]
    public async Task El_asiento_reversa_inventario_iva_retencion_y_lo_que_se_debe()
    {
        var (c, _, a100, a101) = await CasoAsync();
        var devolucion = await c.ConfirmadoAsync(Devolver(c, (a100, 8m), (a101, 2m)));
        var n1 = await c.ConfirmadoAsync(await NotaAsync(c, devolucion.PublicId, a100.PublicId, "1"));
        var n2 = await c.ConfirmadoAsync(await NotaAsync(c, devolucion.PublicId, a101.PublicId, "2"));

        var e = new EscenarioContable();
        var saldos = new Dictionary<string, decimal>();
        var cruces = new List<string?>();
        foreach (var (id, tipo, clase) in new[]
                 {
                     (devolucion.PublicId, DevolucionRegistradaV1.Type, "SupplierReturn"), (n1.PublicId, FacturaProveedorRegistradaV1.Type, "SupplierNote"),
                     (n2.PublicId, FacturaProveedorRegistradaV1.Type, "SupplierNote"),
                 })
        {
            var json = JsonNode.Parse(c.ContenidoDe(id, tipo))!;
            foreach (var l in json["lines"]!.AsArray()) (l!["accountingGroupCode"], l["warehouseCode"]) = ("ABARROTES", "B01");
            foreach (var t in json["taxes"]?.AsArray() ?? []) t!["taxRateCode"] = t["rate"]!.GetValue<decimal>() == 0.19m ? "IVA19D" : "RF25";
            object contenido = tipo == DevolucionRegistradaV1.Type
                ? json.Deserialize<DevolucionRegistradaV1>(OpcionesDeMensajes.Opciones)! : json.Deserialize<FacturaProveedorRegistradaV1>(OpcionesDeMensajes.Opciones)!;
            var sobre = EscenarioContable.Sobre(tipo, clase, "DP", "X-1", persona: EscenarioContable.Proveedor);
            IReadOnlyList<MensajeDeUnidad> unidad = [new MensajeDeUnidad(sobre with { Payload = contenido }, contenido)];
            var r = ConstructorDeLineasDeInventario.Construir(unidad, await e.CatalogosAsync(unidad));
            r.Fallos.Select(f => $"{f.Error.Code}: {f.Error.Message}").Should().BeEmpty();
            foreach (var l in r.Request!.Lines) saldos[l.AccountCode] = saldos.GetValueOrDefault(l.AccountCode) + l.Debit - l.Credit;
            cruces.AddRange(r.Request.Lines.Where(l => l.AccountCode == "22050502").Select(l => l.CrossDocumentNumber));
        }

        saldos.Where(x => x.Value != 0m).Should().BeEquivalentTo(new Dictionary<string, decimal>
        {
            ["22050502"] = 95_413.50m, // proveedor
            ["23654001"] = 2_047.50m, // retención
            ["14350501"] = -81_900m, // inventario
            ["24080503"] = -15_561m, // IVA
        });
        cruces.Should().Equal("A100", "A101");
    }

    [Fact]
    public async Task No_se_devuelve_mas_de_lo_comprado_ni_sumando_varias_devoluciones()
    {
        var (c, p2, _, a101) = await CasoAsync();
        await c.K.EntradaAsync(p2, 10m, 8_910m);
        await c.ConfirmadoAsync(Devolver(c, (a101, 2m)));

        var de_mas = await c.GuardarAsync(Devolver(c, (a101, 4m)));
        var r = await c.ConfirmarAsync(de_mas.Value.PublicId);
        r.Error.Code.Should().Be("Inventory.Return.ExceedsPurchased");
        JsonSerializer.Serialize(CatalogoDePrueba.Datos(r.Error)).Should().Contain("\"purchased\":5").And.Contain("\"alreadyReturned\":2");
        await c.ConfirmadoAsync(Devolver(c, (a101, 3m)));
    }

    [Fact]
    public async Task Sin_existencia_suficiente_no_sale()
    {
        var (c, _, a100, _) = await CasoAsync();
        (await c.K.AjusteAsync(c.K.Borrador("AJN", causa: c.K.Causa(), lineas: [c.K.Linea(c.P1, 1m)]))).Confirmacion.IsSuccess.Should().BeTrue();
        var guardada = await c.GuardarAsync(Devolver(c, (a100, 8m)));
        (await c.ConfirmarAsync(guardada.Value.PublicId)).Error.Code.Should().Be("Inventory.Stock.Insufficient");
    }

    [Fact]
    public async Task Con_otro_costo_promedio_sale_al_de_la_factura_y_la_diferencia_es_ajuste()
    {
        var (c, _, a100, _) = await CasoAsync(costo1: 8_500m);
        var devolucion = await c.ConfirmadoAsync(Devolver(c, (a100, 4m)));

        var doc = c.Documento(devolucion.PublicId);
        var kardex = await c.C.Db.KardexEntries.Where(k => k.DocumentId == doc.Id).ToListAsync();
        kardex.Should().Contain(k => k.Kind == KardexEntryKind.Exit && k.QuantityBase == -4m && k.UnitCost == 8_010m);
        // Quedan 4 a 8.500: 68.000 − 32.040 = 35.960; la diferencia baja 1.960 para dejarlas en 34.000.
        kardex.Should().ContainSingle(k => k.Reason == KardexReason.VoidDifference).Which.TotalCost.Should().Be(-1_960m);
        var estado = await c.C.Db.CostStates.SingleAsync(s => s.ProductId == c.K.ProductoId(c.P1));
        (estado.Quantity, estado.Value, estado.AverageCost).Should().Be((4m, 34_000m, 8_500m));
        c.MensajesDe(devolucion.PublicId).Should().Equal("DevolucionRegistrada", "AjusteDeCostoReconocido");
    }

    [Fact]
    public async Task La_nota_no_pasa_de_lo_devuelto_ni_se_registra_dos_veces()
    {
        var (c, _, a100, a101) = await CasoAsync();
        var devolucion = await c.ConfirmadoAsync(Devolver(c, (a100, 8m), (a101, 2m)));
        var nota = await NotaAsync(c, devolucion.PublicId, a101.PublicId, "2");
        var mayor = nota with { Supplier = ComprasDePrueba.Documento("9", prefijo: "NC"), Lines = [nota.Lines[0] with { Quantity = 3m, Amount = 26_730m }] };
        var guardada = await c.GuardarAsync(mayor);
        (guardada.IsFailure ? guardada.Error : (await c.ConfirmarAsync(guardada.Value.PublicId)).Error).Code.Should().Be("Inventory.SupplierNote.ExceedsReturned");

        await c.ConfirmadoAsync(nota);
        var otra = await c.GuardarAsync(nota with { Supplier = ComprasDePrueba.Documento("3", prefijo: "NC") });
        (otra.IsFailure ? otra.Error : (await c.ConfirmarAsync(otra.Value.PublicId)).Error).Code.Should().Be("Inventory.SupplierNote.ExceedsReturned");
    }

    [Fact]
    public async Task La_devolucion_con_nota_no_se_anula()
    {
        var (c, _, a100, _) = await CasoAsync();
        var devolucion = await c.ConfirmadoAsync(Devolver(c, (a100, 8m)));
        await c.ConfirmadoAsync(await NotaAsync(c, devolucion.PublicId, a100.PublicId, "1"));
        (await AnularAsync(c, devolucion.PublicId)).Error.Code.Should().Be("Inventory.Return.AlreadyCredited");
    }

    [Fact]
    public async Task Anulada_la_nota_se_anula_la_devolucion_y_se_puede_volver_a_devolver()
    {
        var (c, _, a100, _) = await CasoAsync();
        var devolucion = await c.ConfirmadoAsync(Devolver(c, (a100, 8m)));
        var nota = await c.ConfirmadoAsync(await NotaAsync(c, devolucion.PublicId, a100.PublicId, "1"));
        var anulada = await AnularAsync(c, nota.PublicId);
        anulada.IsSuccess.Should().BeTrue(anulada.IsFailure ? $"{anulada.Error.Code}: {anulada.Error.Message}" : null);
        (await EstadoAsync(c, devolucion.PublicId)).Should().Be("Pending");
        var r = await AnularAsync(c, devolucion.PublicId);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        (await ExistenciaAsync(c, c.P1)).Should().Be(8m);
        await c.ConfirmadoAsync(Devolver(c, (a100, 8m)));
    }

    private static async Task<Result<VoidResultDto>> AnularAsync(ComprasDePrueba c, Guid documento) =>
        await c.Anular().Handle(new VoidInventoryDocumentCommand(documento, DocumentClassGroup.Purchases, "Se registró mal", null) { OperationKey = Guid.NewGuid() }, default);

    [Fact]
    public async Task La_factura_anterior_es_unica_no_choca_con_el_erp_y_no_se_corrige_con_devoluciones()
    {
        var (c, _, a100, _) = await CasoAsync();
        (await AnteriorAsync(c, "100", c.P1, 1m, 1_000m)).Error.Code.Should().Be("Inventory.PriorInvoice.Duplicate");
        (await AnteriorAsync(c, "100", c.P1, 1m, 1_000m, c.ProveedorB.PublicId)).IsSuccess.Should().BeTrue("otro proveedor puede tener el mismo número");

        var recepcion = await c.RecepcionDeTresDocenasAsync();
        await c.ConfirmadoAsync(await c.FacturaContraAsync(recepcion, ComprasDePrueba.Documento("900", prefijo: "A")));
        (await AnteriorAsync(c, "900", c.P1, 1m, 1_000m)).Error.Code.Should().Be("Inventory.PriorInvoice.AlreadyInErp");

        (await AnteriorAsync(c, "100", c.P1, 8m, 8_900m, id: a100.PublicId, linea: a100.Lines[0].PublicId)).IsSuccess.Should().BeTrue();
        await c.ConfirmadoAsync(Devolver(c, (a100, 1m)));
        (await AnteriorAsync(c, "100", c.P1, 9m, 8_900m, id: a100.PublicId, linea: a100.Lines[0].PublicId)).Error.Code.Should().Be("Inventory.PriorInvoice.InUse");
    }

    [Fact]
    public async Task Una_devolucion_no_mezcla_origenes_ni_proveedores()
    {
        var (c, _, a100, _) = await CasoAsync();
        var recepcion = await c.RecepcionDeTresDocenasAsync();
        var linea = (await c.LineasAsync(recepcion.PublicId)).Single();
        var mezcla = Devolver(c, (a100, 1m));
        mezcla = mezcla with { Lines = [mezcla.Lines[0], new SaveInventoryDraftLine(null, Guid.Empty, c.Base(c.P1), 1m, ReceiptLinePublicId: linea.PublicId)] };
        (await c.GuardarAsync(mezcla)).Error.Code.Should().Be("Inventory.Return.MixedOrigins");
        var ajena = await c.GuardarAsync(Devolver(c, (a100, 1m)) with { SupplierPersonPublicId = c.ProveedorB.PublicId });
        ajena.Value.Warnings.Should().Contain(w => w.Code == "Inventory.PriorInvoice.FromOtherSupplier");
        (await c.ConfirmarAsync(ajena.Value.PublicId)).Error.Code.Should().Be("Inventory.PriorInvoice.FromOtherSupplier");
    }
}
