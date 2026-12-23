using FluentAssertions;
using IngenIA365ERP.Application.Channel.Common;
using IngenIA365ERP.Application.Channel.Options;
using IngenIA365ERP.Application.Channel.Service;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Entities.Channel;
using IngenIA365ERP.Domain.Enums.Channel;
using IngenIA365ERP.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Channel;

/// <summary>
/// Feature 039 (M1; US2; FR-013 a FR-021): las opciones de Cuenta365 de una empresa. Tres capas —disponible, encendida, completa— y una
/// sola lista resuelta, que es la que recibe el canal.
/// </summary>
public class OpcionesDelCanalTests
{
    private static readonly DateTime Ahora = new(2026, 12, 22, 15, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Empresa = Guid.Parse("c4f1a7d2-0000-4000-8000-000000000039");

    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();
    private readonly TestAdminDbContext _admin = TestAdminDbContext.Create();
    private readonly ICurrentTenantService _tenant = Substitute.For<ICurrentTenantService>();
    private readonly IDateTimeService _reloj = Substitute.For<IDateTimeService>();
    private readonly ICurrentUserService _usuario = Substitute.For<ICurrentUserService>();
    private readonly IAuditService _auditoria = Substitute.For<IAuditService>();

    public OpcionesDelCanalTests()
    {
        _tenant.TenantId.Returns(Empresa.ToString());
        _reloj.UtcNow.Returns(Ahora);
        _usuario.UserName.Returns("quien.administra@ejemplo.test");
    }

    private SaveChannelOptionsCommandHandler Guardar() => new(_db, _admin, _tenant, _reloj, _usuario,
        new AuditoriaDelCanal(new ServiceCollection().AddSingleton(_auditoria).BuildServiceProvider(), NullLogger<AuditoriaDelCanal>.Instance));

    private async Task<IReadOnlyList<ChannelOptionDto>> LeerAsync() =>
        (await new GetChannelOptionsQueryHandler(_db, _admin, _tenant).Handle(new GetChannelOptionsQuery(), default)).Value;

    /// <summary>Lo que la empresa necesita publicado para que sus productos, pagos y documentos tengan qué mostrar.</summary>
    private async Task PublicarAsync(bool conDestino = true)
    {
        var destino = new ChannelPaymentDestination { Name = "Recaudo", IsActive = conDestino };
        _db.ChannelPaymentDestinations.Add(destino);
        await _db.SaveChangesAsync();
        _db.ChannelPublishedConcepts.Add(new ChannelPublishedConcept { Kind = ConceptKind.Contribution, DestinationId = destino.Id, PublishCertificate = true });
        await _db.SaveChangesAsync();
    }

    private async Task DecidirAsync(string codigo, bool disponible)
    {
        var fila = ChannelOptionAvailability.Nueva(Empresa, codigo);
        fila.Cambiar(disponible, Ahora, "maestro@plataforma.test", "Prueba");
        _admin.ChannelOptionAvailability.Add(fila);
        await _admin.SaveChangesAsync();
    }

    private static OpcionDeLaEmpresa Del(string codigo, bool encendida = true, bool rapida = false, string? nombre = null, string? icono = null) =>
        new(codigo, null, ChannelOptionKind.System, nombre, icono, null, null, encendida, rapida);

    private static OpcionDeLaEmpresa Enlace(string nombre, string url, Guid? id = null) =>
        new(null, id, ChannelOptionKind.Link, nombre, "phone", url, null, true, false);

    private static OpcionDeLaEmpresa Pagina(string nombre, string contenido, Guid? id = null) =>
        new(null, id, ChannelOptionKind.Page, nombre, null, null, contenido, true, false);

    // -------------------------------------------------------------------------------------------------- la lectura --

    [Fact]
    public async Task Sin_configurar_salen_las_seis_de_siempre_encendidas_y_en_su_orden()
    {
        var opciones = await LeerAsync();

        opciones.Select(o => o.Code).Should().Equal(CatalogoDeOpciones.Todas.Select(o => o.Codigo));
        opciones.Should().OnlyContain(o => o.IsEnabled && o.IsAvailable, "una empresa que ya usaba la app no pierde nada (FR-021)");
        opciones.Where(o => o.QuickAccess).Select(o => o.Code).Should().Equal("products", "pay", "payments", "documents");
    }

    [Fact]
    public async Task Una_opcion_sin_sus_requisitos_dice_que_le_falta_y_no_se_ve()
    {
        var antes = await LeerAsync();
        antes.Where(o => !o.IsVisible).Select(o => o.Code).Should().Equal("products", "pay", "documents", "credit", "vehicle-services");
        antes.Where(o => !o.IsVisible).Should().OnlyContain(o => !string.IsNullOrWhiteSpace(o.Missing));
        antes.Single(o => o.Code == "payments").IsVisible.Should().BeTrue("el historial de pagos no necesita nada publicado");

        await PublicarAsync();
        (await LeerAsync()).Where(o => o.IsVisible).Select(o => o.Code).Should().Equal("products", "pay", "payments", "documents");
    }

    [Fact]
    public async Task Un_destino_inactivo_no_alcanza_para_pagar()
    {
        await PublicarAsync(conDestino: false);

        var opciones = await LeerAsync();
        opciones.Single(o => o.Code == "products").IsVisible.Should().BeTrue();
        opciones.Single(o => o.Code == "pay").Missing.Should().Contain("destino de pago activo");
    }

    [Fact]
    public async Task Lo_que_la_plataforma_retira_no_se_ve_aunque_la_empresa_lo_tenga_encendido()
    {
        await PublicarAsync();
        await DecidirAsync("pay", disponible: false);

        var pagar = (await LeerAsync()).Single(o => o.Code == "pay");
        (pagar.IsEnabled, pagar.IsAvailable, pagar.IsVisible).Should().Be((true, false, false));
    }

    // ------------------------------------------------------------------------------------------------- la escritura --

    [Fact]
    public async Task Guardar_cambia_orden_nombre_icono_y_accesos_rapidos()
    {
        await PublicarAsync();

        var r = await Guardar().Handle(new SaveChannelOptionsCommand(
            [Del("payments", rapida: true), Del("products", nombre: "Mis cuentas", icono: "coins", rapida: true), Del("pay", encendida: false, rapida: true)]), default);

        r.IsSuccess.Should().BeTrue();
        r.Value.Take(3).Select(o => (o.Code, o.Name, o.IsEnabled, o.QuickAccess)).Should().Equal(
            ("payments", "Mis pagos", true, true), ("products", "Mis cuentas", true, true), ("pay", "Pagar en línea", false, false));
        r.Value.Skip(3).Select(o => o.Code).Should().Equal(["documents", "credit", "vehicle-services"], "lo que no vino en la lista queda al final, como estaba");
        r.Value.Single(o => o.Code == "products").Icon.Should().Be("coins");
        (await _db.ChannelOptions.SingleAsync(o => o.Code == "payments")).Name.Should().BeNull("el nombre del catálogo no se guarda como si fuera propio");
        await _auditoria.Received(1).LogAsync(Arg.Is<AuditLogCommand>(a => a.Action == AuditoriaDelCanal.EventoOpcionesCambiadas && a.OldValues != null && a.NewValues != null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Guardar_dos_veces_lo_mismo_no_duplica_nada()
    {
        var lista = new SaveChannelOptionsCommand([.. CatalogoDeOpciones.Todas.Select(o => Del(o.Codigo))]);
        (await Guardar().Handle(lista, default)).IsSuccess.Should().BeTrue();
        (await Guardar().Handle(lista, default)).IsSuccess.Should().BeTrue();

        (await _db.ChannelOptions.CountAsync()).Should().Be(CatalogoDeOpciones.Todas.Count);
    }

    [Fact]
    public async Task Un_enlace_y_una_pagina_propios_se_agregan_se_cambian_y_se_retiran_sin_borrar_la_fila()
    {
        var creadas = (await Guardar().Handle(new SaveChannelOptionsCommand(
            [Enlace("Línea ética", "https://www.ejemplo.com/etica"), Pagina("Horarios", "Lunes a viernes, de 8 a 5.")]), default)).Value;
        var enlace = creadas.Single(o => o.Kind == ChannelOptionKind.Link);
        var pagina = creadas.Single(o => o.Kind == ChannelOptionKind.Page);
        (enlace.Icon, pagina.Icon).Should().Be(("phone", "info"));
        (enlace.IsVisible, pagina.IsVisible).Should().Be((true, true));

        var r = await Guardar().Handle(new SaveChannelOptionsCommand([Enlace("Línea ética", "https://www.ejemplo.com/nueva", enlace.PublicId)]), default);

        r.Value.Where(o => o.Kind != ChannelOptionKind.System).Should().ContainSingle().Which.Url.Should().Be("https://www.ejemplo.com/nueva");
        var retirada = await _db.ChannelOptions.IgnoreQueryFilters().SingleAsync(o => o.PublicId == pagina.PublicId);
        (retirada.IsDeleted, retirada.DeletedBy).Should().Be((true, "quien.administra@ejemplo.test"));
    }

    [Fact]
    public async Task No_se_enciende_lo_que_la_plataforma_no_da()
    {
        await DecidirAsync("credit", disponible: false);
        await Guardar().Handle(new SaveChannelOptionsCommand([Del("credit", encendida: false)]), default);

        var r = await Guardar().Handle(new SaveChannelOptionsCommand([Del("credit")]), default);

        r.Error.Code.Should().Be(ErroresDeOpciones.NoDisponible);
    }

    [Fact]
    public async Task Lo_que_ya_estaba_encendido_y_la_plataforma_retiro_no_impide_guardar_lo_demas()
    {
        await DecidirAsync("credit", disponible: false);

        var r = await Guardar().Handle(new SaveChannelOptionsCommand([Del("credit"), Del("payments", nombre: "Historial")]), default);

        r.IsSuccess.Should().BeTrue();
        r.Value.Single(o => o.Code == "credit").IsVisible.Should().BeFalse();
        r.Value.Single(o => o.Code == "payments").Name.Should().Be("Historial");
    }

    [Fact]
    public async Task Una_lista_con_errores_no_guarda_nada()
    {
        (await Guardar().Handle(new SaveChannelOptionsCommand([Del("inexistente")]), default)).Error.Code.Should().Be(ErroresDeOpciones.Desconocida);
        (await Guardar().Handle(new SaveChannelOptionsCommand([Del("pay"), Del("pay")]), default)).Error.Code.Should().Be(ErroresDeOpciones.Repetida);
        (await Guardar().Handle(new SaveChannelOptionsCommand([Enlace("X", "https://ejemplo.com", Guid.NewGuid())]), default)).Error.Code
            .Should().Be(ErroresDeOpciones.NoExiste);

        (await _db.ChannelOptions.AsNoTracking().CountAsync()).Should().Be(0);
    }

    // ------------------------------------------------------------------------------------------------ el validador --

    [Theory]
    [InlineData("http://www.ejemplo.com")]
    [InlineData("www.ejemplo.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,hola")]
    [InlineData("https://banco.com@otro.com/")]
    [InlineData("https://usuario:clave@ejemplo.com")]
    [InlineData("")]
    public void Un_enlace_que_no_es_https_limpio_se_rechaza(string url)
    {
        OpcionPropia.EnlaceValido(url).Should().BeFalse();
        new SaveChannelOptionsCommandValidator().Validate(new SaveChannelOptionsCommand([Enlace("Enlace", url)])).IsValid.Should().BeFalse();
    }

    [Fact]
    public void El_validador_acota_la_lista()
    {
        var v = new SaveChannelOptionsCommandValidator();
        bool Vale(params OpcionDeLaEmpresa[] o) => v.Validate(new SaveChannelOptionsCommand(o)).IsValid;

        Vale(Enlace("Sitio", "https://www.ejemplo.com/a?b=c"), Pagina("Horarios", "Texto"), Del("pay")).Should().BeTrue();
        Vale().Should().BeFalse("una lista vacía retiraría todo lo propio por accidente");
        Vale([.. CatalogoDeOpciones.Todas.Take(5).Select(o => Del(o.Codigo, rapida: true))]).Should().BeFalse("en la barra caben cuatro");
        Vale([.. Enumerable.Range(0, 21).Select(i => Enlace($"E{i}", "https://ejemplo.com"))]).Should().BeFalse();
        Vale(Enlace(new string('x', 41), "https://ejemplo.com")).Should().BeFalse();
        Vale(Pagina("Vacía", " ")).Should().BeFalse();
        Vale(Pagina("Larga", new string('x', OpcionPropia.MaximoDelContenido + 1))).Should().BeFalse();
        Vale(Del("pay", icono: "no-existe")).Should().BeFalse();
        Vale(Enlace("Sitio", "https://ejemplo.com") with { Content = "x" }).Should().BeFalse("un enlace no lleva contenido");
    }

    [Fact]
    public void El_catalogo_no_repite_codigos_y_sus_iconos_existen()
    {
        CatalogoDeOpciones.Todas.Should().NotBeEmpty().And.OnlyHaveUniqueItems(o => o.Codigo);
        CatalogoDeOpciones.Todas.Should().OnlyContain(o => IconosDeOpciones.Existe(o.Icono) && o.Nombre.Length <= OpcionPropia.MaximoDelNombre);
        CatalogoDeOpciones.Todas.Count(o => o.NaceEnAccesoRapido).Should().BeLessThanOrEqualTo(CatalogoDeOpciones.MaximoDeAccesosRapidos);
        IconosDeOpciones.Todos.Should().OnlyHaveUniqueItems(i => i.Codigo);
    }

    // ------------------------------------------------------------------------------------------ lo que recibe el canal --

    [Fact]
    public async Task El_canal_recibe_solo_lo_que_se_ve_con_nombre_propio_y_a_lo_sumo_cuatro_rapidas()
    {
        await PublicarAsync();
        _db.ChannelSettings.Add(new ChannelSettings { Version = 1, EffectiveFrom = Ahora.AddDays(-1), IsEnabled = true, ChannelCode = "ABC", DisplayName = "Empresa de prueba" });
        await _db.SaveChangesAsync();
        await Guardar().Handle(new SaveChannelOptionsCommand(
            [Pagina("Horarios", "Texto") with { QuickAccess = true }, Del("payments", rapida: true, nombre: "Historial"), Del("pay", encendida: false)]), default);

        var empresa = (await ListarAsync()).Should().ContainSingle().Subject;

        empresa.Options!.Select(o => (o.Kind, o.Name, o.Quick)).Should().Equal(
            ("Page", "Horarios", true), ("System", "Historial", true), ("System", "Mis productos", true), ("System", "Extractos y certificados", true));
        empresa.Options![0].Code.Should().StartWith("c-");
        empresa.Options![0].Content.Should().Be("Texto");
        empresa.Brand.LogoVersion.Should().BeNull();
    }

    [Fact]
    public async Task Una_empresa_con_todo_apagado_viaja_con_la_lista_vacia_y_no_con_nulo()
    {
        _db.ChannelSettings.Add(new ChannelSettings { Version = 1, EffectiveFrom = Ahora.AddDays(-1), IsEnabled = true, ChannelCode = "ABC", DisplayName = "Empresa de prueba" });
        await _db.SaveChangesAsync();
        await Guardar().Handle(new SaveChannelOptionsCommand([.. CatalogoDeOpciones.Todas.Select(o => Del(o.Codigo, encendida: false))]), default);

        // Nulo le diría al canal «este ERP es anterior a las opciones» y mostraría las de siempre.
        (await ListarAsync()).Single().Options.Should().NotBeNull().And.BeEmpty();
    }

    private async Task<IReadOnlyList<ChannelTenantDto>> ListarAsync()
    {
        var directorio = Substitute.For<ITenantDirectory>();
        directorio.ListActiveAsync(Arg.Any<CancellationToken>()).Returns(
            [new TenantDirectoryEntry(1, Empresa, "900000001", "Empresa de prueba", DatabaseName: "empresa_de_prueba")]);
        var ambito = Substitute.For<ITenantDbScope>();
        ambito.Db.Returns(_db);
        var fabrica = Substitute.For<ITenantDbContextFactory>();
        fabrica.Abrir("empresa_de_prueba", Arg.Any<string?>()).Returns(ambito);
        var r = await new ListChannelTenantsQueryHandler(directorio, fabrica, _admin, _reloj, NullLogger<ListChannelTenantsQueryHandler>.Instance)
            .Handle(new ListChannelTenantsQuery(), default);
        return r.Value;
    }
}
