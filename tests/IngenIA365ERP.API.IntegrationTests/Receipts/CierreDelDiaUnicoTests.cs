using System.Net;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.API.IntegrationTests.Lending;
using IngenIA365ERP.API.IntegrationTests.Ventas;

namespace IngenIA365ERP.API.IntegrationTests.Receipts;

/// <summary>
/// 2026-12-04 (pedido del dueño, fase 2 de las cajas): el punto de venta dentro de Recaudo, de punta a punta, en una oficina con caja principal y con
/// <c>Caja.PuntoDeVentaEnRecaudo = Concentrar</c> y <c>Caja.CierreDelDiaUnico = Sí</c>. La caja suelta del punto de venta sólo cierra entregando a la
/// caja principal o a la caja fuerte, la caja principal cierra de última, el punto de venta no cierra su día (lo cierra Recaudo), la lista de verificación
/// de la oficina dice lo que falta, el día de la oficina se cierra desde Recaudo con el del punto de venta ligado y se reabre todo junto. (nuevo)
/// </summary>
[Collection(RecaudoYTesoreriaCollection.Nombre)]
public sealed class CierreDelDiaUnicoTests(CentralIdentityApiFixture fx)
{
    private const string Nombre = "cierreunico";

    [Fact]
    public async Task Con_el_cierre_unico_el_dia_de_la_oficina_se_cierra_y_se_reabre_desde_Recaudo_con_el_punto_de_venta()
    {
        var esc = await EscenarioDeVentas.PrepararAsync(fx, Nombre);
        using var http = fx.CreateClient();
        var t = esc.Inv.Admin;
        var hoy = CarteraE2E.Hoy(fx);
        var coop = new CarteraE2E.CooperativaAislada
        {
            TokenAdmin = t, TenantPublicId = esc.Inv.Coop.TenantPublicId, SucursalPrincipal = esc.Inv.S1,
            CorreoAdmin = $"admin.{Nombre}@coop.inventario.test",
        };

        // Recaudo en la oficina del punto de venta: un punto con su caja, que es la caja principal de la oficina.
        var efectivo = await ConfiguracionDeRecaudoE2E.MedioAsync(http, t, "EFUNICO", "Cash", hoy.AddDays(-1));
        var (punto, caja) = await ConfiguracionDeRecaudoE2E.PuntoConCajaAsync(http, t, esc.Inv.S1, "CAJAUNI", efectivo);
        var b50 = await CajaE2E.BilleteAsync(http, t, 50_000m);
        var cajera = await CarteraE2E.UsuarioPorCorreoAsync(http, t, coop.CorreoAdmin);
        await CarteraE2E.AsociarPersonaAsync(http, t, cajera, coop.CorreoAdmin, await CarteraE2E.PersonaAsync(http, t, "Cecilia", "Principal"));
        (await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/receipts/cash-boxes/{caja}/cashiers", new { userPublicId = cajera }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        await RecaudoYTesoreriaE2E.RegistrarYActivarAsync(http, coop);
        var principalMarcada = await InventarioE2E.MandarAsync(http, t, HttpMethod.Put, $"/api/receipts/cash-boxes/{caja}",
            new { name = "Caja 1", baseMode = "DailyBase", baseAmount = 500_000m, isMainCashBox = true });
        principalMarcada.StatusCode.Should().Be(HttpStatusCode.OK, await principalMarcada.Content.ReadAsStringAsync());
        var boveda = await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, "/api/receipts/vaults",
            new { branchPublicId = esc.Inv.S1, mode = "MainCashBox", mainCashBoxPublicId = caja });
        boveda.StatusCode.Should().Be(HttpStatusCode.Created, await boveda.Content.ReadAsStringAsync());
        await RecaudoYTesoreriaE2E.ParametroAsync(fx, coop, "RCD", "Caja.PuntoDeVentaEnRecaudo", "Concentrar", hoy, "El efectivo del punto de venta a la caja principal");
        await RecaudoYTesoreriaE2E.ParametroAsync(fx, coop, "RCD", "Caja.CierreDelDiaUnico", "true", hoy, "Un solo cierre del día por oficina");

        // Abren la caja del punto de venta (suelta, sin base) y la caja principal de Recaudo.
        var cajero = esc.Cajero1.Token;
        var supervisor = esc.Supervisor.Token;
        var pos = await EscenarioDeVentas.AbrirAsync(http, cajero, esc.Caja1, 0m);
        var principal = await RecaudoYTesoreriaE2E.LeerAsync(await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, "/api/receipts/sessions",
            new { cashBoxPublicId = caja, openingBase = new[] { new { denominationPublicId = b50, quantity = 10 } } }));
        var sesion = principal.GetProperty("publicId").GetGuid();
        var conteo = new
        {
            means = new[] { new { paymentMeansPublicId = efectivo, denominations = new[] { new { denominationPublicId = b50, quantity = 10 } } } },
        };

        // La lista de la oficina dice lo que falta y el día no cierra.
        var lista = await ListaAsync(http, t, punto, hoy);
        lista.GetProperty("applies").GetBoolean().Should().BeTrue(lista.ToString());
        lista.GetProperty("ready").GetBoolean().Should().BeFalse(lista.ToString());
        lista.GetProperty("steps").EnumerateArray().Should().Contain(p => p.GetProperty("area").GetString() == "Punto de venta"
            && p.GetProperty("state").GetInt32() == 1, lista.ToString());
        var antes = await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/receipts/collection-points/{punto}/days/{hoy:yyyy-MM-dd}/close", new { });
        (await RecaudoYTesoreriaE2E.CodigoDeErrorAsync(antes)).Should().Be("Receipts.Day.OfficeNotReady");

        // La caja principal cierra de última: mientras la del punto de venta siga abierta, no cierra.
        var deUltima = await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/receipts/sessions/{sesion}/count", conteo);
        deUltima.IsSuccessStatusCode.Should().BeFalse();
        (await deUltima.Content.ReadAsStringAsync()).Should().Contain("cierra de última");

        // La caja suelta del punto de venta no se queda con el efectivo: cierra entregándolo a la caja principal.
        var sinEntregar = await esc.CerrarAsync(http, cajero, pos);
        (await InventarioE2E.CodigoDeErrorAsync(sinEntregar)).Should().Be("Inventory.CashSession.ClosingGoesToMainCashBox");
        var cerrada = await esc.CerrarAsync(http, cajero, pos, retiroDeCierre: new { destination = "Safe" });
        cerrada.StatusCode.Should().Be(HttpStatusCode.OK, await cerrada.Content.ReadAsStringAsync());

        // El punto de venta no cierra su día: lo cierra Recaudo.
        var deRecaudo = await InventarioE2E.GetAsync(http, supervisor, $"/api/inventory/day-closes/closed-by-receipts?date={hoy:yyyy-MM-dd}");
        deRecaudo.EnumerateArray().Select(p => p.GetGuid()).Should().Contain(esc.Punto);
        var delPunto = await InventarioE2E.MandarAsync(http, supervisor, HttpMethod.Post, "/api/inventory/day-closes",
            new { pointOfSalePublicId = esc.Punto, operatingDate = hoy });
        (await InventarioE2E.CodigoDeErrorAsync(delPunto)).Should().Be("Inventory.DayClose.ClosesWithReceipts");

        // Ahora la caja principal cierra y la lista queda completa.
        var cerrado = await RecaudoYTesoreriaE2E.LeerAsync(await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/receipts/sessions/{sesion}/count", conteo));
        RecaudoYTesoreriaE2E.Enum<CashSessionState>(cerrado.GetProperty("sessionStatus")).Should().Be(CashSessionState.Closed);
        (await ListaAsync(http, t, punto, hoy)).GetProperty("ready").GetBoolean().Should().BeTrue();

        // El día de la oficina se cierra desde Recaudo, con el del punto de venta ligado a él.
        var dia = await RecaudoYTesoreriaE2E.LeerAsync(await InventarioE2E.MandarAsync(http, t, HttpMethod.Post,
            $"/api/receipts/collection-points/{punto}/days/{hoy:yyyy-MM-dd}/close", new { }));
        var cierreDelPunto = await CierreDelPuntoAsync(http, supervisor, esc.Punto, hoy);
        cierreDelPunto.GetProperty("closedFromReceipts").GetBoolean().Should().BeTrue(cierreDelPunto.ToString());
        cierreDelPunto.GetProperty("status").GetInt32().Should().Be(1, "cerrado");
        dia.GetProperty("publicId").GetGuid().Should().NotBeEmpty();

        // Un cierre que hizo Recaudo no se reabre desde el punto de venta (ni con el permiso de reabrir); reabrir desde Recaudo reabre los dos.
        var idDelPunto = cierreDelPunto.GetProperty("dayClosePublicId").GetGuid();
        var reabrirElPunto = await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/inventory/day-closes/{idDelPunto}/reopen",
            new { reason = "Desde el punto de venta" });
        (await InventarioE2E.CodigoDeErrorAsync(reabrirElPunto)).Should().Be("Inventory.DayClose.ReopensWithReceipts");
        var reabierto = await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/receipts/collection-points/{punto}/days/{hoy:yyyy-MM-dd}/reopen",
            new { reason = "Faltó registrar una venta" });
        reabierto.StatusCode.Should().Be(HttpStatusCode.OK, await reabierto.Content.ReadAsStringAsync());
        var despues = await InventarioE2E.GetAsync(http, supervisor, $"/api/inventory/day-closes/{idDelPunto}");
        despues.GetProperty("dayClose").GetProperty("status").GetInt32().Should().Be(2, "reabierto junto con el de Recaudo");
    }

    private static Task<JsonElement> ListaAsync(HttpClient http, string token, Guid punto, DateOnly dia) =>
        InventarioE2E.GetAsync(http, token, $"/api/receipts/collection-points/{punto}/days/{dia:yyyy-MM-dd}/office-close");

    private static async Task<JsonElement> CierreDelPuntoAsync(HttpClient http, string token, Guid punto, DateOnly dia)
    {
        var cierres = await InventarioE2E.GetAsync(http, token, $"/api/inventory/day-closes?pointOfSale={punto}&from={dia:yyyy-MM-dd}&to={dia:yyyy-MM-dd}");
        return cierres.EnumerateArray().Single();
    }
}
