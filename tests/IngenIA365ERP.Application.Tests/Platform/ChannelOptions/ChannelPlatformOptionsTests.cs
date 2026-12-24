using FluentAssertions;
using IngenIA365ERP.Application.Channel.Options;
using IngenIA365ERP.Application.Channel.Service;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Audit;
using IngenIA365ERP.Application.Common.Interfaces.Identity;
using IngenIA365ERP.Application.Platform.ChannelOptions;
using IngenIA365ERP.Application.Platform.Common;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Enums.Channel;
using IngenIA365ERP.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Platform.ChannelOptions;

/// <summary>
/// Feature 039 (M1; FR-014, FR-018, FR-078): sólo el maestro pone una opción a disposición de una empresa y administra las zonas pública y
/// personal de Cuenta365; cada cambio queda auditado y nada se borra.
/// </summary>
public class ChannelPlatformOptionsTests
{
    private readonly TestAdminDbContext _admin = TestAdminDbContext.Create();
    private readonly ICurrentCentralUserContext _usuario = Substitute.For<ICurrentCentralUserContext>();
    private readonly IDateTimeService _reloj = Substitute.For<IDateTimeService>();
    private readonly IAuditAppendOnlyWriter _auditoria = Substitute.For<IAuditAppendOnlyWriter>();
    private readonly Guid _empresa;

    public ChannelPlatformOptionsTests()
    {
        _usuario.IsAuthenticated.Returns(true);
        _usuario.CentralUserId.Returns(Guid.NewGuid());
        _usuario.IsGlobalMasterAdmin.Returns(true);
        _usuario.Email.Returns("maestro@plataforma.test");
        _reloj.UtcNow.Returns(new DateTime(2026, 12, 22, 15, 0, 0, DateTimeKind.Utc));
        var tenant = new Tenant { Name = "Empresa de prueba", SchemaName = "dbo" };
        _admin.Tenants.Add(tenant);
        _admin.SaveChanges();
        _empresa = tenant.PublicId;
    }

    private SetTenantChannelOptionCommandHandler Poner() => new(_admin, _usuario, _reloj, _auditoria);
    private SaveChannelPlatformOptionCommandHandler Guardar() => new(_admin, _usuario, _reloj, _auditoria);

    private static SaveChannelPlatformOptionCommand Enlace(Guid id, string nombre = "Blog", int orden = 1, bool activa = true,
        ChannelOptionZone zona = ChannelOptionZone.Public) =>
        new(id, zona, ChannelOptionKind.Link, nombre, "news", "https://www.ejemplo.com/blog", null, orden, activa);

    [Fact]
    public async Task La_disponibilidad_se_cambia_con_motivo_y_queda_auditada()
    {
        var r = await Poner().Handle(new SetTenantChannelOptionCommand(_empresa, "credit", false, " No está en su plan "), default);

        r.IsSuccess.Should().BeTrue();
        var opciones = (await new GetTenantChannelOptionsQueryHandler(_admin, _usuario).Handle(new GetTenantChannelOptionsQuery(_empresa), default)).Value;
        opciones.Should().HaveCount(CatalogoDeOpciones.Todas.Count);
        opciones.Single(o => o.Code == "credit").Should().BeEquivalentTo(new { IsAvailable = false, Reason = "No está en su plan", ChangedBy = "maestro@plataforma.test" });
        opciones.Where(o => o.Code != "credit").Should().OnlyContain(o => o.IsAvailable && o.ChangedAt == null);
        await _auditoria.Received(1).AppendAsync(Arg.Is<AuditEventDocument>(e => e.Action == AuditoriaDePlataforma.OpcionDeCuenta365), Arg.Any<CancellationToken>());

        (await Poner().Handle(new SetTenantChannelOptionCommand(_empresa, "credit", true, "Ampliación"), default)).IsSuccess.Should().BeTrue();
        (await _admin.ChannelOptionAvailability.CountAsync()).Should().Be(1, "es una fila por empresa y opción");
    }

    [Fact]
    public async Task Quien_no_es_maestro_no_ve_ni_cambia_nada()
    {
        _usuario.IsGlobalMasterAdmin.Returns(false);

        (await Poner().Handle(new SetTenantChannelOptionCommand(_empresa, "pay", false, "x"), default)).Error.Code.Should().Be("Saas.MasterOnly");
        (await Guardar().Handle(Enlace(Guid.NewGuid()), default)).Error.Code.Should().Be("Saas.MasterOnly");
        (await new DeleteChannelPlatformOptionCommandHandler(_admin, _usuario, _reloj, _auditoria).Handle(new DeleteChannelPlatformOptionCommand(Guid.NewGuid()), default))
            .Error.Code.Should().Be("Saas.MasterOnly");
        (await new GetTenantChannelOptionsQueryHandler(_admin, _usuario).Handle(new GetTenantChannelOptionsQuery(_empresa), default)).Error.Code.Should().Be("Saas.MasterOnly");
        (await new ListChannelPlatformOptionsQueryHandler(_admin, _usuario).Handle(new ListChannelPlatformOptionsQuery(), default)).Error.Code.Should().Be("Saas.MasterOnly");
        (await _admin.ChannelPlatformOptions.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task Una_empresa_inexistente_se_rechaza() =>
        (await Poner().Handle(new SetTenantChannelOptionCommand(Guid.NewGuid(), "pay", false, "x"), default)).Error.Code.Should().Be("Tenant.NotFound");

    [Fact]
    public async Task Repetir_la_creacion_con_el_mismo_identificador_no_crea_otra()
    {
        var id = Guid.NewGuid();
        await Guardar().Handle(Enlace(id), default);
        await Guardar().Handle(Enlace(id, "Blog de finanzas"), default);

        (await _admin.ChannelPlatformOptions.SingleAsync()).Name.Should().Be("Blog de finanzas");
    }

    [Fact]
    public async Task El_canal_recibe_las_activas_por_zona_y_en_su_orden()
    {
        await Guardar().Handle(Enlace(Guid.NewGuid(), "Segundo", 2), default);
        await Guardar().Handle(Enlace(Guid.NewGuid(), "Primero", 1), default);
        await Guardar().Handle(Enlace(Guid.NewGuid(), "Apagado", 3, activa: false), default);
        await Guardar().Handle(Enlace(Guid.NewGuid(), "Personal", 1, zona: ChannelOptionZone.Personal), default);
        var retirada = Guid.NewGuid();
        await Guardar().Handle(Enlace(retirada, "Retirado", 4), default);
        await new DeleteChannelPlatformOptionCommandHandler(_admin, _usuario, _reloj, _auditoria).Handle(new DeleteChannelPlatformOptionCommand(retirada), default);

        var zonas = (await new GetChannelPlatformQueryHandler(_admin).Handle(new GetChannelPlatformQuery(), default)).Value;

        zonas.Public.Select(o => o.Name).Should().Equal("Primero", "Segundo");
        zonas.Personal.Select(o => o.Name).Should().Equal("Personal");
        (await _admin.ChannelPlatformOptions.IgnoreQueryFilters().AnyAsync(o => o.PublicId == retirada && o.IsDeleted)).Should().BeTrue();
    }

    [Fact]
    public async Task Cada_zona_admite_hasta_veinte_activas()
    {
        for (var i = 1; i <= OpcionPropia.MaximoPorLista; i++)
            (await Guardar().Handle(Enlace(Guid.NewGuid(), $"E{i}", i), default)).IsSuccess.Should().BeTrue();

        (await Guardar().Handle(Enlace(Guid.NewGuid(), "Sobra", 21), default)).Error.Code.Should().Be(ErroresDeOpciones.DemasiadasPropias);
        (await Guardar().Handle(Enlace(Guid.NewGuid(), "Apagada", 21, activa: false), default)).IsSuccess.Should().BeTrue();
        (await Guardar().Handle(Enlace(Guid.NewGuid(), "Otra zona", 1, zona: ChannelOptionZone.Personal), default)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Los_validadores_exigen_motivo_enlace_limpio_e_icono_de_la_lista()
    {
        var poner = new SetTenantChannelOptionCommandValidator();
        poner.Validate(new SetTenantChannelOptionCommand(_empresa, "pay", false, " ")).IsValid.Should().BeFalse();
        poner.Validate(new SetTenantChannelOptionCommand(_empresa, "otra", false, "x")).IsValid.Should().BeFalse();
        poner.Validate(new SetTenantChannelOptionCommand(_empresa, "pay", false, "x")).IsValid.Should().BeTrue();

        var guardar = new SaveChannelPlatformOptionCommandValidator();
        guardar.Validate(Enlace(Guid.NewGuid())).IsValid.Should().BeTrue();
        guardar.Validate(Enlace(Guid.NewGuid()) with { Url = "http://ejemplo.com" }).IsValid.Should().BeFalse();
        guardar.Validate(Enlace(Guid.NewGuid()) with { Icon = "otro" }).IsValid.Should().BeFalse();
        guardar.Validate(Enlace(Guid.NewGuid()) with { Kind = ChannelOptionKind.System }).IsValid.Should().BeFalse();
        guardar.Validate(Enlace(Guid.Empty)).IsValid.Should().BeFalse();
    }
}
