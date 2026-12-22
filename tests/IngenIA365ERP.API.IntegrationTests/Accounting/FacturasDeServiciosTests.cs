using System.Net;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Identity;
using static IngenIA365ERP.API.IntegrationTests.Accounting.ContabilidadE2E;

namespace IngenIA365ERP.API.IntegrationTests.Accounting;

/// <summary>
/// Feature 039, frente D, por HTTP en una cooperativa aislada («servicios», ejercicio 2026): configurar las cuentas, digitar la factura de un servicio,
/// ver su asiento, confirmarla, encontrarla por pagar en Tesorería con su vencimiento, comprobar que no se repite y anularla. Datos inventados.
/// </summary>
[Collection(ContabilidadCollection.Nombre)]
public class FacturasDeServiciosTests(CentralIdentityApiFixture fx)
{
    private const string Ruta = "/api/accounting/service-invoices";
    private const string Gasto = "51100501";
    private const string PorPagar = "24050501";
    private const string Redondeo = "51101001";

    private static async Task<CooperativaAislada> PrepararAsync(CentralIdentityApiFixture fx, HttpClient http, string nombre)
    {
        var coop = await CooperativaAisladaAsync(fx, nombre, 2026);
        var t = coop.TokenAdmin;
        await CrearCuentaAsync(http, t, Gasto, "Servicios de software", "511005", ["CNT"]);
        await CrearCuentaAsync(http, t, PorPagar, "Servicios por pagar", "240505", ["CNT", "TES"], tercero: true, cruce: true);
        await CrearCuentaAsync(http, t, Redondeo, "Ajuste al peso", "511010", ["CNT"]);
        foreach (var (clave, valor) in new[] { ("FacturasDeServicios.CuentaPorPagar", PorPagar), ("FacturasDeServicios.CuentaDeRedondeo", Redondeo) })
        {
            var r = await Inventory.InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"{Ruta}/parameters/{clave}/versions", new { value = valor, validFrom = new DateOnly(2026, 1, 1), reason = "Configuración inicial" });
            r.IsSuccessStatusCode.Should().BeTrue($"{clave}: «{await r.Content.ReadAsStringAsync()}»");
        }
        return coop;
    }

    private static object Factura(Guid proveedor, string numero) => new
    {
        kind = "Invoice", source = "Manual", supplierPublicId = proveedor, prefix = "SW", number = numero, cufe = new string('b', 93) + numero, issueDate = new DateOnly(2026, 3, 12), postingDate = new DateOnly(2026, 3, 12),
        dueDate = new DateOnly(2026, 4, 11), isCredit = true, total = 1_933_750.40m,
        lines = new[] { new { description = "Licencia mensual", quantity = 1m, unitPrice = 1_933_750m, discount = 0m, accountCode = Gasto, taxes = Array.Empty<object>() } },
        withholdings = Array.Empty<object>(),
    };

    [Fact]
    public async Task Se_digita_se_causa_la_ve_tesoreria_no_se_repite_y_se_anula()
    {
        using var http = fx.CreateClient();
        var t = (await PrepararAsync(fx, http, "servicios")).TokenAdmin;
        var proveedor = await CrearPersonaAsync(http, t, "Software");

        var alta = await Inventory.InventarioE2E.MandarAsync(http, t, HttpMethod.Post, Ruta, Factura(proveedor, "501"));
        alta.StatusCode.Should().Be(HttpStatusCode.Created, await alta.Content.ReadAsStringAsync());
        var guardada = await LeerAsync(alta);
        var id = guardada.GetProperty("publicId").GetGuid();
        guardada.GetProperty("entry").GetProperty("roundingDifference").GetDecimal().Should().Be(0.40m);
        guardada.GetProperty("entry").GetProperty("canConfirm").GetBoolean().Should().BeTrue();

        var confirmar = await Inventory.InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"{Ruta}/{id}/confirm", new { });
        confirmar.StatusCode.Should().Be(HttpStatusCode.OK, await confirmar.Content.ReadAsStringAsync());
        (await LeerAsync(confirmar)).GetProperty("posted").GetBoolean().Should().BeTrue();

        var porPagar = await GetAsync(http, t, $"/api/treasury/payables?person={proveedor}");
        porPagar.ToString().Should().Contain("SW501").And.Contain("2026-04-11", "Tesorería la ve con su vencimiento, no con la fecha del comprobante");

        // D3: es electrónica y a crédito: nace con sus dos eventos RADIAN, que aquí se anotan como emitidos por fuera.
        (await GetAsync(http, t, $"{Ruta}/{id}")).GetProperty("radianEvents").GetArrayLength().Should().Be(2);
        foreach (var codigo in new[] { 30, 32 })
        {
            var evento = await Inventory.InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"{Ruta}/{id}/radian-events", new { eventCode = codigo, date = new DateOnly(2026, 3, 13), source = "DianPortal" });
            evento.IsSuccessStatusCode.Should().BeTrue(await evento.Content.ReadAsStringAsync());
        }
        var valores = await Inventory.InventarioE2E.MandarAsync(http, t, HttpMethod.Put, $"{Ruta}/supplier/{proveedor}/defaults", new { accountCode = Gasto });
        valores.IsSuccessStatusCode.Should().BeTrue(await valores.Content.ReadAsStringAsync());
        (await GetAsync(http, t, $"/api/reports/accounting/service-invoices?from=2026-03-01&to=2026-03-31&person={proveedor}")).ToString().Should().Contain("SW501").And.Contain("Registrado por fuera");

        var repetida = await Inventory.InventarioE2E.MandarAsync(http, t, HttpMethod.Post, Ruta, Factura(proveedor, "501"));
        repetida.IsSuccessStatusCode.Should().BeFalse("la misma factura del mismo proveedor no se registra dos veces");

        var anular = await Inventory.InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"{Ruta}/{id}/void", new { reason = "Se registró con la cuenta equivocada" });
        anular.StatusCode.Should().Be(HttpStatusCode.OK, await anular.Content.ReadAsStringAsync());
        (await GetAsync(http, t, $"{Ruta}/{id}")).GetProperty("status").GetString().Should().Be("Voided");
        (await GetAsync(http, t, $"/api/treasury/payables?person={proveedor}")).ToString().Should().NotContain("SW501");
    }

    /// <summary>D2: a quien no está obligado a facturar se le exige documento soporte y, sin resolución de la DIAN, no se confirma ni se causa nada.</summary>
    [Fact]
    public async Task A_quien_no_factura_se_le_pide_documento_soporte_y_sin_resolucion_no_se_confirma()
    {
        using var http = fx.CreateClient();
        var t = (await PrepararAsync(fx, http, "soporte")).TokenAdmin;
        var proveedor = await CrearPersonaAsync(http, t, "Aseo");
        (await GetAsync(http, t, $"{Ruta}/supplier/{proveedor}")).GetProperty("isObligatedToInvoice").GetBoolean().Should().BeFalse();

        var soporte = await Inventory.InventarioE2E.MandarAsync(http, t, HttpMethod.Post, Ruta, new
        {
            kind = "SupportDocument", supplierPublicId = proveedor, issueDate = new DateOnly(2026, 3, 12), postingDate = new DateOnly(2026, 3, 12), isWeekly = true,
            lines = new[] { new { description = "Servicio de aseo", quantity = 1m, unitPrice = 200_000m, accountCode = Gasto } },
        });
        soporte.StatusCode.Should().Be(HttpStatusCode.Created, await soporte.Content.ReadAsStringAsync());
        var id = (await LeerAsync(soporte)).GetProperty("publicId").GetGuid();

        var confirmar = await Inventory.InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"{Ruta}/{id}/confirm", new { });
        confirmar.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await confirmar.Content.ReadAsStringAsync()).Should().Contain("ElectronicInvoicing.NotReady");
        (await GetAsync(http, t, $"{Ruta}/{id}")).GetProperty("status").GetString().Should().Be("Draft");
        (await GetAsync(http, t, "/api/treasury/payables?person=" + proveedor)).ToString().Should().NotContain("200000");
    }
}
