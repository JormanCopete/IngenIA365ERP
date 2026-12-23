using FluentAssertions;
using IngenIA365ERP.Domain.Accounting.Budgeting;

namespace IngenIA365ERP.Domain.Tests.Accounting.Budgeting;

/// <summary>Feature 042, P2: casos dorados de la proyección, calculados a mano.</summary>
public class MotorDeProyeccionTests
{
    private static HistoriaDelAnio Igual(int anio, decimal porMes) => new(anio, Enumerable.Repeat<decimal?>(porMes, 12).ToList());

    private static HistoriaDelAnio Con(int anio, params (int Mes, decimal Valor)[] meses)
    {
        var m = new decimal?[12];
        foreach (var (mes, valor) in meses) m[mes - 1] = valor;
        return new(anio, m);
    }

    private static ReglaDeProyeccion Regla(MetodoDeProyeccion metodo, decimal aumento = 0m, int desde = 1, RepartoMensual reparto = RepartoMensual.Seasonal) =>
        new(metodo, new AumentoDeProyeccion(aumento, desde), reparto);

    [Fact]
    public void Mismo_mes_aplica_el_aumento_a_cada_mes()
    {
        var meses = Enumerable.Range(1, 12).Select(i => (decimal?)(i * 1000m)).ToList();
        var r = MotorDeProyeccion.Proyectar(2027, [new(2026, meses)], Regla(MetodoDeProyeccion.SameMonth, 0.0662m));

        r.PorRevisar.Should().BeFalse();
        r.Meses[0].Should().Be(1066m, "1.000 × 1,0662 = 1.066,2");
        r.Total.Should().Be(83164m, "78.000 × 1,0662 = 83.163,6");
    }

    [Fact]
    public void Mismo_mes_con_un_mes_sin_dato_queda_por_revisar_y_no_lo_toma_como_cero()
    {
        var r = MotorDeProyeccion.Proyectar(2027, [Con(2026, [.. Enumerable.Range(1, 11).Select(m => (m, 100m))])], Regla(MetodoDeProyeccion.SameMonth));
        r.PorRevisar.Should().BeTrue();
        r.Total.Should().Be(0m);
        r.Notas.Should().ContainSingle().Which.Should().Contain("(12)");
    }

    [Fact]
    public void Un_acumulado_de_apertura_se_anualiza_con_sus_meses_y_se_reparte_por_igual_diciendolo()
    {
        // Apertura al 30/11 con 11.000.000: 1.000.000 al mes × 12 × 1,101 = 13.212.000.
        var apertura = new HistoriaDelAnio(2026, new decimal?[12], 11_000_000m, 11);
        var r = MotorDeProyeccion.Proyectar(2027, [apertura], Regla(MetodoDeProyeccion.Annualized, 0.101m));
        r.Total.Should().Be(13_212_000m);
        r.Meses.Should().OnlyContain(m => m == 1_101_000m);
        r.MesesUsados.Should().Be(11);
        r.Notas.Should().ContainSingle().Which.Should().Contain("por igual");
    }

    [Fact]
    public void La_apertura_y_diciembre_del_libro_suman_el_anio_completo()
    {
        var h = new HistoriaDelAnio(2026, Con(2026, (12, 3_000m)).Meses, 11_000m, 11);
        MotorDeProyeccion.Proyectar(2027, [h], Regla(MetodoDeProyeccion.Annualized)).Total.Should().Be(14_000m, "no se vuelve a anualizar");
    }

    [Fact]
    public void El_aumento_desde_julio_deja_los_primeros_seis_meses_como_estaban()
    {
        var r = MotorDeProyeccion.Proyectar(2027, [Igual(2026, 1000m)], Regla(MetodoDeProyeccion.Annualized, 0.10m, desde: 7));
        r.Meses.Should().Equal(1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1100m, 1100m, 1100m, 1100m, 1100m, 1100m);
    }

    [Fact]
    public void Promedio_con_pesos_50_30_20()
    {
        // 12.000 × 0,5 + 10.800 × 0,3 + 9.600 × 0,2 = 6.000 + 3.240 + 1.920 = 11.160.
        var regla = Regla(MetodoDeProyeccion.MultiYearAverage) with { PesosPorAnio = new Dictionary<int, decimal> { [2026] = 50m, [2025] = 30m, [2024] = 20m } };
        MotorDeProyeccion.Proyectar(2027, [Igual(2024, 800m), Igual(2025, 900m), Igual(2026, 1000m)], regla).Total.Should().Be(11_160m);
    }

    [Fact]
    public void Si_falta_un_anio_con_peso_se_reparte_entre_los_demas_y_se_dice()
    {
        // Sólo 2026 (50) y 2025 (30): (12.000 × 50 + 10.800 × 30) / 80 = 11.550.
        var regla = Regla(MetodoDeProyeccion.MultiYearAverage) with { PesosPorAnio = new Dictionary<int, decimal> { [2026] = 50m, [2025] = 30m, [2024] = 20m } };
        var r = MotorDeProyeccion.Proyectar(2027, [Igual(2025, 900m), Igual(2026, 1000m)], regla);
        r.Total.Should().Be(11_550m);
        r.Notas.Should().ContainSingle().Which.Should().Contain("2024");
    }

    [Fact]
    public void Tendencia_compuesta_entre_el_primer_y_el_ultimo_anio()
    {
        // 12.000 → 14.520 en dos años = 10 % anual; 14.520 × 1,1 = 15.972.
        var r = MotorDeProyeccion.Proyectar(2027, [Igual(2024, 1000m), Igual(2026, 1210m)], Regla(MetodoDeProyeccion.Trend));
        r.Total.Should().Be(15_972m);
        r.Notas.Should().ContainSingle().Which.Should().Contain("10");
    }

    [Fact]
    public void Tendencia_sin_dos_anios_completos_o_con_base_en_cero_queda_por_revisar()
    {
        MotorDeProyeccion.Proyectar(2027, [Igual(2026, 1000m)], Regla(MetodoDeProyeccion.Trend)).PorRevisar.Should().BeTrue();
        MotorDeProyeccion.Proyectar(2027, [Igual(2025, 0m), Igual(2026, 1000m)], Regla(MetodoDeProyeccion.Trend)).PorRevisar.Should().BeTrue();
    }

    [Fact]
    public void Ultimos_meses_cruza_de_un_anio_a_otro_y_no_salta_huecos()
    {
        // Feb y ene de 2026 y dic de 2025: (300 + 200 + 100) / 3 × 12 = 2.400.
        var historia = new[] { Con(2025, (12, 100m)), Con(2026, (1, 200m), (2, 300m)) };
        MotorDeProyeccion.Proyectar(2027, historia, Regla(MetodoDeProyeccion.LastMonths) with { UltimosMeses = 3 }).Total.Should().Be(2_400m);
        MotorDeProyeccion.Proyectar(2027, historia, Regla(MetodoDeProyeccion.LastMonths) with { UltimosMeses = 4 }).PorRevisar.Should().BeTrue();
    }

    [Fact]
    public void Valor_fijo_no_necesita_historia_y_se_reparte_con_la_diferencia_en_diciembre()
    {
        var r = MotorDeProyeccion.Proyectar(2027, [], Regla(MetodoDeProyeccion.Fixed, reparto: RepartoMensual.Equal) with { ValorFijo = 1000m });
        r.Meses.Take(11).Should().OnlyContain(m => m == 83m);
        r.Meses[11].Should().Be(87m);
    }

    [Fact]
    public void Una_base_negativa_no_se_recorta_a_cero_en_silencio()
    {
        var r = MotorDeProyeccion.Proyectar(2027, [Igual(2026, -10m)], Regla(MetodoDeProyeccion.Annualized));
        r.PorRevisar.Should().BeTrue();
        r.BaseAnual.Should().Be(-120m);
        MotorDeProyeccion.Proyectar(2027, [Con(2026, [(1, -5m), .. Enumerable.Range(2, 11).Select(m => (m, 100m))])], Regla(MetodoDeProyeccion.SameMonth))
            .PorRevisar.Should().BeTrue("un solo mes contrario también se revisa");
    }

    [Fact]
    public void El_reparto_estacional_sigue_la_historia_y_el_de_porcentajes_exige_cien()
    {
        var historia = new[] { Con(2026, [(1, 600m), .. Enumerable.Range(2, 10).Select(m => (m, 0m)), (12, 400m)]) };
        var fijo = Regla(MetodoDeProyeccion.Fixed) with { ValorFijo = 2000m };
        MotorDeProyeccion.Proyectar(2027, historia, fijo).Meses.Should().Equal(1200m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 800m);
        MotorDeProyeccion.Proyectar(2027, historia, fijo with { Reparto = RepartoMensual.Percent, Porcentajes = [50m, .. new decimal[11]] }).PorRevisar.Should().BeTrue();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1000)]
    public void Los_meses_siempre_suman_el_total_redondeado(int unidad)
    {
        for (var semilla = 1; semilla <= 200; semilla++)
        {
            var azar = new Random(semilla);
            var meses = Enumerable.Range(0, 12).Select(_ => (decimal?)Math.Round((decimal)azar.NextDouble() * 5_000_000m, 2)).ToList();
            var r = MotorDeProyeccion.Proyectar(2027, [new(2026, meses)], Regla(MetodoDeProyeccion.SameMonth, 0.0662m) with { RedondearA = unidad });
            r.Total.Should().Be(Math.Round(meses.Sum()!.Value * 1.0662m / unidad, 0, MidpointRounding.AwayFromZero) * unidad);
            r.Meses.Should().OnlyContain(m => m >= 0m && m % unidad == 0m);
        }
    }

    [Fact]
    public void La_historia_del_mismo_anio_que_se_presupuesta_no_entra()
    {
        MotorDeProyeccion.Proyectar(2027, [Igual(2027, 500m)], Regla(MetodoDeProyeccion.Annualized)).PorRevisar.Should().BeTrue();
    }
}
