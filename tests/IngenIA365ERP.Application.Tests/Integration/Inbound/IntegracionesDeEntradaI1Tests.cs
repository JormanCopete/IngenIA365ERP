using System.Net;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Integration.Inbound;
using IngenIA365ERP.Application.Platform.Modules;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Integration.Inbound;

/// <summary>
/// Feature 033, I1 (T012, T014, T016): secretos, permisos del token, idempotencia de la llegada y autenticación de los clientes de
/// integración contra la base administrativa.
/// </summary>
public class IntegracionesDeEntradaI1Tests
{
    private static readonly DateTime Ahora = new(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc);
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();
    private readonly TestAdminDbContext _admin = TestAdminDbContext.Create();
    private readonly IDateTimeService _reloj = Substitute.For<IDateTimeService>();
    private readonly ICurrentTenantService _cooperativa = Substitute.For<ICurrentTenantService>();
    private readonly ICurrentUserService _usuario = Substitute.For<ICurrentUserService>();
    private readonly IModulosHabilitados _modulos = Substitute.For<IModulosHabilitados>();
    private readonly Guid _tenant = Guid.NewGuid();

    public IntegracionesDeEntradaI1Tests()
    {
        _reloj.UtcNow.Returns(_ => Ahora);
        _cooperativa.TenantId.Returns(_tenant.ToString());
        _usuario.UserName.Returns("admin@cooperativa.test");
        _modulos.EstaHabilitadoAsync(_tenant, ModulosHabilitables.IntegracionesEntrada, Arg.Any<CancellationToken>()).Returns(true);
    }

    // ------------------------------------------------------------ secretos

    [Fact]
    public void El_secreto_verifica_contra_su_huella_y_no_contra_otro()
    {
        var s = SecretosDeIntegracion.Generar();
        s.Secreto.Should().StartWith("isk_").And.HaveLength(4 + 43);
        SecretosDeIntegracion.Verificar(s.Secreto, s.Sal, s.Huella).Should().BeTrue();
        SecretosDeIntegracion.Verificar(s.Secreto + "x", s.Sal, s.Huella).Should().BeFalse();
        SecretosDeIntegracion.Verificar(SecretosDeIntegracion.Generar().Secreto, s.Sal, s.Huella).Should().BeFalse();
        SecretosDeIntegracion.Verificar(null, s.Sal, s.Huella).Should().BeFalse();
        s.Huella.Should().NotContain(s.Secreto[4..], "la huella no deja ver el secreto");
    }

    [Theory]
    [InlineData(null, "203.0.113.7", true)]
    [InlineData("203.0.113.7", "203.0.113.7", true)]
    [InlineData("203.0.113.0/24", "203.0.113.200", true)]
    [InlineData("203.0.113.0/24", "198.51.100.1", false)]
    [InlineData("198.51.100.1, 203.0.113.0/28", "203.0.113.9", true)]
    [InlineData("no-es-ip", "203.0.113.7", false)]
    public void La_lista_de_ip_admite_direcciones_y_redes(string? lista, string ip, bool esperado) =>
        SecretosDeIntegracion.IpPermitida(lista, IPAddress.Parse(ip)).Should().Be(esperado);

    [Fact]
    public void Una_ip_v4_mapeada_a_v6_se_compara_como_v4() =>
        SecretosDeIntegracion.IpPermitida("203.0.113.7", IPAddress.Parse("203.0.113.7").MapToIPv6()).Should().BeTrue();

    [Fact]
    public void Los_permisos_pedidos_se_recortan_a_los_del_cliente()
    {
        AutenticacionDeClientes.Recortar(InboundScopes.All, null).Should().Be(InboundScopes.All);
        AutenticacionDeClientes.Recortar(InboundScopes.All, "transacciones:consultar").Should().Be(InboundScopes.QueryTransactions);
        AutenticacionDeClientes.Recortar(InboundScopes.QueryTransactions, "pagos:registrar").Should().BeNull();
        AutenticacionDeClientes.Recortar(InboundScopes.QueryTransactions, "pagos:registrar transacciones:consultar")
            .Should().Be(InboundScopes.QueryTransactions);
    }

    // ------------------------------------------------------------ clientes y token

    [Fact]
    public async Task Crear_un_cliente_deja_identidad_con_huella_configuracion_y_el_secreto_una_vez()
    {
        var r = await CrearClienteAsync();

        r.Secret.Should().StartWith("isk_");
        var identidad = await _admin.IntegrationClients.Include(c => c.Secrets).SingleAsync();
        identidad.PublicId.Should().Be(r.ClientPublicId);
        identidad.TenantId.Should().Be(_tenant);
        identidad.Secrets.Should().ContainSingle().Which.Hash.Should().NotContain(r.Secret);
        (await _db.InboundClients.SingleAsync()).PublicId.Should().Be(r.ClientPublicId);

        var auth = new AutenticacionDeClientes(_admin, _modulos, _reloj);
        (await auth.AutenticarAsync(r.ClientId, r.Secret, IPAddress.Loopback, default)).IsSuccess.Should().BeTrue();
        (await auth.AutenticarAsync(r.ClientId, "isk_otro", IPAddress.Loopback, default)).Error.Should().Be(AutenticacionDeClientes.ClienteInvalido);
    }

    [Fact]
    public async Task Pausar_o_apagar_el_modulo_cierra_el_token_y_vence_los_emitidos()
    {
        var r = await CrearClienteAsync();
        var auth = new AutenticacionDeClientes(_admin, _modulos, _reloj);
        var ok = await auth.AutenticarAsync(r.ClientId, r.Secret, null, default);
        (await auth.SigueVigenteAsync(r.ClientPublicId, ok.Value.SecurityVersion, null, default)).Should().BeTrue();

        await new SetInboundClientStatusCommandHandler(_admin, _usuario, _reloj)
            .Handle(new SetInboundClientStatusCommand(r.ClientPublicId, InboundClientStatus.Paused, "Fin del convenio"), default);

        (await auth.AutenticarAsync(r.ClientId, r.Secret, null, default)).IsFailure.Should().BeTrue();
        (await auth.SigueVigenteAsync(r.ClientPublicId, ok.Value.SecurityVersion, null, default)).Should().BeFalse();

        await new SetInboundClientStatusCommandHandler(_admin, _usuario, _reloj)
            .Handle(new SetInboundClientStatusCommand(r.ClientPublicId, InboundClientStatus.Active, "Se renovó"), default);
        _modulos.EstaHabilitadoAsync(_tenant, ModulosHabilitables.IntegracionesEntrada, Arg.Any<CancellationToken>()).Returns(false);
        (await auth.AutenticarAsync(r.ClientId, r.Secret, null, default)).IsFailure.Should().BeTrue("con el módulo apagado no hay token");
    }

    [Fact]
    public async Task Rotar_da_treinta_dias_al_anterior_y_no_admite_un_tercero()
    {
        var r = await CrearClienteAsync();
        var rotar = new RotateInboundClientSecretCommandHandler(_admin, _usuario, _reloj);

        var nuevo = await rotar.Handle(new RotateInboundClientSecretCommand(r.ClientPublicId), default);
        nuevo.IsSuccess.Should().BeTrue();
        var secretos = await _admin.IntegrationClientSecrets.OrderBy(s => s.Id).ToListAsync();
        secretos[0].ExpiresAt.Should().Be(Ahora.AddDays(30));
        secretos[1].ExpiresAt.Should().BeNull();

        var auth = new AutenticacionDeClientes(_admin, _modulos, _reloj);
        (await auth.AutenticarAsync(r.ClientId, r.Secret, null, default)).IsSuccess.Should().BeTrue("el anterior sigue vivo durante la gracia");
        (await auth.AutenticarAsync(r.ClientId, nuevo.Value.Secret, null, default)).IsSuccess.Should().BeTrue();

        (await rotar.Handle(new RotateInboundClientSecretCommand(r.ClientPublicId), default)).Error.Code.Should().Be("Integracion.Secreto.Conflict");
    }

    [Fact]
    public async Task No_se_retira_el_unico_secreto_de_un_cliente_activo()
    {
        var r = await CrearClienteAsync();
        var secreto = await _admin.IntegrationClientSecrets.SingleAsync();
        var retirar = new RevokeInboundClientSecretCommandHandler(_admin, _usuario, _reloj);
        (await retirar.Handle(new RevokeInboundClientSecretCommand(r.ClientPublicId, secreto.PublicId), default)).Error.Code
            .Should().Be("Integracion.Secreto.Ultimo");
    }

    [Fact]
    public async Task Una_ip_fuera_de_la_lista_no_obtiene_token()
    {
        var r = (await new CreateInboundClientCommandHandler(_db, _admin, _cooperativa, _usuario, _reloj)
            .Handle(new CreateInboundClientCommand("Proveedor de radio", InboundNoticePolicy.Never, null, AllowedIps: "203.0.113.0/24"), default)).Value;
        var auth = new AutenticacionDeClientes(_admin, _modulos, _reloj);
        (await auth.AutenticarAsync(r.ClientId, r.Secret, IPAddress.Parse("203.0.113.5"), default)).IsSuccess.Should().BeTrue();
        (await auth.AutenticarAsync(r.ClientId, r.Secret, IPAddress.Parse("198.51.100.5"), default)).IsFailure.Should().BeTrue();
    }

    // ------------------------------------------------------------ llegada

    [Fact]
    public async Task La_llegada_guarda_cuerpo_huella_y_evento_y_el_reenvio_igual_no_crea_otra()
    {
        var r = await CrearClienteAsync();
        var handler = new RegisterInboundServicePaymentCommandHandler(_db, _reloj);

        var primera = await handler.Handle(Pago(r.ClientPublicId, Pago1()), default);
        primera.Value.Nueva.Should().BeTrue();
        primera.Value.Estado.Should().Be("Recibido");
        primera.Value.Consulta.Should().Be("/api/integraciones/v1/transacciones/APP-0001");

        // El mismo pago con otro orden y espacios (otra forma, mismo contenido).
        var segunda = await handler.Handle(Pago(r.ClientPublicId, Pago1() with { Servicio = " radio " }), default);
        segunda.IsSuccess.Should().BeTrue();
        segunda.Value.Nueva.Should().BeFalse();

        var t = await _db.InboundTransactions.SingleAsync();
        t.Status.Should().Be(InboundTransactionStatus.Received);
        t.PayloadSha256.Should().HaveLength(64);
        var eventos = await _db.InboundTransactionEvents.OrderBy(e => e.Id).ToListAsync();
        eventos.Select(e => e.Type).Should().Equal(InboundEventType.Received, InboundEventType.DuplicateReceived);
        eventos[0].IsPublic.Should().BeTrue();
        eventos[1].IsPublic.Should().BeFalse();
    }

    [Fact]
    public async Task El_mismo_transactionId_con_otro_valor_es_conflicto()
    {
        var r = await CrearClienteAsync();
        var handler = new RegisterInboundServicePaymentCommandHandler(_db, _reloj);
        await handler.Handle(Pago(r.ClientPublicId, Pago1()), default);

        var otra = await handler.Handle(Pago(r.ClientPublicId, Pago1() with { Valor = 90000m }), default);

        otra.Error.Code.Should().Be("Integracion.Transaccion.Conflict");
        (await _db.InboundTransactions.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task La_consulta_del_integrador_solo_ve_lo_suyo_y_lo_publico()
    {
        var a = await CrearClienteAsync();
        var b = await CrearClienteAsync("Otro integrador");
        await new RegisterInboundServicePaymentCommandHandler(_db, _reloj).Handle(Pago(a.ClientPublicId, Pago1()), default);

        var q = new GetInboundTransactionQueryHandler(_db);
        var suya = await q.Handle(new GetInboundTransactionQuery(a.ClientPublicId, "APP-0001"), default);
        suya.Value.Cuerpo.Should().BeNull("el integrador no recibe de vuelta el cuerpo guardado");
        suya.Value.Eventos.Should().OnlyContain(e => e.Detalle == null);
        (await q.Handle(new GetInboundTransactionQuery(b.ClientPublicId, "APP-0001"), default)).Error.Code.Should().Be("Integracion.Transaccion.NotFound");

        var delAdmin = await q.Handle(new GetInboundTransactionQuery(null, null, suya.Value.PublicId), default);
        delAdmin.Value.Cuerpo.Should().NotBeNull();
    }

    [Fact]
    public void La_validacion_exige_identificador_vehiculo_servicio_valor_y_fecha()
    {
        var v = new RegisterInboundServicePaymentCommandValidator(_reloj);
        v.Validate(Pago(Guid.NewGuid(), Pago1())).IsValid.Should().BeTrue();
        v.Validate(Pago(Guid.NewGuid(), Pago1() with { TransactionId = "con espacio" })).IsValid.Should().BeFalse();
        v.Validate(Pago(Guid.NewGuid(), Pago1() with { Valor = 0m })).IsValid.Should().BeFalse();
        v.Validate(Pago(Guid.NewGuid(), Pago1() with { Valor = 10.123m })).IsValid.Should().BeFalse();
        v.Validate(Pago(Guid.NewGuid(), Pago1() with { PagadoEn = new DateTimeOffset(Ahora.AddDays(1)) })).IsValid.Should().BeFalse();
        v.Validate(Pago(Guid.NewGuid(), Pago1() with { Vehiculo = null })).IsValid.Should().BeFalse();
    }

    // ------------------------------------------------------------ apoyo

    private async Task<SecretoNuevoDto> CrearClienteAsync(string nombre = "Proveedor de radio") =>
        (await new CreateInboundClientCommandHandler(_db, _admin, _cooperativa, _usuario, _reloj)
            .Handle(new CreateInboundClientCommand(nombre, InboundNoticePolicy.Never, null), default)).Value;

    private static PagoDeServicioDto Pago1() => new("APP-0001", new VehiculoDelPagoDto("ABC123", null), "RADIO", 85000m,
        new DateTimeOffset(2026, 12, 3, 9, 15, 0, TimeSpan.FromHours(-5)), new MedioDelPagoDto("PSE", "PSE-1"), null, false, "Diciembre");

    private static RegisterInboundServicePaymentCommand Pago(Guid cliente, PagoDeServicioDto pago) =>
        new(cliente, pago, System.Text.Json.JsonSerializer.Serialize(pago), new OrigenDeLaPeticion("203.0.113.7", "prueba", "t-1"));
}
