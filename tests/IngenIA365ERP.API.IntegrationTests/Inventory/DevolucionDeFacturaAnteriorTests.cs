using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Treasury.Activation;
using IngenIA365ERP.Domain.Entities.Integration;
using IngenIA365ERP.Domain.Enums.Integration;
using Microsoft.EntityFrameworkCore;
using IngenIA365ERP.API.IntegrationTests.Identity;

namespace IngenIA365ERP.API.IntegrationTests.Inventory;

/// <summary>
/// Feature 039, por HTTP y en el motor de <c>DB_PROVIDER</c>: una factura del sistema anterior se digita, se devuelve contra ella sin pasar de lo comprado, sale del
/// inventario a su precio neto, queda «pendiente de nota», y la nota crédito la cubre con su IVA y su retención en proporción. Lo acreditado
/// queda a favor en Tesorería y paga parte de otra factura del mismo proveedor. (nuevo)
/// </summary>
[Collection(InventarioCollection.Nombre)]
public class DevolucionDeFacturaAnteriorTests(CentralIdentityApiFixture fx)
{
    private const string Compras = "/api/inventory/purchases";

    /// <summary>Tesorería activada, sin el cuadre de su puesta en marcha (que tiene sus propias pruebas): sin activar, sus mensajes esperan.</summary>
    private Task<int> ConTesoreriaAsync(Guid cooperativa) => Lending.CausacionE2E.EnLaBaseAsync(fx, cooperativa, async db =>
    {
        var setup = await db.TreasurySetups.SingleAsync();
        (setup.Status, setup.ActivatedOn) = (Domain.Enums.Treasury.TreasuryModuleStatus.Active, InventarioE2E.HoyEnColombia.AddDays(-90));
        (await db.IntegrationParticipants.AnyAsync(p => p.Code == "TES" && p.ValidTo == null)).Should().BeFalse("la cooperativa nace sin Tesorería activada");
        var desde = InventarioE2E.HoyEnColombia.AddDays(-90);
        var destino = new IntegrationParticipant
        {
            Code = "TES", Class = IntegrationParticipantClass.Treasury, Role = IntegrationParticipantRole.MessageDestination, Destination = IntegrationDestinations.Treasury,
            IsEnabled = true, IsTestDouble = false, ValidFrom = desde, Reason = "Prueba", RegisteredByKind = ActorKind.Process, RegisteredByName = "Prueba",
        };
        foreach (var v in ActivateTreasuryCommandHandler.VersionesDelDestino)
            destino.Adoptions.Add(new IntegrationParticipantAdoption { Participant = destino, ContractName = v.Contrato, Version = (short)v.Version, ValidFrom = desde, Reason = "Prueba" });
        db.IntegrationParticipants.Add(destino);
        return await db.SaveChangesAsync();
    });

    [Fact]
    public async Task Se_devuelve_contra_una_factura_anterior_y_su_nota_la_cubre()
    {
        var esc = await EscenarioDeInventario.PrepararAsync(fx, "compras");
        using var http = fx.CreateClient();
        await ConTesoreriaAsync(esc.Coop.TenantPublicId);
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
        await NoCabeAsync(9m);

        var borrador = (await InventarioE2E.BorradorAsync(http, esc.Admin, $"{Compras}/returns", Devolucion(8m))).GetProperty("publicId").GetGuid();
        await InventarioE2E.ConfirmarAsync(http, esc.Admin, $"{Compras}/returns", borrador);

        var hoy = InventarioE2E.HoyEnColombia.ToString("yyyy-MM-dd");
        var kardex = await InventarioE2E.InformeAsync(http, esc.Admin, "kardex", $"product={esc.P("P1").Id}&warehouse={esc.Bodega("PRIN")}&from={hoy}&to={hoy}");
        kardex.Numero(kardex.Filas.Single(f => kardex.Numero(f, "Salida") == 8m), "Costo unitario").Should().Be(8_010m, "sale al neto de la factura anterior");
        (await EstadoDeLaNotaAsync()).Should().Be("Pending");

        // Otra devolución ya no cabe: se devolvió todo.
        await NoCabeAsync(1m);

        var nota = await InventarioE2E.BorradorAsync(http, esc.Admin, $"{Compras}/supplier-notes", new
        {
            documentTypePublicId = esc.Tipos["NTP"], supplierPersonPublicId = proveedor, noteKind = "Credit", externalReference = await ReferenciaAsync(),
            supplier = new { prefix = "NC", number = "88", issueDate = hoy, isElectronic = false },
            lines = new[] { new { quantity = 8m, priorInvoiceLinePublicId = linea } },
        });
        nota.GetProperty("totals").GetProperty("taxTotal").GetDecimal().Should().Be(12_175.20m);
        await InventarioE2E.ConfirmarAsync(http, esc.Admin, $"{Compras}/supplier-notes", nota.GetProperty("publicId").GetGuid());
        (await EstadoDeLaNotaAsync()).Should().Be("Covered");

        // De la factura anterior no se debe nada: la nota entera queda a favor en Tesorería (71.200 − 7.120 + 12.175,20).
        await fx.Despachador.PasadasAsync(esc.Coop.TenantPublicId, 3);
        var credito = await CreditoAsync();
        credito.GetProperty("available").GetDecimal().Should().Be(76_255.20m);

        // Paga una parte de otra factura del mismo proveedor, a crédito: la orden baja en lo aplicado y el saldo también.
        var recepcion = (await InventarioE2E.BorradorAsync(http, esc.Admin, $"{Compras}/receipts", new
        {
            documentTypePublicId = esc.Tipos["REC"], warehousePublicId = esc.Bodega("PRIN"), supplierPersonPublicId = proveedor,
            lines = new[] { new { productPublicId = esc.P("P1").Id, unitPublicId = esc.P("P1").Unidad, quantity = 10m, unitPrice = 9_000m } },
        })).GetProperty("publicId").GetGuid();
        await InventarioE2E.ConfirmarAsync(http, esc.Admin, $"{Compras}/receipts", recepcion);
        var recibida = (await InventarioE2E.GetAsync(http, esc.Admin, $"{Compras}/receipts/{recepcion}")).GetProperty("document").GetProperty("lines")[0].GetProperty("linePublicId").GetGuid();
        var otra = (await InventarioE2E.BorradorAsync(http, esc.Admin, $"{Compras}/supplier-invoices", new
        {
            documentTypePublicId = esc.Tipos["FCP"], supplierPersonPublicId = proveedor,
            supplier = new { prefix = "FA", number = "777", issueDate = hoy, dueDate = InventarioE2E.HoyEnColombia.AddDays(30).ToString("yyyy-MM-dd"), paymentForm = "Credit", isElectronic = false },
            lines = new[] { new { receiptLinePublicId = recibida, productPublicId = esc.P("P1").Id, unitPublicId = esc.P("P1").Unidad, quantity = 10m, unitPrice = 9_000m } },
        })).GetProperty("publicId").GetGuid();
        await InventarioE2E.ConfirmarAsync(http, esc.Admin, $"{Compras}/supplier-invoices", otra);
        await fx.Despachador.PasadasAsync(esc.Coop.TenantPublicId, 3);
        var orden = await OrdenAsync();
        var debia = orden.GetProperty("netAmount").GetDecimal();
        debia.Should().BeGreaterThanOrEqualTo(90_000m);

        var usos = $"/api/treasury/supplier-credits/{credito.GetProperty("publicId").GetGuid()}/applications";
        var ordenId = orden.GetProperty("publicId").GetGuid();
        await InventarioE2E.FallaAsync(await InventarioE2E.MandarAsync(http, esc.Admin, HttpMethod.Post, usos, new { amount = 76_255.21m, paymentOrderPublicId = ordenId }),
            "Treasury.SupplierCredit.OverAvailable");
        await InventarioE2E.ExitoAsync(http, esc.Admin, HttpMethod.Post, usos, new { amount = 50_000m, paymentOrderPublicId = ordenId });
        (await OrdenAsync()).GetProperty("netAmount").GetDecimal().Should().Be(debia - 50_000m);
        var usado = await CreditoAsync();
        usado.GetProperty("available").GetDecimal().Should().Be(26_255.20m);

        // Con el saldo usado, la nota no se anula; retirado el uso, la orden y el saldo vuelven a su valor.
        var notaId = nota.GetProperty("publicId").GetGuid();
        await InventarioE2E.FallaAsync(await InventarioE2E.MandarAsync(http, esc.Admin, HttpMethod.Post, $"{Compras}/supplier-notes/{notaId}/void", new { reason = "Se registró por error" }),
            "Treasury.SupplierCredit.InUse");
        await InventarioE2E.ExitoAsync(http, esc.Admin, HttpMethod.Post,
            $"/api/treasury/supplier-credits/applications/{usado.GetProperty("applications")[0].GetProperty("publicId").GetGuid()}/reversal", new { reason = "Se aplicó a la que no era" });
        (await OrdenAsync()).GetProperty("netAmount").GetDecimal().Should().Be(debia);
        (await CreditoAsync()).GetProperty("available").GetDecimal().Should().Be(76_255.20m);

        async Task<System.Text.Json.JsonElement> CreditoAsync() =>
            (await InventarioE2E.GetAsync(http, esc.Admin, $"/api/treasury/supplier-credits?person={proveedor}")).GetProperty("items").EnumerateArray().Single().Clone();
        async Task<System.Text.Json.JsonElement> OrdenAsync() => (await InventarioE2E.GetAsync(http, esc.Admin, "/api/treasury/payment-orders")).EnumerateArray()
            .Single(o => o.GetProperty("beneficiaryPersonPublicId").GetGuid() == proveedor).Clone();

        // El borrador se guarda (se puede corregir); lo que no deja pasar de lo comprado es confirmar.
        async Task NoCabeAsync(decimal cantidad)
        {
            var id = (await InventarioE2E.BorradorAsync(http, esc.Admin, $"{Compras}/returns", Devolucion(cantidad))).GetProperty("publicId").GetGuid();
            await InventarioE2E.FallaAsync(await InventarioE2E.PedirConfirmarAsync(http, esc.Admin, $"{Compras}/returns", id), "Inventory.Return.ExceedsPurchased");
        }
        async Task<string?> EstadoDeLaNotaAsync() =>
            (await InventarioE2E.GetAsync(http, esc.Admin, $"{Compras}/returns/credit-status?ids={borrador}"))[0].GetProperty("status").GetString();
        async Task<string?> ReferenciaAsync() =>
            (await InventarioE2E.GetAsync(http, esc.Admin, $"{Compras}/returns/{borrador}/credit-proposal")).GetProperty("reference").GetString();
    }
}
