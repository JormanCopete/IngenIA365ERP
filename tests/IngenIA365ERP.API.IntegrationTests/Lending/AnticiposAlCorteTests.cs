using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.Domain.Enums.Lending;
using Microsoft.EntityFrameworkCore;
using static IngenIA365ERP.API.IntegrationTests.Lending.MigracionE2E;
using A = IngenIA365ERP.Application.Lending.Migration.AnticiposAlCorte.PlantillaDeAnticiposAlCorte.Columnas;
using P = IngenIA365ERP.Application.Lending.Imports.DefinicionesDeMigracion.Partes;

namespace IngenIA365ERP.API.IntegrationTests.Lending;

/// <summary>
/// 2026-11-29 (pedido del dueño): la plantilla <c>lending.advances-at-cutoff</c> sobre un crédito migrado y ya activado. Revisar no guarda y marca el
/// documento que no es del deudor; aplicar deja una operación <c>AdvanceAtCutoff</c> con <c>+Advance</c> por cuota (filas <c>OpeningBalance</c>, sin
/// mensaje contable); la misma cuota no se carga dos veces. Que el anticipo cubra la cuota al vencer lo fijan las pruebas del motor
/// (<c>AnticipoAlCorteEnLaReconstruccionTests</c>). (nuevo)
/// </summary>
[Collection(CarteraCollection.Nombre)]
public sealed class AnticiposAlCorteTests(CentralIdentityApiFixture fx)
{
    private const string Ruta = "/api/lending/migration/advances-at-cutoff/import";

    [Fact]
    public async Task El_anticipo_de_las_cuotas_pagadas_antes_del_corte_queda_en_el_credito_migrado()
    {
        var hoy = CarteraE2E.Hoy(fx);
        var corte = hoy.AddDays(-1);
        var coop = await CarteraE2E.CooperativaAisladaAsync(fx, "anticipos_corte", corte.Year);
        using var http = fx.CreateClient();
        var admin = coop.TokenAdmin;
        await CarteraE2E.PersonaDelAdministradorAsync(http, coop);
        await LineaAsync(fx, coop, corte);
        await CarteraE2E.RecaudoYTesoreriaRealesAsync(fx, http, coop, corte);
        await CarteraE2E.AdvertirSinReglaContableAsync(http, admin, corte);
        var usuarios = await UsuariosDeCartera.CrearAsync(fx, coop);
        var oficina = $"Agencia {usuarios.O1.Codigo}";

        // ------------------------------------------------------------------ un crédito migrado y Cartera activada --
        var (deudor, _) = await PersonaAsync(http, admin, "Deudor", "Anticipado");
        var (otro, _) = await PersonaAsync(http, admin, "Otro", "Anticipado");
        const string numero = "AN-0001";
        var carga = await CrearCargaAsync(http, admin, corte, "Cartera con cuotas anticipadas (e2e)", periodoCompleto: false);
        await CargarAsync(http, admin, carga, P.Loans, [Credito(numero, deudor, oficina, corte.AddDays(-60), 1_200_000m, 12)]);
        await CargarAsync(http, admin, carga, P.Installments, Cuotas(numero, corte, 10, 100_000m));
        await CargarAsync(http, admin, carga, P.Balances, [Saldo(numero, "Principal", 1_000_000m)]);
        await CargarAsync(http, admin, carga, P.RiskData, [Riesgo(numero)]);
        var aplicar = await AplicarAsync(http, admin, carga, "Carga con anticipos (e2e)");
        aplicar.StatusCode.Should().Be(HttpStatusCode.OK, await aplicar.Content.ReadAsStringAsync());
        await CarteraE2E.RequisitosDeActivacionAsync(fx, coop, corte);
        var punto = await CarteraE2E.ActaDeActivacionAsync(http, coop, carga, hoy);
        await AceptarDiferenciasAsync(http, admin, carga, punto);
        var activar = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, "/api/lending/activation", new
        {
            migrationLoadPublicId = carga, activationDate = hoy, sessionItemPublicId = punto, acknowledgeWarnings = true,
            reason = "Activación con anticipos (e2e)", payrollWarningAcknowledged = true,
        });
        activar.StatusCode.Should().Be(HttpStatusCode.Created, await activar.Content.ReadAsStringAsync());

        // Las cuotas del plan migrado vencen a los 15 días del corte y cada mes después.
        var primera = corte.AddDays(15);
        var ciclo = primera.ToString("yyyyMM", CultureInfo.InvariantCulture);

        // -------------------------------------------------------- revisar: el documento que no es del deudor, sin guardar --
        var revision = await ImportarAsync(http, admin, [(otro, numero, ciclo, null, 150_000m)], "review");
        revision.StatusCode.Should().Be(HttpStatusCode.OK, await revision.Content.ReadAsStringAsync());
        var revisado = await CarteraE2E.LeerAsync(revision);
        revisado.GetProperty("valid").GetBoolean().Should().BeFalse();
        Errores(revisado).Should().ContainSingle(e => e.GetProperty("code").GetString() == "Lending.AdvanceAtCutoff.DebtorMismatch"
                                                       && e.GetProperty("column").GetString() == A.Documento);

        // ---------------------------------------------------------------- aplicar: la cuota del ciclo y la segunda --
        var filas = new (string, string, string?, int?, decimal)[] { (deudor, numero, ciclo, null, 150_000m), (deudor, numero, null, 2, 100_000m) };
        var bien = await ImportarAsync(http, admin, filas, "review");
        bien.StatusCode.Should().Be(HttpStatusCode.OK, await bien.Content.ReadAsStringAsync());
        (await CarteraE2E.LeerAsync(bien)).GetProperty("valid").GetBoolean().Should().BeTrue(await bien.Content.ReadAsStringAsync());
        var aplicada = await ImportarAsync(http, admin, filas, "apply");
        aplicada.StatusCode.Should().Be(HttpStatusCode.OK, await aplicada.Content.ReadAsStringAsync());
        (await CarteraE2E.LeerAsync(aplicada)).GetProperty("applied").GetBoolean().Should().BeTrue();

        var (operaciones, anticipos) = await EnLaBaseAsync(fx, coop.TenantPublicId, async db =>
        {
            var id = await db.Loans.Where(l => l.Number == numero).Select(l => l.Id).SingleAsync();
            var ops = await db.LoanOperations.Where(o => o.LoanId == id && o.Kind == LoanOperationKind.AdvanceAtCutoff).ToListAsync();
            var filasDelLibro = await db.LoanTransactions.Where(t => t.LoanId == id && t.Concept == LoanConcept.Advance).ToListAsync();
            return (ops, filasDelLibro);
        });
        operaciones.Should().ContainSingle().Which.Amount.Should().Be(250_000m);
        anticipos.Should().HaveCount(2);
        anticipos.Should().OnlyContain(t => t.Kind == LoanTransactionKind.OpeningBalance && t.MessagePublicId == null,
            "el anticipo ya está en la apertura contable: no emite hechos");
        anticipos.Single(t => t.InstallmentNumber == 1).Amount.Should().Be(150_000m);
        anticipos.Single(t => t.InstallmentNumber == 2).Amount.Should().Be(100_000m);

        // ------------------------------------------- el informe «Cuotas anticipadas»: las dos cuotas, por aplicar, con su anticipo --
        var informe = new ContabilidadE2E.Tabla(await CarteraE2E.GetAsync(http, admin,
            $"/api/reports/lending/advance-installments?status=Pending&from={hoy:yyyy-MM-dd}&to={hoy:yyyy-MM-dd}"));
        var delCredito = informe.Filas.Where(f => ContabilidadE2E.Tabla.Texto(f, informe.Indice("Crédito")) == numero).ToList();
        delCredito.Should().HaveCount(2);
        delCredito.Select(f => (ContabilidadE2E.Tabla.Numero(f, informe.Indice("Cuota")), ContabilidadE2E.Tabla.Numero(f, informe.Indice("Anticipo"))))
            .Should().BeEquivalentTo([(1m, 150_000m), (2m, 100_000m)]);
        delCredito.Should().OnlyContain(f => ContabilidadE2E.Tabla.Texto(f, informe.Indice("Documento")) == deudor);

        // --------------------------------------------------------------------------- la misma cuota no se carga dos veces --
        var repetida = await ImportarAsync(http, admin, [(deudor, numero, ciclo, null, 150_000m)], "review");
        var repetidaLeida = await CarteraE2E.LeerAsync(repetida);
        repetidaLeida.GetProperty("valid").GetBoolean().Should().BeFalse();
        Errores(repetidaLeida).Should().Contain(e => e.GetProperty("code").GetString() == "Lending.AdvanceAtCutoff.AlreadyLoaded");
    }

    private static Task<HttpResponseMessage> ImportarAsync(HttpClient http, string token,
        IEnumerable<(string Documento, string Credito, string? Ciclo, int? Cuota, decimal Valor)> filas, string modo)
    {
        var texto = new StringBuilder();
        texto.AppendLine(string.Join(';', A.Documento, A.NumeroDeCredito, A.Ciclo, A.Cuota, A.Valor, A.Observaciones));
        foreach (var f in filas)
            texto.AppendLine(string.Join(';', f.Documento, f.Credito, f.Ciclo ?? string.Empty,
                f.Cuota?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, Monto(f.Valor), "Pagada en el sistema anterior (e2e)"));
        var formulario = new MultipartFormDataContent();
        var bytes = new ByteArrayContent(Encoding.UTF8.GetBytes(texto.ToString()));
        bytes.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        formulario.Add(bytes, "file", "anticipos-al-corte.csv");
        formulario.Add(new StringContent("Cuotas pagadas por adelantado en el sistema anterior (e2e)"), "reason");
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
