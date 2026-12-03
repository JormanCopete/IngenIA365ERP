using FluentAssertions;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Setup;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Receipts.Configuration;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.Setup;

/// <summary>Feature 032: las opciones de descuento de un concepto vario (el SOAT): el cálculo, sus reglas en la caja y su configuración.</summary>
public sealed class DescuentosDeConceptosTests
{
    private static readonly DateOnly Hoy = new(2026, 12, 3);
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();
    private readonly MiscConcept _soat;
    private readonly Person _asociado, _particular;

    public DescuentosDeConceptosTests()
    {
        _soat = new MiscConcept { Code = "SOAT", Name = "SOAT", Direction = MiscConceptDirection.Income };
        _asociado = new Person { FirstName = "Ana", LastName = "Asociada", TaxId = "2001", IsAssociate = true };
        _particular = new Person { FirstName = "Pedro", LastName = "Particular", TaxId = "2002" };
        _db.MiscConcepts.Add(_soat);
        _db.People.AddRange(_asociado, _particular);
        _db.SaveChanges();
    }

    private MiscConceptDiscountOption Opcion(string codigo, decimal fraccion, decimal? valor = null, bool soloAsociados = true, DateOnly? desde = null,
        DateOnly? hasta = null)
    {
        var o = new MiscConceptDiscountOption
        {
            MiscConceptId = _soat.Id, Code = codigo, Name = $"Opción {codigo}", Fraction = fraccion, Amount = valor, OnlyAssociates = soloAsociados,
            ValidFrom = desde ?? new DateOnly(2026, 1, 1), ValidTo = hasta, Status = ReceiptsCatalogStatus.Active,
        };
        _db.MiscConceptDiscountOptions.Add(o);
        _db.SaveChanges();
        return o;
    }

    [Theory]
    [InlineData(0.5, null, 450_000, 225_000)]
    [InlineData(0.15, null, 333_333, 50_000)]
    [InlineData(0, 100_000.0, 450_000, 100_000)]
    [InlineData(0, 600_000.0, 450_000, 450_000)]
    public void El_descuento_es_el_porcentaje_al_peso_o_el_valor_fijo_a_lo_sumo_el_valor(double fraccion, double? fijo, double valor, double esperado)
    {
        var o = new MiscConceptDiscountOption { Fraction = (decimal)fraccion, Amount = (decimal?)fijo };
        o.Descuento((decimal)valor).Should().Be((decimal)esperado);
    }

    [Fact]
    public async Task Con_la_opcion_vigente_y_un_asociado_calcula_el_descuento()
    {
        Opcion("D50", 0.5m);
        var r = await DescuentosDeConceptos.CalcularAsync(_db, _soat, "d50", 450_000m, Hoy, _asociado.Id, CancellationToken.None);
        r.IsSuccess.Should().BeTrue();
        r.Value.Descuento.Should().Be(225_000m);
        r.Value.Opcion.Code.Should().Be("D50");
    }

    [Fact]
    public async Task Solo_asociados_rechaza_a_quien_no_es_asociado()
    {
        Opcion("D50", 0.5m);
        var r = await DescuentosDeConceptos.CalcularAsync(_db, _soat, "D50", 450_000m, Hoy, _particular.Id, CancellationToken.None);
        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be(DescuentosDeConceptos.CodigoInvalido);
    }

    [Fact]
    public async Task Sin_solo_asociados_cualquiera_lo_recibe()
    {
        Opcion("D10", 0.1m, soloAsociados: false);
        var r = await DescuentosDeConceptos.CalcularAsync(_db, _soat, "D10", 450_000m, Hoy, _particular.Id, CancellationToken.None);
        r.Value.Descuento.Should().Be(45_000m);
    }

    [Fact]
    public async Task Una_opcion_vencida_o_inactiva_no_aplica()
    {
        Opcion("VIEJA", 0.5m, hasta: new DateOnly(2026, 11, 30));
        var inactiva = Opcion("INACT", 0.5m);
        inactiva.Status = ReceiptsCatalogStatus.Inactive;
        _db.SaveChanges();
        (await DescuentosDeConceptos.CalcularAsync(_db, _soat, "VIEJA", 450_000m, Hoy, _asociado.Id, CancellationToken.None)).IsFailure.Should().BeTrue();
        (await DescuentosDeConceptos.CalcularAsync(_db, _soat, "INACT", 450_000m, Hoy, _asociado.Id, CancellationToken.None)).IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task El_descuento_no_puede_cubrir_todo_el_valor()
    {
        Opcion("FIJO", 0m, 500_000m);
        var r = await DescuentosDeConceptos.CalcularAsync(_db, _soat, "FIJO", 450_000m, Hoy, _asociado.Id, CancellationToken.None);
        r.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task Un_concepto_de_anticipo_no_admite_descuento()
    {
        Opcion("D50", 0.5m);
        _soat.IsAdvance = true;
        var r = await DescuentosDeConceptos.CalcularAsync(_db, _soat, "D50", 450_000m, Hoy, _asociado.Id, CancellationToken.None);
        r.IsFailure.Should().BeTrue();
    }

    [Theory]
    [InlineData("D50", "Mitad", 0.5, null, true)]
    [InlineData("F100", "Cien mil", 0, 100_000.0, true)]
    [InlineData("", "Sin código", 0.5, null, false)]
    [InlineData("D 50", "Con espacio", 0.5, null, false)]
    [InlineData("D100", "Todo", 1, null, false)]
    [InlineData("AMBOS", "Los dos", 0.5, 100_000.0, false)]
    [InlineData("NADA", "Nada", 0, null, false)]
    public void Valida_los_datos_de_la_opcion(string codigo, string nombre, double fraccion, double? fijo, bool valida)
    {
        var problema = DescuentosDeConceptos.Problema(codigo, nombre, (decimal)fraccion, (decimal?)fijo, Hoy, null);
        (problema is null).Should().Be(valida, problema);
    }

    [Fact]
    public async Task Una_tarifa_nueva_del_mismo_codigo_cierra_la_anterior_la_vispera()
    {
        var anterior = Opcion("D50", 0.5m);
        var handler = new CreateMiscConceptDiscountOptionCommandHandler(_db);
        var r = await handler.Handle(new CreateMiscConceptDiscountOptionCommand(_soat.PublicId, "d50", "Mitad 2027", 0.4m, null, true, new DateOnly(2027, 1, 1)),
            CancellationToken.None);
        r.IsSuccess.Should().BeTrue();
        r.Value.Options.Should().HaveCount(2);
        (await _db.MiscConceptDiscountOptions.AsNoTracking().FirstAsync(o => o.Id == anterior.Id)).ValidTo.Should().Be(new DateOnly(2026, 12, 31));
    }

    [Fact]
    public async Task Una_tarifa_que_no_empieza_despues_de_la_ultima_se_rechaza()
    {
        Opcion("D50", 0.5m, desde: new DateOnly(2026, 12, 1));
        var handler = new CreateMiscConceptDiscountOptionCommandHandler(_db);
        var r = await handler.Handle(new CreateMiscConceptDiscountOptionCommand(_soat.PublicId, "D50", "Otra", 0.4m, null, true, new DateOnly(2026, 12, 1)),
            CancellationToken.None);
        r.Error.Code.Should().Be(CodigosDeDescuentosDeConceptos.Traslape);
    }

    [Fact]
    public async Task Un_concepto_de_egreso_no_admite_opciones()
    {
        var egreso = new MiscConcept { Code = "EGR", Name = "Egreso", Direction = MiscConceptDirection.Expense };
        _db.MiscConcepts.Add(egreso);
        _db.SaveChanges();
        var r = await new CreateMiscConceptDiscountOptionCommandHandler(_db).Handle(
            new CreateMiscConceptDiscountOptionCommand(egreso.PublicId, "D50", "Mitad", 0.5m, null, true, Hoy), CancellationToken.None);
        r.Error.Code.Should().Be(CodigosDeDescuentosDeConceptos.ConceptoInvalido);
    }

    [Fact]
    public async Task Editar_no_deja_traslapar_con_la_tarifa_siguiente()
    {
        var primera = Opcion("D50", 0.5m, hasta: new DateOnly(2026, 12, 31));
        Opcion("D50", 0.4m, desde: new DateOnly(2027, 1, 1));
        var handler = new UpdateMiscConceptDiscountOptionCommandHandler(_db);
        var r = await handler.Handle(new UpdateMiscConceptDiscountOptionCommand(primera.PublicId, "Mitad", true, null, ReceiptsCatalogStatus.Active),
            CancellationToken.None);
        r.Error.Code.Should().Be(CodigosDeDescuentosDeConceptos.Traslape);
        var ok = await handler.Handle(new UpdateMiscConceptDiscountOptionCommand(primera.PublicId, "Mitad", false, new DateOnly(2026, 12, 15),
            ReceiptsCatalogStatus.Active), CancellationToken.None);
        ok.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Las_vigentes_salen_por_concepto()
    {
        Opcion("D50", 0.5m);
        Opcion("D10", 0.1m, hasta: new DateOnly(2026, 11, 30));
        var vigentes = await DescuentosDeConceptos.VigentesAsync(_db, [_soat.Id], Hoy, CancellationToken.None);
        vigentes[_soat.Id].Select(o => o.Code).Should().Equal("D50");
    }
}
