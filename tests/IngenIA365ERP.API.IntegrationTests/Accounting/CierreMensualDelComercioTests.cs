using System.Net;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.ElectronicInvoicing;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.API.IntegrationTests.Security;
using IngenIA365ERP.API.IntegrationTests.Ventas;
using static IngenIA365ERP.API.IntegrationTests.Accounting.ContabilidadDeInventarioE2E;

namespace IngenIA365ERP.API.IntegrationTests.Accounting;

/// <summary>
/// 2026-12-22 (pedido del dueño): el cierre mensual del comercio de punta a punta, por HTTP, con el costo de venta al cierre del mes y el reloj
/// de la suite adelantado al mes siguiente. Compra, ventas (una anulada), remisión sin facturar, traslado con diferencia, conteo leído con
/// el código del producto y con un producto que no apareció, ajuste aprobado por otra persona, conciliación sin nada por explicar antes de
/// cerrar, cierre con avisos y remisión aceptada, un solo comprobante del costo fechado al fin del mes, conciliación en cero, cierre
/// contable, y la reapertura que lo devuelve todo y admite volver a cerrar.
/// </summary>
[Collection(InventarioCollection.Nombre)]
public class CierreMensualDelComercioTests(CentralIdentityApiFixture fx)
{
    private const string Periodos = "/api/inventory/periods";
    private const string Conteos = "/api/inventory/counts";
    private const string Remisiones = "/api/inventory/sales/shipments";
    private const string Traslados = "/api/inventory/transfers";

    [Fact]
    public async Task El_mes_se_cierra_completo_del_conteo_al_comprobante_del_costo_y_se_puede_reabrir()
    {
        var ventas = await ContabilidadDeVentasE2E.PrepararAsync(fx, "cierremensual");
        var esc = ventas.Inv;
        var u = await UsuariosDelEnsayo.CrearAsync(fx, esc);
        using var http = fx.CreateClient();
        var t = esc.Admin;
        var coop = esc.Coop.TenantPublicId;
        var hoy = InventarioE2E.HoyEnColombia;
        var enero = new DateOnly(hoy.Year, 1, 1);
        var finDeMes = new DateOnly(hoy.Year, hoy.Month, 1).AddMonths(1).AddDays(-1);
        await ParametroAsync(http, t, "Contabilidad.CostoDeVenta", "AlCierreDelPeriodo", enero);
        await ReglaAsync(http, t, "AjusteNegativo", "Contrapartida", PerdidaDeInventario, enero, new { reasonCode = "DIFCONTEO" });
        await ReglaAsync(http, t, "Baja", "Contrapartida", PerdidaDeInventario, enero, new { reasonCode = "RECLTRANSP" });
        foreach (var grupo in new[] { "ASEO", "ABARROTES" })
            await ReglaAsync(http, t, "Baja", "Transito", Transito, enero, new { accountingGroupCode = grupo });

        await CuentasConTerceroAsync(esc);

        // ------------------------------------------------------------------------------------ (1) el movimiento del mes
        var proveedor = await ContabilidadE2E.CrearPersonaAsync(http, t, "ProveedorCierre");
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, "/api/inventory/purchases/direct", new
        {
            acknowledgeWithoutVat = true,
            receipt = new
            {
                documentTypePublicId = esc.Tipos["REC"], warehousePublicId = esc.Bodega("PRIN"), supplierPersonPublicId = proveedor,
                lines = new[] { new { productPublicId = esc.P("P1").Id, unitPublicId = esc.P("P1").Unidad, quantity = 100m, unitPrice = 1_000m } },
            },
            invoice = new
            {
                documentTypePublicId = esc.Tipos["FCP"],
                supplier = new { prefix = "FC", number = "9001", issueDate = hoy.ToString("yyyy-MM-dd"), paymentForm = "Cash", isElectronic = false },
            },
        });

        var sesion = await EscenarioDeVentas.SesionAsync(http, ventas.Cajero1.Token, ventas.Caja1);
        var vendidas = new List<Guid>();
        for (var i = 0; i < 3; i++)
            vendidas.Add((await ventas.VentaDeContadoAsync(http, ventas.Cajero1.Token, sesion, "P7")).GetProperty("documentPublicId").GetGuid());
        (await MensajesAsync(http, t, vendidas[0])).Select(m => m.GetProperty("type").GetString()).Should().NotContain("CostoDeVentaReconocido", "el costo espera el cierre");
        var anular = await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/inventory/sales/invoices/{vendidas[2]}/void", new { reason = "Error de cobro" });
        anular.StatusCode.Should().Be(HttpStatusCode.Created, await anular.Content.ReadAsStringAsync());
        const decimal costoDelMes = 2 * 60_000m;

        var cliente = await ContabilidadDeVentasE2E.AsociadoAsync(http, t, "Clara", "72000077");
        var tipos = (await InventarioE2E.GetAsync(http, t, "/api/inventory/document-types")).EnumerateArray()
            .ToDictionary(x => x.GetProperty("code").GetString()!, x => x.GetProperty("publicId").GetGuid());
        var remision = EscenarioDeFacturacionElectronica.Id(await InventarioE2E.BorradorAsync(http, t, Remisiones, new
        {
            documentTypePublicId = tipos["REM"], warehousePublicId = esc.Bodega("PV1"), counterpartyPersonPublicId = cliente,
            lines = new[] { new { productPublicId = esc.P("P5").Id, unitPublicId = esc.P("P5").Unidad, quantity = 3m } }, payments = Array.Empty<object>(),
        }));
        await InventarioE2E.ConfirmarAsync(http, t, Remisiones, remision);

        // El traslado llega con una unidad menos.
        var traslado = (await InventarioE2E.BorradorAsync(http, u.BodegaA.Token, Traslados, new
        {
            documentTypePublicId = esc.Tipos["TRD"], warehousePublicId = esc.Bodega("PRIN"), destinationWarehousePublicId = esc.Bodega("PV2"),
            lines = esc.Lineas(new EscenarioDeInventario.Linea("P1", 10)),
        })).GetProperty("publicId").GetGuid();
        await InventarioE2E.ExitoAsync(http, u.BodegaA.Token, HttpMethod.Post, $"{Traslados}/{traslado}/dispatch", new { });
        var despacho = await InventarioE2E.GetAsync(http, u.BodegaB.Token, $"{Traslados}/{traslado}");
        var recibido = await InventarioE2E.ExitoAsync(http, u.BodegaB.Token, HttpMethod.Post, $"{Traslados}/{traslado}/receive", new
        {
            lines = new[] { new { dispatchLinePublicId = despacho.GetProperty("lines")[0].GetProperty("dispatchLinePublicId").GetGuid(), receivedQuantity = 9m } },
        });
        var faltante = recibido.GetProperty("shortages")[0].GetProperty("discrepancyPublicId").GetGuid();

        // ------------------------------------------------- (2) el conteo: P1 por su código, P2 no aparece, P3 completo
        var conteo = (await InventarioE2E.BorradorAsync(http, u.Jefe.Token, Conteos, new
        {
            documentTypePublicId = esc.Tipos["CON"], warehousePublicId = esc.Bodega("PV1"), kind = "Cyclic", blind = false, scope = "Selection",
            productPublicIds = new[] { esc.P("P1").Id, esc.P("P2").Id, esc.P("P3").Id }, counterUserPublicIds = new[] { u.BodegaA.PublicId },
        })).GetProperty("publicId").GetGuid();
        await InventarioE2E.ExitoAsync(http, u.Jefe.Token, HttpMethod.Post, $"{Conteos}/{conteo}/open", new { });
        await CapturarAsync(http, u.BodegaA.Token, conteo, 1, ("P1", 498m), ("P3", 500m));
        await InventarioE2E.FallaAsync(await InventarioE2E.MandarAsync(http, u.Jefe.Token, HttpMethod.Post, $"{Conteos}/{conteo}/close", new { }), "Inventory.Count.RecountRequired");
        await CapturarAsync(http, u.BodegaA.Token, conteo, 2, ("P1", 498m), ("P2", 0m));
        var cerrado = await InventarioE2E.ExitoAsync(http, u.Jefe.Token, HttpMethod.Post, $"{Conteos}/{conteo}/close", new { });
        cerrado.GetProperty("withDifference").GetInt32().Should().Be(2);

        var avisos = (await InventarioE2E.GetAsync(http, t, $"{Periodos}/{hoy.Year}/{hoy.Month}/close")).GetProperty("warnings");
        avisos.GetProperty("unadjustedCounts").EnumerateArray().Should().ContainSingle("el conteo cerró con diferencias y falta su ajuste")
            .Which.GetProperty("countPublicId").GetGuid().Should().Be(conteo);
        avisos.GetProperty("unresolvedTransfers").GetArrayLength().Should().Be(1, "el faltante del traslado sigue sin resolver");

        var ajuste = (await InventarioE2E.ExitoAsync(http, u.Jefe.Token, HttpMethod.Post, $"{Conteos}/{conteo}/adjustment", new { }))
            .GetProperty("documents").EnumerateArray().Single();
        var solicitud = ajuste.GetProperty("approvalRequestPublicId").GetGuid();
        await InventarioE2E.FallaAsync(await InventarioE2E.DecidirAsync(http, t, u.Jefe.Token, solicitud, aprobar: true), "Approvals.SelfApprovalForbidden");
        await EscenarioDeVentas.AprobadaAsync(await InventarioE2E.DecidirAsync(http, t, u.Aprobador.Token, solicitud, aprobar: true));
        (await esc.FisicaAsync(http, t, "P1", "PV1")).Should().Be(498m);
        (await esc.FisicaAsync(http, t, "P2", "PV1")).Should().Be(0m);

        var baja = await InventarioE2E.ExitoAsync(http, u.BodegaB.Token, HttpMethod.Post, $"{Traslados}/discrepancies/{faltante}/resolve",
            new { resolution = "WriteOffFromTransit", adjustmentCausePublicId = esc.Causas["RECLTRANSP"], reason = "Se perdió en el camino" });
        await EscenarioDeVentas.AprobadaAsync(await InventarioE2E.DecidirAsync(http, t, u.Jefe.Token, baja.GetProperty("approvalRequestPublicId").GetGuid(), aprobar: true));

        // ----------------------------------- (3) antes de cerrar: la diferencia es el costo del mes y no queda nada sin explicar
        await fx.Despachador.PasadasAsync(coop, 4);
        await ConciliadoAsync(http, t, finDeMes, diferencia: -costoDelMes, alCierre: -costoDelMes, "antes de cerrar");

        // --------------------------------------------------------- (4) ya es el mes siguiente: los meses anteriores y el de hoy
        using var _ = fx.Despachador.Adelantar(TimeSpan.FromDays(finDeMes.DayNumber - hoy.DayNumber + 5));
        await ContabilidadE2E.AbrirEjercicioAsync(http, t, finDeMes.AddDays(1).Year);
        foreach (var p in (await InventarioE2E.GetAsync(http, t, Periodos)).GetProperty("periods").EnumerateArray()
                     .Select(p => new DateOnly(p.GetProperty("year").GetInt32(), p.GetProperty("month").GetInt32(), 1))
                     .Where(p => p < new DateOnly(hoy.Year, hoy.Month, 1)).Order().ToList())
            await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, $"{Periodos}/{p.Year}/{p.Month}/close", new { acknowledgeWarnings = true });
        await fx.Despachador.PasadasAsync(coop, 3);
        for (var m = enero; m.Month < hoy.Month; m = m.AddMonths(1)) await ContabilidadE2E.CerrarMesAsync(http, t, m.Year, m.Month);

        // Contabilidad no cierra con el costo del mes por pasar.
        await InventarioE2E.FallaAsync(await CerrarContabilidadAsync(http, t, hoy), "Accounting.Period.InventoryCostPending");

        // La remisión sin facturar hay que aceptarla con motivo.
        var cierre = $"{Periodos}/{hoy.Year}/{hoy.Month}/close";
        var revision = await InventarioE2E.GetAsync(http, t, cierre);
        revision.GetProperty("canClose").GetBoolean().Should().BeTrue($"nada lo bloquea: {revision}");
        revision.GetProperty("unbilledShipments").EnumerateArray().Should().ContainSingle().Which.GetProperty("documentPublicId").GetGuid().Should().Be(remision);
        revision.GetProperty("warnings").GetProperty("unadjustedCounts").GetArrayLength().Should().Be(0, "el conteo ya tiene su ajuste");
        revision.GetProperty("warnings").GetProperty("unresolvedTransfers").GetArrayLength().Should().Be(0);
        (await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, cierre, new { acknowledgeWarnings = true })).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, cierre,
            new { acknowledgeWarnings = true, acceptUnbilledShipments = true, reason = "Se factura el mes siguiente" });

        // -------------------------------------------------------------- (5) un comprobante del costo, al último día del mes
        await fx.Despachador.PasadasAsync(coop, 3);
        var comprobante = (await ComprobantesDelCostoAsync(esc)).Should().ContainSingle("un solo comprobante por el costo del mes").Which;
        var detalle = await InventarioE2E.GetAsync(http, t, $"/api/accounting/documents/{comprobante}");
        DateOnly.Parse(detalle.GetProperty("date").GetString()!).Should().Be(finDeMes);
        var lineas = detalle.GetProperty("lines").EnumerateArray().ToList();
        lineas.Where(l => ContabilidadDeVentasE2E.Cuenta(l) == ContabilidadDeVentasE2E.CostoDeVentas).Sum(ContabilidadDeVentasE2E.Debito).Should().Be(costoDelMes, "las dos ventas vigentes; la anulada se compensa");
        lineas.Where(l => ContabilidadDeVentasE2E.Cuenta(l) == Inventario).Sum(ContabilidadDeVentasE2E.Credito).Should().Be(costoDelMes);
        (await LineasDelCostoSinTerceroAsync(esc)).Should().Be(0, "el costo del mes lleva el tercero por defecto");
        await ConciliadoAsync(http, t, finDeMes, 0m, 0m, "cerrado el mes");

        var contable = await CerrarContabilidadAsync(http, t, hoy);
        contable.StatusCode.Should().Be(HttpStatusCode.NoContent, await contable.Content.ReadAsStringAsync());

        // ------------------------------------------------------------------------ (6) reabrir lo devuelve y se vuelve a cerrar
        await ContabilidadE2E.ReabrirMesAsync(http, t, hoy.Year, hoy.Month, "Corregir una venta");
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, $"{Periodos}/{hoy.Year}/{hoy.Month}/reopen", new { reason = "Corregir una venta" });
        await fx.Despachador.PasadasAsync(coop, 3);
        await ConciliadoAsync(http, t, finDeMes, -costoDelMes, -costoDelMes, "reabierto");
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, cierre,
            new { acknowledgeWarnings = true, acceptUnbilledShipments = true, reason = "Se factura el mes siguiente" });
        await fx.Despachador.PasadasAsync(coop, 3);
        await ConciliadoAsync(http, t, finDeMes, 0m, 0m, "vuelto a cerrar");
        (await ComprobantesDelCostoAsync(esc)).Should().HaveCount(3, "el del primer cierre, su reversión y el nuevo");

        (await ComprobantesSinReciboAsync(fx, esc)).Should().Be(0);
        (await RecibosSinComprobanteAsync(fx, esc)).Should().Be(0);
        (await DescuadreDelLibroAsync(fx, esc)).Should().Be(0m);
    }

    // ------------------------------------------------------------------------------------------------ ayudantes --

    private static async Task CapturarAsync(HttpClient http, string token, Guid conteo, int ronda, params (string Codigo, decimal Cantidad)[] lecturas)
    {
        var r = await InventarioE2E.ExitoAsync(http, token, HttpMethod.Post, $"{Conteos}/{conteo}/captures", new
        {
            round = ronda, reads = lecturas.Select(l => new { barcode = l.Codigo, quantity = l.Cantidad, readAt = DateTime.UtcNow }).ToList(),
        });
        r.GetProperty("accepted").GetInt32().Should().Be(lecturas.Length, $"vale el código del producto: {r}");
    }

    private static Task<HttpResponseMessage> CerrarContabilidadAsync(HttpClient http, string token, DateOnly mes) =>
        InventarioE2E.MandarAsync(http, token, HttpMethod.Post, $"/api/accounting/periods/{mes.Year}/{mes.Month}/close", new { });

    private static async Task ConciliadoAsync(HttpClient http, string token, DateOnly corte, decimal diferencia, decimal alCierre, string cuando)
    {
        var c = await InventarioE2E.InformeAsync(http, token, "reconciliation", $"asOf={corte:yyyy-MM-dd}");
        var conjuntos = c.Filas.Where(f => ContabilidadE2E.Tabla.Texto(f, 0).StartsWith("Conjunto ", StringComparison.Ordinal)).ToList();
        conjuntos.Should().NotBeEmpty();
        conjuntos.Sum(f => c.Numero(f, "Diferencia")).Should().Be(diferencia, $"la diferencia, {cuando}: {string.Join(" | ", conjuntos)}");
        conjuntos.Sum(f => c.Numero(f, "Costo al cierre del mes")).Should().Be(alCierre, $"el costo que espera, {cuando}");
        conjuntos.Should().OnlyContain(f => c.Numero(f, "Sin explicar") == 0m, $"nada sin explicar, {cuando}: {string.Join(" | ", conjuntos)}");
    }

    /// <summary>
    /// 2026-12-23: las cuentas de mercancía y de costo exigen tercero, como en una cooperativa implantada, y el tercero por defecto está puesto.
    /// Va por SQL porque las cuentas ya tienen movimiento y sus reglas no se cambian por la pantalla.
    /// </summary>
    private async Task CuentasConTerceroAsync(EscenarioDeInventario esc)
    {
        await InventarioE2E.EscalarEnLaCooperativaAsync(fx, esc.Coop,
            $"""UPDATE dbo."ACC_ChartOfAccounts" SET "RequiresThirdParty" = true WHERE "Code" IN ('{Inventario}', '{ContabilidadDeVentasE2E.CostoDeVentas}')""",
            $"UPDATE [dbo].[ACC_ChartOfAccounts] SET [RequiresThirdParty] = 1 WHERE [Code] IN ('{Inventario}', '{ContabilidadDeVentasE2E.CostoDeVentas}')");
        await InventarioE2E.EscalarEnLaCooperativaAsync(fx, esc.Coop,
            """
            UPDATE dbo."COR_SystemSettings" SET "SettingValue" = (SELECT "TaxId" FROM dbo."COR_People" WHERE NOT "IsDeleted" ORDER BY "Id" LIMIT 1)
            WHERE "SettingKey" = 'Accounting.DefaultThirdPartyDocument'
            """,
            """
            UPDATE [dbo].[COR_SystemSettings] SET [SettingValue] = (SELECT TOP 1 [TaxId] FROM [dbo].[COR_People] WHERE [IsDeleted] = 0 ORDER BY [Id])
            WHERE [SettingKey] = 'Accounting.DefaultThirdPartyDocument'
            """);
    }

    private Task<int> LineasDelCostoSinTerceroAsync(EscenarioDeInventario esc) => EnteroAsync(fx, esc,
        """
        SELECT COUNT(*) FROM dbo."ACC_JournalEntries" e WHERE e."PersonId" IS NULL AND e."DocumentId" IN
        (SELECT p."AccountingDocumentId" FROM dbo."ACC_InventoryPostings" p WHERE p."MessageType" = 'CostoDelPeriodoReconocido')
        """,
        """
        SELECT COUNT(*) FROM [dbo].[ACC_JournalEntries] e WHERE e.[PersonId] IS NULL AND e.[DocumentId] IN
        (SELECT p.[AccountingDocumentId] FROM [dbo].[ACC_InventoryPostings] p WHERE p.[MessageType] = 'CostoDelPeriodoReconocido')
        """);

    /// <summary>Los comprobantes que nacieron del costo del período (cierre o reversión).</summary>
    private async Task<List<Guid>> ComprobantesDelCostoAsync(EscenarioDeInventario esc)
    {
        var texto = Convert.ToString(await InventarioE2E.EscalarEnLaCooperativaAsync(fx, esc.Coop,
            """
            SELECT COALESCE(STRING_AGG(x.id, ','), '') FROM (SELECT DISTINCT CAST(d."PublicId" AS text) AS id FROM dbo."ACC_InventoryPostings" p
            JOIN dbo."ACC_Documents" d ON d."Id" = p."AccountingDocumentId" WHERE p."MessageType" = 'CostoDelPeriodoReconocido') x
            """,
            """
            SELECT COALESCE(STRING_AGG(x.id, ','), '') FROM (SELECT DISTINCT CAST(d.[PublicId] AS varchar(36)) AS id FROM [dbo].[ACC_InventoryPostings] p
            JOIN [dbo].[ACC_Documents] d ON d.[Id] = p.[AccountingDocumentId] WHERE p.[MessageType] = 'CostoDelPeriodoReconocido') x
            """));
        return (texto ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList();
    }
}
