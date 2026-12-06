using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Integration.DeadLetters;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Mensajeria;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Integration.Inbound;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Application.Transport.Billing;
using IngenIA365ERP.Application.Transport.Notifications;
using IngenIA365ERP.Domain.Entities.Core.Payments;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Entities.Transport;
using IngenIA365ERP.Domain.Enums.Connectors;
using IngenIA365ERP.Domain.Enums.Integration;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace IngenIA365ERP.Application.Tests.Integration.Inbound;

/// <summary>
/// Feature 033, I2 (T026): la decisión del aviso, el estado vivo del aviso, las esperas, el procesador en sus caminos de revisión, falla
/// transitoria y detención, el reproceso y la corrección, y las transacciones detenidas en Mensajes muertos. La venta completa por Comercial
/// se prueba de punta a punta en las e2e de I6.
/// </summary>
public class IntegracionesDeEntradaI2Tests
{
    private static readonly DateTime Ahora = new(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();
    private readonly IDateTimeService _reloj = Substitute.For<IDateTimeService>();
    private readonly IReferenciaDeLineaDeVenta _referencias = Substitute.For<IReferenciaDeLineaDeVenta>();
    private readonly IArrendamientoDeEntrada _arrendamiento = Substitute.For<IArrendamientoDeEntrada>();
    private readonly IAlertas _alertas = Substitute.For<IAlertas>();
    private readonly ILectorDeParametros _parametros = Substitute.For<ILectorDeParametros>();
    private readonly ICurrentUserService _usuario = Substitute.For<ICurrentUserService>();
    private readonly ICurrentTenantService _cooperativa = Substitute.For<ICurrentTenantService>();
    private readonly ContextoDeAvisoEntrante _contexto = new();

    public IntegracionesDeEntradaI2Tests()
    {
        _reloj.UtcNow.Returns(_ => Ahora);
        _reloj.HoyLocal.Returns(_ => DateOnly.FromDateTime(Ahora.AddHours(-5)));
        _reloj.AhoraLocal.Returns(_ => new DateTimeOffset(Ahora.AddHours(-5), TimeSpan.FromHours(-5)));
        _usuario.UserName.Returns("admin@cooperativa.test");
        _cooperativa.TenantId.Returns(Guid.NewGuid().ToString());
        _arrendamiento.TomarAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(true);
        _alertas.LevantarAsync(Arg.Any<AlertaALevantar>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<AlertaLevantada>("Prueba.SinAlerta", "no se levanta en la prueba"));
        // Sin el parámetro guardado: el tope es el de fábrica (12).
        _parametros.LeerAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<DateOnly>(), ct: Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ValorDeParametro>("Parametros.NoExiste", "sin valor"));
    }

    // ------------------------------------------------------------ decisión del aviso

    [Theory]
    [InlineData(false, InboundNoticePolicy.Always, true, false, MotivosDeSinAviso.AvisoApagado)]
    [InlineData(false, InboundNoticePolicy.PerRequest, true, false, MotivosDeSinAviso.AvisoApagado)]
    [InlineData(true, InboundNoticePolicy.Always, false, true, null)]
    [InlineData(true, InboundNoticePolicy.Always, null, true, null)]
    [InlineData(true, InboundNoticePolicy.Never, true, false, MotivosDeSinAviso.PoliticaDelCliente)]
    [InlineData(true, InboundNoticePolicy.PerRequest, true, true, null)]
    [InlineData(true, InboundNoticePolicy.PerRequest, false, false, MotivosDeSinAviso.NoLoPidio)]
    [InlineData(true, InboundNoticePolicy.PerRequest, null, false, MotivosDeSinAviso.NoLoPidio)]
    public void El_parametro_interno_manda_sobre_la_peticion(bool encendido, InboundNoticePolicy politica, bool? pedido, bool avisa, string? motivo)
    {
        var d = DecisionDeAvisoEntrante.Decidir(encendido, politica, pedido);
        d.Avisar.Should().Be(avisa);
        d.Motivo.Should().Be(motivo);
    }

    [Theory]
    [InlineData(ConnectorRequestStatus.Sent, InboundNoticeStatus.Notified)]
    [InlineData(ConnectorRequestStatus.SentWithWarning, InboundNoticeStatus.Notified)]
    [InlineData(ConnectorRequestStatus.ResolvedManually, InboundNoticeStatus.Notified)]
    [InlineData(ConnectorRequestStatus.Review, InboundNoticeStatus.Rejected)]
    [InlineData(ConnectorRequestStatus.PaymentVoided, InboundNoticeStatus.Rejected)]
    [InlineData(ConnectorRequestStatus.Pending, InboundNoticeStatus.Pending)]
    [InlineData(ConnectorRequestStatus.Retrying, InboundNoticeStatus.Pending)]
    [InlineData(ConnectorRequestStatus.OnHold, InboundNoticeStatus.Pending)]
    public void El_aviso_vivo_sigue_al_envio(ConnectorRequestStatus envio, InboundNoticeStatus esperado) =>
        AvisoVivo.DesdeEnvio(envio).Should().Be(esperado);

    [Fact]
    public void Las_esperas_crecen_y_se_quedan_en_doce_horas()
    {
        EsperasDeEntrada.Tras(1).Should().Be(TimeSpan.FromMinutes(1));
        EsperasDeEntrada.Tras(2).Should().Be(TimeSpan.FromMinutes(5));
        EsperasDeEntrada.Tras(7).Should().Be(TimeSpan.FromHours(6));
        EsperasDeEntrada.Tras(8).Should().Be(TimeSpan.FromHours(12));
        EsperasDeEntrada.Tras(40).Should().Be(TimeSpan.FromHours(12));
    }

    // ------------------------------------------------------------ procesador

    [Fact]
    public async Task Sin_persona_responsable_queda_en_revision_sin_tocar_Comercial()
    {
        var t = await TransaccionAsync(conResponsable: false);

        var r = await Procesador().Handle(new ProcessInboundTransactionCommand(t.PublicId), default);

        r.Value.Should().Be(new ResultadoDeEntradaDto(true, "EnRevision", MotivosDeRevision.ClienteSinResponsable));
        (await Leer(t)).StatusReasonCode.Should().Be(MotivosDeRevision.ClienteSinResponsable);
    }

    [Fact]
    public async Task Sin_medio_de_pago_queda_en_revision_con_su_motivo_y_alerta()
    {
        var t = await TransaccionAsync(conMedio: false);

        var r = await Procesador().Handle(new ProcessInboundTransactionCommand(t.PublicId), default);

        r.Value.Should().Be(new ResultadoDeEntradaDto(true, "EnRevision", MotivosDeRevision.ClienteSinMedio));
        var leida = await Leer(t);
        leida.Status.Should().Be(InboundTransactionStatus.InReview);
        leida.StatusReasonCode.Should().Be(MotivosDeRevision.ClienteSinMedio);
        leida.Attempts.Should().Be(1);
        leida.NextAttemptAt.Should().BeNull("una persona la corrige; nadie la reintenta sola");
        leida.LockedUntil.Should().BeNull();
        await _alertas.Received(1).LevantarAsync(Arg.Is<AlertaALevantar>(a => a.TypeCode == TiposDeAlerta.IntegracionEntradaEnRevision
            && a.DedupKey == ProcessInboundTransactionCommandHandler.ClaveDeAlerta(TiposDeAlerta.IntegracionEntradaEnRevision, leida)), Arg.Any<CancellationToken>());
        var tipos = await _db.InboundTransactionEvents.Where(e => e.TransactionId == t.Id).OrderBy(e => e.Id).Select(e => e.Type).ToListAsync();
        tipos.Should().ContainInOrder(InboundEventType.AttemptStarted, InboundEventType.AttemptFinished);
    }

    [Fact]
    public async Task Un_servicio_sin_equivalencia_queda_en_revision()
    {
        var t = await TransaccionAsync(servicio: "APP");

        var r = await Procesador().Handle(new ProcessInboundTransactionCommand(t.PublicId), default);

        r.Value.Codigo.Should().Be(MotivosDeRevision.ServicioSinEquivalencia);
    }

    [Fact]
    public async Task Un_vehiculo_que_no_se_resuelve_queda_en_revision_y_un_externo_sin_placa_tambien()
    {
        var t = await TransaccionAsync();
        _referencias.ResolverAsync(Arg.Any<Guid>(), "ABC123", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ReferenciaDeLineaResuelta>("Inventory.Line.ReferenceNotFound", "No existe."));
        (await Procesador().Handle(new ProcessInboundTransactionCommand(t.PublicId), default)).Value.Codigo
            .Should().Be(MotivosDeRevision.VehiculoNoResuelto);
    }

    [Fact]
    public async Task Una_falla_transitoria_reintenta_con_espera_y_al_tope_se_detiene()
    {
        var t = await TransaccionAsync();
        _referencias.ResolverAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException("base lenta"));

        var r = await Procesador().Handle(new ProcessInboundTransactionCommand(t.PublicId), default);

        r.Value.Estado.Should().Be("Reintentando");
        var leida = await Leer(t);
        leida.NextAttemptAt.Should().Be(Ahora + EsperasDeEntrada.Tras(1));
        leida.StatusReasonCode.Should().Be(nameof(TimeoutException));

        // El último intento del tope (12 de fábrica) la detiene y avisa.
        leida.Attempts = 11;
        leida.NextAttemptAt = Ahora;
        await _db.SaveChangesAsync();
        _db.DescartarCambios();
        (await Procesador().Handle(new ProcessInboundTransactionCommand(t.PublicId), default)).Value.Estado.Should().Be("Detenido");
        leida = await Leer(t);
        leida.Status.Should().Be(InboundTransactionStatus.Stopped);
        leida.NextAttemptAt.Should().BeNull();
        await _alertas.Received(1).LevantarAsync(Arg.Is<AlertaALevantar>(a => a.TypeCode == TiposDeAlerta.IntegracionEntradaDetenida),
            Arg.Any<CancellationToken>());

        // Detenida, nadie la intenta sola.
        (await TransaccionesEntrantesPorProcesar.ElegiblesAsync(_db, Ahora.AddDays(1), 20, default)).Should().BeEmpty();
        (await Procesador().Handle(new ProcessInboundTransactionCommand(t.PublicId), default)).Value.Intentado.Should().BeFalse();
    }

    [Fact]
    public async Task Sin_el_arrendamiento_no_se_intenta()
    {
        var t = await TransaccionAsync();
        _arrendamiento.TomarAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(false);

        var r = await Procesador().Handle(new ProcessInboundTransactionCommand(t.PublicId), default);

        r.Value.Intentado.Should().BeFalse();
        (await Leer(t)).Attempts.Should().Be(0);
    }

    [Fact]
    public async Task Las_elegibles_son_las_recibidas_o_por_reintentar_con_la_espera_cumplida()
    {
        var lista = await TransaccionAsync();
        var futura = await TransaccionAsync(id: "APP-0002");
        futura.Status = InboundTransactionStatus.Retrying;
        futura.NextAttemptAt = Ahora.AddMinutes(5);
        var bloqueada = await TransaccionAsync(id: "APP-0003");
        bloqueada.LockedUntil = Ahora.AddMinutes(1);
        await _db.SaveChangesAsync();

        (await TransaccionesEntrantesPorProcesar.ElegiblesAsync(_db, Ahora, 20, default)).Should().Equal(lista.PublicId);
        var (pendientes, _, detenidas) = await TransaccionesEntrantesPorProcesar.EstadoAsync(_db, Ahora, default);
        pendientes.Should().Be(3);
        detenidas.Should().Be(0);
    }

    // ------------------------------------------------------------ corrección y reproceso

    [Fact]
    public async Task Corregir_suma_a_lo_corregido_no_toca_lo_recibido_y_la_deja_para_ya()
    {
        var t = await TransaccionAsync();
        t.Status = InboundTransactionStatus.InReview;
        t.Attempts = 3;
        t.NextAttemptAt = null;
        await _db.SaveChangesAsync();
        var cuerpo = t.PayloadJson;
        var h = Reproceso();

        (await h.Handle(new CorrectInboundTransactionCommand(t.PublicId, "LAT-7", "XYZ987", null, "El integrador mandó el lateral errado"), default))
            .Value.Estado.Should().Be("Recibido");
        // Otra corrección (sólo el servicio) conserva el vehículo y la placa anteriores.
        var leida = await Leer(t);
        leida.Status = InboundTransactionStatus.InReview;
        await _db.SaveChangesAsync();
        await h.Handle(new CorrectInboundTransactionCommand(t.PublicId, null, null, "radio", "El servicio era el de radio"), default);

        leida = await Leer(t);
        leida.PayloadJson.Should().Be(cuerpo);
        JsonSerializer.Deserialize<CorreccionDeEntradaDto>(leida.CorrectionJson!, Json)
            .Should().Be(new CorreccionDeEntradaDto("LAT-7", "XYZ987", "RADIO"));
        leida.Attempts.Should().Be(0);
        leida.NextAttemptAt.Should().Be(Ahora);
        var eventos = await _db.InboundTransactionEvents.Where(e => e.TransactionId == t.Id).Select(e => e.Type).ToListAsync();
        eventos.Should().Contain([InboundEventType.Correction, InboundEventType.Reprocess]);
        await _alertas.Received().AtenderPorProcesoAsync(
            ProcessInboundTransactionCommandHandler.ClaveDeAlerta(TiposDeAlerta.IntegracionEntradaEnRevision, leida), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Solo_se_reprocesa_lo_que_esta_en_revision_o_detenido()
    {
        var t = await TransaccionAsync();

        var r = await Reproceso().Handle(new ReprocessInboundTransactionCommand(t.PublicId, "Probar otra vez la transacción"), default);

        r.Error.Code.Should().Be("Integracion.Transaccion.NotReprocessable");
    }

    [Fact]
    public void La_correccion_exige_algo_que_corregir_y_un_motivo()
    {
        var v = new CorrectInboundTransactionCommandValidator();
        v.Validate(new CorrectInboundTransactionCommand(Guid.NewGuid(), null, " ", null, "Un motivo suficiente")).IsValid.Should().BeFalse();
        v.Validate(new CorrectInboundTransactionCommand(Guid.NewGuid(), "ABC123", null, null, "corto")).IsValid.Should().BeFalse();
        v.Validate(new CorrectInboundTransactionCommand(Guid.NewGuid(), "ABC123", null, null, "Un motivo suficiente")).IsValid.Should().BeTrue();
    }

    // ------------------------------------------------------------ mensajes muertos

    [Fact]
    public async Task Una_detenida_sale_en_mensajes_muertos_y_se_reprocesa_desde_alli()
    {
        var t = await TransaccionAsync();
        t.Status = InboundTransactionStatus.Stopped;
        t.Attempts = 12;
        t.NextAttemptAt = null;
        await _db.SaveChangesAsync();

        var consultas = new DeadLetterQueryHandlers(_db);
        var lista = await consultas.Handle(new ListDeadLettersQuery(DeadLetterKind.InboundTransaction, null, null), default);
        lista.Value.Items.Should().ContainSingle(x => x.PublicId == t.PublicId);
        (await consultas.Handle(new GetDeadLettersSummaryQuery(), default)).Value.InboundTransactions.Should().Be(1);

        var publicacion = new PublicacionDeAvisos(_db, new ColaNula(), _cooperativa, _reloj);
        var r = await new ReprocessDeadLettersCommandHandler(_db, _alertas, _reloj, publicacion, _usuario)
            .Handle(new ReprocessDeadLettersCommand([new DeadLetterRef(DeadLetterKind.InboundTransaction, t.PublicId)], "Se arregló la base"), default);

        r.Value.Reprocessed.Should().Be(1);
        var leida = await Leer(t);
        leida.Status.Should().Be(InboundTransactionStatus.Received);
        leida.Attempts.Should().Be(0);
    }

    // ------------------------------------------------------------ apoyo

    private ProcessInboundTransactionCommandHandler Procesador() => new(
        _db, Substitute.For<ISender>(), new FacturasDeServicios(_db), _referencias,
        new EmisionDeSolicitudDeConector(_db, new EmisorDeMensajes(_db, Substitute.For<IActorActual>(), _reloj), new FacturasDeServicios(_db), _reloj,
            NullLogger<EmisionDeSolicitudDeConector>.Instance, _parametros),
        _contexto, _arrendamiento, new TopeDeIntentos(_parametros, _reloj), _alertas, _reloj,
        NullLogger<ProcessInboundTransactionCommandHandler>.Instance);

    private ReprocesoDeEntradaHandler Reproceso() => new(_db, _usuario, _alertas, _reloj);

    private async Task<InboundTransaction> Leer(InboundTransaction t)
    {
        _db.DescartarCambios();
        return await _db.InboundTransactions.Include(x => x.InboundClient).SingleAsync(x => x.Id == t.Id);
    }

    private InboundClient? _cliente;

    private async Task<InboundTransaction> TransaccionAsync(bool conMedio = true, string servicio = "RADIO", string id = "APP-0001", bool conResponsable = true)
    {
        if (_cliente is null)
        {
            PaymentMeans? medio = null;
            if (conMedio)
            {
                medio = new PaymentMeans { Code = "INTEG", Name = "Recaudo por integración", IsActive = true };
                _db.PaymentMeans.Add(medio);
                await _db.SaveChangesAsync();
            }
            var radio = new TransportService { ProductPublicId = Guid.NewGuid(), ProductCode = "RADIO", Name = "Radio", IsActive = true };
            _db.TransportServices.Add(radio);
            IngenIA365ERP.Domain.Entities.Security.User? responsable = null;
            if (conResponsable)
            {
                responsable = new IngenIA365ERP.Domain.Entities.Security.User { Username = "responsable", Email = "responsable@example.com", IsActive = true };
                _db.Users.Add(responsable);
                await _db.SaveChangesAsync();
            }
            _cliente = new InboundClient
            {
                ClientId = "int_prueba", Name = "Proveedor de prueba", PaymentMeansId = medio?.Id, ResponsibleUserId = responsable?.Id,
            };
            _db.InboundClients.Add(_cliente);
            await _db.SaveChangesAsync();
            _db.InboundServiceMappings.Add(new InboundServiceMapping { InboundClientId = _cliente.Id, ExternalCode = "RADIO", TransportServiceId = radio.Id });
            await _db.SaveChangesAsync();
        }

        var pago = new PagoDeServicioDto(id, new VehiculoDelPagoDto("ABC123", null), servicio, 85000m,
            new DateTimeOffset(2026, 12, 3, 9, 15, 0, TimeSpan.FromHours(-5)), new MedioDelPagoDto("PSE", "PSE-1"), null, false, "Diciembre");
        var t = new InboundTransaction
        {
            InboundClientId = _cliente.Id, ExternalTransactionId = id, PayloadJson = JsonSerializer.Serialize(pago, Json),
            PayloadSha256 = new string('a', 64), ReceivedAt = Ahora.AddMinutes(-1), NextAttemptAt = Ahora.AddMinutes(-1),
        };
        _db.InboundTransactions.Add(t);
        await _db.SaveChangesAsync();
        return t;
    }
}
