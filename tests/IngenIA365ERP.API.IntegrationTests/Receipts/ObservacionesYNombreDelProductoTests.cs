using System.Net;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.API.IntegrationTests.Lending;

namespace IngenIA365ERP.API.IntegrationTests.Receipts;

/// <summary>
/// 2026-12-20 (pedido del dueño): «Observaciones (F8)» de la caja. Por HTTP sobre Cartera real: las observaciones se guardan en la operación en preparación
/// (<c>PUT /api/receipts/cash-operations/{id}/notes</c>), más de 500 caracteres se rechazan, al confirmar pasan al recibo y la operación confirmada ya no las
/// cambia; cada renglón del recibo lleva el nombre de la línea de crédito de Cartera y el número. Escrita sin correr: se corre en la integración. (nuevo)
/// </summary>
[Collection(RecaudoYTesoreriaCollection.Nombre)]
public sealed class ObservacionesYNombreDelProductoTests(CentralIdentityApiFixture fx)
{
    [Fact]
    public async Task Las_observaciones_pasan_al_recibo_y_el_renglon_lleva_el_nombre_de_la_linea()
    {
        using var http = fx.CreateClient();
        var c = await CajaE2E.PreparadaAsync(fx, http, "observaciones");
        var op = await CajaE2E.OperacionAsync(http, c, [CajaE2E.Cuota(c.CreditoA, 50_000m)], [CajaE2E.Medio(c.Efectivo, 50_000m)]);
        var url = $"/api/receipts/cash-operations/{op}/notes";

        var largas = await CarteraE2E.ConClaveAsync(http, c.Token, HttpMethod.Put, url, new { notes = new string('x', 501) });
        largas.IsSuccessStatusCode.Should().BeFalse(await largas.Content.ReadAsStringAsync());

        var notas = "Consignó la hija del asociado. " + new string('n', 469);
        notas.Length.Should().Be(500);
        var anotada = await CarteraE2E.ConClaveAsync(http, c.Token, HttpMethod.Put, url, new { notes = notas });
        anotada.StatusCode.Should().Be(HttpStatusCode.OK, await anotada.Content.ReadAsStringAsync());
        (await RecaudoYTesoreriaE2E.LeerAsync(anotada)).GetProperty("notes").GetString().Should().Be(notas);

        var recibo = await CajaE2E.ReciboAsync(http, c, op);
        recibo.GetProperty("notes").GetString().Should().Be(notas);
        var aplicacion = recibo.GetProperty("applications")[0];
        aplicacion.GetProperty("productName").GetString().Should().NotBeNullOrWhiteSpace("el nombre de la línea de crédito, de Cartera");
        aplicacion.GetProperty("productNumber").GetString().Should().NotBeNullOrWhiteSpace();

        var tarde = await CarteraE2E.ConClaveAsync(http, c.Token, HttpMethod.Put, url, new { notes = "después de confirmar" });
        tarde.IsSuccessStatusCode.Should().BeFalse("la operación ya no está en preparación");

        var detalle = await InventarioE2E.GetAsync(http, c.Token, $"/api/receipts/receipts/{op}/detail");
        detalle.GetProperty("document").GetProperty("notes").GetString().Should().Be(notas);
        detalle.GetProperty("document").GetProperty("lines")[0].GetProperty("description").GetString()
            .Should().Be(aplicacion.GetProperty("productName").GetString());

        foreach (var formato in new[] { "thermal", "letter" })
        {
            var documento = await http.SendAsync(new HttpRequestMessage(HttpMethod.Get, $"/api/receipts/receipts/{op}/document?format={formato}")
            {
                Headers = { Authorization = new("Bearer", c.Token) },
            });
            documento.StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }
}
