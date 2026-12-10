using FluentAssertions;
using IngenIA365ERP.Domain.Payroll.Calculation;
using IngenIA365ERP.Domain.Payroll.Settlements;
using IngenIA365ERP.Domain.Tests.Payroll.Calculation;
using IngenIA365ERP.Domain.Tests.Payroll.Settlements;

namespace IngenIA365ERP.Domain.Tests.Payroll;

/// <summary>
/// Puesta en marcha de la nómina a mitad de semestre (2026-12-10): quien se retiró antes del arranque
/// no entra a la prima ni a las cesantías, y la prima de diciembre, aprobada antes del 20 con corte al
/// 31, apaga la provisión de prima de la quincena que la sigue.
/// </summary>
public class ArranqueYPrimaYaPagadaTests
{
    private static SettlementInput Liquidacion(string archivo) =>
        CasoDoradoLiquidacion.Cargar(Path.Combine(CasoDoradoLiquidacion.DirectorioDeCasos, archivo))[0].ConstruirEntrada();

    private static void Fijar(object objeto, string propiedad, object? valor) =>
        objeto.GetType().GetProperty(propiedad)!.SetValue(objeto, valor);

    [Theory]
    [InlineData("01-prima-fija.json", "PRIMA")]
    [InlineData("03-cesantias-estable.json", "CESANTIAS")]
    public void El_retirado_antes_del_arranque_queda_excluido(string archivo, string concepto)
    {
        var entrada = Liquidacion(archivo);
        var retiro = entrada.CutoffDate.Date.AddMonths(-3);
        Fijar(entrada, nameof(SettlementInput.Employee), entrada.Employee with { TerminationDate = retiro });
        Fijar(entrada, nameof(SettlementInput.Policies), entrada.Policies with { PayrollStartDate = retiro.AddMonths(1) });

        var r = new SettlementCalculationEngine().Calculate(entrada);

        r.ExclusionReasonCode.Should().Be(SettlementReasonCodes.RetiradoAntesDelArranque);
        r.Lines.Should().BeEmpty();
        r.Skips.Should().Contain(s => s.ConceptCode == concepto && s.ReasonCode == SettlementReasonCodes.RetiradoAntesDelArranque);
        r.Warnings.Should().NotContain(w => w.Contains("saldo inicial"), "al excluido no se le pide saldo inicial");
    }

    [Fact]
    public void El_retirado_despues_del_arranque_si_entra()
    {
        var entrada = Liquidacion("01-prima-fija.json");
        var retiro = entrada.CutoffDate.Date.AddMonths(-1);
        Fijar(entrada, nameof(SettlementInput.Employee), entrada.Employee with { TerminationDate = retiro });
        Fijar(entrada, nameof(SettlementInput.Policies), entrada.Policies with { PayrollStartDate = retiro.AddMonths(-2) });

        var r = new SettlementCalculationEngine().Calculate(entrada);

        r.ExclusionReasonCode.Should().NotBe(SettlementReasonCodes.RetiradoAntesDelArranque);
        r.Lines.Should().Contain(l => l.Code == "PRIMA" && l.Amount > 0m);
    }

    private static CalculationInput Ordinaria() =>
        CasoDorado.Cargar(Path.Combine(CasoDorado.DirectorioDeCasos, "01-tiempo-completo-mes-entero.json")).ConstruirEntrada();

    [Fact]
    public void La_prima_aprobada_hasta_el_fin_del_periodo_apaga_su_provision()
    {
        var entrada = Ordinaria();
        var sinPrima = new PayrollCalculationEngine().Calculate(entrada);
        sinPrima.Lines.Should().Contain(l => l.Code == WellKnownConceptCodes.ServiceBonusProvision && l.Amount > 0m, "control: sin prima aprobada sí provisiona");

        Fijar(entrada, nameof(CalculationInput.Employee), entrada.Employee with { ServiceBonusPaidThrough = entrada.Period.EndDate.Date });
        var conPrima = new PayrollCalculationEngine().Calculate(entrada);

        conPrima.Lines.Should().NotContain(l => l.Code == WellKnownConceptCodes.ServiceBonusProvision);
        conPrima.Skips.Should().Contain(s => s.StartsWith(WellKnownConceptCodes.ServiceBonusProvision) && s.Contains("ya se aprobó"));
        conPrima.Lines.Should().Contain(l => l.Code == WellKnownConceptCodes.SeveranceProvision && l.Amount > 0m, "las demás provisiones siguen");
        conPrima.InputsHash.Should().NotBe(sinPrima.InputsHash, "el insumo cambió: el borrador viejo queda desactualizado");
    }

    [Fact]
    public void La_prima_aprobada_antes_del_fin_del_periodo_no_apaga_la_provision()
    {
        var entrada = Ordinaria();
        Fijar(entrada, nameof(CalculationInput.Employee), entrada.Employee with { ServiceBonusPaidThrough = entrada.Period.StartDate.Date.AddDays(-1) });

        var r = new PayrollCalculationEngine().Calculate(entrada);

        r.Lines.Should().Contain(l => l.Code == WellKnownConceptCodes.ServiceBonusProvision && l.Amount > 0m);
    }
}
