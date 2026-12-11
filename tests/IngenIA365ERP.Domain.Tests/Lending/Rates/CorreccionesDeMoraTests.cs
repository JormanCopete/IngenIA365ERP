using FluentAssertions;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Replay;

namespace IngenIA365ERP.Domain.Tests.Lending.Rates;

/// <summary>
/// 2026-12-11: las correcciones de la tasa de mora fija rigen día por día desde su fecha valor; antes rige la sellada, y si dos rigen el mismo día
/// manda la registrada después.
/// </summary>
public class CorreccionesDeMoraTests
{
    private static readonly CondicionesDeCredito Selladas = new("LND-2026.1", 0.2m, DefaultRateKind.RelativeToCurrent, DayCountConvention.Actual365,
        RateEquivalence.Compound, RepaymentPeriodicity.Monthly, RedondeoDeCartera.AlCentavo) { FactorDeMora = 1.5m };

    [Fact]
    public void Sin_correcciones_rige_la_sellada()
    {
        Selladas.MoraDelDia(new DateOnly(2027, 1, 5)).Should().Be((DefaultRateKind.RelativeToCurrent, (decimal?)null));
    }

    [Fact]
    public void Cada_correccion_rige_desde_su_fecha_y_la_ultima_registrada_manda()
    {
        var c = Selladas with
        {
            CorreccionesDeMora = [new ValorConVigencia<decimal>(new DateOnly(2027, 1, 10), 0.25m), new ValorConVigencia<decimal>(new DateOnly(2027, 1, 5), 0.2m)],
        };

        c.MoraDelDia(new DateOnly(2027, 1, 4)).Should().Be((DefaultRateKind.RelativeToCurrent, (decimal?)null), "antes de toda corrección");
        c.MoraDelDia(new DateOnly(2027, 1, 5)).Should().Be((DefaultRateKind.Fixed, (decimal?)0.2m));
        c.MoraDelDia(new DateOnly(2027, 1, 12)).Should().Be((DefaultRateKind.Fixed, (decimal?)0.2m),
            "la registrada después rige desde el 5 y reemplaza a la anterior también desde el 10");
    }
}
