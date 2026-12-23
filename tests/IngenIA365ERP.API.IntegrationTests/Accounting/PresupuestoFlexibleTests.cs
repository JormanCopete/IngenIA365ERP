using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Identity;
using static IngenIA365ERP.API.IntegrationTests.Accounting.ContabilidadE2E;

namespace IngenIA365ERP.API.IntegrationTests.Accounting;

/// <summary>
/// Feature 042 de punta a punta contra la base real: guardar sólo cambios con revisión, proyectar y pasar al presupuesto, los ocho informes en pantalla y en
/// archivo, vistas y explicaciones, y el envío con responsables. En una cooperativa propia: cambia el presupuesto y los parámetros de toda la empresa.
/// </summary>
[Collection(ContabilidadCollection.Nombre)]
public class PresupuestoFlexibleTests(CentralIdentityApiFixture fx)
{
    private const int Anio = 2026;
    private const string Ruta = "/api/accounting/budgets";
    private static readonly string[] Informes = ["execution", "monthly", "deviations", "forecast", "previous-years", "by-dimension", "comparison", "approved"];

    [Fact]
    public async Task Se_arma_se_proyecta_se_informa_se_explica_y_se_envia()
    {
        var coop = await CooperativaAisladaAsync(fx, "presupuesto", Anio);
        using var http = fx.CreateClient();
        var admin = coop.TokenAdmin;
        await CrearAuxiliarAsync(http, admin, GastoAseo, "Aseo");
        await CrearAuxiliarAsync(http, admin, GastoCafeteria, "Cafetería");
        await CrearAuxiliarAsync(http, admin, HonorariosPorPagar, "Honorarios por pagar");
        var (aseo, cafeteria) = (await CuentaAsync(http, admin, GastoAseo), await CuentaAsync(http, admin, GastoCafeteria));

        async Task<JsonElement> Bien(HttpMethod metodo, string url, object? cuerpo = null)
        {
            var r = await EnviarAsync(http, admin, metodo, url, cuerpo);
            r.IsSuccessStatusCode.Should().BeTrue($"{metodo} {url}: «{await r.Content.ReadAsStringAsync()}»");
            return r.StatusCode == HttpStatusCode.NoContent ? default : await LeerAsync(r);
        }
        async Task<string> Falla(HttpMethod metodo, string url, object? cuerpo, HttpStatusCode estado = HttpStatusCode.UnprocessableEntity)
        {
            var r = await EnviarAsync(http, admin, metodo, url, cuerpo);
            r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
            return await CodigoDeErrorAsync(r);
        }
        static object Cambio(Guid cuenta, decimal mes) => new { accountPublicId = cuenta, branchPublicId = (Guid?)null, costCenterPublicId = (Guid?)null, amounts = Enumerable.Repeat(mes, 12).ToArray() };
        static string Revision(JsonElement p) => p.GetProperty("revision").GetString()!;

        // P1: sólo lo que cambió, con la revisión leída; con una vieja, 409 y no se pisa nada.
        var p1 = await Bien(HttpMethod.Post, Ruta, new { year = Anio, lines = new[] { Cambio(aseo, 100_000m) } });
        var p2 = await Bien(HttpMethod.Patch, $"{Ruta}/{Anio}/lines", new { revision = Revision(p1), changes = new[] { Cambio(cafeteria, 50_000m) }, reason = (string?)null });
        p2.GetProperty("lines").GetArrayLength().Should().Be(2);
        (await Falla(HttpMethod.Patch, $"{Ruta}/{Anio}/lines", new { revision = Revision(p1), changes = new[] { Cambio(aseo, 1m) }, reason = (string?)null }, HttpStatusCode.Conflict))
            .Should().StartWith("Concurrency.");
        await Bien(HttpMethod.Post, $"{Ruta}/{Anio}/approve?revision={Revision(p2)}");

        await ContabilizarAsync(http, admin, new DateOnly(Anio, 2, 10), "Aseo de febrero", [Linea(GastoAseo, coop.SucursalPrincipal, 240_000m, 0m), Linea(HonorariosPorPagar, coop.SucursalPrincipal, 0m, 240_000m)]);

        // P2: un escenario del año siguiente, con IPC sobre los gastos, calculado y pasado al presupuesto.
        await AbrirEjercicioAsync(http, admin, Anio + 1);
        var escenario = await Bien(HttpMethod.Post, $"{Ruta}/scenarios", new { year = Anio + 1, name = "Esperado" });
        static string RevisionDe(JsonElement e) => e.GetProperty("summary").GetProperty("revision").GetString()!;
        var id = escenario.GetProperty("summary").GetProperty("publicId").GetGuid();
        escenario = await Bien(HttpMethod.Put, $"{Ruta}/scenarios/{id}", new
        {
            revision = RevisionDe(escenario),
            input = new
            {
                name = "Esperado", notes = "Prueba", detail = "Company", historyFromYear = Anio, historyUntil = $"{Anio}-02-28", excludedMonths = Array.Empty<string>(), excludedVouchers = Array.Empty<string>(),
                roundTo = 1, assumptions = new[] { new { kind = "Ipc", value = 10m, isEstimated = true, source = "Prueba" } },
                rules = new[] { new { accountPrefix = "5", method = "Annualized", factor = "Ipc", extraPercent = 0m } },
            },
        });
        escenario = await Bien(HttpMethod.Post, $"{Ruta}/scenarios/{id}/calculate", new { revision = RevisionDe(escenario), discardManual = false });
        escenario.GetProperty("summary").GetProperty("lines").GetInt32().Should().BeGreaterThan(0);
        var siguiente = await GetAsync(http, admin, $"{Ruta}?year={Anio + 1}");
        var pasado = await Bien(HttpMethod.Post, $"{Ruta}/scenarios/{id}/convert", new { revision = RevisionDe(escenario), budgetRevision = Revision(siguiente), replaceAll = true, reason = (string?)null });
        pasado.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("accountCode").GetString()).Should().Contain(GastoAseo);

        // Con una sola versión no hay con qué comparar, y se dice.
        (await Falla(HttpMethod.Get, $"{Ruta}/reports/comparison?from={Anio}-01-01&to={Anio}-03-31", null)).Should().Be("Accounting.BudgetReport.NothingToCompare");
        var vigente = await GetAsync(http, admin, $"{Ruta}?year={Anio}");
        await Bien(HttpMethod.Patch, $"{Ruta}/{Anio}/lines", new { revision = Revision(vigente), changes = new[] { Cambio(cafeteria, 60_000m) }, reason = "Alza de precios" });

        // P3: los ocho, en pantalla y en Excel; y una vista guardada.
        (await GetAsync(http, admin, $"{Ruta}/reports")).EnumerateArray().Select(i => i.GetProperty("key").GetString()).Should().Equal(Informes);
        foreach (var informe in Informes)
        {
            var url = $"{Ruta}/reports/{informe}?from={Anio}-01-01&to={Anio}-03-31";
            (await Bien(HttpMethod.Get, url)).GetProperty("filas").GetArrayLength().Should().BeGreaterThan(0, informe);
            (await InformeAsync(http, admin, $"budget/{informe}?from={Anio}-01-01&to={Anio}-03-31")).Filas.Should().NotBeEmpty();
            var archivo = await EnviarAsync(http, admin, HttpMethod.Get, url + "&format=xlsx", null);
            archivo.StatusCode.Should().Be(HttpStatusCode.OK, informe);
            (await archivo.Content.ReadAsByteArrayAsync()).Take(2).Should().Equal((byte)'P', (byte)'K');
        }
        var ejecucion = new Tabla(await Bien(HttpMethod.Get, $"{Ruta}/reports/execution?from={Anio}-01-01&to={Anio}-03-31"));
        var fila = ejecucion.PorCodigo(GastoAseo)!.Value;
        (ejecucion.Numero(fila, "Presupuestado"), ejecucion.Numero(fila, "Ejecutado")).Should().Be((300_000m, 240_000m));
        Guid.Parse(ejecucion.Oculta(fila, "_cuenta")).Should().Be(aseo);
        await Bien(HttpMethod.Post, $"{Ruta}/views", new { reportKey = "deviations", name = "Comité", settings = "minPercent=5", share = true });
        (await GetAsync(http, admin, $"{Ruta}/views?report=deviations")).GetArrayLength().Should().Be(1);

        // P4: la explicación sale en Desviaciones.
        await Bien(HttpMethod.Post, $"{Ruta}/notes", new { year = Anio, month = 2, accountPublicId = aseo, text = "Se pagó por anticipado" });
        (await Bien(HttpMethod.Get, $"{Ruta}/reports/deviations?from={Anio}-02-01&to={Anio}-02-28")).GetRawText().Should().Contain("Se pagó por anticipado");

        // Con responsables: se envía, enviado no se edita, y devuelto trae el motivo.
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));
        using (var pedido = new HttpRequestMessage(HttpMethod.Post, $"{Ruta}/parameters/Presupuesto.UsaResponsables/versions") { Content = JsonContent.Create(new { value = "true", validFrom = hoy, reason = "Prueba" }) })
        {
            pedido.Headers.Authorization = new("Bearer", admin);
            pedido.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            var r = await http.SendAsync(pedido);
            r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        }
        (await GetAsync(http, admin, $"{Ruta}/settings")).GetProperty("usesOwners").GetBoolean().Should().BeTrue();
        (await Falla(HttpMethod.Post, $"{Ruta}/{Anio + 1}/approve?revision={Revision(pasado)}", null)).Should().Be("Accounting.Budget.NotSubmitted");
        var enviado = await Bien(HttpMethod.Post, $"{Ruta}/{Anio + 1}/submit", new { revision = Revision(pasado) });
        (await Falla(HttpMethod.Patch, $"{Ruta}/{Anio + 1}/lines", new { revision = Revision(enviado), changes = new[] { Cambio(aseo, 1m) }, reason = (string?)null })).Should().Be("Accounting.Budget.Submitted");
        (await Bien(HttpMethod.Post, $"{Ruta}/{Anio + 1}/return", new { reason = "Falta cafetería" })).GetProperty("returnReason").GetString().Should().Be("Falta cafetería");
        enviado = await Bien(HttpMethod.Post, $"{Ruta}/{Anio + 1}/submit", new { revision = Revision(await GetAsync(http, admin, $"{Ruta}?year={Anio + 1}")) });
        (await Bien(HttpMethod.Post, $"{Ruta}/{Anio + 1}/approve?revision={Revision(enviado)}")).GetProperty("status").GetString().Should().Be("Approved");
        (await EnviarAsync(http, admin, HttpMethod.Get, $"{Ruta}/owners", null)).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
