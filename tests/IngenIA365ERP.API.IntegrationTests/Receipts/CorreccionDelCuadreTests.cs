using System.Net;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.API.IntegrationTests.Lending;

namespace IngenIA365ERP.API.IntegrationTests.Receipts;

/// <summary>
/// 2026-12-04 (pedido del dueño, <c>Caja.CorreccionDelCuadre</c>): con la caja cerrada y el día abierto, el cajero corrige su propio arqueo (el anterior
/// queda reemplazado y una corrección igual no procede) o pide reabrir su caja; mientras la solicitud está pendiente el día no cierra, quien la pidió no la
/// decide y un supervisor la aprueba: la caja vuelve a quedar abierta y se cierra otra vez. Con el arqueo sencillo de fábrica, como en producción. (nuevo)
/// </summary>
[Collection(RecaudoYTesoreriaCollection.Nombre)]
public sealed class CorreccionDelCuadreTests(CentralIdentityApiFixture fx)
{
    [Fact]
    public async Task El_cajero_corrige_el_arqueo_de_su_caja_cerrada_y_el_anterior_queda_reemplazado()
    {
        var c = await PrepararAsync("ryt_corrige", "EFCORR", "CAJACOR");
        var sesion = await AbrirAsync(c, 10);

        // Cierra contando 450.000 de 500.000: un faltante de 50.000 con su motivo.
        var cierre = await ContarAsync(c, sesion, 9, "Faltó un billete");
        cierre.GetProperty("lines").EnumerateArray().Single().GetProperty("difference").GetDecimal().Should().Be(-50_000m);

        // En «Mi caja» la caja cerrada se puede corregir y reabrir; la corrección trae lo que contó.
        var mias = await InventarioE2E.GetAsync(c.Http, c.Token, "/api/receipts/sessions/mine/closed");
        var mia = mias.EnumerateArray().Single(m => m.GetProperty("sessionPublicId").GetGuid() == sesion);
        mia.GetProperty("canCorrect").GetBoolean().Should().BeTrue(mia.ToString());
        mia.GetProperty("canRequestReopening").GetBoolean().Should().BeTrue(mia.ToString());
        var aCorregir = await InventarioE2E.GetAsync(c.Http, c.Token, $"/api/receipts/sessions/{sesion}/count-correction");
        aCorregir.GetProperty("means").EnumerateArray().Single().GetProperty("counted").GetDecimal().Should().Be(450_000m);

        // Sin motivo no procede.
        var sinMotivo = await InventarioE2E.MandarAsync(c.Http, c.Token, HttpMethod.Post, $"/api/receipts/sessions/{sesion}/count-correction",
            new { means = Medios(c, 10), reason = "" });
        sinMotivo.IsSuccessStatusCode.Should().BeFalse(await sinMotivo.Content.ReadAsStringAsync());

        // Encontró el billete: corrige contando 500.000 y la caja queda cerrada sin diferencia.
        var corregido = await RecaudoYTesoreriaE2E.LeerAsync(await InventarioE2E.MandarAsync(c.Http, c.Token, HttpMethod.Post,
            $"/api/receipts/sessions/{sesion}/count-correction", new { means = Medios(c, 10), reason = "El billete estaba en el cajón de los cheques" }));
        RecaudoYTesoreriaE2E.Enum<CashSessionState>(corregido.GetProperty("sessionStatus")).Should().Be(CashSessionState.Closed);
        RecaudoYTesoreriaE2E.Enum<CashCountKind>(corregido.GetProperty("kind")).Should().Be(CashCountKind.Correction);
        corregido.GetProperty("lines").EnumerateArray().Single().GetProperty("difference").GetDecimal().Should().Be(0m);

        // El arqueo de cierre queda reemplazado (ya no rige) y la corrección es la vigente.
        var arqueos = (await InventarioE2E.GetAsync(c.Http, c.Token, $"/api/receipts/sessions/{sesion}/counts")).EnumerateArray().ToList();
        arqueos.Should().HaveCount(2);
        var original = arqueos.Single(a => RecaudoYTesoreriaE2E.Enum<CashCountKind>(a.GetProperty("kind")) == CashCountKind.Closing);
        original.GetProperty("replacedAt").ValueKind.Should().NotBe(JsonValueKind.Null, original.ToString());
        var vigente = arqueos.Single(a => RecaudoYTesoreriaE2E.Enum<CashCountKind>(a.GetProperty("kind")) == CashCountKind.Correction);
        vigente.GetProperty("replacedAt").ValueKind.Should().Be(JsonValueKind.Null, vigente.ToString());

        // Corregir otra vez con lo mismo no procede: no hay nada que corregir.
        var igual = await InventarioE2E.MandarAsync(c.Http, c.Token, HttpMethod.Post, $"/api/receipts/sessions/{sesion}/count-correction",
            new { means = Medios(c, 10), reason = "Otra vez" });
        (await RecaudoYTesoreriaE2E.CodigoDeErrorAsync(igual)).Should().Be("Receipts.Count.NoChanges");

        // Y el día cierra con la caja corregida.
        var dia = await InventarioE2E.MandarAsync(c.Http, c.Token, HttpMethod.Post,
            $"/api/receipts/collection-points/{c.Punto}/days/{c.Hoy:yyyy-MM-dd}/close", new { });
        dia.StatusCode.Should().Be(HttpStatusCode.OK, await dia.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task El_cajero_pide_reabrir_su_caja_y_un_supervisor_la_aprueba()
    {
        var c = await PrepararAsync("ryt_reabre", "EFREAB", "CAJAREA");
        // El supervisor ve todas las cajas (sin oficinas asignadas, el alcance de Recaudo lo da Receipts.Scope.All, como al rol de supervisor).
        var (tokenSupervisor, _) = await ListaDeGoNoGoTests.UsuarioConPermisosAsync(fx, c.Http, c.Coop, "SUPREA",
            "Receipts.Session.Adjust", "Receipts.Session.View", "Receipts.Scope.All");
        var sesion = await AbrirAsync(c, 10);
        var cierre = await ContarAsync(c, sesion, 10, null);
        RecaudoYTesoreriaE2E.Enum<CashSessionState>(cierre.GetProperty("sessionStatus")).Should().Be(CashSessionState.Closed);

        // Pide reabrirla con un motivo; pedirla dos veces no procede.
        var pedida = await RecaudoYTesoreriaE2E.LeerAsync(await InventarioE2E.MandarAsync(c.Http, c.Token, HttpMethod.Post,
            $"/api/receipts/sessions/{sesion}/reopen-requests", new { reason = "Falta registrar un recibo del SOAT cobrado en efectivo" }));
        var solicitud = pedida.GetProperty("publicId").GetGuid();
        RecaudoYTesoreriaE2E.Enum<CashSessionReopenRequestState>(pedida.GetProperty("status")).Should().Be(CashSessionReopenRequestState.Pending);
        var otraVez = await InventarioE2E.MandarAsync(c.Http, c.Token, HttpMethod.Post, $"/api/receipts/sessions/{sesion}/reopen-requests",
            new { reason = "Otra vez" });
        (await RecaudoYTesoreriaE2E.CodigoDeErrorAsync(otraVez)).Should().Be("Receipts.Session.ReopeningAlreadyRequested");

        // Mientras está pendiente, el día no cierra.
        var dia = await InventarioE2E.MandarAsync(c.Http, c.Token, HttpMethod.Post,
            $"/api/receipts/collection-points/{c.Punto}/days/{c.Hoy:yyyy-MM-dd}/close", new { });
        (await RecaudoYTesoreriaE2E.CodigoDeErrorAsync(dia)).Should().Be("Receipts.Day.ReopeningsPending");

        // Quien la pidió no la decide.
        var propia = await InventarioE2E.MandarAsync(c.Http, c.Token, HttpMethod.Post, $"/api/receipts/sessions/reopen-requests/{solicitud}/decide",
            new { approve = true, reason = "Yo mismo" });
        (await RecaudoYTesoreriaE2E.CodigoDeErrorAsync(propia)).Should().Be("Receipts.Session.ReopeningNotYours");

        // El supervisor la ve y la aprueba: la caja vuelve a quedar abierta.
        var pendientes = await InventarioE2E.GetAsync(c.Http, tokenSupervisor, "/api/receipts/sessions/reopen-requests");
        var vista = pendientes.EnumerateArray().Single(s => s.GetProperty("publicId").GetGuid() == solicitud);
        vista.GetProperty("canDecide").GetBoolean().Should().BeTrue(vista.ToString());
        var aprobada = await RecaudoYTesoreriaE2E.LeerAsync(await InventarioE2E.MandarAsync(c.Http, tokenSupervisor, HttpMethod.Post,
            $"/api/receipts/sessions/reopen-requests/{solicitud}/decide", new { approve = true, reason = "Que registre el recibo" }));
        RecaudoYTesoreriaE2E.Enum<CashSessionReopenRequestState>(aprobada.GetProperty("status")).Should().Be(CashSessionReopenRequestState.Approved);
        var abierta = await InventarioE2E.GetAsync(c.Http, c.Token, $"/api/receipts/sessions/{sesion}");
        RecaudoYTesoreriaE2E.Enum<CashSessionState>(abierta.GetProperty("status")).Should().Be(CashSessionState.Open);

        // El arqueo de cierre quedó anulado; el cajero la cierra otra vez y el día cierra.
        var anulado = (await InventarioE2E.GetAsync(c.Http, c.Token, $"/api/receipts/sessions/{sesion}/counts")).EnumerateArray().Single();
        anulado.GetProperty("replacedAt").ValueKind.Should().NotBe(JsonValueKind.Null, anulado.ToString());
        var segundo = await ContarAsync(c, sesion, 10, null);
        RecaudoYTesoreriaE2E.Enum<CashSessionState>(segundo.GetProperty("sessionStatus")).Should().Be(CashSessionState.Closed);
        var cerrado = await InventarioE2E.MandarAsync(c.Http, c.Token, HttpMethod.Post,
            $"/api/receipts/collection-points/{c.Punto}/days/{c.Hoy:yyyy-MM-dd}/close", new { });
        cerrado.StatusCode.Should().Be(HttpStatusCode.OK, await cerrado.Content.ReadAsStringAsync());
    }

    private sealed record Caja(CarteraE2E.CooperativaAislada Coop, HttpClient Http, string Token, DateOnly Hoy, Guid Efectivo, Guid Punto, Guid CajaId,
        Guid Billete);

    /// <summary>Una cooperativa con su caja de efectivo, el administrador como cajero y <c>Caja.CorreccionDelCuadre = Ambas</c>.</summary>
    private async Task<Caja> PrepararAsync(string nombre, string medio, string codigoCaja)
    {
        var coop = await CarteraE2E.CooperativaAisladaAsync(fx, nombre, null);
        var http = fx.CreateClient();
        var t = coop.TokenAdmin;
        var hoy = CarteraE2E.Hoy(fx);
        var efectivo = await ConfiguracionDeRecaudoE2E.MedioAsync(http, t, medio, "Cash", hoy.AddDays(-1));
        var (punto, caja) = await ConfiguracionDeRecaudoE2E.PuntoConCajaAsync(http, t, coop.SucursalPrincipal, codigoCaja, efectivo);
        var b50 = await CajaE2E.BilleteAsync(http, t, 50_000m);
        var cajera = await CarteraE2E.UsuarioPorCorreoAsync(http, t, coop.CorreoAdmin!);
        await CarteraE2E.AsociarPersonaAsync(http, t, cajera, coop.CorreoAdmin!, await CarteraE2E.PersonaAsync(http, t, "Celia", "Cajera"));
        (await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/receipts/cash-boxes/{caja}/cashiers", new { userPublicId = cajera }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        await RecaudoYTesoreriaE2E.RegistrarYActivarAsync(http, coop);
        await RecaudoYTesoreriaE2E.ParametroAsync(fx, coop, "RCD", "Caja.CorreccionDelCuadre", "Ambas", hoy, "El cajero corrige o pide reabrir su caja");
        return new Caja(coop, http, t, hoy, efectivo, punto, caja, b50);
    }

    private static async Task<Guid> AbrirAsync(Caja c, int billetes)
    {
        var sesion = await RecaudoYTesoreriaE2E.LeerAsync(await InventarioE2E.MandarAsync(c.Http, c.Token, HttpMethod.Post, "/api/receipts/sessions",
            new { cashBoxPublicId = c.CajaId, openingBase = new[] { new { denominationPublicId = c.Billete, quantity = billetes } } }));
        return sesion.GetProperty("publicId").GetGuid();
    }

    private static async Task<JsonElement> ContarAsync(Caja c, Guid sesion, int billetes, string? motivo) =>
        await RecaudoYTesoreriaE2E.LeerAsync(await InventarioE2E.MandarAsync(c.Http, c.Token, HttpMethod.Post, $"/api/receipts/sessions/{sesion}/count",
            new { means = Medios(c, billetes, motivo) }));

    private static object[] Medios(Caja c, int billetes, string? motivo = null) =>
        [new { paymentMeansPublicId = c.Efectivo, denominations = new[] { new { denominationPublicId = c.Billete, quantity = billetes } }, reason = motivo }];
}
