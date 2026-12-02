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
using A = IngenIA365ERP.Application.Lending.Migration.CorreccionDeLaCarga.PlantillaDeCorreccionDeLaCarga.Columnas;
using P = IngenIA365ERP.Application.Lending.Imports.DefinicionesDeMigracion.Partes;
using C = IngenIA365ERP.Application.Lending.Imports.DefinicionesDeMigracion.Columnas;

namespace IngenIA365ERP.API.IntegrationTests.Lending;

/// <summary>
/// 2026-12-02 (pedido del dueño, COOFLOPAL): la plantilla <c>lending.migrated-load-corrections</c> sobre un crédito migrado con tasa, interés corriente
/// cargado y el período al corte causado completo, ya activado y con el ciclo diario corrido. Aplicar deja la operación <c>MigratedLoadCorrection</c>, el
/// plan con la primera cuota pendiente en la fecha nueva, las condiciones con la tasa en cero desde el corte y nada de interés corriente: ni el cargado, ni
/// el del período al corte, ni lo causado después. La fecha del crédito es la de su desembolso en el plano. El mismo crédito no se corrige dos veces. (nuevo)
/// </summary>
[Collection(CarteraCollection.Nombre)]
public sealed class CorreccionDeLaCargaTests(CentralIdentityApiFixture fx)
{
    private const string Ruta = "/api/lending/migration/load-corrections/import";

    [Fact]
    public async Task La_correccion_corre_el_primer_vencimiento_deja_la_tasa_en_cero_y_quita_todo_el_interes_corriente()
    {
        var hoy = CarteraE2E.Hoy(fx);
        var corte = hoy.AddDays(-1);
        var coop = await CarteraE2E.CooperativaAisladaAsync(fx, "correccion_carga", corte.Year);
        using var http = fx.CreateClient();
        var admin = coop.TokenAdmin;
        await CarteraE2E.PersonaDelAdministradorAsync(http, coop);
        await LineaAsync(fx, coop, corte);
        await CarteraE2E.RecaudoYTesoreriaRealesAsync(fx, http, coop, corte);
        await CarteraE2E.AdvertirSinReglaContableAsync(http, admin, corte);
        var usuarios = await UsuariosDeCartera.CrearAsync(fx, coop);
        var oficina = $"Agencia {usuarios.O1.Codigo}";

        var (deudor, _) = await PersonaAsync(http, admin, "Deudor", "Corregido");
        var (otro, _) = await PersonaAsync(http, admin, "Otro", "Corregido");
        const string numero = "CG-0001";
        var desembolso = corte.AddDays(-60);
        var carga = await CrearCargaAsync(http, admin, corte, "Cartera con la carga por corregir (e2e)", periodoCompleto: true);
        await CargarAsync(http, admin, carga, P.Loans, [Credito(numero, deudor, oficina, desembolso, 1_200_000m, 12)]);
        // La primera cuota trae el interés corriente que se cargó (la carga cuadra cuotas contra saldos).
        var cuotas = Cuotas(numero, corte, 10, 100_000m).ToList();
        cuotas[0][C.InteresCorriente] = Monto(4_500m);
        await CargarAsync(http, admin, carga, P.Installments, cuotas);
        await CargarAsync(http, admin, carga, P.Balances, [Saldo(numero, "Principal", 1_000_000m), Saldo(numero, "CurrentInterest", 4_500m)]);
        await CargarAsync(http, admin, carga, P.RiskData, [Riesgo(numero)]);
        var aplicar = await AplicarAsync(http, admin, carga, "Carga por corregir (e2e)");
        aplicar.StatusCode.Should().Be(HttpStatusCode.OK, await aplicar.Content.ReadAsStringAsync());
        await CarteraE2E.RequisitosDeActivacionAsync(fx, coop, corte);
        var punto = await CarteraE2E.ActaDeActivacionAsync(http, coop, carga, hoy);
        await AceptarDiferenciasAsync(http, admin, carga, punto);
        var activar = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, "/api/lending/activation", new
        {
            migrationLoadPublicId = carga, activationDate = hoy, sessionItemPublicId = punto, acknowledgeWarnings = true,
            reason = "Activación con la carga por corregir (e2e)", payrollWarningAcknowledged = true,
        });
        activar.StatusCode.Should().Be(HttpStatusCode.Created, await activar.Content.ReadAsStringAsync());
        await CausacionE2E.CicloDeHoyAsync(fx, http, admin, coop.TenantPublicId);
        (await InteresCorrienteAsync(numero, coop.TenantPublicId, corte)).Should().BeGreaterThan(0m, "el ciclo causó con la tasa cargada");

        var antes = await PlanAsync(numero, coop.TenantPublicId);
        var primera = antes.First(c => c.DueDate > corte);
        var nueva = primera.DueDate.AddMonths(2);

        // ------------------------------------------------------- revisar: documento ajeno, fila sin nada, fecha en el corte --
        var revision = await ImportarAsync(http, admin, [(otro, numero, nueva, true, true)], "review");
        revision.StatusCode.Should().Be(HttpStatusCode.OK, await revision.Content.ReadAsStringAsync());
        Errores(await CarteraE2E.LeerAsync(revision)).Should().ContainSingle(e => e.GetProperty("code").GetString() == "Lending.MigratedCorrection.DebtorMismatch");
        Errores(await CarteraE2E.LeerAsync(await ImportarAsync(http, admin, [(deudor, numero, null, false, false)], "review")))
            .Should().ContainSingle(e => e.GetProperty("code").GetString() == "Lending.MigratedCorrection.NothingToCorrect");
        Errores(await CarteraE2E.LeerAsync(await ImportarAsync(http, admin, [(deudor, numero, corte, false, false)], "review")))
            .Should().ContainSingle(e => e.GetProperty("code").GetString() == "Lending.MigratedCorrection.FirstDueDateInvalid");

        // ------------------------------------------------------------------------------------------------- aplicar --
        var bien = await ImportarAsync(http, admin, [(deudor, numero, nueva, true, true)], "review");
        (await CarteraE2E.LeerAsync(bien)).GetProperty("valid").GetBoolean().Should().BeTrue(await bien.Content.ReadAsStringAsync());
        var aplicada = await ImportarAsync(http, admin, [(deudor, numero, nueva, true, true)], "apply");
        aplicada.StatusCode.Should().Be(HttpStatusCode.OK, await aplicada.Content.ReadAsStringAsync());
        (await CarteraE2E.LeerAsync(aplicada)).GetProperty("applied").GetBoolean().Should().BeTrue(await aplicada.Content.ReadAsStringAsync());

        var despues = await PlanAsync(numero, coop.TenantPublicId);
        despues.Select(c => c.Principal).Should().Equal(antes.Select(c => c.Principal), "cada cuota conserva su capital");
        despues.First(c => c.Number == primera.Number).DueDate.Should().Be(nueva);
        despues.Should().OnlyContain(c => c.Interest == 0m, "con la tasa en cero el plan no lleva interés");
        (await InteresCorrienteAsync(numero, coop.TenantPublicId, corte)).Should().Be(0m,
            "lo causado después del corte y el interés del período al corte quedan reversados");

        var (operaciones, cargado, tasa, apertura, filas) = await EnLaBaseAsync(fx, coop.TenantPublicId, async db =>
        {
            var credito = await db.Loans.Where(l => l.Number == numero).SingleAsync();
            var ops = await db.LoanOperations.Where(o => o.LoanId == credito.Id && o.Kind == LoanOperationKind.MigratedLoadCorrection).CountAsync();
            var interesCargado = await db.LoanTransactions.Where(t => t.LoanId == credito.Id && t.Kind == LoanTransactionKind.OpeningBalance
                && t.Concept == LoanConcept.CurrentInterest).SumAsync(t => t.Amount);
            var condiciones = await db.LoanTermsVersions.Where(t => t.LoanId == credito.Id).OrderByDescending(t => t.VersionNumber).FirstAsync();
            var hechos = await db.LoanTransactions.Where(t => t.LoanId == credito.Id && t.ValueDate > corte
                && (t.Kind == LoanTransactionKind.AccrualAdjustment || t.Kind == LoanTransactionKind.CutoverInterestAdjustment)).ToListAsync();
            return (ops, interesCargado, (condiciones.Cause, condiciones.AnnualRate), credito.OpenedOn, hechos);
        });
        operaciones.Should().Be(1);
        cargado.Should().Be(0m, "el interés corriente cargado sale del saldo inicial");
        tasa.Cause.Should().Be(TermsVersionCause.CutoverCorrection);
        tasa.AnnualRate.Should().Be(0m);
        apertura.Should().Be(desembolso, "la fecha del crédito es la de su desembolso en el plano, no el corte");
        filas.Should().OnlyContain(t => t.MessagePublicId != null, "cada reverso de interés con su hecho contable");

        // --------------------------------- corregir otra vez no cambia nada (2026-12-02: se admite para completar una corrección) --
        var repetida = await ImportarAsync(http, admin, [(deudor, numero, nueva, true, true)], "apply");
        repetida.StatusCode.Should().Be(HttpStatusCode.OK, await repetida.Content.ReadAsStringAsync());
        (await InteresCorrienteAsync(numero, coop.TenantPublicId, corte)).Should().Be(0m);
        (await PlanAsync(numero, coop.TenantPublicId)).First(c => c.Number == primera.Number).DueDate.Should().Be(nueva);
        (await EnLaBaseAsync(fx, coop.TenantPublicId, db => db.LoanTermsVersions.CountAsync(t => t.Loan!.Number == numero && t.Cause == TermsVersionCause.CutoverCorrection)))
            .Should().Be(1, "la tasa ya estaba en cero: no hay otra versión de condiciones");
    }

    /// <summary>
    /// 2026-12-02 (producción, POLCEEXC con pagos): el deudor canceló pagando también el interés corriente que no se debía cobrar. La corrección con
    /// «sin interés corriente» redistribuye ese pago (<c>PagoRedistribuidoPorValorNacional</c>): el interés que pagó queda como saldo a favor y el
    /// crédito sigue cancelado.
    /// </summary>
    [Fact]
    public async Task Con_un_pago_que_cubrio_el_interes_la_correccion_lo_redistribuye_con_su_hecho()
    {
        var hoy = CarteraE2E.Hoy(fx);
        var corte = hoy.AddDays(-1);
        var coop = await CarteraE2E.CooperativaAisladaAsync(fx, "correccion_con_pago", corte.Year);
        using var http = fx.CreateClient();
        var admin = coop.TokenAdmin;
        await CarteraE2E.PersonaDelAdministradorAsync(http, coop);
        await LineaAsync(fx, coop, corte);
        await CarteraE2E.RecaudoYTesoreriaRealesAsync(fx, http, coop, corte);
        await CarteraE2E.AdvertirSinReglaContableAsync(http, admin, corte);
        var usuarios = await UsuariosDeCartera.CrearAsync(fx, coop);
        var oficina = $"Agencia {usuarios.O1.Codigo}";

        var (deudor, persona) = await PersonaAsync(http, admin, "Deudor", "ConPago");
        const string numero = "CG-0002";
        // Con el período completo al corte (como en producción): el pago del mismo día cubrió el interés del corte y el causado; la reversa del interés del
        // corte se netea con él desde su origen, así el pago se redistribuye entero.
        var carga = await CrearCargaAsync(http, admin, corte, "Cartera con pago por corregir (e2e)", periodoCompleto: true);
        await CargarAsync(http, admin, carga, P.Loans, [Credito(numero, deudor, oficina, corte.AddDays(-60), 1_200_000m, 12)]);
        await CargarAsync(http, admin, carga, P.Installments, Cuotas(numero, corte, 10, 100_000m));
        await CargarAsync(http, admin, carga, P.Balances, [Saldo(numero, "Principal", 1_000_000m)]);
        await CargarAsync(http, admin, carga, P.RiskData, [Riesgo(numero)]);
        (await AplicarAsync(http, admin, carga, "Carga con pago (e2e)")).StatusCode.Should().Be(HttpStatusCode.OK);
        await CarteraE2E.RequisitosDeActivacionAsync(fx, coop, corte);
        var punto = await CarteraE2E.ActaDeActivacionAsync(http, coop, carga, hoy);
        await AceptarDiferenciasAsync(http, admin, carga, punto);
        var activar = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, "/api/lending/activation", new
        {
            migrationLoadPublicId = carga, activationDate = hoy, sessionItemPublicId = punto, acknowledgeWarnings = true,
            reason = "Activación con pago por corregir (e2e)", payrollWarningAcknowledged = true,
        });
        activar.StatusCode.Should().Be(HttpStatusCode.Created, await activar.Content.ReadAsStringAsync());
        await CausacionE2E.CicloDeHoyAsync(fx, http, admin, coop.TenantPublicId);
        var interes = await InteresCorrienteAsync(numero, coop.TenantPublicId, corte);
        interes.Should().BeGreaterThan(0m);

        // El deudor cancela: paga el capital y el interés corriente causado.
        var credito = await EnLaBaseAsync(fx, coop.TenantPublicId, db => db.Loans.Where(l => l.Number == numero).Select(l => l.PublicId).SingleAsync());
        var simulado = await PagosE2E.SimularAsync(http, usuarios, credito, "FullPayoff", 5_000_000m, hoy);
        var total = simulado.GetProperty("value").GetProperty("appliedAmount").GetDecimal();
        total.Should().BeGreaterThan(1_000_000m, "la cancelación cobra interés corriente: " + simulado);
        await PagosE2E.AplicadoAsync(http, usuarios, PagosE2E.Pago(credito, persona, "FullPayoff", total, hoy));
        (await EnLaBaseAsync(fx, coop.TenantPublicId, db => db.Loans.Where(l => l.Number == numero).Select(l => l.Status).SingleAsync()))
            .Should().Be(LoanStatus.PaidOff);

        // La corrección: sin interés corriente; el pago se redistribuye y el interés pagado queda a favor del deudor.
        var bien = await ImportarAsync(http, admin, [(deudor, numero, null, true, false)], "review");
        (await CarteraE2E.LeerAsync(bien)).GetProperty("valid").GetBoolean().Should().BeTrue(await bien.Content.ReadAsStringAsync());
        var aplicada = await ImportarAsync(http, admin, [(deudor, numero, null, true, false)], "apply");
        aplicada.StatusCode.Should().Be(HttpStatusCode.OK, await aplicada.Content.ReadAsStringAsync());
        (await CarteraE2E.LeerAsync(aplicada)).GetProperty("applied").GetBoolean().Should().BeTrue(await aplicada.Content.ReadAsStringAsync());

        var (estado, aFavor, reparto, interesNeto) = await EnLaBaseAsync(fx, coop.TenantPublicId, async db =>
        {
            var l = await db.Loans.Where(x => x.Number == numero).SingleAsync();
            var filas = await db.LoanTransactions.Where(t => t.LoanId == l.Id).ToListAsync();
            return (l.Status, filas.Where(t => t.Concept == LoanConcept.CreditBalance).Sum(t => t.Amount),
                filas.Where(t => t.Kind == LoanTransactionKind.PaymentReallocation).ToList(),
                filas.Where(t => t.Concept == LoanConcept.CurrentInterest).Sum(t => t.Amount));
        });
        estado.Should().Be(LoanStatus.PaidOff);
        reparto.Should().NotBeEmpty().And.OnlyContain(t => t.MessagePublicId != null, "el pago redistribuido lleva su hecho contable");
        aFavor.Should().Be(total - 1_000_000m, "todo el interés corriente que pagó queda a su favor");
        interesNeto.Should().Be(0m, "el interés corriente queda en cero: ni causado ni cobrado");
    }

    private Task<decimal> InteresCorrienteAsync(string numero, Guid tenant, DateOnly corte) => EnLaBaseAsync(fx, tenant, async db =>
    {
        var id = await db.Loans.Where(l => l.Number == numero).Select(l => l.Id).SingleAsync();
        return await db.LoanTransactions.Where(t => t.LoanId == id && t.ValueDate > corte && t.Concept == LoanConcept.CurrentInterest
                && (t.Kind == LoanTransactionKind.Accrual || t.Kind == LoanTransactionKind.AccrualAdjustment
                    || t.Kind == LoanTransactionKind.CutoverInterestAdjustment))
            .SumAsync(t => t.Amount);
    });

    private sealed record CuotaDelPlan(int Number, DateOnly DueDate, decimal Principal, decimal Interest);

    private Task<List<CuotaDelPlan>> PlanAsync(string numero, Guid tenant) => EnLaBaseAsync(fx, tenant, async db =>
    {
        var id = await db.Loans.Where(l => l.Number == numero).Select(l => l.Id).SingleAsync();
        var version = await db.RepaymentScheduleVersions.Where(v => v.LoanId == id).OrderByDescending(v => v.VersionNumber).Select(v => v.Id).FirstAsync();
        return await db.RepaymentInstallments.Where(i => i.ScheduleVersionId == version).OrderBy(i => i.InstallmentNumber)
            .Select(i => new CuotaDelPlan(i.InstallmentNumber, i.DueDate, i.Principal, i.Interest)).ToListAsync();
    });

    private static Task<HttpResponseMessage> ImportarAsync(HttpClient http, string token,
        IEnumerable<(string Documento, string Credito, DateOnly? Vence, bool SinInteres, bool Quitar)> filas, string modo)
    {
        var texto = new StringBuilder();
        texto.AppendLine(string.Join(';', A.Documento, A.NumeroDeCredito, A.PrimerVencimiento, A.SinInteresCorriente, A.QuitarInteresCargado, A.Observaciones));
        foreach (var f in filas)
            texto.AppendLine(string.Join(';', f.Documento, f.Credito, f.Vence?.ToString("yyyy-MM-dd") ?? string.Empty, f.SinInteres ? "sí" : "no",
                f.Quitar ? "sí" : "no", "Plano del sistema anterior (e2e)"));
        var formulario = new MultipartFormDataContent();
        var bytes = new ByteArrayContent(Encoding.UTF8.GetBytes(texto.ToString()));
        bytes.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        formulario.Add(bytes, "file", "correccion-de-la-carga.csv");
        formulario.Add(new StringContent("Corrección de la carga según el plano (e2e)"), "reason");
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
