using System.Net;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.API.IntegrationTests.Lending;
using IngenIA365ERP.API.IntegrationTests.Treasury;
using IngenIA365ERP.API.IntegrationTests.Ventas;

namespace IngenIA365ERP.API.IntegrationTests.Receipts;

/// <summary>
/// 2026-12-19, Caja.RechazoDeEntregasDelPuntoDeVenta, de punta a punta: la caja del punto de venta cierra entregando a la caja principal tres veces y la
/// entrega se rechaza con cada salida. (1) «Quedó en la caja del cajero»: vuelve a la caja del punto de venta al abrir su siguiente sesión, con aviso;
/// (2) «Está en la caja fuerte»: entra a ella contada por billetes; (3) «A cargo del cajero», desde Cajas del día por la oficina (sin sesión): queda como
/// faltante del cajero. Una entrega rechazada ya no está por recibir ni se rechaza dos veces. (nuevo; se corre con las suites de integración, al final)
/// </summary>
[Collection(RecaudoYTesoreriaCollection.Nombre)]
public sealed class RechazoDeEntregasDelPuntoDeVentaTests(CentralIdentityApiFixture fx)
{
    private const string Nombre = "rechazoentregas";

    [Fact]
    public async Task La_caja_principal_rechaza_las_entregas_del_punto_de_venta_con_las_tres_salidas()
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

        // Recaudo en la oficina del punto de venta, con caja principal y caja fuerte, y el administrador como su cajero y custodio.
        var efectivo = await ConfiguracionDeRecaudoE2E.MedioAsync(http, t, "EFRECHA", "Cash", hoy.AddDays(-1));
        var (_, caja) = await ConfiguracionDeRecaudoE2E.PuntoConCajaAsync(http, t, esc.Inv.S1, "CAJARECH", efectivo);
        var b50 = await CajaE2E.BilleteAsync(http, t, 50_000m);
        var cajera = await CarteraE2E.UsuarioPorCorreoAsync(http, t, coop.CorreoAdmin);
        await CarteraE2E.AsociarPersonaAsync(http, t, cajera, coop.CorreoAdmin, await CarteraE2E.PersonaAsync(http, t, "Celia", "Principal"));
        (await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/receipts/cash-boxes/{caja}/cashiers", new { userPublicId = cajera }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        await RecaudoYTesoreriaE2E.RegistrarYActivarAsync(http, coop);
        (await InventarioE2E.MandarAsync(http, t, HttpMethod.Put, $"/api/receipts/cash-boxes/{caja}",
            new { name = "Caja 1", baseMode = "DailyBase", baseAmount = 500_000m, isMainCashBox = true })).StatusCode.Should().Be(HttpStatusCode.OK);
        var boveda = (await RecaudoYTesoreriaE2E.LeerAsync(await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, "/api/receipts/vaults",
            new { branchPublicId = esc.Inv.S1, mode = "MainCashBox", mainCashBoxPublicId = caja }))).GetProperty("publicId").GetGuid();
        // Un solo custodio basta para la prueba: la doble custodia (encendida de fábrica) exige dos personas al asignarlos.
        await RecaudoYTesoreriaE2E.ParametroAsync(fx, coop, "RCD", "Caja.DobleCustodia", "false", hoy, "Un solo custodio en la prueba");
        TesoreriaE2E.EsExito(await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/receipts/vaults/{boveda}/custodians",
            new { userPublicIds = new[] { cajera } }), "el custodio de la caja fuerte");
        await RecaudoYTesoreriaE2E.ParametroAsync(fx, coop, "RCD", "Caja.PuntoDeVentaEntregaALaCajaPrincipal", "true", hoy, "El punto de venta entrega a la principal");
        await RecaudoYTesoreriaE2E.ParametroAsync(fx, coop, "RCD", "Caja.RechazoDeEntregasDelPuntoDeVenta", "VuelveALaCaja,CajaFuerte,ACargoDelCajero", hoy,
            "Rechazar las entregas que no llegan");

        var cajero = esc.Cajero1.Token;
        var principal = (await RecaudoYTesoreriaE2E.LeerAsync(await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, "/api/receipts/sessions",
            new { cashBoxPublicId = caja, openingBase = new[] { new { denominationPublicId = b50, quantity = 10 } } }))).GetProperty("publicId").GetGuid();

        // (1) La entrega no llegó porque el dinero quedó en el cajón: vuelve a la caja del punto de venta al abrir.
        var primera = await EntregaAsync(http, esc, cajero, t, principal, base_: 100_000m);
        var r1 = await RechazarAsync(http, t, $"/api/receipts/sessions/{principal}/pos-deliveries/{primera}/reject", "BackToRegister");
        r1.StatusCode.Should().Be(HttpStatusCode.OK, await r1.Content.ReadAsStringAsync());
        (await PendientesAsync(http, t, principal)).Should().NotContain(primera);
        (await RechazarAsync(http, t, $"/api/receipts/sessions/{principal}/pos-deliveries/{primera}/reject", "ChargedToCashier"))
            .IsSuccessStatusCode.Should().BeFalse("se rechaza una vez");
        var reabre = await EscenarioDeVentas.PedirAbrirAsync(http, cajero, esc.Caja1, 100_000m);
        var abierta = await RecaudoYTesoreriaE2E.LeerAsync(reabre);
        abierta.GetProperty("warnings").EnumerateArray().Should().Contain(a => a.GetProperty("code").GetString() == "Inventory.CashSession.RejectedDeliveryReturned",
            abierta.ToString());

        // (2) El cajero la llevó a la caja fuerte: entra contada por billetes. Lo retirado es la base más lo que volvió.
        var segunda = await CerrarYEntregarAsync(http, esc, cajero, t, principal, abierta.GetProperty("session").GetProperty("cashSessionPublicId").GetGuid());
        var r2 = await RechazarAsync(http, t, $"/api/receipts/sessions/{principal}/pos-deliveries/{segunda}/reject", "Vault",
            new[] { new { denominationPublicId = b50, quantity = 4 } });
        var rechazo2 = await RecaudoYTesoreriaE2E.LeerAsync(r2);
        rechazo2.GetProperty("vaultMovementNumber").GetString().Should().NotBeNullOrEmpty(rechazo2.ToString());

        // (3) Nadie tiene el dinero y la caja principal no está: el supervisor lo rechaza desde Cajas del día, a cargo del cajero.
        var tercera = await EntregaAsync(http, esc, cajero, t, principal, base_: 100_000m);
        var deLaOficina = await InventarioE2E.GetAsync(http, t, "/api/receipts/pos-deliveries/pending");
        deLaOficina.EnumerateArray().SelectMany(o => o.GetProperty("deliveries").EnumerateArray()).Select(e => e.GetProperty("publicId").GetGuid())
            .Should().Contain(tercera);
        var r3 = await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/receipts/pos-deliveries/{tercera}/reject",
            new { branchPublicId = esc.Inv.S1, outcome = "ChargedToCashier", reason = "Nadie sabe dónde quedó el dinero" });
        r3.StatusCode.Should().Be(HttpStatusCode.OK, await r3.Content.ReadAsStringAsync());
        (await PendientesAsync(http, t, principal)).Should().NotContain(tercera);
    }

    private static Task<HttpResponseMessage> RechazarAsync(HttpClient http, string token, string ruta, string salida, object? billetes = null) =>
        InventarioE2E.MandarAsync(http, token, HttpMethod.Post, ruta, new { outcome = salida, reason = "El dinero no llegó a la caja principal", denominations = billetes });

    /// <summary>Abre la caja del punto de venta con su base y la cierra entregando todo a la caja principal: devuelve la entrega por recibir.</summary>
    private static async Task<Guid> EntregaAsync(HttpClient http, EscenarioDeVentas esc, string cajero, string principalToken, Guid principal, decimal base_)
    {
        var sesion = await EscenarioDeVentas.AbrirAsync(http, cajero, esc.Caja1, base_);
        return await CerrarYEntregarAsync(http, esc, cajero, principalToken, principal, sesion);
    }

    private static async Task<Guid> CerrarYEntregarAsync(HttpClient http, EscenarioDeVentas esc, string cajero, string principalToken, Guid principal, Guid sesion)
    {
        var antes = await PendientesAsync(http, principalToken, principal);
        // La caja del punto de venta trabaja con fondo fijo: el retiro de cierre es lo contado menos la base, así que vende algo de contado.
        await esc.VentaDeContadoAsync(http, cajero, sesion, "P7");
        var cerrada = await esc.CerrarAsync(http, cajero, sesion, retiroDeCierre: new { destination = "Safe" });
        cerrada.StatusCode.Should().Be(HttpStatusCode.OK, await cerrada.Content.ReadAsStringAsync());
        return (await PendientesAsync(http, principalToken, principal)).Except(antes).Should().ContainSingle().Subject;
    }

    private static async Task<IReadOnlyList<Guid>> PendientesAsync(HttpClient http, string token, Guid sesion) =>
        (await InventarioE2E.GetAsync(http, token, $"/api/receipts/sessions/{sesion}/pending-deliveries")).EnumerateArray()
            .Where(e => e.GetProperty("fromPointOfSale").GetBoolean()).Select(e => e.GetProperty("publicId").GetGuid()).ToList();
}
