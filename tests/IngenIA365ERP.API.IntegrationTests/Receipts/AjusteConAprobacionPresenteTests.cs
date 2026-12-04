using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.API.IntegrationTests.Lending;

namespace IngenIA365ERP.API.IntegrationTests.Receipts;

/// <summary>
/// 2026-12-04 (producción, 3/12): el ajuste de una caja cerrada pedía la aprobación de otra persona presente y respondía 500 a los 30 s sin dejar nada. La
/// solicitud se guardaba dentro de la transacción de la operación al avisar a los aprobadores y después se volvía a insertar por otra conexión, que esperaba
/// esa fila sin confirmar. Las pruebas no lo veían porque ninguna e2e llegaba al 428 de Recaudo. Aquí, con el aviso de «Aprobación pendiente» activo y un
/// aprobador real: el 428 llega en seguida, la solicitud queda guardada y la ve el aprobador, que la aprueba desde su sesión, y el ajuste repetido con la
/// misma clave y la solicitud se registra. (nuevo)
/// </summary>
[Collection(RecaudoYTesoreriaCollection.Nombre)]
public sealed class AjusteConAprobacionPresenteTests(CentralIdentityApiFixture fx)
{
    [Fact]
    public async Task El_ajuste_de_una_caja_cerrada_pide_la_aprobacion_sin_bloquearse_y_se_registra_al_aprobarla()
    {
        // Con el arqueo sencillo de fábrica (como en producción): el estricto de las demás e2e de la caja exige el soporte del ajuste.
        var coop = await CarteraE2E.CooperativaAisladaAsync(fx, "ryt_ajuste", null);
        using var http = fx.CreateClient();
        var t = coop.TokenAdmin;
        var hoy = CarteraE2E.Hoy(fx);
        var efectivo = await ConfiguracionDeRecaudoE2E.MedioAsync(http, t, "EFAJUS", "Cash", hoy.AddDays(-1));
        var transferencia = await ConfiguracionDeRecaudoE2E.MedioAsync(http, t, "TRAJUS", "Transfer", hoy.AddDays(-1));
        var (_, caja) = await ConfiguracionDeRecaudoE2E.PuntoConCajaAsync(http, t, coop.SucursalPrincipal, "CAJAAJU", efectivo, transferencia);
        var b50 = await CajaE2E.BilleteAsync(http, t, 50_000m);

        var cajera = await CarteraE2E.UsuarioPorCorreoAsync(http, t, coop.CorreoAdmin!);
        await CarteraE2E.AsociarPersonaAsync(http, t, cajera, coop.CorreoAdmin!, await CarteraE2E.PersonaAsync(http, t, "Carla", "Cajera"));
        (await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/receipts/cash-boxes/{caja}/cashiers", new { userPublicId = cajera }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        await RecaudoYTesoreriaE2E.RegistrarYActivarAsync(http, coop);
        var (tokenAprobador, _) = await ListaDeGoNoGoTests.UsuarioConPermisosAsync(fx, http, coop, "AJUSTA", "Receipts.Session.Adjust", "Inventory.Approvals.View");

        // Abrir con 500.000 y cerrar contando lo mismo: la caja queda cerrada.
        var sesion = await RecaudoYTesoreriaE2E.LeerAsync(await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, "/api/receipts/sessions",
            new { cashBoxPublicId = caja, openingBase = new[] { new { denominationPublicId = b50, quantity = 10 } } }));
        var sesionId = sesion.GetProperty("publicId").GetGuid();
        var conteo = await RecaudoYTesoreriaE2E.LeerAsync(await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/receipts/sessions/{sesionId}/count",
            new { means = new object[] { new { paymentMeansPublicId = efectivo, denominations = new[] { new { denominationPublicId = b50, quantity = 10 } } } } }));
        RecaudoYTesoreriaE2E.Enum<CashSessionState>(conteo.GetProperty("sessionStatus")).Should().Be(CashSessionState.Closed);

        // El ajuste pide la aprobación de otra persona: 428 en seguida, no un 500 a los 30 s.
        var clave = Guid.NewGuid();
        var ajuste = new { kind = "CountCorrection", paymentMeansPublicId = efectivo, amount = 20_000m, reason = "Recibo que no se registró en la caja" };
        var reloj = Stopwatch.StartNew();
        var pedido = await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/receipts/sessions/{sesionId}/adjustments", ajuste, clave);
        reloj.Stop();
        var sobre = await InventarioE2E.FallaAsync(pedido, "Approvals.PresenceRequired", (HttpStatusCode)428);
        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(15), "la solicitud no espera a la transacción de la operación");
        var solicitud = sobre.GetProperty("data").GetProperty("approvalRequestPublicId").GetGuid();
        var huella = sobre.GetProperty("data").GetProperty("contentSha256").GetString();

        // La solicitud quedó guardada aunque la operación se revirtió, y el aprobador la tiene pendiente.
        var pendientes = await InventarioE2E.GetAsync(http, tokenAprobador, "/api/inventory/approvals");
        pendientes.ToString().Should().Contain(solicitud.ToString(), "el aprobador ve la solicitud que quedó esperando");

        // Mientras nadie la aprueba, repetir con la solicitud vuelve a pedirla.
        var sinAprobar = await RepetirAsync(http, t, sesionId, ajuste, clave, solicitud);
        (await InventarioE2E.FallaAsync(sinAprobar, "Approvals.PresenceRequired", (HttpStatusCode)428))
            .GetProperty("data").GetProperty("approvalRequestPublicId").GetGuid().Should().Be(solicitud);

        // El aprobador la aprueba desde su sesión y el ajuste repetido con la misma clave y la solicitud se registra.
        var decision = await InventarioE2E.DecidirAsync(http, t, tokenAprobador, solicitud, aprobar: true, huella: huella);
        decision.StatusCode.Should().Be(HttpStatusCode.OK, await decision.Content.ReadAsStringAsync());
        var registrado = await RepetirAsync(http, t, sesionId, ajuste, clave, solicitud);
        var cuerpo = await RecaudoYTesoreriaE2E.LeerAsync(registrado);
        cuerpo.GetProperty("number").GetString().Should().NotBeNullOrWhiteSpace();
        cuerpo.GetProperty("amount").GetDecimal().Should().Be(20_000m);
    }

    /// <summary>La misma operación con su <c>Idempotency-Key</c> y la solicitud en <c>X-Approval-Request</c>, como la repite la pantalla.</summary>
    private static Task<HttpResponseMessage> RepetirAsync(HttpClient http, string token, Guid sesion, object ajuste, Guid clave, Guid solicitud)
    {
        var peticion = new HttpRequestMessage(HttpMethod.Post, $"/api/receipts/sessions/{sesion}/adjustments") { Content = JsonContent.Create(ajuste) };
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        peticion.Headers.Add(InventarioE2E.CabeceraDeClave, clave.ToString());
        peticion.Headers.Add("X-Approval-Request", solicitud.ToString());
        return http.SendAsync(peticion);
    }
}
