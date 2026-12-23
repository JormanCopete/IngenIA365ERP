using FluentAssertions;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Core.SystemSettings;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Platform;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Core.SystemSettings;

/// <summary>
/// Feature 036 (T400): el interruptor de las ventanas nuevas por cooperativa. El parámetro <c>Interfaz.VentanasNuevas</c> lleva los códigos
/// separados por coma; llega a cualquier pestaña con la política de la cooperativa (sin permiso de parámetros), sin fila o vacío vale
/// «ninguna» y al guardarlo se rechaza un código que no exista.
/// </summary>
public class VentanasNuevasTests
{
    private static TestApplicationDbContext ConParametro(string? valor)
    {
        var db = TestDbContextFactory.Create();
        db.SystemSettings.Add(new SystemSetting
        {
            SettingKey = VentanasNuevas.ClaveDelParametro, SettingValue = valor, ValueType = "String", ModulePrefix = "COR", CreatedBy = "test",
        });
        db.SaveChanges();
        return db;
    }

    private static async Task<IReadOnlyList<string>?> PoliticaAsync(TestApplicationDbContext db)
    {
        var r = await new PoliticaDeSesionDeLaCooperativaQueryHandler(db).Handle(new PoliticaDeSesionDeLaCooperativaQuery(), CancellationToken.None);
        r.IsSuccess.Should().BeTrue();
        return r.Value.VentanasNuevas;
    }

    [Theory]
    [InlineData("personas", new[] { "personas" })]
    [InlineData("personas,productos", new[] { "personas", "productos" })]
    [InlineData(" Personas ; PRODUCTOS ,, personas ", new[] { "personas", "productos" })]
    [InlineData("personas, otra-que-no-existe", new[] { "personas" })]
    [InlineData("", new string[0])]
    [InlineData(null, new string[0])]
    public void El_parametro_se_lee_sin_mayusculas_espacios_repetidos_ni_codigos_que_no_existen(string? valor, string[] esperadas)
    {
        VentanasNuevas.LeerParametro(valor).Should().Equal(esperadas);
    }

    [Fact]
    public void Los_codigos_son_los_de_las_diez_ventanas_del_piloto_y_la_del_presupuesto()
    {
        VentanasNuevas.Todas.Select(v => v.Codigo).Should().Equal(
            "personas", "productos", "estado-de-cuenta", "sesiones-de-caja", "compras", "comprobante-contable", "solicitud-de-credito",
            "nueva-factura", "punto-de-venta", "caja-de-recaudo", "presupuesto");
    }

    [Fact]
    public async Task La_politica_de_la_cooperativa_trae_las_ventanas_encendidas()
    {
        await using var db = ConParametro("personas, productos");

        (await PoliticaAsync(db)).Should().Equal("personas", "productos");
    }

    [Fact]
    public async Task Sin_fila_ninguna_ventana_esta_encendida()
    {
        await using var db = TestDbContextFactory.Create();

        (await PoliticaAsync(db)).Should().BeEmpty("apagado deja a todos con la versión de hoy");
    }

    [Fact]
    public async Task Vacio_ninguna_ventana_esta_encendida()
    {
        await using var db = ConParametro("");

        (await PoliticaAsync(db)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("personas")]
    [InlineData("personas, productos")]
    [InlineData("caja-de-recaudo;punto-de-venta")]
    [InlineData("")]
    public async Task Guardar_el_parametro_con_codigos_que_existen_o_vacio_vale(string valor)
    {
        await using var db = ConParametro(null);
        var parametro = db.SystemSettings.Single();

        var r = await new ActualizarParametroCommandHandler(db, Substitute.For<ICurrentUserService>())
            .Handle(new ActualizarParametroCommand(parametro.PublicId, valor), CancellationToken.None);

        r.IsSuccess.Should().BeTrue();
        db.SystemSettings.Single().SettingValue.Should().Be(valor);
    }

    [Theory]
    [InlineData("persona")]
    [InlineData("personas, cartera")]
    [InlineData("todas")]
    public async Task Guardar_el_parametro_con_un_codigo_que_no_existe_se_rechaza_y_dice_cuales_valen(string valor)
    {
        await using var db = ConParametro("personas");
        var parametro = db.SystemSettings.Single();

        var r = await new ActualizarParametroCommandHandler(db, Substitute.For<ICurrentUserService>())
            .Handle(new ActualizarParametroCommand(parametro.PublicId, valor), CancellationToken.None);

        r.IsSuccess.Should().BeFalse();
        r.Error!.Code.Should().Be("Validation.VentanasNuevas");
        r.Error.Message.Should().Contain("caja-de-recaudo");
        db.SystemSettings.Single().SettingValue.Should().Be("personas", "lo rechazado no se guarda");
    }
}
