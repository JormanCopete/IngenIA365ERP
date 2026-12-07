using FluentAssertions;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Core.Connectors;
using IngenIA365ERP.Application.Integration.Inbound;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Core.Connectors;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Entities.Transport;
using IngenIA365ERP.Domain.Enums.Connectors;
using IngenIA365ERP.Domain.Enums.Integration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Integration.Inbound;

/// <summary>
/// Feature 033, I4 (T041): la firma del webhook con un vector fijo (el mismo del manual del integrador), las esperas, cuándo se encola, la
/// entrega (éxito, reintento, tope y dirección bloqueada), el reenvío y la confirmación del aviso que dispara <c>transaccion.avisada</c>.
/// </summary>
public class IntegracionesDeEntradaI4Tests
{
    private static readonly DateTime Ahora = new(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc);
    private const string Secreto = "whsec_prueba";
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();
    private readonly IDateTimeService _reloj = Substitute.For<IDateTimeService>();
    private readonly IEjecutorDeConector _http = Substitute.For<IEjecutorDeConector>();
    private readonly IArrendamientoDeWebhook _arrendamiento = Substitute.For<IArrendamientoDeWebhook>();
    private readonly ICurrentUserService _usuario = Substitute.For<ICurrentUserService>();
    private readonly ProtectorDeSecretosDeWebhook _protector;

    public IntegracionesDeEntradaI4Tests()
    {
        _reloj.UtcNow.Returns(_ => Ahora);
        _usuario.UserName.Returns("admin@cooperativa.test");
        _arrendamiento.TomarAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(true);
        var cooperativa = Substitute.For<ICurrentTenantService>();
        cooperativa.TenantId.Returns("coop-prueba");
        _protector = new ProtectorDeSecretosDeWebhook(new EphemeralDataProtectionProvider(), cooperativa);
    }

    // ------------------------------------------------------------ firma

    [Fact]
    public void La_firma_es_el_hmac_del_tiempo_y_el_cuerpo_con_el_vector_del_manual()
    {
        FirmaDeWebhook.Firmar(Secreto, 1764774904, """{"evento":"prueba"}""")
            .Should().Be("t=1764774904,v1=fec0dd79a9f9be21a31d21078ddfadc5dba59fea320580d0d180a5ec261b23cf");
    }

    [Fact]
    public void Verificar_acepta_la_firma_y_rechaza_cuerpo_cambiado_secreto_ajeno_o_tiempo_viejo()
    {
        const string cuerpo = """{"evento":"prueba"}""";
        var cabecera = FirmaDeWebhook.Firmar(Secreto, 1764774904, cuerpo);
        var cuando = DateTimeOffset.FromUnixTimeSeconds(1764774904 + 60);
        var tolerancia = TimeSpan.FromMinutes(5);

        FirmaDeWebhook.Verificar(Secreto, cabecera, cuerpo, cuando, tolerancia).Should().BeTrue();
        FirmaDeWebhook.Verificar(Secreto, cabecera, cuerpo + " ", cuando, tolerancia).Should().BeFalse();
        FirmaDeWebhook.Verificar("otro", cabecera, cuerpo, cuando, tolerancia).Should().BeFalse();
        FirmaDeWebhook.Verificar(Secreto, cabecera, cuerpo, cuando.AddMinutes(10), tolerancia).Should().BeFalse();
        FirmaDeWebhook.Verificar(Secreto, "v1=abc", cuerpo, cuando, tolerancia).Should().BeFalse();
    }

    [Fact]
    public void Las_esperas_van_de_un_minuto_a_un_dia_y_despues_no_hay_mas()
    {
        EsperasDeWebhook.Tras(1).Should().Be(TimeSpan.FromMinutes(1));
        EsperasDeWebhook.Tras(3).Should().Be(TimeSpan.FromMinutes(30));
        EsperasDeWebhook.Tras(7).Should().Be(TimeSpan.FromHours(24));
        EsperasDeWebhook.Tras(8).Should().BeNull();
        EsperasDeWebhook.MaximoDeIntentos.Should().Be(8);
    }

    // ------------------------------------------------------------ cuándo se encola

    [Fact]
    public async Task Cambiar_a_un_estado_que_avisa_encola_solo_si_el_cliente_esta_suscrito_y_tiene_secreto()
    {
        var t = await TransaccionAsync(InboundWebhookEvents.Invoiced | InboundWebhookEvents.Stopped);

        RegistroDeEntrada.CambiarEstado(_db, t, InboundTransactionStatus.InReview, Ahora);
        RegistroDeEntrada.CambiarEstado(_db, t, InboundTransactionStatus.Invoiced, Ahora);
        RegistroDeEntrada.CambiarEstado(_db, t, InboundTransactionStatus.Retrying, Ahora);
        await _db.SaveChangesAsync();

        var entregas = await _db.InboundWebhookDeliveries.ToListAsync();
        entregas.Should().ContainSingle().Which.EventType.Should().Be(EventosDeWebhook.Facturada);
        entregas[0].Status.Should().Be(InboundWebhookStatus.Pending);
        entregas[0].NextAttemptAt.Should().Be(Ahora);
    }

    [Fact]
    public async Task Sin_secreto_de_firma_no_se_encola()
    {
        var t = await TransaccionAsync(InboundWebhookEvents.All, conSecreto: false);
        RegistroDeEntrada.CambiarEstado(_db, t, InboundTransactionStatus.Invoiced, Ahora);
        await _db.SaveChangesAsync();
        (await _db.InboundWebhookDeliveries.CountAsync()).Should().Be(0);
    }

    // ------------------------------------------------------------ entrega

    [Fact]
    public async Task Una_entrega_aceptada_queda_entregada_firmada_con_el_secreto_y_con_su_evento()
    {
        var entrega = await EntregaAsync();
        SolicitudHttp? enviada = null;
        _http.EjecutarAsync(Arg.Do<SolicitudHttp>(s => enviada = s), Arg.Any<CancellationToken>()).Returns(new RespuestaHttp(204, "", 35));

        var r = await Entregador().Handle(new DeliverInboundWebhookCommand(entrega.PublicId), default);

        r.Value.Estado.Should().Be("Entregado");
        var leida = await LeerAsync(entrega);
        leida.Status.Should().Be(InboundWebhookStatus.Delivered);
        leida.Attempts.Should().Be(1);
        leida.DeliveredAt.Should().Be(Ahora);
        enviada!.Url.Should().Be(new Uri("https://integrador.example/webhooks/erp"));
        enviada.SegundosDeEspera.Should().Be(10);
        enviada.Cabeceras[FirmaDeWebhook.CabeceraDeEvento].Should().Be(entrega.PublicId.ToString("D"));
        FirmaDeWebhook.Verificar(Secreto, enviada.Cabeceras[FirmaDeWebhook.Cabecera], enviada.Cuerpo!, new DateTimeOffset(Ahora), TimeSpan.FromMinutes(5))
            .Should().BeTrue();
        enviada.Cuerpo.Should().Contain("\"evento\":\"transaccion.facturada\"").And.Contain("\"transactionId\":\"APP-0001\"")
            .And.Contain("/api/integraciones/v1/transacciones/APP-0001");
        (await _db.InboundTransactionEvents.CountAsync(e => e.Type == InboundEventType.WebhookAttempt && e.Outcome == "Entregado")).Should().Be(1);
    }

    [Fact]
    public async Task Un_rechazo_reintenta_con_espera_y_al_octavo_intento_queda_fallida()
    {
        var entrega = await EntregaAsync();
        _http.EjecutarAsync(Arg.Any<SolicitudHttp>(), Arg.Any<CancellationToken>()).Returns(new RespuestaHttp(500, "caído", 40));

        await Entregador().Handle(new DeliverInboundWebhookCommand(entrega.PublicId), default);
        var leida = await LeerAsync(entrega);
        leida.Status.Should().Be(InboundWebhookStatus.Pending);
        leida.Attempts.Should().Be(1);
        leida.LastHttpStatus.Should().Be(500);
        leida.NextAttemptAt.Should().Be(Ahora.AddMinutes(1));

        leida.Attempts = 7;
        leida.NextAttemptAt = Ahora;
        await _db.SaveChangesAsync();
        await Entregador().Handle(new DeliverInboundWebhookCommand(entrega.PublicId), default);
        leida = await LeerAsync(entrega);
        leida.Status.Should().Be(InboundWebhookStatus.Failed);
        leida.Attempts.Should().Be(8);
        leida.NextAttemptAt.Should().BeNull();
    }

    [Fact]
    public async Task Una_direccion_bloqueada_no_se_reintenta()
    {
        var entrega = await EntregaAsync();
        _http.EjecutarAsync(Arg.Any<SolicitudHttp>(), Arg.Any<CancellationToken>())
            .Returns(new RespuestaHttp(0, null, 3, "La dirección resolvió a una red interna.", DireccionBloqueada: true));

        await Entregador().Handle(new DeliverInboundWebhookCommand(entrega.PublicId), default);

        (await LeerAsync(entrega)).Status.Should().Be(InboundWebhookStatus.Failed);
    }

    [Fact]
    public async Task Sin_el_arrendamiento_no_se_intenta()
    {
        var entrega = await EntregaAsync();
        _arrendamiento.TomarAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(false);

        var r = await Entregador().Handle(new DeliverInboundWebhookCommand(entrega.PublicId), default);

        r.Value.Intentado.Should().BeFalse();
        await _http.DidNotReceive().EjecutarAsync(Arg.Any<SolicitudHttp>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Las_elegibles_son_las_pendientes_vencidas_y_libres()
    {
        var vencida = await EntregaAsync();
        var futura = await EntregaAsync();
        futura.NextAttemptAt = Ahora.AddMinutes(5);
        var tomada = await EntregaAsync();
        tomada.LockedUntil = Ahora.AddMinutes(1);
        await _db.SaveChangesAsync();

        (await ColaDeWebhooks.ElegiblesAsync(_db, Ahora, 10, default)).Should().Equal(vencida.PublicId);
    }

    // ------------------------------------------------------------ reenvío

    [Fact]
    public async Task Reenviar_vuelve_a_poner_en_fila_una_fallida_con_el_mismo_evento_y_no_una_pendiente()
    {
        var entrega = await EntregaAsync();
        var handler = new ResendInboundWebhookCommandHandler(_db, _usuario, _reloj);

        (await handler.Handle(new ResendInboundWebhookCommand(entrega.PublicId, "El integrador ya está arriba"), default))
            .Error.Code.Should().Be("Integracion.Webhook.NotResendable");

        entrega.Status = InboundWebhookStatus.Failed;
        entrega.Attempts = 8;
        entrega.NextAttemptAt = null;
        await _db.SaveChangesAsync();
        (await handler.Handle(new ResendInboundWebhookCommand(entrega.PublicId, "El integrador ya está arriba"), default)).IsSuccess.Should().BeTrue();

        var leida = await LeerAsync(entrega);
        leida.Status.Should().Be(InboundWebhookStatus.Pending);
        leida.Attempts.Should().Be(0);
        leida.NextAttemptAt.Should().Be(Ahora);
        leida.PublicId.Should().Be(entrega.PublicId);
    }

    // ------------------------------------------------------------ prueba

    [Fact]
    public async Task La_prueba_exige_url_y_secreto_y_devuelve_lo_que_respondio_el_integrador()
    {
        var t = await TransaccionAsync(InboundWebhookEvents.All);
        _http.EjecutarAsync(Arg.Any<SolicitudHttp>(), Arg.Any<CancellationToken>()).Returns(new RespuestaHttp(200, "ok", 12));
        var handler = new SendInboundWebhookTestCommandHandler(_db, _http, _protector, _reloj);

        var r = await handler.Handle(new SendInboundWebhookTestCommand(t.InboundClient!.PublicId), default);
        r.Value.Should().Be(new PruebaDeWebhookDto(true, 200, 12, null));
        (await _db.InboundWebhookDeliveries.CountAsync()).Should().Be(0, "la prueba no deja entrega guardada");

        var sin = new InboundClient { ClientId = "int_sin", Name = "Sin webhook" };
        _db.InboundClients.Add(sin);
        await _db.SaveChangesAsync();
        (await handler.Handle(new SendInboundWebhookTestCommand(sin.PublicId), default)).Error.Code.Should().Be("Integracion.Webhook.NotConfigured");
    }

    // ------------------------------------------------------------ confirmación del aviso

    [Fact]
    public async Task Cuando_el_envio_del_conector_sale_la_transaccion_queda_avisada_y_se_encola_el_webhook()
    {
        var t = await TransaccionAsync(InboundWebhookEvents.Notified);
        var envio = new ConnectorRequest { MessagePublicId = Guid.NewGuid(), OriginRef = "x", Status = ConnectorRequestStatus.Sent };
        _db.ConnectorRequests.Add(envio);
        var cargo = new ServiceCharge { Period = "202612", NotifiedRequestPublicId = envio.PublicId };
        _db.ServiceCharges.Add(cargo);
        await _db.SaveChangesAsync();
        t.Status = InboundTransactionStatus.Invoiced;
        t.ServiceChargePublicId = cargo.PublicId;
        t.NoticeStatus = InboundNoticeStatus.Pending;
        await _db.SaveChangesAsync();

        var r = await new ConfirmInboundNoticesCommandHandler(_db, _reloj).Handle(new ConfirmInboundNoticesCommand(), default);

        r.Value.Should().Be(1);
        _db.DescartarCambios();
        (await _db.InboundTransactions.SingleAsync(x => x.Id == t.Id)).NoticeStatus.Should().Be(InboundNoticeStatus.Notified);
        (await _db.InboundWebhookDeliveries.SingleAsync()).EventType.Should().Be(EventosDeWebhook.Avisada);

        // Otra pasada no repite nada.
        (await new ConfirmInboundNoticesCommandHandler(_db, _reloj).Handle(new ConfirmInboundNoticesCommand(), default)).Value.Should().Be(0);
    }

    // ------------------------------------------------------------ apoyo

    private DeliverInboundWebhookCommandHandler Entregador() =>
        new(_db, _http, _protector, _arrendamiento, _reloj, NullLogger<DeliverInboundWebhookCommandHandler>.Instance);

    private async Task<InboundWebhookDelivery> LeerAsync(InboundWebhookDelivery e)
    {
        _db.DescartarCambios();
        return await _db.InboundWebhookDeliveries.SingleAsync(x => x.Id == e.Id);
    }

    private InboundTransaction? _transaccion;

    private async Task<InboundWebhookDelivery> EntregaAsync()
    {
        var t = _transaccion ?? await TransaccionAsync(InboundWebhookEvents.All);
        t.Status = InboundTransactionStatus.Invoiced;
        var e = new InboundWebhookDelivery
        {
            TransactionId = t.Id, EventType = EventosDeWebhook.Facturada, Status = InboundWebhookStatus.Pending, NextAttemptAt = Ahora, CreatedAt = Ahora,
        };
        _db.InboundWebhookDeliveries.Add(e);
        await _db.SaveChangesAsync();
        return e;
    }

    private async Task<InboundTransaction> TransaccionAsync(InboundWebhookEvents eventos, bool conSecreto = true)
    {
        var cliente = new InboundClient
        {
            ClientId = "int_prueba", Name = "Proveedor de prueba", WebhookUrl = "https://integrador.example/webhooks/erp", WebhookEvents = eventos,
            WebhookSecretProtected = conSecreto ? _protector.Proteger(Secreto) : null,
        };
        _db.InboundClients.Add(cliente);
        await _db.SaveChangesAsync();
        var t = new InboundTransaction
        {
            InboundClientId = cliente.Id, InboundClient = cliente, ExternalTransactionId = "APP-0001", PayloadJson = "{}",
            PayloadSha256 = new string('a', 64), ReceivedAt = Ahora.AddMinutes(-1),
        };
        _db.InboundTransactions.Add(t);
        await _db.SaveChangesAsync();
        _transaccion = t;
        return t;
    }
}
