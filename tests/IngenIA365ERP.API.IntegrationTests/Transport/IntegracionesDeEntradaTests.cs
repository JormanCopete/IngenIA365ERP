using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.API.IntegrationTests.Integration;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.API.IntegrationTests.Ventas;
using IngenIA365ERP.Application.Integration.Inbound;

namespace IngenIA365ERP.API.IntegrationTests.Transport;

/// <summary>
/// Feature 033 (T062): las integraciones de entrada de punta a punta por la API, contra la base real y con el <see cref="ProveedorFalso"/>
/// como sistema externo y como receptor del webhook. Un sistema externo saca su token, registra pagos de servicio y los consulta; el
/// procesador (conducido a mano: el barrido está apagado en las pruebas) factura por Comercial con el medio del cliente, nace el cargo pagado
/// y el aviso al sistema externo sale sólo si lo dicen el parámetro de la cooperativa y la política del cliente. Repetir un pago no factura dos
/// veces; uno que no cuadra queda en revisión, se corrige y se reprocesa; cada evento sale por webhook con una firma que el integrador verifica.
/// El tipo «Recaudo» y la app del asociado los cubren las unitarias de I5 (<c>IntegracionesDeEntradaI5Tests</c>).
/// </summary>
[Collection(TransporteCollection.Nombre)]
public class IntegracionesDeEntradaTests(ApiConProveedorFalsoFixture fx)
{
    private const decimal PrecioRadio = 50_000m;
    private static readonly string Origen = IngenIA365ERP.Application.Common.Execution.Actor.OrigenDeTarea("integraciones.entrada");
    private const string UrlDelWebhook = "https://integrador.example.com/avisos";

    [Fact]
    public async Task Pago_de_servicio_factura_avisa_segun_la_politica_se_corrige_y_firma_sus_webhooks()
    {
        var v = await EscenarioDeVentas.PrepararAsync(fx, "int033");
        var coop = v.Inv.Coop;
        var t = v.Inv.Admin;
        using var http = fx.CreateClient();
        var conductor = new ConductorDelDespachador(fx);
        var hoy = InventarioE2E.HoyEnColombia;
        var mes = new DateOnly(hoy.Year, hoy.Month, 1);

        // 1. Transporte e Integraciones de entrada encendidos; el aviso al sistema externo, encendido en la cooperativa.
        await TransporteE2E.HabilitarAsync(fx, http, coop.TenantPublicId);
        await HabilitarIntegracionesAsync(http, coop.TenantPublicId);
        await TransporteE2E.AvisoEncendidoAsync(http, t, hoy);

        // 2. El servicio de radio (producto de Comercial con su conector), la política de facturación y dos vehículos suscritos.
        var servicio = await ServicioDeRadioAsync(http, t, v);
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, "/api/transport/billing-policies", new
        {
            validFrom = mes.ToString("yyyy-MM-dd"), proration = "FullMonth", salesDocumentTypeCode = "RV", warehouseCode = "PV1", salesPointCode = "PV1", dueDay = 0,
        });
        var dueno = await ContabilidadE2E.CrearPersonaAsync(http, t, "Propietario Integracion");
        await VehiculoSuscritoAsync(http, t, dueno, servicio, "INT201", "0201", "201", mes);
        await VehiculoSuscritoAsync(http, t, dueno, servicio, "INT202", "0202", "202", mes);

        // 3. El cliente de integración: la política «según la petición», el medio de pago para conciliar (sin arqueo: D-02), la equivalencia y el webhook.
        var medio = await MedioDeIntegracionAsync(http, t, mes);
        // La persona a cuyo nombre se crean y confirman las facturas: el proceso no tiene usuario.
        var responsable = (await InventarioE2E.GetAsync(http, t, "/api/admin/users?page=1&pageSize=200")).GetProperty("items").EnumerateArray()
            .First(u => u.GetProperty("isActive").GetBoolean()).GetProperty("publicId").GetGuid();
        var alta = await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, "/api/integraciones/admin/clients", new
        {
            name = "Sistema externo e2e", noticePolicy = "PerRequest", paymentMeansPublicId = medio, responsibleUserPublicId = responsable,
        });
        var cliente = alta.GetProperty("clientPublicId").GetGuid();
        var clientId = alta.GetProperty("clientId").GetString()!;
        var secreto = alta.GetProperty("secret").GetString()!;
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Put, $"/api/integraciones/admin/clients/{cliente}/service-mappings",
            new { mappings = new[] { new { externalCode = "RADIO", servicePublicId = servicio } } });
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Put, $"/api/integraciones/admin/clients/{cliente}", new
        {
            name = "Sistema externo e2e", noticePolicy = "PerRequest", paymentMeansPublicId = medio, scopes = 3,
            allowedIps = (string?)null, rateLimitPerMinute = 120, webhookUrl = UrlDelWebhook, webhookEvents = 15, responsibleUserPublicId = responsable,
        });
        var secretoDelWebhook = (await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, $"/api/integraciones/admin/clients/{cliente}/webhook-secret"))
            .GetProperty("secret").GetString()!;
        alta.ToString().Should().NotContain(secretoDelWebhook);

        // 4. El token: con el secreto bueno sí; con uno malo, invalid_client sin decir qué falló.
        (await TokenAsync(http, clientId, "secreto-equivocado")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var token = await TokenValidoAsync(http, clientId, secreto);

        // 4a. Sin scope da los permisos del cliente; con las credenciales sólo en Basic también; sin credenciales, 401. Ninguno es un 500.
        (await FormularioAsync(http, new() { ["grant_type"] = "client_credentials", ["client_id"] = clientId, ["client_secret"] = secreto }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await FormularioAsync(http, new() { ["grant_type"] = "client_credentials" }, $"{clientId}:{secreto}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await FormularioAsync(http, new() { ["grant_type"] = "client_credentials" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await FormularioAsync(http, new() { ["client_id"] = clientId })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 5. Pago con aviso pedido: 202; repetido igual, 200 (no se registra otra vez); con otro contenido, 409.
        var pagoA = Pago("E2E-INT-0001", "INT201", notificar: true);
        var r = await PagarAsync(http, token, pagoA);
        r.StatusCode.Should().Be(HttpStatusCode.Accepted, await r.Content.ReadAsStringAsync());
        (await PagarAsync(http, token, pagoA)).StatusCode.Should().Be(HttpStatusCode.OK);
        var conflicto = await PagarAsync(http, token, Pago("E2E-INT-0001", "INT201", notificar: true, valor: 40_000m));
        conflicto.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await TransporteE2E.CodigoAsync(conflicto)).Should().Be("Integracion.Transaccion.Conflict");

        // 6. El procesador factura: estado Facturado con su factura y el cargo pagado, que avisa al sistema externo una sola vez.
        var idA = await PublicIdAsync(http, t, "E2E-INT-0001");
        await ProcesarAsync(conductor, coop.TenantPublicId, idA, "Facturado");
        await ProcesarAsync(conductor, coop.TenantPublicId, idA, "Facturado", intentado: false);
        var consultaA = await ConsultarAsync(http, token, "E2E-INT-0001");
        consultaA.GetProperty("estado").GetString().Should().Be("Facturado");
        consultaA.GetProperty("factura").GetProperty("numero").GetString().Should().NotBeNullOrEmpty();
        consultaA.GetProperty("aviso").GetProperty("estado").GetString().Should().Be("Pendiente");

        var avisosAntes = fx.Proveedor.ExternalIds.Count;
        await conductor.PasadasAsync(coop.TenantPublicId);
        fx.Proveedor.ExternalIds.Count.Should().Be(avisosAntes + 1, "el cargo pagado avisa una vez al sistema externo");
        await conductor.EnviarComoProcesoAsync(coop.TenantPublicId, Origen, new ConfirmInboundNoticesCommand());
        (await ConsultarAsync(http, token, "E2E-INT-0001")).GetProperty("aviso").GetProperty("estado").GetString().Should().Be("Avisado");

        // 7. Pago sin aviso pedido: se factura igual y no sale nada al sistema externo (lo interno manda).
        (await PagarAsync(http, token, Pago("E2E-INT-0002", "INT202", notificar: false, referencia: "PSE-1797379198448"))).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var idB = await PublicIdAsync(http, t, "E2E-INT-0002");
        await ProcesarAsync(conductor, coop.TenantPublicId, idB, "Facturado");

        // 7a. La consulta por el día de hoy (de Colombia, fecha sola) trae lo recibido hoy; la de mañana en adelante, nada.
        var diaDeHoy = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-5));
        (await TotalAsync(http, token, $"desde={diaDeHoy:yyyy-MM-dd}&hasta={diaDeHoy:yyyy-MM-dd}")).Should().BeGreaterThanOrEqualTo(2);
        (await TotalAsync(http, token, $"desde={diaDeHoy.AddDays(1):yyyy-MM-dd}")).Should().Be(0);

        await conductor.PasadasAsync(coop.TenantPublicId);
        fx.Proveedor.ExternalIds.Count.Should().Be(avisosAntes + 1, "sin aviso pedido no se avisa");
        (await ConsultarAsync(http, token, "E2E-INT-0002")).GetProperty("aviso").GetProperty("estado").GetString().Should().Be("SinAviso");

        // 8. Un vehículo que no existe: en revisión con el motivo, sin factura; se corrige el vehículo y se reprocesa.
        (await PagarAsync(http, token, Pago("E2E-INT-0003", "NOEXISTE-12345", notificar: false))).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var idC = await PublicIdAsync(http, t, "E2E-INT-0003");
        await ProcesarAsync(conductor, coop.TenantPublicId, idC, "EnRevision");
        var enRevision = await ConsultarAsync(http, token, "E2E-INT-0003");
        enRevision.GetProperty("motivoCodigo").GetString().Should().Be("Integracion.VehiculoNoResuelto");
        (enRevision.TryGetProperty("factura", out var sinFactura) ? sinFactura.ValueKind : JsonValueKind.Null).Should().Be(JsonValueKind.Null);
        (await InventarioE2E.MandarAsync(http, t, HttpMethod.Post, $"/api/integraciones/admin/transactions/{idA}/reprocess",
            new { reason = "No se reprocesa lo facturado" })).StatusCode.Should().NotBe(HttpStatusCode.OK);
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, $"/api/integraciones/admin/transactions/{idC}/correction",
            new { vehiculoReferencia = "INT202", reason = "El integrador mandó mal la placa" });
        await ProcesarAsync(conductor, coop.TenantPublicId, idC, "Facturado");
        var detalleC = await InventarioE2E.GetAsync(http, t, $"/api/integraciones/admin/transactions/{idC}");
        detalleC.GetProperty("eventos").EnumerateArray().Select(e => e.GetProperty("tipo").GetString())
            .Should().Contain(["Correccion", "Reproceso"]);
        detalleC.GetProperty("cuerpo").GetString().Should().Contain("NOEXISTE-12345", "el cuerpo recibido no cambia con la corrección");

        // 9. Los webhooks: facturada y avisada de la primera, firmados con el secreto del webhook; el integrador los verifica.
        var detalleA = await InventarioE2E.GetAsync(http, t, $"/api/integraciones/admin/transactions/{idA}");
        var entregas = detalleA.GetProperty("webhooks").EnumerateArray().ToList();
        entregas.Select(e => e.GetProperty("evento").GetString()).Should().Contain(["transaccion.facturada", "transaccion.avisada"]);
        foreach (var entrega in entregas)
        {
            var resultado = await conductor.EnviarComoProcesoAsync(coop.TenantPublicId, Origen,
                new DeliverInboundWebhookCommand(entrega.GetProperty("publicId").GetGuid()));
            resultado.IsSuccess.Should().BeTrue();
            resultado.Value.Estado.Should().Be("Entregado");
        }
        var recibidos = fx.Proveedor.Solicitudes.Where(s => s.Url.ToString() == UrlDelWebhook).ToList();
        recibidos.Should().NotBeEmpty();
        foreach (var s in recibidos)
        {
            FirmaDeWebhook.Verificar(secretoDelWebhook, s.Cabeceras[FirmaDeWebhook.Cabecera], s.Cuerpo!, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5))
                .Should().BeTrue("el integrador verifica la firma con su secreto");
            FirmaDeWebhook.Verificar(secretoDelWebhook, s.Cabeceras[FirmaDeWebhook.Cabecera], s.Cuerpo! + " ", DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5))
                .Should().BeFalse("un cuerpo alterado no verifica");
            FirmaDeWebhook.Verificar(secreto, s.Cabeceras[FirmaDeWebhook.Cabecera], s.Cuerpo!, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5))
                .Should().BeFalse("el webhook se firma con su propio secreto, no con el del cliente");
            s.Cabeceras.Should().ContainKey(FirmaDeWebhook.CabeceraDeEvento);
            s.Cuerpo.Should().NotContain(secretoDelWebhook).And.NotContain(secreto);
        }

        // El reenvío de una entrega ya entregada vuelve a ponerla en fila y sale con el mismo identificador de evento.
        var facturada = entregas.First(e => e.GetProperty("evento").GetString() == "transaccion.facturada").GetProperty("publicId").GetGuid();
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, $"/api/integraciones/admin/webhooks/{facturada}/resend", new { reason = "El integrador lo perdió" });
        var reenvio = await conductor.EnviarComoProcesoAsync(coop.TenantPublicId, Origen, new DeliverInboundWebhookCommand(facturada));
        reenvio.Value.Estado.Should().Be("Entregado");
        fx.Proveedor.Solicitudes.Count(s => s.Url.ToString() == UrlDelWebhook && s.Cabeceras[FirmaDeWebhook.CabeceraDeEvento] == facturada.ToString("D"))
            .Should().Be(2);

        // 10. Ni el secreto ni el token quedan en el registro de la transacción.
        var registro = (await InventarioE2E.GetAsync(http, t, $"/api/integraciones/admin/transactions/{idA}")).ToString();
        registro.Should().NotContain(secreto).And.NotContain(token).And.NotContain(secretoDelWebhook);

        // 11. Pausar el cliente invalida el token ya emitido en la siguiente petición.
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, $"/api/integraciones/admin/clients/{cliente}/status",
            new { status = "Paused", reason = "Prueba e2e" });
        (await PagarAsync(http, token, Pago("E2E-INT-0004", "INT201", notificar: false))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static object Pago(string transactionId, string vehiculo, bool notificar, decimal valor = PrecioRadio, string? referencia = null) => new
    {
        transactionId,
        vehiculo = new { referencia = vehiculo },
        servicio = "RADIO",
        valor,
        pagadoEn = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)),
        medio = new { codigo = "PSE", referencia = referencia ?? $"PSE-{transactionId}" },
        notificarSistemaExterno = notificar,
        observacion = "Prueba e2e",
    };

    private async Task HabilitarIntegracionesAsync(HttpClient http, Guid cooperativa)
    {
        var maestro = await InventarioE2E.TokenMaestroAsync(fx, http);
        var r = await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Put, $"/api/saas/tenants/{cooperativa}/modules/INT",
            new { enabled = true, reason = "Prueba e2e de integraciones de entrada" });
        r.StatusCode.Should().Be(HttpStatusCode.NoContent, $"habilitar Integraciones de entrada: «{await r.Content.ReadAsStringAsync()}»");
        await fx.CorrerTareaAsync(cooperativa, "modulos.aprovisionar");
    }

    private async Task<Guid> ServicioDeRadioAsync(HttpClient http, string t, EscenarioDeVentas v)
    {
        await InventarioE2E.RevisarYAplicarAsync(http, t, "/api/inventory/products", InventarioE2E.Libro(
            ("Productos", ["codigo", "nombre", "tipo", "categoria", "marca", "unidadBase", "grupoContable", "tratamientoIva", "tarifaIva", "conceptoRetencion"],
                [["RADIO", "SERVICIO DE RADIO", "Service", "GENERAL", null, "UND", "ABARROTES", "Excluded", null, "COMPRAS"]])));
        var radio = (await InventarioE2E.GetAsync(http, t, "/api/inventory/products?pageSize=50")).GetProperty("items").EnumerateArray()
            .Single(p => p.GetProperty("code").GetString() == "RADIO").GetProperty("publicId").GetGuid();
        var unidad = (await InventarioE2E.GetAsync(http, t, $"/api/inventory/products/{radio}")).GetProperty("baseUnit").GetProperty("publicId").GetGuid();
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Put, $"/api/inventory/price-lists/{v.ListaGeneral}/items", new
        {
            items = new[] { new { productPublicId = radio, unitPublicId = unidad, price = PrecioRadio } }, reason = "Precio del servicio de radio",
        });

        var conector = await TransporteE2E.ConectorAsync(fx, http, "RADIOINT", "https://proveedor.example.com", TransporteE2E.DefinicionDeReferencia);
        var maestro = await InventarioE2E.TokenMaestroAsync(fx, http);
        (await InventarioE2E.EnviarAsync(http, maestro, HttpMethod.Put, $"/api/saas/connectors/{conector}/tenants/{v.Coop.TenantPublicId}",
            new { enabled = true, reason = "Prueba e2e" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await fx.CorrerTareaAsync(v.Coop.TenantPublicId, "conectores.replicar");
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Put, $"/api/core/connectors/{conector}/credentials",
            new { fields = new Dictionary<string, string> { ["username"] = "usuario-e2e", ["password"] = "clave-e2e" } });

        return (await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, "/api/transport/services",
            new { productPublicId = radio, priority = 1, connectorPublicId = conector, isActive = true })).GetProperty("publicId").GetGuid();
    }

    /// <summary>El medio «Recaudo por integración» (D-02): transferencia sin arqueo, que es lo que admite un cliente de integración.</summary>
    private static async Task<Guid> MedioDeIntegracionAsync(HttpClient http, string t, DateOnly desde)
    {
        var banco = (await InventarioE2E.GetAsync(http, t, "/api/core/banks?PageSize=500")).GetProperty("items").EnumerateArray()
            .First(b => b.GetProperty("code").GetString() == "BCOENS").GetProperty("publicId").GetGuid();
        var creado = await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, "/api/core/payment-means", new
        {
            code = "RECINTEG", name = "Recaudo por integración", displayOrder = 8, @class = "Transfer", countMethod = "None",
            bankPublicId = banco, destinationAccountNumber = "001122334466", destinationAccountType = 1,
            dianPaymentMeansCode = "47", validFrom = desde.ToString("yyyy-MM-dd"),
        });
        return creado.GetProperty("paymentMeansPublicId").GetGuid();
    }

    private static async Task VehiculoSuscritoAsync(HttpClient http, string t, Guid dueno, Guid servicio, string placa, string interno, string radio,
        DateOnly desde)
    {
        var alta = await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, "/api/transport/vehicles", new
        {
            vehicle = new { plate = placa, internalNumber = interno, radioCode = radio, joinedOn = desde.AddMonths(-1).ToString("yyyy-MM-dd") },
            ownerPersonPublicId = dueno,
        });
        await InventarioE2E.ExitoAsync(http, t, HttpMethod.Post, $"/api/transport/vehicles/{alta.GetProperty("vehiclePublicId").GetGuid()}/subscriptions",
            new { servicePublicId = servicio, from = desde.ToString("yyyy-MM-dd") });
    }

    private static async Task<int> TotalAsync(HttpClient http, string token, string filtro)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"/api/integraciones/v1/transacciones?{filtro}");
        req.Headers.Authorization = new("Bearer", token);
        var r = await http.SendAsync(req);
        var cuerpo = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(HttpStatusCode.OK, cuerpo);
        return JsonDocument.Parse(cuerpo).RootElement.GetProperty("total").GetInt32();
    }

    private static async Task<HttpResponseMessage> FormularioAsync(HttpClient http, Dictionary<string, string> campos, string? basic = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, PeticionDeIntegracionRutas.Token) { Content = new FormUrlEncodedContent(campos) };
        if (basic is not null) req.Headers.Authorization = new("Basic", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(basic)));
        return await http.SendAsync(req);
    }

    private static Task<HttpResponseMessage> TokenAsync(HttpClient http, string clientId, string secreto) =>
        http.PostAsync(PeticionDeIntegracionRutas.Token, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials", ["client_id"] = clientId, ["client_secret"] = secreto,
            ["scope"] = "pagos:registrar transacciones:consultar",
        }));

    private static async Task<string> TokenValidoAsync(HttpClient http, string clientId, string secreto)
    {
        var r = await TokenAsync(http, clientId, secreto);
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(HttpStatusCode.OK, texto);
        using var doc = JsonDocument.Parse(texto);
        doc.RootElement.GetProperty("token_type").GetString().Should().Be("Bearer");
        return doc.RootElement.GetProperty("access_token").GetString()!;
    }

    private static Task<HttpResponseMessage> PagarAsync(HttpClient http, string token, object pago)
    {
        var peticion = new HttpRequestMessage(HttpMethod.Post, PeticionDeIntegracionRutas.Prefijo + "/pagos-de-servicio") { Content = JsonContent.Create(pago) };
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http.SendAsync(peticion);
    }

    private static async Task<JsonElement> ConsultarAsync(HttpClient http, string token, string transactionId)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Get, $"{PeticionDeIntegracionRutas.Prefijo}/transacciones/{transactionId}");
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var r = await http.SendAsync(peticion);
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(HttpStatusCode.OK, texto);
        return JsonDocument.Parse(texto).RootElement.Clone();
    }

    private static async Task<Guid> PublicIdAsync(HttpClient http, string t, string transactionId)
    {
        var lista = await InventarioE2E.GetAsync(http, t, $"/api/integraciones/admin/transactions?buscar={transactionId}");
        return lista.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("transactionId").GetString() == transactionId)
            .GetProperty("publicId").GetGuid();
    }

    private static async Task ProcesarAsync(ConductorDelDespachador conductor, Guid cooperativa, Guid transaccion, string esperado, bool intentado = true)
    {
        var r = await conductor.EnviarComoProcesoAsync(cooperativa, Origen, new ProcessInboundTransactionCommand(transaccion));
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        r.Value.Intentado.Should().Be(intentado);
        r.Value.Estado.Should().Be(esperado, $"motivo: {r.Value.Codigo}");
    }

    /// <summary>Las rutas públicas de la API de integraciones (las de la API, repetidas para no depender del ensamblado de presentación).</summary>
    private static class PeticionDeIntegracionRutas
    {
        public const string Prefijo = "/api/integraciones/v1";
        public const string Token = Prefijo + "/token";
    }
}
