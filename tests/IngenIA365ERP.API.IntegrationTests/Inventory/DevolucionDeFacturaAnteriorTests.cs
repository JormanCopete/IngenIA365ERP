using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Identity;

namespace IngenIA365ERP.API.IntegrationTests.Inventory;

/// <summary>
/// Feature 039, por HTTP y en el motor de <c>DB_PROVIDER</c>: una factura del sistema anterior se digita, se devuelve contra ella sin pasar de lo comprado, sale del
/// inventario a su precio neto, queda «pendiente de nota», y la nota crédito la cubre con su IVA y su retención en proporción. Escrita para la corrida de
/// cierre de la 039; sin correr. (nuevo)
/// </summary>
[Collection(InventarioCollection.Nombre)]
public class DevolucionDeFacturaAnteriorTests(CentralIdentityApiFixture fx)
{
    private const string Compras = "/api/inventory/purchases";

    [Fact]
    public async Task Se_devuelve_contra_una_factura_anterior_y_su_nota_la_cubre()
    {
        var esc = await EscenarioDeInventario.PrepararAsync(fx, "compras");
        using var http = fx.CreateClient();
        var proveedor = await Accounting.ContabilidadE2E.CrearPersonaAsync(http, esc.Admin, "ProveedorAnterior");
        await esc.AjusteConfirmadoAsync(http, esc.Admin, "AJP", "PRIN", [new("P1", 20, 8_000m)]);

        var emision = InventarioE2E.HoyEnColombia.AddDays(-60).ToString("yyyy-MM-dd");
        var tarifas = await InventarioE2E.GetAsync(http, esc.Admin, $"{Compras}/prior-invoices/tax-options?issueDate={emision}");
        var iva = tarifas.GetProperty("vatRates").EnumerateArray().First(t => t.GetProperty("rate").GetDecimal() == 0.19m).GetProperty("publicId").GetGuid();
        var factura = await InventarioE2E.ExitoAsync(http, esc.Admin, HttpMethod.Post, $"{Compras}/prior-invoices", new
        {
            supplierPersonPublicId = proveedor, prefix = "FA", number = "501", issueDate = emision,
            lines = new[] { new { productPublicId = esc.P("P1").Id, unitPublicId = esc.P("P1").Unidad, quantity = 8m, unitPrice = 8_900m, discountPercent = 0.10m, vatTaxRatePublicId = iva } },
        });
        factura.GetProperty("subtotal").GetDecimal().Should().Be(71_200m);
        factura.GetProperty("taxTotal").GetDecimal().Should().Be(12_175.20m);
        var linea = factura.GetProperty("lines")[0].GetProperty("publicId").GetGuid();

        object Devolucion(decimal cantidad) => new
        {
            documentTypePublicId = esc.Tipos["DVP"], warehousePublicId = esc.Bodega("PRIN"), supplierPersonPublicId = proveedor, reason = "Mercancía averiada",
            lines = new[] { new { quantity = cantidad, priorInvoiceLinePublicId = linea } },
        };
        await InventarioE2E.FallaAsync(await InventarioE2E.MandarAsync(http, esc.Admin, HttpMethod.Post, $"{Compras}/returns", Devolucion(9m)), "Inventory.Return.ExceedsPurchased");

        var borrador = (await InventarioE2E.BorradorAsync(http, esc.Admin, $"{Compras}/returns", Devolucion(8m))).GetProperty("publicId").GetGuid();
        await InventarioE2E.ConfirmarAsync(http, esc.Admin, $"{Compras}/returns", borrador);

        var hoy = InventarioE2E.HoyEnColombia.ToString("yyyy-MM-dd");
        var kardex = await InventarioE2E.InformeAsync(http, esc.Admin, "kardex", $"product={esc.P("P1").Id}&warehouse={esc.Bodega("PRIN")}&from={hoy}&to={hoy}");
        kardex.Numero(kardex.Filas.Single(f => kardex.Numero(f, "Salida") == 8m), "Costo unitario").Should().Be(8_010m, "sale al neto de la factura anterior");
        (await EstadoDeLaNotaAsync()).Should().Be("Pending");

        // Otra devolución ya no cabe: se devolvió todo.
        await InventarioE2E.FallaAsync(await InventarioE2E.MandarAsync(http, esc.Admin, HttpMethod.Post, $"{Compras}/returns", Devolucion(1m)), "Inventory.Return.ExceedsPurchased");

        var nota = await InventarioE2E.BorradorAsync(http, esc.Admin, $"{Compras}/supplier-notes", new
        {
            documentTypePublicId = esc.Tipos["NTP"], supplierPersonPublicId = proveedor, noteKind = "Credit", externalReference = await ReferenciaAsync(),
            supplier = new { prefix = "NC", number = "88", issueDate = hoy, isElectronic = false },
            lines = new[] { new { quantity = 8m, priorInvoiceLinePublicId = linea } },
        });
        nota.GetProperty("totals").GetProperty("taxTotal").GetDecimal().Should().Be(12_175.20m);
        await InventarioE2E.ConfirmarAsync(http, esc.Admin, $"{Compras}/supplier-notes", nota.GetProperty("publicId").GetGuid());
        (await EstadoDeLaNotaAsync()).Should().Be("Covered");

        async Task<string?> EstadoDeLaNotaAsync() =>
            (await InventarioE2E.GetAsync(http, esc.Admin, $"{Compras}/returns/credit-status?ids={borrador}"))[0].GetProperty("status").GetString();
        async Task<string?> ReferenciaAsync() =>
            (await InventarioE2E.GetAsync(http, esc.Admin, $"{Compras}/returns/{borrador}/credit-proposal")).GetProperty("reference").GetString();
    }
}
