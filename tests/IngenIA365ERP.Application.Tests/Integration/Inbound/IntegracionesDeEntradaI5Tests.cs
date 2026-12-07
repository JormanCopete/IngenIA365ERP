using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Mensajeria;
using IngenIA365ERP.Application.Common.Integration.DeadLetters;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Integration.Inbound;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Application.Transport.Billing;
using IngenIA365ERP.Application.Transport.Notifications;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Core.Payments;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Entities.Receipts.Configuration;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Integration.Inbound;

/// <summary>
/// Feature 033, I5 (T050): los dos tipos de registro (facturación y recaudo), el recaudo por concepto vario sin factura, el cliente que no
/// admite un tipo, y los registros deterministas del pago de servicios de la app (aviso del canal y conciliación de la pasarela).
/// </summary>
public class IntegracionesDeEntradaI5Tests
{
    private static readonly DateTime Ahora = new(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();
    private readonly IDateTimeService _reloj = Substitute.For<IDateTimeService>();
    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly IArrendamientoDeEntrada _arrendamiento = Substitute.For<IArrendamientoDeEntrada>();
    private readonly IAlertas _alertas = Substitute.For<IAlertas>();
    private readonly ILectorDeParametros _parametros = Substitute.For<ILectorDeParametros>();

    public IntegracionesDeEntradaI5Tests()
    {
        _reloj.UtcNow.Returns(_ => Ahora);
        _reloj.HoyLocal.Returns(_ => DateOnly.FromDateTime(Ahora.AddHours(-5)));
        _reloj.AhoraLocal.Returns(_ => new DateTimeOffset(DateTime.SpecifyKind(Ahora.AddHours(-5), DateTimeKind.Unspecified), TimeSpan.FromHours(-5)));
        _arrendamiento.TomarAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(true);
        _alertas.LevantarAsync(Arg.Any<AlertaALevantar>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<AlertaLevantada>("Prueba.SinAlerta", "no se levanta en la prueba"));
        _parametros.LeerAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<DateOnly>(), ct: Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ValorDeParametro>("Parametros.NoExiste", "sin valor"));
    }

    // ------------------------------------------------------------ tipos de registro

    [Theory]
    [InlineData(null, InboundTransactionKind.ServicePayment)]
    [InlineData("", InboundTransactionKind.ServicePayment)]
    [InlineData("facturacion", InboundTransactionKind.ServicePayment)]
    [InlineData(" Recaudo ", InboundTransactionKind.Collection)]
    public void El_tipo_se_lee_sin_importar_mayusculas_y_por_defecto_es_facturacion(string? texto, InboundTransactionKind esperado)
    {
        TiposDeRegistro.Leer(texto).Should().Be(esperado);
        TiposDeRegistro.Mascara(esperado).Should().Be(esperado == InboundTransactionKind.Collection ? InboundKinds.Collection : InboundKinds.Invoicing);
    }

    [Fact]
    public void Un_tipo_desconocido_no_se_lee() => TiposDeRegistro.Leer("Donacion").Should().BeNull();

    [Fact]
    public async Task Un_cliente_que_solo_factura_rechaza_un_registro_de_recaudo()
    {
        var cliente = new InboundClient { ClientId = "int_solo_factura", Name = "Proveedor", AllowedKinds = InboundKinds.Invoicing };
        _db.InboundClients.Add(cliente);
        await _db.SaveChangesAsync();
        var pago = Pago("EXT-1", tipo: TiposDeRegistro.Recaudo);

        var r = await new RegisterInboundServicePaymentCommandHandler(_db, _reloj)
            .Handle(new RegisterInboundServicePaymentCommand(cliente.PublicId, pago, JsonSerializer.Serialize(pago, Json), new OrigenDeLaPeticion(null, null, null)), default);

        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be(ErroresDeIntegracionEntrada.TipoNoAdmitido("Recaudo").Code);
        (await _db.InboundTransactions.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Un_registro_de_recaudo_queda_con_su_tipo()
    {
        var cliente = new InboundClient { ClientId = "int_todo", Name = "Proveedor", AllowedKinds = InboundKinds.All };
        _db.InboundClients.Add(cliente);
        await _db.SaveChangesAsync();
        var pago = Pago("EXT-2", tipo: "recaudo");

        var r = await new RegisterInboundServicePaymentCommandHandler(_db, _reloj)
            .Handle(new RegisterInboundServicePaymentCommand(cliente.PublicId, pago, JsonSerializer.Serialize(pago, Json), new OrigenDeLaPeticion(null, null, null)), default);

        r.IsSuccess.Should().BeTrue();
        (await _db.InboundTransactions.SingleAsync()).Kind.Should().Be(InboundTransactionKind.Collection);
    }

    [Fact]
    public void La_huella_de_facturacion_no_cambia_por_decir_el_tipo()
    {
        HuellaDelPago.De(Pago("EXT-3")).Should().Be(HuellaDelPago.De(Pago("EXT-3", tipo: "Facturacion")));
        HuellaDelPago.De(Pago("EXT-3")).Should().NotBe(HuellaDelPago.De(Pago("EXT-3", tipo: "Recaudo")));
    }

    // ------------------------------------------------------------ recaudo por el procesador

    [Fact]
    public async Task Un_registro_de_recaudo_se_aplica_por_recaudo_al_concepto_del_codigo_y_al_medio_de_recaudo()
    {
        var (t, concepto, medioRecaudo, persona) = await RecaudoAsync();
        IngenIA365ERP.Application.Receipts.BankItems.LineaNoInteractiva? enviada = null;
        _sender.Send(Arg.Do<ApplyInboundCollectionCommand>(c => enviada = c.Linea), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ReciboDeEntradaDto(Guid.NewGuid(), "RC-000123")));

        var r = await Procesador().Handle(new ProcessInboundTransactionCommand(t.PublicId), default);

        r.Value.Should().Be(new ResultadoDeEntradaDto(true, "Aplicado", null));
        enviada.Should().NotBeNull();
        enviada!.PaymentMeansId.Should().Be(medioRecaudo.Id, "el medio de recaudo del cliente manda sobre el de facturación");
        enviada.PayerPersonPublicId.Should().Be(persona.PublicId);
        enviada.Parts.Should().ContainSingle(p => p.Target == ApplicationTarget.MiscConcept && p.MiscConceptPublicId == concepto.PublicId && p.Amount == 35000m);

        _db.DescartarCambios();
        var leida = await _db.InboundTransactions.SingleAsync(x => x.Id == t.Id);
        leida.Status.Should().Be(InboundTransactionStatus.Applied);
        leida.ReceiptNumber.Should().Be("RC-000123");
        leida.NoticeStatus.Should().Be(InboundNoticeStatus.NotNotified);
        leida.NoticeReason.Should().Be(MotivosDeSinAviso.PorRecaudo);
        leida.SalesDocumentPublicId.Should().BeNull("recaudo no factura");
    }

    [Fact]
    public async Task Un_recaudo_sin_concepto_queda_en_revision()
    {
        var (t, concepto, _, _) = await RecaudoAsync();
        concepto.Status = ReceiptsCatalogStatus.Inactive;
        await _db.SaveChangesAsync();

        var r = await Procesador().Handle(new ProcessInboundTransactionCommand(t.PublicId), default);

        r.Value.Codigo.Should().Be(MotivosDeRevision.ConceptoSinEquivalencia);
        await _sender.DidNotReceive().Send(Arg.Any<ApplyInboundCollectionCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Un_recaudo_sin_persona_queda_en_revision()
    {
        var (t, _, _, _) = await RecaudoAsync(documento: "999999");

        var r = await Procesador().Handle(new ProcessInboundTransactionCommand(t.PublicId), default);

        r.Value.Codigo.Should().Be(MotivosDeRevision.PagadorNoResuelto);
    }

    [Fact]
    public async Task Lo_que_recaudo_rechaza_queda_en_revision_con_su_codigo()
    {
        var (t, _, _, _) = await RecaudoAsync();
        _sender.Send(Arg.Any<ApplyInboundCollectionCommand>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ReciboDeEntradaDto>("Receipts.Concept.ThirdPartyRequired", "El concepto exige tercero."));

        var r = await Procesador().Handle(new ProcessInboundTransactionCommand(t.PublicId), default);

        r.Value.Should().Be(new ResultadoDeEntradaDto(true, "EnRevision", "Receipts.Concept.ThirdPartyRequired"));
        r.Value.Codigo.Should().Be("Receipts.Concept.ThirdPartyRequired");
    }

    // ------------------------------------------------------------ pago de servicios de la app

    [Theory]
    [InlineData(InboundTransactionKind.ServicePayment, "radio", "ABC123", "SERVICE:F:RADIO:ABC123")]
    [InlineData(InboundTransactionKind.Collection, "soat", null, "SERVICE:R:SOAT:")]
    public void La_clave_del_servicio_va_y_vuelve(InboundTransactionKind tipo, string codigo, string? vehiculo, string clave)
    {
        ClaveDeServicioDelCanal.Armar(tipo, codigo, vehiculo).Should().Be(clave);
        ClaveDeServicioDelCanal.Leer(clave).Should().Be((tipo, codigo.ToUpperInvariant(), vehiculo));
    }

    [Theory]
    [InlineData("CUOTA:123")]
    [InlineData("SERVICE:F:RADIO:")]
    [InlineData("SERVICE:X:RADIO:ABC")]
    [InlineData("SERVICE:R::ABC")]
    public void Una_clave_mal_formada_no_se_lee(string clave) => ClaveDeServicioDelCanal.Leer(clave).Should().BeNull();

    [Fact]
    public void Del_mismo_pago_salen_siempre_los_mismos_registros()
    {
        var pagador = new PagadorDelPagoDto("CC", "123456", "Ana Prueba");
        var renglones = new[]
        {
            new RenglonDeServicioDelCanalDto("SERVICE:F:RADIO:ABC123", 85000m),
            new RenglonDeServicioDelCanalDto("SERVICE:R:SOAT:", 35000m),
        };
        var aprobado = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.FromHours(-5));

        var a = RegistrosDelPagoDelCanal.Armar("CNL261203A1B2", aprobado, "AUT9", pagador, renglones);
        var b = RegistrosDelPagoDelCanal.Armar("CNL261203A1B2", aprobado, "AUT9", pagador, renglones);

        a.Should().HaveCount(2);
        a.Select(HuellaDelPago.De).Should().Equal(b.Select(HuellaDelPago.De));
        a[0].TransactionId.Should().Be("CNL261203A1B2-1");
        a[0].Tipo.Should().Be(TiposDeRegistro.Facturacion);
        a[0].Vehiculo!.Referencia.Should().Be("ABC123");
        a[1].TransactionId.Should().Be("CNL261203A1B2-2");
        a[1].Tipo.Should().Be(TiposDeRegistro.Recaudo);
        a[1].Vehiculo.Should().BeNull();
        a[1].Medio!.Referencia.Should().Be("CNL261203A1B2 · AUT9");
    }

    [Fact]
    public void El_aviso_del_canal_exige_claves_de_servicio_pesos_enteros_y_que_cuadre()
    {
        var v = new RegisterChannelServicePaymentNoticeCommandValidator();
        var bien = new RegisterChannelServicePaymentNoticeCommand(Guid.NewGuid(), "CNL261203A1B2", 120000m, Ahora, null,
            [new("SERVICE:F:RADIO:ABC123", 85000m), new("SERVICE:R:SOAT:", 35000m)]);
        v.Validate(bien).IsValid.Should().BeTrue();
        v.Validate(bien with { Total = 100000m }).IsValid.Should().BeFalse();
        v.Validate(bien with { Items = [new("CUOTA:1", 120000m)] }).IsValid.Should().BeFalse();
        v.Validate(bien with { Total = 120000.5m, Items = [new("SERVICE:F:RADIO:ABC123", 120000.5m)] }).IsValid.Should().BeFalse();
    }

    // ------------------------------------------------------------ apoyo

    private ProcessInboundTransactionCommandHandler Procesador() => new(
        _db, _sender, new FacturasDeServicios(_db), Substitute.For<IReferenciaDeLineaDeVenta>(),
        new EmisionDeSolicitudDeConector(_db, new EmisorDeMensajes(_db, Substitute.For<IActorActual>(), _reloj), new FacturasDeServicios(_db), _reloj,
            NullLogger<EmisionDeSolicitudDeConector>.Instance, _parametros),
        new ContextoDeAvisoEntrante(), _arrendamiento, new TopeDeIntentos(_parametros, _reloj), _alertas, _reloj,
        NullLogger<ProcessInboundTransactionCommandHandler>.Instance);

    private static PagoDeServicioDto Pago(string id, string? tipo = null, string? documento = "123456", decimal valor = 85000m)
    {
        var recaudo = TiposDeRegistro.Leer(tipo) == InboundTransactionKind.Collection;
        return new(id, recaudo ? null : new VehiculoDelPagoDto("ABC123", null), recaudo ? "SOAT" : "RADIO", valor, new DateTimeOffset(2026, 12, 3, 9, 15, 0, TimeSpan.FromHours(-5)), new MedioDelPagoDto("PSE", "PSE-1"),
            new PagadorDelPagoDto("CC", documento, "Ana Prueba"), false, "Diciembre", tipo);
    }

    private async Task<(InboundTransaction T, MiscConcept Concepto, PaymentMeans MedioRecaudo, Person Persona)> RecaudoAsync(string documento = "123456")
    {
        var persona = new Person { IdType = "CC", FirstName = "Ana", LastName = "Prueba", TaxId = "123456", Status = "A", CreatedBy = "test" };
        _db.People.Add(persona);
        _db.Branches.Add(new Branch { Name = "Principal", CreatedBy = "test" });
        var concepto = new MiscConcept { Code = "SOAT", Name = "SOAT", Direction = MiscConceptDirection.Income, Status = ReceiptsCatalogStatus.Active };
        _db.MiscConcepts.Add(concepto);
        var medioFactura = new PaymentMeans { Code = "INTEG", Name = "Recaudo por integración", IsActive = true };
        var medioRecaudo = new PaymentMeans { Code = "INTREC", Name = "Recaudo por integración (conceptos)", IsActive = true };
        _db.PaymentMeans.AddRange(medioFactura, medioRecaudo);
        await _db.SaveChangesAsync();
        var cliente = new InboundClient
        {
            ClientId = "int_recaudo", Name = "Proveedor", AllowedKinds = InboundKinds.All, PaymentMeansId = medioFactura.Id,
            CollectionPaymentMeansId = medioRecaudo.Id,
        };
        _db.InboundClients.Add(cliente);
        await _db.SaveChangesAsync();

        var pago = Pago("REC-1", tipo: TiposDeRegistro.Recaudo, documento: documento, valor: 35000m);
        var t = new InboundTransaction
        {
            InboundClientId = cliente.Id, ExternalTransactionId = "REC-1", Kind = InboundTransactionKind.Collection,
            PayloadJson = JsonSerializer.Serialize(pago, Json), PayloadSha256 = new string('b', 64), ReceivedAt = Ahora.AddMinutes(-1),
            NextAttemptAt = Ahora.AddMinutes(-1),
        };
        _db.InboundTransactions.Add(t);
        await _db.SaveChangesAsync();
        return (t, concepto, medioRecaudo, persona);
    }
}
