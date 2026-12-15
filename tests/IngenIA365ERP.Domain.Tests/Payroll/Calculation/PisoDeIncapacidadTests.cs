using FluentAssertions;
using IngenIA365ERP.Domain.Payroll.Calculation;

namespace IngenIA365ERP.Domain.Tests.Payroll.Calculation;

/// <summary>
/// El día de incapacidad general no se paga por debajo del salario mínimo diario. Los casos
/// dorados 02, 08 y 24 a 26 fijan los valores del mes; aquí, lo que un caso mensual no mira: la
/// incapacidad que cruza dos quincenas, la explicación que ve la persona y la huella.
/// </summary>
public class PisoDeIncapacidadTests
{
    private static CasoDorado Caso(string archivo) => CasoDorado.Cargar(Path.Combine(CasoDorado.DirectorioDeCasos, archivo));

    private static CasoDorado Quincena(int desde, int hasta)
    {
        var caso = Caso("08-incapacidad-de-diez-dias.json");
        caso.Periodo = new() { Inicio = new(2026, 4, desde), Fin = new(2026, 4, hasta), Periodicidad = Domain.Enums.Payroll.PayrollPeriodicity.Biweekly };
        caso.Empleado.Salarios = [new() { Desde = new(2023, 2, 1), Mensual = 1750905m }];
        caso.Novedades = [new() { Concepto = WellKnownConceptCodes.GeneralSickLeave, Desde = new(2026, 4, 13), Hasta = new(2026, 4, 17) }];
        return caso;
    }

    private static CalculationLine Incapacidad(CasoDorado caso) =>
        new PayrollCalculationEngine().Calculate(caso.ConstruirEntrada()).Lines.Single(l => l.Code == WellKnownConceptCodes.GeneralSickLeave);

    [Theory]
    [InlineData(1, 15, 3, 175091)]   // 13 al 15: 3 × 58.363,50 = 175.090,50
    [InlineData(16, 30, 2, 116727)]  // 16 y 17: 2 × 58.363,50
    public void Una_incapacidad_que_cruza_dos_quincenas_paga_el_piso_por_los_dias_de_cada_una(int desde, int hasta, int dias, decimal valor)
    {
        var linea = Incapacidad(Quincena(desde, hasta));

        linea.Quantity.Should().Be(dias);
        linea.Amount.Should().Be(valor);
    }

    [Fact]
    public void La_explicacion_dice_que_se_aplico_el_piso_y_de_que_salario_minimo()
    {
        var explicacion = Incapacidad(Quincena(16, 30)).Explanation;

        explicacion.Steps.Should().Contain(s => s.Label == "Valor día con el porcentaje");
        explicacion.Steps.Should().Contain(s => s.Label.StartsWith("Piso: salario mínimo diario (SMMLV", StringComparison.Ordinal) && s.Value == 58363.5m);
        explicacion.Parameter!.Code.Should().Be(LegalParameterCodes.Smmlv, "el valor sale del salario mínimo, no del porcentaje");
        explicacion.Summary.Should().NotContain("%", "con el piso el día se paga completo, sin porcentaje");
    }

    [Fact]
    public void Quien_gana_menos_del_minimo_ve_que_el_piso_es_su_propio_salario()
    {
        var explicacion = Incapacidad(Caso("25-incapacidad-medio-tiempo-piso-en-su-salario.json")).Explanation;

        explicacion.Steps.Should().Contain(s => s.Label.StartsWith("Piso: su propio salario diario", StringComparison.Ordinal) && s.Value == 30000m);
    }

    [Fact]
    public void Por_encima_del_minimo_diario_la_explicacion_no_menciona_el_piso()
    {
        var explicacion = Incapacidad(Caso("24-incapacidad-salario-alto-sin-piso.json")).Explanation;

        explicacion.Steps.Should().NotContain(s => s.Label.StartsWith("Piso", StringComparison.Ordinal));
    }

    [Fact]
    public void La_politica_cambia_la_huella_solo_de_quien_tiene_incapacidad()
    {
        static string Huella(string archivo, bool piso)
        {
            var caso = Caso(archivo);
            caso.Politicas.PisoDeIncapacidad = piso;
            return InputsHasher.Compute(caso.ConstruirEntrada());
        }

        Huella("08-incapacidad-de-diez-dias.json", true).Should().NotBe(Huella("08-incapacidad-de-diez-dias.json", false));
        Huella("01-tiempo-completo-mes-entero.json", true).Should().Be(Huella("01-tiempo-completo-mes-entero.json", false));
    }
}
