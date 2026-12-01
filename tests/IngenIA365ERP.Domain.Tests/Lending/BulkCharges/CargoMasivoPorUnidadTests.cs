using FluentAssertions;
using IngenIA365ERP.Domain.Entities.Lending.BulkCharges;
using IngenIA365ERP.Domain.Lending.BulkCharges;

namespace IngenIA365ERP.Domain.Tests.Lending.BulkCharges;

/// <summary>
/// 2026-11-30 (pedido del dueño: COOFLOPAL cobra el fondo de solidaridad por vehículo): la ocupación del período es por persona y referencia de la unidad
/// de cobro. El mismo vehículo no se carga dos veces en el período; un dueño con varios recibe uno por cada uno; los demás orígenes siguen igual.
/// </summary>
public class CargoMasivoPorUnidadTests
{
    [Fact]
    public void El_mismo_vehiculo_ocupa_la_misma_clave() =>
        ReglasDeCargoMasivo.Ocupacion(7, "ABC123").Should().Be(ReglasDeCargoMasivo.Ocupacion(7, " ABC123 "));

    [Fact]
    public void Dos_vehiculos_del_mismo_dueno_no_se_estorban() =>
        ReglasDeCargoMasivo.Ocupacion(7, "ABC123").Should().NotBe(ReglasDeCargoMasivo.Ocupacion(7, "XYZ987"));

    [Fact]
    public void Sin_referencia_sigue_siendo_uno_por_persona()
    {
        ReglasDeCargoMasivo.Ocupacion(7, null).Should().Be(ReglasDeCargoMasivo.Ocupacion(7, string.Empty));
        ReglasDeCargoMasivo.Ocupacion(7, null).Should().NotBe(ReglasDeCargoMasivo.Ocupacion(8, null));
    }

    [Fact]
    public void Un_cargo_por_asociado_no_choca_con_uno_por_vehiculo_del_mismo_dueno() =>
        ReglasDeCargoMasivo.Ocupacion(7, null).Should().NotBe(ReglasDeCargoMasivo.Ocupacion(7, "ABC123"));

    [Fact]
    public void La_linea_omitida_guarda_su_referencia_y_las_demas_van_vacias()
    {
        BulkChargeLine.Omitida(1, 7, 2, 202612, 3, MotivosDeCargoMasivo.Retirado, null, referencia: "ABC123").Reference.Should().Be("ABC123");
        BulkChargeLine.Omitida(1, 7, 2, 202612, 3, MotivosDeCargoMasivo.Retirado, null).Reference.Should().BeEmpty();
        new BulkChargeLine().Reference.Should().BeEmpty();
    }

    [Fact]
    public void El_motivo_de_la_unidad_no_vigente_esta_en_el_catalogo() =>
        MotivosDeCargoMasivo.Todos.Should().Contain(MotivosDeCargoMasivo.UnidadNoVigente);
}
