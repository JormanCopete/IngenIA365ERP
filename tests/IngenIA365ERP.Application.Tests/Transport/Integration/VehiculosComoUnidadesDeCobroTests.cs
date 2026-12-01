using FluentAssertions;
using IngenIA365ERP.Application.Platform.Modules;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Application.Transport.Integration;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Transport;
using IngenIA365ERP.Domain.Enums.Transport;
using IngenIA365ERP.Domain.Platform;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Transport.Integration;

/// <summary>
/// 2026-11-30 (pedido del dueño: COOFLOPAL cobra el fondo de solidaridad por vehículo): los vehículos del parque como unidades de cobro de los cargos
/// masivos de Cartera. Una unidad por vehículo activo y no retirado, con su dueño; la referencia es la placa (o el lateral); sin Transporte, nada.
/// </summary>
public class VehiculosComoUnidadesDeCobroTests
{
    private static readonly DateOnly Ingreso = new(2026, 1, 1);
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();
    private Person _dueno = null!, _otro = null!;

    private void Sembrar()
    {
        _dueno = new Person { TaxId = "1010", IdType = "CC", FirstName = "Ana", LastName = "Dueña" };
        _otro = new Person { TaxId = "2020", IdType = "CC", FirstName = "Luis", LastName = "Otro" };
        _db.People.AddRange(_dueno, _otro);
        _db.SaveChanges();
        Vehiculo(_dueno, "AAA111", "101", "0001");
        Vehiculo(_dueno, "BBB222", "102", "0002");
        Vehiculo(_dueno, "CCC333", "103", "0003");
        Vehiculo(_otro, "", "204", "0004");
        var retirado = Vehiculo(_dueno, "DDD444", "105", "0005");
        retirado.Retirar(new DateOnly(2026, 10, 1), "Vendido");
        var inactivo = Vehiculo(_otro, "EEE555", "206", "0006");
        inactivo.CambiarEstado(VehicleStatus.Inactive, new DateOnly(2026, 10, 1));
        _db.SaveChanges();
    }

    private Vehicle Vehiculo(Person dueno, string placa, string lateral, string interno)
    {
        var v = Vehicle.Registrar(dueno, Ingreso);
        (v.Plate, v.RadioCode, v.InternalNumber) = (placa, lateral, interno);
        _db.Vehicles.Add(v);
        return v;
    }

    private static IModulosHabilitados Modulos(bool transporte)
    {
        var m = Substitute.For<IModulosHabilitados>();
        m.DeLaCooperativaActualAsync(Arg.Any<CancellationToken>())
            .Returns(transporte ? new HashSet<string> { ModulosHabilitables.Transporte } : new HashSet<string>());
        return m;
    }

    [Fact]
    public async Task Un_dueno_con_tres_vehiculos_activos_da_tres_unidades_y_los_retirados_o_inactivos_no_cuentan()
    {
        Sembrar();
        var unidades = await new VehiculosComoUnidadesDeCobro(_db, Modulos(true)).VigentesAsync(default);

        unidades.Where(u => u.PersonId == _dueno.Id).Select(u => u.Reference).Should().Equal("AAA111", "BBB222", "CCC333");
        unidades.Should().HaveCount(4);
        unidades.Select(u => u.Reference).Should().NotContain(["DDD444", "EEE555"]);
    }

    [Fact]
    public async Task El_numero_de_la_unidad_es_el_lateral()
    {
        Sembrar();
        var unidades = await new VehiculosComoUnidadesDeCobro(_db, Modulos(true)).VigentesAsync(default);

        unidades.Where(u => u.PersonId == _dueno.Id).Select(u => u.Number).Should().Equal("101", "102", "103");
        unidades.Single(u => u.PersonId == _otro.Id).Number.Should().Be("204");
    }

    [Fact]
    public async Task Sin_placa_la_referencia_es_el_lateral()
    {
        Sembrar();
        var unidades = await new VehiculosComoUnidadesDeCobro(_db, Modulos(true)).VigentesAsync(default);

        unidades.Should().ContainSingle(u => u.PersonId == _otro.Id).Which.Reference.Should().Be("204");
        VehiculosComoUnidadesDeCobro.Referencia(null, null, "0009").Should().Be("0009");
    }

    [Fact]
    public async Task Al_ejecutar_se_relee_si_la_unidad_sigue_vigente_y_es_del_mismo_dueno()
    {
        Sembrar();
        var puerto = new VehiculosComoUnidadesDeCobro(_db, Modulos(true));

        (await puerto.SigueVigenteAsync(_dueno.Id, "AAA111", default)).Should().BeTrue();
        (await puerto.SigueVigenteAsync(_otro.Id, "AAA111", default)).Should().BeFalse("cambió de dueño");
        (await puerto.SigueVigenteAsync(_dueno.Id, "DDD444", default)).Should().BeFalse("se retiró");
        (await puerto.SigueVigenteAsync(_otro.Id, "204", default)).Should().BeTrue();
    }

    [Fact]
    public async Task Sin_Transporte_encendido_no_hay_unidades()
    {
        Sembrar();
        var puerto = new VehiculosComoUnidadesDeCobro(_db, Modulos(false));

        (await puerto.DisponibleAsync(default)).Should().BeFalse();
        (await puerto.VigentesAsync(default)).Should().BeEmpty();
        (await puerto.SigueVigenteAsync(_dueno.Id, "AAA111", default)).Should().BeFalse();
    }
}
