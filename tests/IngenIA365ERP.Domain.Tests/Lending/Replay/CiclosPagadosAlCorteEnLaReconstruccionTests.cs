using FluentAssertions;
using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Replay;
using IngenIA365ERP.Domain.Lending.Schedules;
using IngenIA365ERP.Domain.Lending.Rates;

namespace IngenIA365ERP.Domain.Tests.Lending.Replay;

/// <summary>
/// 2026-11-29 (pedido del dueño): los ciclos pagados al corte (<c>PrepaidCyclesAtCutoff</c>) corren el plan migrado —cada cuota conserva su número y su
/// capital, el inicio y el vencimiento se mueven— y el interés de la primera cuota corre desde su nuevo inicio, no desde el corte.
/// </summary>
public class CiclosPagadosAlCorteEnLaReconstruccionTests
{
    private static readonly DateOnly Corte = new(2026, 11, 30);
    private const decimal Capital = 1_200_000m;

    /// <summary>Un crédito migrado al corte: seis cuotas mensuales de 200.000 de capital, la primera vence el 2 de diciembre (período desde el 2 de noviembre).</summary>
    private static EntradaDeReconstruccion Migrado()
    {
        var ea = 0.24m;
        var redondeo = RedondeoDeCartera.AlCentavo;
        var condiciones = new CondicionesDeCredito(VersionesDeReglas.Vigente, ea, DefaultRateKind.RelativeToCurrent, DayCountConvention.Thirty360,
            RateEquivalence.Compound, RepaymentPeriodicity.Monthly, redondeo) { FactorDeMora = 1.5m };
        var cuotas = Enumerable.Range(1, 6).Select(i => new CuotaMigrada(i, new DateOnly(2026, 12, 2).AddMonths(i - 1), 200_000m)
        {
            Desde = i == 1 ? new DateOnly(2026, 11, 2) : null,
        }).ToList();
        var apertura = new EntradaDeOperacion("O1", LoanOperationKind.OpeningBalance, Corte, CreditosDePrueba.Instante(Corte), 1)
        {
            Saldos = [new SaldoInicialDeCredito(LoanConcept.Principal, null, Capital)],
            CuotasMigradas = cuotas,
        };
        return new EntradaDeReconstruccion(condiciones, null, [apertura], CreditosDePrueba.Siempre)
        {
            Usura = CreditosDePrueba.UsuraMensual(new DateOnly(2026, 6, 1), 18, 0.30m),
            UmbralesDeSuspension = [new ValorConVigencia<int>(new DateOnly(2020, 1, 1), 61)],
        };
    }

    private static EntradaDeReconstruccion ConCiclos(int ciclos)
    {
        var e = Migrado();
        return e with
        {
            Operaciones = [.. e.Operaciones, new EntradaDeOperacion("C1", LoanOperationKind.PrepaidCyclesAtCutoff, Corte, CreditosDePrueba.Instante(Corte, 18), 2)
            {
                Contenido = new ContenidoDeCiclosPagadosAlCorte(ciclos),
            }],
        };
    }

    [Fact]
    public void El_plan_se_corre_los_ciclos_pagados_con_el_mismo_capital()
    {
        var antes = MotorDeCartera.Reconstruir(Migrado(), Corte).Plan!;
        var despues = MotorDeCartera.Reconstruir(ConCiclos(1), Corte).Plan!;

        despues.Cuotas.Select(c => c.Numero).Should().Equal(antes.Cuotas.Select(c => c.Numero));
        despues.Cuotas.Select(c => c.Capital).Should().Equal(antes.Cuotas.Select(c => c.Capital));
        despues.Cuotas.Select(c => c.Vencimiento).Should().Equal(antes.Cuotas.Select(c => c.Vencimiento.AddMonths(1)));
        despues.Cuotas[0].Desde.Should().Be(new DateOnly(2026, 12, 2), "el período de la primera cuota pendiente empieza donde vencía la pagada");
    }

    [Fact]
    public void La_primera_cuota_cobra_un_periodo_completo_desde_su_nuevo_inicio_y_nada_antes()
    {
        var despues = MotorDeCartera.Reconstruir(ConCiclos(1), new DateOnly(2026, 12, 1));
        var plan = despues.Plan!;
        var rd = EquivalenciaDeTasas.TasaDiaria(0.24m, DayCountConvention.Thirty360, RateEquivalence.Compound, RepaymentPeriodicity.Monthly);
        var esperado = RedondeoDeCartera.AlCentavo.Concepto(Capital * EquivalenciaDeTasas.TasaDelPeriodo(rd, 30, RateEquivalence.Compound));

        plan.Cuotas[0].Interes.Should().Be(esperado, "treinta días sobre todo el saldo, del 2 de diciembre al 2 de enero");
        despues.Saldo(LoanConcept.CurrentInterest).Should().Be(0m, "antes del nuevo inicio del período no se causa nada");
    }

    [Fact]
    public void Tres_ciclos_dejan_la_primera_cuota_en_marzo_y_diciembre_sin_nada_vencido()
    {
        var despues = MotorDeCartera.Reconstruir(ConCiclos(3), new DateOnly(2026, 12, 31));

        despues.Plan!.Cuotas[0].Vencimiento.Should().Be(new DateOnly(2027, 3, 2));
        despues.CapitalVencido.Should().Be(0m);
        despues.Saldo(LoanConcept.CurrentInterest).Should().Be(0m, "el período de la primera cuota empieza el 2 de febrero");
    }

    [Fact]
    public void Al_vencer_la_primera_cuota_lo_causado_es_su_interes()
    {
        var alVencer = MotorDeCartera.Reconstruir(ConCiclos(1), new DateOnly(2027, 1, 2), Corte);

        alVencer.Libro.Movimientos.Where(m => m.Clase == LoanTransactionKind.Accrual && m.Concepto == LoanConcept.CurrentInterest).Min(m => m.Dia)
            .Should().Be(new DateOnly(2026, 12, 3), "el primer día que causa es el siguiente al último pagado");
        alVencer.Saldo(LoanConcept.CurrentInterest, 1).Should().Be(alVencer.Plan!.Cuotas[0].Interes,
            "el deudor paga en enero el interés de un período, del 2 de diciembre al 2 de enero");
    }
}
