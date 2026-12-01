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
        MotivosDeCargoMasivo.Todos.Should().Contain(MotivosDeCargoMasivo.UnidadNoVigente, MotivosDeCargoMasivo.UnidadSinNumero);

    // 2026-11-30 (pedido del dueño): el número de la obligación de cada vehículo, como lo numeraba el sistema anterior (43-202611001310).

    [Theory]
    [InlineData("43-", 202612, "246", "43-202612000246")]
    [InlineData("43-", 202611, "1310", "43-202611001310")]
    [InlineData("43-", 202701, "1", "43-202701000001")]
    [InlineData(" 44- ", 202612, " 626 ", "44-202612000626")]
    [InlineData("43-", 202612, "a12", "43-202612000A12")]
    public void El_numero_es_el_prefijo_el_periodo_y_el_lateral_en_seis_digitos(string prefijo, int periodo, string lateral, string esperado) =>
        ReglasDeCargoMasivo.NumeroPorUnidad(prefijo, periodo, lateral).Should().Be(esperado);

    [Theory]
    [InlineData(null, "246")]
    [InlineData("", "246")]
    [InlineData("43-", null)]
    [InlineData("43-", "  ")]
    public void Sin_prefijo_o_sin_lateral_no_hay_numero_propio(string? prefijo, string? lateral) =>
        ReglasDeCargoMasivo.NumeroPorUnidad(prefijo, 202612, lateral).Should().BeNull();

    [Fact]
    public void Un_numero_que_no_cabe_en_la_obligacion_no_se_usa()
    {
        ReglasDeCargoMasivo.NumeroPorUnidad("ABCDEFGH", 202612, "246").Should().Be("ABCDEFGH202612000246").And.HaveLength(20);
        ReglasDeCargoMasivo.NumeroPorUnidad("ABCDEFGH", 202612, "1234567").Should().BeNull();
    }

    [Fact]
    public void Laterales_distintos_dan_numeros_distintos_aunque_uno_sea_prefijo_del_otro() =>
        ReglasDeCargoMasivo.NumeroPorUnidad("43-", 202612, "11").Should().NotBe(ReglasDeCargoMasivo.NumeroPorUnidad("43-", 202612, "111"));

    [Fact]
    public void La_linea_omitida_guarda_el_numero_que_hubiera_tenido() =>
        BulkChargeLine.Omitida(1, 7, 2, 202611, 3, MotivosDeCargoMasivo.YaCargado, null, referencia: "VQA981", numero: "43-202611001204")
            .LoanNumber.Should().Be("43-202611001204");
}
