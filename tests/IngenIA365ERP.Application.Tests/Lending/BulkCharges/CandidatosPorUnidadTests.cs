using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Transport;
using IngenIA365ERP.Application.Lending.BulkCharges;
using IngenIA365ERP.Domain.Entities.Lending.BulkCharges;
using IngenIA365ERP.Domain.Lending.BulkCharges;
using static IngenIA365ERP.Application.Lending.BulkCharges.CorridasDeCargoMasivo;

namespace IngenIA365ERP.Application.Tests.Lending.BulkCharges;

/// <summary>
/// 2026-11-30 (pedido del dueño: COOFLOPAL cobra el fondo de solidaridad FDOSOL por cada vehículo del parque): la población de una corrida con origen
/// «Vehículos del parque» es una línea por unidad de cobro, con su dueño como deudor. Las exclusiones del dueño siguen y dicen el motivo; los filtros
/// miran la ficha del dueño.
/// </summary>
public class CandidatosPorUnidadTests
{
    private static readonly DateOnly Fecha = new(2026, 12, 1);

    private static readonly UnidadDeCobro[] Parque =
    [
        new(1, "AAA101", 9), new(1, "AAA102", 9), new(1, "AAA103", 9), new(1, "AAA104", 9), new(1, "AAA105", 9), new(1, "AAA106", 9), new(1, "AAA107", 9),
        new(1, "AAA108", 9),
        new(2, "BBB201", 9),
        new(3, "CCC301", null),
    ];

    private static readonly Dictionary<int, FichaDelDueno> Fichas = new()
    {
        [1] = new FichaDelDueno(10, "C", "M", null),
        [2] = new FichaDelDueno(20, "N", "Q", 5),
        // El 3 no tiene ficha de asociado.
    };

    [Fact]
    public void Un_dueno_con_ocho_vehiculos_tiene_ocho_lineas_cada_una_con_su_placa()
    {
        var candidatos = CandidatosPorUnidad(Parque, Fichas, FiltrosResueltos.Ninguno);

        candidatos.Where(c => c.PersonId == 1).Select(c => c.Reference).Should()
            .Equal("AAA101", "AAA102", "AAA103", "AAA104", "AAA105", "AAA106", "AAA107", "AAA108");
        candidatos.Should().HaveCount(Parque.Length);
        candidatos.Select(c => ReglasDeCargoMasivo.Ocupacion(c.PersonId, c.Reference)).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Cada_candidato_lleva_el_numero_de_su_unidad()
    {
        var candidatos = CandidatosPorUnidad([new UnidadDeCobro(1, "VQA665", 9, "246"), new UnidadDeCobro(1, "WDK926", 9, null)], Fichas,
            FiltrosResueltos.Ninguno);

        candidatos.Select(c => c.UnitNumber).Should().Equal("246", null);
    }

    [Fact]
    public void La_oficina_es_la_de_la_ficha_del_dueno_y_sin_ella_la_del_vehiculo()
    {
        var candidatos = CandidatosPorUnidad(Parque, Fichas, FiltrosResueltos.Ninguno);

        candidatos.First(c => c.PersonId == 1).BranchId.Should().Be(10);
        candidatos.Single(c => c.PersonId == 3).BranchId.Should().BeNull();
        CandidatosPorUnidad([new UnidadDeCobro(3, "X1", 9)], Fichas, FiltrosResueltos.Ninguno).Single().BranchId.Should().Be(9);
    }

    [Fact]
    public void Sin_filtros_el_dueno_sin_ficha_entra_y_queda_omitido_por_no_asociado()
    {
        var sinFicha = CandidatosPorUnidad(Parque, Fichas, FiltrosResueltos.Ninguno).Single(c => c.PersonId == 3);

        // Lo que hace CalcularAsync con cada candidato: la exclusión del dueño (aquí, sin ficha de asociado).
        ReglasDeCargoMasivo.Exclusion(new ReglasDeCargoMasivo.Asociado(false, null, null, null, false, false, false), Fecha)
            .Should().Be(MotivosDeCargoMasivo.NoAsociado);
        sinFicha.Reference.Should().Be("CCC301");
    }

    [Fact]
    public void El_dueno_retirado_no_se_filtra_antes_sino_que_sale_con_su_motivo()
    {
        // La población por unidades no mira el estado de la ficha (los filtros por asociados sí exigen «A»): el retirado llega a la decisión y
        // queda omitido con el motivo, como pidió el dueño.
        CandidatosPorUnidad(Parque, Fichas, FiltrosResueltos.Ninguno).Count(c => c.PersonId == 2).Should().Be(1);
        ReglasDeCargoMasivo.Exclusion(new ReglasDeCargoMasivo.Asociado(true, "R", null, null, false, false, false), Fecha)
            .Should().Be(MotivosDeCargoMasivo.Retirado);
    }

    [Fact]
    public void Los_filtros_miran_la_ficha_del_dueno()
    {
        var porAgencia = CandidatosPorUnidad(Parque, Fichas, new FiltrosResueltos([20], null, null, null));
        porAgencia.Should().ContainSingle().Which.Reference.Should().Be("BBB201");

        var porDescuento = CandidatosPorUnidad(Parque, Fichas, new FiltrosResueltos(null, ["C"], ["M"], null));
        porDescuento.Should().HaveCount(8).And.OnlyContain(c => c.PersonId == 1);

        var porEmpresa = CandidatosPorUnidad(Parque, Fichas, new FiltrosResueltos(null, null, null, [5]));
        porEmpresa.Should().ContainSingle().Which.PersonId.Should().Be(2);
    }

    [Fact]
    public void Con_filtros_el_dueno_sin_ficha_queda_fuera() =>
        CandidatosPorUnidad(Parque, Fichas, new FiltrosResueltos(null, ["C", "N"], null, null)).Should().NotContain(c => c.PersonId == 3);

    [Fact]
    public void Un_segundo_cargo_del_mismo_vehiculo_en_el_periodo_choca_con_el_primero()
    {
        // La corrida anterior dejó ocupado el AAA101 del dueño 1; la nueva sólo choca en ese vehículo, no en los otros siete.
        var ocupados = new HashSet<string> { ReglasDeCargoMasivo.Ocupacion(1, "AAA101") };
        var candidatos = CandidatosPorUnidad(Parque, Fichas, FiltrosResueltos.Ninguno);

        candidatos.Where(c => ocupados.Contains(ReglasDeCargoMasivo.Ocupacion(c.PersonId, c.Reference)))
            .Should().ContainSingle().Which.Reference.Should().Be("AAA101");
    }

    [Fact]
    public void En_los_demas_origenes_la_huella_no_cambia_sin_referencia()
    {
        var run = new BulkChargeRun { CreditLineId = 1, Period = 202612, ChargeDate = Fecha, FirstDueDate = Fecha.AddMonths(1), Amount = 13557m, Installments = 1 };
        var sin = new LineaCalculada(5, 1, 13557m, 1, Fecha.AddMonths(1), default, null, Domain.Enums.Lending.BulkChargeLineStatus.Pending, null, null, null,
            null);
        var con = sin with { Reference = "AAA101" };

        Huella(run, 1, [sin]).Should().NotBe(Huella(run, 1, [con]));
        Huella(run, 1, [sin]).Should().Be(Huella(run, 1, [sin with { Reference = "" }]));
    }
}
