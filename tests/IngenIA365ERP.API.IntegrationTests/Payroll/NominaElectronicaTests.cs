using System.Net;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Identity;

namespace IngenIA365ERP.API.IntegrationTests.Payroll;

/// <summary>
/// Feature 010, US6 por HTTP contra la base real: habilitación apagada → nómina de octubre de 2027 aprobada y pagada → el mes la muestra →
/// generar crea un documento y repetir no lo duplica → el detalle suma los totales → transmitir se niega porque está apagada → permisos.
/// Nunca se enciende: ninguna petición sale hacia Conecta.
/// </summary>
[Collection(NominaCollection.Nombre)]
public class NominaElectronicaTests(CentralIdentityApiFixture fx)
{
    private const string Ruta = "/api/payroll/electronic-payroll";

    [Fact]
    public async Task El_mes_pagado_se_genera_se_revisa_y_apagada_no_transmite()
    {
        var ctx = await NominaE2E.PrepararAsync(fx);
        using var http = fx.CreateClient();
        var admin = ctx.TokenAdmin;

        // --- habilitación: apagada, incompleta no enciende, y guardar no enciende ---
        var h = await NominaE2E.GetAsync(http, admin, $"{Ruta}/settings");
        h.GetProperty("isEnabled").GetBoolean().Should().BeFalse();
        var encender = await NominaE2E.EnviarAsync(http, admin, HttpMethod.Put, $"{Ruta}/settings/enabled", new { enabled = true });
        encender.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await NominaE2E.CodigoDeErrorAsync(encender)).Should().Be("Payroll.ElectronicPayroll.SettingsIncomplete");
        var ajustes = new { environment = 2, payrollPrefix = "NOM", adjustmentPrefix = "NAJ", workplaceMunicipalityCode = "76001", workplaceAddress = "Carrera 1 2-3" };
        var guardada = await NominaE2E.EnviarAsync(http, admin, HttpMethod.Put, $"{Ruta}/settings", ajustes);
        guardada.StatusCode.Should().Be(HttpStatusCode.OK, await guardada.Content.ReadAsStringAsync());
        (await NominaE2E.LeerAsync(guardada)).GetProperty("isEnabled").GetBoolean().Should().BeFalse();
        (await NominaE2E.EnviarAsync(http, ctx.TokenSoloLectura, HttpMethod.Put, $"{Ruta}/settings", ajustes)).StatusCode.Should().Be(HttpStatusCode.NotFound, "sin permiso");

        // --- un empleado con la ficha completa, en su plan, con octubre de 2027 aprobado y pagado ---
        var (empleado, corrida, _) = await MesPagadoAsync(http, admin, new DateTime(2027, 10, 1), "NELE2E");

        var mes = await NominaE2E.GetAsync(http, admin, $"{Ruta}/2027/10");
        mes.GetProperty("enabled").GetBoolean().Should().BeFalse();
        var fila = Fila(mes, empleado);
        fila.GetProperty("state").GetInt32().Should().Be(1, "por generar: " + fila.GetProperty("issues"));
        fila.GetProperty("sources").EnumerateArray().Single().GetProperty("runPublicId").GetGuid().Should().Be(corrida);

        // --- generar: uno, y repetir no duplica ---
        var primera = await GenerarAsync(http, admin, empleado);
        primera.GetProperty("created").GetInt32().Should().Be(1, primera.ToString());
        (await GenerarAsync(http, admin, empleado)).GetProperty("unchanged").GetInt32().Should().Be(1);

        fila = Fila(await NominaE2E.GetAsync(http, admin, $"{Ruta}/2027/10"), empleado);
        fila.GetProperty("state").GetInt32().Should().Be(2, "generado");
        var documento = fila.GetProperty("documentPublicId").GetGuid();
        var detalle = await NominaE2E.GetAsync(http, admin, $"{Ruta}/documents/{documento}");
        detalle.GetProperty("lines").EnumerateArray().Where(l => l.GetProperty("earning").GetBoolean()).Sum(l => l.GetProperty("amount").GetDecimal())
            .Should().Be(detalle.GetProperty("totalAccrued").GetDecimal()).And.Be(8_000_000m);
        detalle.GetProperty("transmissions").GetArrayLength().Should().Be(0);

        // --- apagada no transmite; lo no aceptado no se ajusta; sin archivos no hay enlace ---
        await NiegaAsync(http, admin, "documents/transmit", new { documentPublicIds = new[] { documento } }, "Payroll.ElectronicPayroll.NotEnabled");
        await NiegaAsync(http, admin, $"documents/{documento}/adjust", null, "Payroll.ElectronicPayroll.NotAccepted");
        await NiegaAsync(http, admin, $"documents/{documento}/retry", null, "Payroll.ElectronicPayroll.NotRetryable");
        await NiegaAsync(http, admin, $"documents/{documento}/files/Pdf/download-link", null, "Payroll.ElectronicPayroll.FileNotReady");
        var ajeno = await NominaE2E.EnviarAsync(http, admin, HttpMethod.Get, $"{Ruta}/documents/{Guid.NewGuid()}", null);
        ajeno.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // --- sin permiso: 404 ---
        foreach (var ruta in new[] { "2027/10/generate", "documents/transmit", $"documents/{documento}/adjust" })
            (await NominaE2E.EnviarAsync(http, ctx.TokenSoloLectura, HttpMethod.Post, $"{Ruta}/{ruta}", new { documentPublicIds = new[] { documento } })).StatusCode
                .Should().Be(HttpStatusCode.NotFound, ruta);
    }

    private static JsonElement Fila(JsonElement mes, Guid empleado) =>
        mes.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("employeePublicId").GetGuid() == empleado);

    private static async Task<JsonElement> GenerarAsync(HttpClient http, string token, Guid empleado)
    {
        var r = await NominaE2E.EnviarAsync(http, token, HttpMethod.Post, $"{Ruta}/2027/10/generate", new { employeePublicIds = new[] { empleado } });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return await NominaE2E.LeerAsync(r);
    }

    private static async Task NiegaAsync(HttpClient http, string token, string ruta, object? cuerpo, string codigo)
    {
        var r = await NominaE2E.EnviarAsync(http, token, HttpMethod.Post, $"{Ruta}/{ruta}", cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, ruta);
        (await NominaE2E.CodigoDeErrorAsync(r)).Should().Be(codigo);
    }

    /// <summary>Un empleado con la ficha completa salvo el municipio, en un plan propio, con el mes aprobado y pagado. Lo usa también el recorrido de navegador.</summary>
    public static async Task<(Guid Empleado, Guid Corrida, string Documento)> MesPagadoAsync(HttpClient http, string token, DateTime mes, string codigoDePlan)
    {
        async Task<JsonElement> Crear(string ruta, object cuerpo)
        {
            var r = await NominaE2E.EnviarAsync(http, token, HttpMethod.Post, ruta, cuerpo);
            r.StatusCode.Should().Be(HttpStatusCode.Created, $"{ruta}: «{await r.Content.ReadAsStringAsync()}»");
            return await NominaE2E.LeerAsync(r);
        }

        var ejercicio = await NominaE2E.EnviarAsync(http, token, HttpMethod.Post, "/api/accounting/periods/years", new { year = mes.Year });
        ejercicio.StatusCode.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity]);
        var plan = (await Crear("/api/payroll/plans", new { code = codigoDePlan, name = $"Plan nómina electrónica {codigoDePlan}", periodicity = "Monthly" })).GetProperty("publicId").GetGuid();
        var documento = (800_000_000 + Random.Shared.Next(1, 99_999_999)).ToString();
        var persona = (await Crear("/api/core/people", new
        {
            idType = "C", taxId = documento, firstName = "Elena", lastName = "Prueba", secondLastName = "Segunda", email = $"elena.{documento}@coop.nomina.test", isEmployee = true,
        })).GetGuid();
        // Sin municipio en la ficha: sale de la habilitación.
        var empleado = (await Crear("/api/payroll/employees", new
        {
            personPublicId = persona, baseSalary = 8_000_000m, contractType = 1, hireDate = new DateTime(2026, 1, 15), payrollPlanPublicId = plan,
            dian = new { contractTypeDian = 2 },
        })).GetGuid();
        var periodo = (await Crear("/api/payroll/pay-periods",
            new { planPublicId = plan, startDate = mes, endDate = mes.AddMonths(1).AddDays(-1), description = $"Mes {mes:MM/yyyy} (e2e)", statusMessage = string.Empty })).GetGuid();
        var corrida = (await NominaE2E.CalcularAsync(http, token, periodo)).GetProperty("runPublicId").GetGuid();
        await NominaE2E.AprobarAsync(http, token, corrida);
        var pago = await NominaE2E.EnviarAsync(http, token, HttpMethod.Post, $"/api/payroll/runs/{corrida}/payments",
            new { employeePublicIds = (Guid[]?)null, paidAt = $"{mes:yyyy-MM}-28T15:00:00", method = "Cash", reference = (string?)null });
        pago.StatusCode.Should().Be(HttpStatusCode.OK, await pago.Content.ReadAsStringAsync());
        return (empleado, corrida, documento);
    }
}
