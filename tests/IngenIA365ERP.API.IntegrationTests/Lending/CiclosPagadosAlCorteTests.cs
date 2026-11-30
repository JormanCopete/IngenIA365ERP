using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.Domain.Enums.Lending;
using Microsoft.EntityFrameworkCore;
using static IngenIA365ERP.API.IntegrationTests.Lending.MigracionE2E;
using A = IngenIA365ERP.Application.Lending.Migration.CiclosPagadosAlCorte.PlantillaDeCiclosPagadosAlCorte.Columnas;
using P = IngenIA365ERP.Application.Lending.Imports.DefinicionesDeMigracion.Partes;

namespace IngenIA365ERP.API.IntegrationTests.Lending;

/// <summary>
/// 2026-11-29 (pedido del dueño): la plantilla <c>lending.prepaid-cycles-at-cutoff</c> sobre un crédito migrado con la opción «el período en curso al corte
/// se causa completo» y ya activado. Revisar no guarda y rechaza ciclos que no empiezan en el mes de la primera cuota sin vencer; aplicar deja la
/// operación <c>PrepaidCyclesAtCutoff</c>, una versión del plan con todas las cuotas un mes después y el ajuste del período completo reversado (la fila
/// negativa con su <c>InteresDelCorte</c>); el mismo crédito no se corre dos veces. Que no cause antes del nuevo inicio lo fijan las pruebas del motor
/// (<c>CiclosPagadosAlCorteEnLaReconstruccionTests</c>). (nuevo)
/// </summary>
[Collection(CarteraCollection.Nombre)]
public sealed class CiclosPagadosAlCorteTests(CentralIdentityApiFixture fx)
{
    private const string Ruta = "/api/lending/migration/prepaid-cycles-at-cutoff/import";

    [Fact]
    public async Task El_ciclo_pagado_antes_del_corte_corre_el_plan_y_reversa_el_interes_del_periodo_completo()
    {
        var hoy = CarteraE2E.Hoy(fx);
        var corte = hoy.AddDays(-1);
        var coop = await CarteraE2E.CooperativaAisladaAsync(fx, "ciclos_pagados", corte.Year);
        using var http = fx.CreateClient();
        var admin = coop.TokenAdmin;
        await CarteraE2E.PersonaDelAdministradorAsync(http, coop);
        await LineaAsync(fx, coop, corte);
        await CarteraE2E.RecaudoYTesoreriaRealesAsync(fx, http, coop, corte);
        await CarteraE2E.AdvertirSinReglaContableAsync(http, admin, corte);
        var usuarios = await UsuariosDeCartera.CrearAsync(fx, coop);
        var oficina = $"Agencia {usuarios.O1.Codigo}";

        // -------------------------------------------- un crédito migrado con el período completo y Cartera activada --
        var (deudor, _) = await PersonaAsync(http, admin, "Deudor", "Prepagado");
        var (otro, _) = await PersonaAsync(http, admin, "Otro", "Prepagado");
        const string numero = "CP-0001";
        var carga = await CrearCargaAsync(http, admin, corte, "Cartera con ciclos pagados (e2e)", periodoCompleto: true);
        await CargarAsync(http, admin, carga, P.Loans, [Credito(numero, deudor, oficina, corte.AddDays(-60), 1_200_000m, 12)]);
        await CargarAsync(http, admin, carga, P.Installments, Cuotas(numero, corte, 10, 100_000m));
        await CargarAsync(http, admin, carga, P.Balances, [Saldo(numero, "Principal", 1_000_000m)]);
        await CargarAsync(http, admin, carga, P.RiskData, [Riesgo(numero)]);
        var aplicar = await AplicarAsync(http, admin, carga, "Carga con ciclos pagados (e2e)");
        aplicar.StatusCode.Should().Be(HttpStatusCode.OK, await aplicar.Content.ReadAsStringAsync());
        await CarteraE2E.RequisitosDeActivacionAsync(fx, coop, corte);
        var punto = await CarteraE2E.ActaDeActivacionAsync(http, coop, carga, hoy);
        await AceptarDiferenciasAsync(http, admin, carga, punto);
        var activar = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, "/api/lending/activation", new
        {
            migrationLoadPublicId = carga, activationDate = hoy, sessionItemPublicId = punto, acknowledgeWarnings = true,
            reason = "Activación con ciclos pagados (e2e)", payrollWarningAcknowledged = true,
        });
        activar.StatusCode.Should().Be(HttpStatusCode.Created, await activar.Content.ReadAsStringAsync());

        var antes = await PlanAsync(numero, coop.TenantPublicId);
        var primera = antes.First(c => c.DueDate > corte);
        var ciclo = primera.DueDate.ToString("yyyyMM", CultureInfo.InvariantCulture);
        var siguiente = primera.DueDate.AddMonths(1).ToString("yyyyMM", CultureInfo.InvariantCulture);

        // ------------------------------------------- revisar: documento ajeno y ciclo que no es el de la primera cuota --
        var revision = await ImportarAsync(http, admin, [(otro, numero, ciclo)], "review");
        revision.StatusCode.Should().Be(HttpStatusCode.OK, await revision.Content.ReadAsStringAsync());
        Errores(await CarteraE2E.LeerAsync(revision)).Should().ContainSingle(e => e.GetProperty("code").GetString() == "Lending.PrepaidCycles.DebtorMismatch"
                                                                                  && e.GetProperty("column").GetString() == A.Documento);
        var corrido = await ImportarAsync(http, admin, [(deudor, numero, siguiente)], "review");
        Errores(await CarteraE2E.LeerAsync(corrido)).Should().ContainSingle(e => e.GetProperty("code").GetString() == "Lending.PrepaidCycles.CyclesInvalid");

        // ------------------------------------------------------------------------------------------------- aplicar --
        var bien = await ImportarAsync(http, admin, [(deudor, numero, ciclo)], "review");
        (await CarteraE2E.LeerAsync(bien)).GetProperty("valid").GetBoolean().Should().BeTrue(await bien.Content.ReadAsStringAsync());
        var aplicada = await ImportarAsync(http, admin, [(deudor, numero, ciclo)], "apply");
        aplicada.StatusCode.Should().Be(HttpStatusCode.OK, await aplicada.Content.ReadAsStringAsync());
        (await CarteraE2E.LeerAsync(aplicada)).GetProperty("applied").GetBoolean().Should().BeTrue();

        var despues = await PlanAsync(numero, coop.TenantPublicId);
        despues.Select(c => c.Number).Should().Equal(antes.Select(c => c.Number));
        despues.Select(c => c.Principal).Should().Equal(antes.Select(c => c.Principal), "cada cuota conserva su capital");
        despues.Select(c => c.DueDate).Should().Equal(antes.Select(c => c.DueDate.AddMonths(1)), "el plan se corre el ciclo pagado");

        var (operaciones, ajustes) = await EnLaBaseAsync(fx, coop.TenantPublicId, async db =>
        {
            var id = await db.Loans.Where(l => l.Number == numero).Select(l => l.Id).SingleAsync();
            var ops = await db.LoanOperations.Where(o => o.LoanId == id && o.Kind == LoanOperationKind.PrepaidCyclesAtCutoff).CountAsync();
            var filas = await db.LoanTransactions.Where(t => t.LoanId == id && t.Kind == LoanTransactionKind.CutoverInterestAdjustment).ToListAsync();
            return (ops, filas);
        });
        operaciones.Should().Be(1);
        ajustes.Should().Contain(t => t.Amount > 0m, "la activación sumó el interés del período completo");
        ajustes.Sum(t => t.Amount).Should().Be(0m, "y la plantilla lo reversa");
        ajustes.Should().OnlyContain(t => t.MessagePublicId != null, "cada uno con su InteresDelCorte");

        // ----------------------------------------------------------------------------------- no se corre dos veces --
        var repetida = await ImportarAsync(http, admin, [(deudor, numero, ciclo)], "review");
        Errores(await CarteraE2E.LeerAsync(repetida)).Should().Contain(e => e.GetProperty("code").GetString() == "Lending.PrepaidCycles.LoanNotEligible");
    }

    /// <summary>
    /// 2026-11-30 (producción): el ciclo diario corrió el día de la activación antes de cargar la plantilla y causó ese día con el plan anterior. La
    /// plantilla lo corrige: un ajuste de causación que deja en cero lo causado después del corte y el interés del período al corte reversado.
    /// </summary>
    [Fact]
    public async Task Si_el_ciclo_diario_ya_causo_con_el_plan_anterior_la_plantilla_lo_corrige_con_un_ajuste_de_causacion()
    {
        var hoy = CarteraE2E.Hoy(fx);
        var corte = hoy.AddDays(-1);
        var coop = await CarteraE2E.CooperativaAisladaAsync(fx, "ciclos_causados", corte.Year);
        using var http = fx.CreateClient();
        var admin = coop.TokenAdmin;
        await CarteraE2E.PersonaDelAdministradorAsync(http, coop);
        await LineaAsync(fx, coop, corte);
        await CarteraE2E.RecaudoYTesoreriaRealesAsync(fx, http, coop, corte);
        await CarteraE2E.AdvertirSinReglaContableAsync(http, admin, corte);
        var usuarios = await UsuariosDeCartera.CrearAsync(fx, coop);
        var oficina = $"Agencia {usuarios.O1.Codigo}";

        var (deudor, _) = await PersonaAsync(http, admin, "Deudor", "Causado");
        const string numero = "CP-0002";
        var carga = await CrearCargaAsync(http, admin, corte, "Cartera con ciclos pagados ya causada (e2e)", periodoCompleto: true);
        await CargarAsync(http, admin, carga, P.Loans, [Credito(numero, deudor, oficina, corte.AddDays(-60), 1_200_000m, 12)]);
        await CargarAsync(http, admin, carga, P.Installments, Cuotas(numero, corte, 10, 100_000m));
        await CargarAsync(http, admin, carga, P.Balances, [Saldo(numero, "Principal", 1_000_000m)]);
        await CargarAsync(http, admin, carga, P.RiskData, [Riesgo(numero)]);
        var aplicar = await AplicarAsync(http, admin, carga, "Carga con ciclos pagados ya causada (e2e)");
        aplicar.StatusCode.Should().Be(HttpStatusCode.OK, await aplicar.Content.ReadAsStringAsync());
        await CarteraE2E.RequisitosDeActivacionAsync(fx, coop, corte);
        var punto = await CarteraE2E.ActaDeActivacionAsync(http, coop, carga, hoy);
        await AceptarDiferenciasAsync(http, admin, carga, punto);
        var activar = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, "/api/lending/activation", new
        {
            migrationLoadPublicId = carga, activationDate = hoy, sessionItemPublicId = punto, acknowledgeWarnings = true,
            reason = "Activación con ciclos pagados ya causada (e2e)", payrollWarningAcknowledged = true,
        });
        activar.StatusCode.Should().Be(HttpStatusCode.Created, await activar.Content.ReadAsStringAsync());

        // El ciclo diario de hoy causa con el plan anterior antes de la plantilla.
        await CausacionE2E.CicloDeHoyAsync(fx, http, admin, coop.TenantPublicId);
        var causado = await InteresDespuesDelCorteAsync(numero, coop.TenantPublicId, corte);
        causado.Should().BeGreaterThan(0m, "el ciclo causó el interés del día con el plan anterior");

        var antes = await PlanAsync(numero, coop.TenantPublicId);
        var ciclo = antes.First(c => c.DueDate > corte).DueDate.ToString("yyyyMM", CultureInfo.InvariantCulture);
        var bien = await ImportarAsync(http, admin, [(deudor, numero, ciclo)], "review");
        (await CarteraE2E.LeerAsync(bien)).GetProperty("valid").GetBoolean().Should().BeTrue(await bien.Content.ReadAsStringAsync());
        var aplicada = await ImportarAsync(http, admin, [(deudor, numero, ciclo)], "apply");
        aplicada.StatusCode.Should().Be(HttpStatusCode.OK, await aplicada.Content.ReadAsStringAsync());
        (await CarteraE2E.LeerAsync(aplicada)).GetProperty("applied").GetBoolean().Should().BeTrue(await aplicada.Content.ReadAsStringAsync());

        (await PlanAsync(numero, coop.TenantPublicId)).Select(c => c.DueDate).Should().Equal(antes.Select(c => c.DueDate.AddMonths(1)));
        (await InteresDespuesDelCorteAsync(numero, coop.TenantPublicId, corte)).Should().Be(0m,
            "lo causado con el plan anterior y el interés del período al corte quedan reversados: el ciclo ya está pagado");
        var filas = await EnLaBaseAsync(fx, coop.TenantPublicId, async db =>
        {
            var id = await db.Loans.Where(l => l.Number == numero).Select(l => l.Id).SingleAsync();
            return await db.LoanTransactions.Where(t => t.LoanId == id && t.ValueDate > corte
                && (t.Kind == LoanTransactionKind.AccrualAdjustment || t.Kind == LoanTransactionKind.CutoverInterestAdjustment)).ToListAsync();
        });
        filas.Should().Contain(t => t.Kind == LoanTransactionKind.AccrualAdjustment && t.Amount < 0m, "lo causado de más se reversa con un ajuste");
        filas.Should().OnlyContain(t => t.MessagePublicId != null, "cada fila con su hecho contable");
    }

    private Task<decimal> InteresDespuesDelCorteAsync(string numero, Guid tenant, DateOnly corte) => EnLaBaseAsync(fx, tenant, async db =>
    {
        var id = await db.Loans.Where(l => l.Number == numero).Select(l => l.Id).SingleAsync();
        return await db.LoanTransactions.Where(t => t.LoanId == id && t.ValueDate > corte && t.Concept == LoanConcept.CurrentInterest
                && (t.Kind == LoanTransactionKind.Accrual || t.Kind == LoanTransactionKind.AccrualAdjustment
                    || t.Kind == LoanTransactionKind.CutoverInterestAdjustment))
            .SumAsync(t => t.Amount);
    });

    private sealed record CuotaDelPlan(int Number, DateOnly DueDate, decimal Principal);

    private Task<List<CuotaDelPlan>> PlanAsync(string numero, Guid tenant) => EnLaBaseAsync(fx, tenant, async db =>
    {
        var id = await db.Loans.Where(l => l.Number == numero).Select(l => l.Id).SingleAsync();
        var version = await db.RepaymentScheduleVersions.Where(v => v.LoanId == id).OrderByDescending(v => v.VersionNumber).Select(v => v.Id).FirstAsync();
        return await db.RepaymentInstallments.Where(i => i.ScheduleVersionId == version).OrderBy(i => i.InstallmentNumber)
            .Select(i => new CuotaDelPlan(i.InstallmentNumber, i.DueDate, i.Principal)).ToListAsync();
    });

    private static Task<HttpResponseMessage> ImportarAsync(HttpClient http, string token, IEnumerable<(string Documento, string Credito, string Ciclo)> filas,
        string modo)
    {
        var texto = new StringBuilder();
        texto.AppendLine(string.Join(';', A.Documento, A.NumeroDeCredito, A.Ciclo, A.Valor, A.Observaciones));
        foreach (var f in filas) texto.AppendLine(string.Join(';', f.Documento, f.Credito, f.Ciclo, "250000", "Pagado en el sistema anterior (e2e)"));
        var formulario = new MultipartFormDataContent();
        var bytes = new ByteArrayContent(Encoding.UTF8.GetBytes(texto.ToString()));
        bytes.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        formulario.Add(bytes, "file", "ciclos-pagados.csv");
        formulario.Add(new StringContent("Ciclos pagados por adelantado en el sistema anterior (e2e)"), "reason");
        var peticion = new HttpRequestMessage(HttpMethod.Post, $"{Ruta}?mode={modo}") { Content = formulario };
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http.SendAsync(InventarioE2E.ConClave(peticion));
    }

    private static async Task AceptarDiferenciasAsync(HttpClient http, string token, Guid carga, Guid punto)
    {
        var diferencias = (await CarteraE2E.GetAsync(http, token, $"{Cargas}/{carga}/balance-check")).GetProperty("differences").EnumerateArray()
            .Where(d => d.GetProperty("acceptedAt").ValueKind == JsonValueKind.Null).Select(d => d.GetProperty("publicId").GetGuid()).ToList();
        if (diferencias.Count == 0) return;
        var aceptar = await CarteraE2E.ConClaveAsync(http, token, HttpMethod.Post, $"{Cargas}/{carga}/differences/accept",
            new { differencePublicIds = diferencias, sessionItemPublicId = punto, reason = "Cuadre aceptado por el consejo (e2e)" });
        aceptar.StatusCode.Should().Be(HttpStatusCode.OK, await aceptar.Content.ReadAsStringAsync());
    }
}
