using FluentAssertions;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Payments;
using IngenIA365ERP.Domain.Lending.Replay;
using IngenIA365ERP.Domain.Lending.Schedules;

namespace IngenIA365ERP.Domain.Tests.Lending.Payments;

/// <summary>
/// 2026-12-01 (pedido del dueño): <c>Pagos.AnticipoSoloConModalidadAnticipo</c> = Sí (<see cref="SolicitudDeDistribucion.AbonoInmediato"/>). «Cuota del
/// período» y «Valor libre» cubren lo exigible y después, sin dejar anticipo, los rubros que el libro ya trae de las cuotas siguientes —el interés que la
/// causación reconoció y el capital—, cuota por cuota y con la prelación dentro de cada una, hasta agotar el valor; la «Cuota específica» abona a su cuota
/// aunque no haya vencido; «Anticipo» sigue siendo anticipo. Sin la bandera, todo es como siempre.
/// </summary>
public class AbonoInmediatoTests
{
    private static readonly RedondeoDeCartera Redondeo = RedondeoDeCartera.AlCentavo;

    private static readonly PlanDePagos Plan = GeneradorDePlan.Generar(new EntradaDePlan(1_200_000m, new DateOnly(2026, 8, 1), 12,
        RepaymentPeriodicity.Monthly, AmortizationSystem.LevelPayment, 0.24m, DayCountConvention.Thirty360, RateEquivalence.Compound, Redondeo));

    /// <summary>El 15-08-2026: nada vencido; la causación ya reconoció 10.000 de interés de la cuota 1.</summary>
    private static readonly DateOnly AntesDelPrimerVencimiento = new(2026, 8, 15);

    /// <summary>El 20-10-2026: las cuotas 1 y 2 vencidas y 11.000 de interés de la 3 reconocido.</summary>
    private static readonly DateOnly ConVencidas = new(2026, 10, 20);

    private static EstadoDelCredito AlDia()
    {
        var saldos = Plan.Cuotas.Select(c => new SaldoDeCuota(c.Numero, LoanConcept.Principal, c.Capital)).ToList();
        saldos.Add(new SaldoDeCuota(1, LoanConcept.CurrentInterest, 10_000m));
        return EstadoDelCredito.Armado(AntesDelPrimerVencimiento, Plan, saldos);
    }

    private static EstadoDelCredito ConCuotasVencidas()
    {
        var saldos = Plan.Cuotas.Select(c => new SaldoDeCuota(c.Numero, LoanConcept.Principal, c.Capital)).ToList();
        saldos.AddRange(
        [
            new(1, LoanConcept.CurrentInterest, 21_705.10m), new(2, LoanConcept.CurrentInterest, 20_069.30m), new(3, LoanConcept.CurrentInterest, 11_000m),
        ]);
        return EstadoDelCredito.Armado(ConVencidas, Plan, saldos);
    }

    private static DistribucionDePago Distribuir(EstadoDelCredito estado, PaymentModality modalidad, decimal valor, bool inmediato = true, int? cuota = null) =>
        AplicadorDePagos.Distribuir(estado, new SolicitudDeDistribucion(modalidad, valor, estado.Fecha) { AbonoInmediato = inmediato, Cuota = cuota },
            Prelacion.PorDefecto, Redondeo);

    private static void CuadraElValor(DistribucionDePago d) =>
        (d.Lineas.Sum(l => l.Monto) + d.Anticipo + d.SaldoAFavor + d.Excedente - d.AnticipoUsado.Sum(l => l.Monto)).Should().Be(d.Valor);

    [Theory]
    [InlineData(PaymentModality.CycleInstallment)]
    [InlineData(PaymentModality.FreeAmount)]
    public void Sin_nada_vencido_abona_a_la_cuota_siguiente_por_la_prelacion_y_deja_pendiente_lo_que_no_alcanza(PaymentModality modalidad)
    {
        var d = Distribuir(AlDia(), modalidad, 50_000m);

        d.Lineas.Select(l => (l.Cuota, l.Concepto, l.Monto)).Should().Equal(
            (1, LoanConcept.CurrentInterest, 10_000m), (1, LoanConcept.Principal, 40_000m));
        d.Anticipo.Should().Be(0m, "sólo la modalidad «Anticipo» deja anticipo");
        d.Excedente.Should().Be(0m);
        d.Cancela.Should().BeFalse();
        CuadraElValor(d);
    }

    [Fact]
    public void Despues_de_lo_vencido_sigue_con_las_cuotas_siguientes_y_su_interes_ya_reconocido()
    {
        var c1 = Plan.Cuotas[0];
        var c2 = Plan.Cuotas[1];
        var c3 = Plan.Cuotas[2];
        var vencido = c1.Capital + 21_705.10m + c2.Capital + 20_069.30m;

        var d = Distribuir(ConCuotasVencidas(), PaymentModality.CycleInstallment, vencido + 11_000m + c3.Capital + 5_000m);

        d.Lineas.Select(l => (l.Cuota, l.Concepto, l.Monto)).Should().Equal(
            (1, LoanConcept.CurrentInterest, 21_705.10m), (1, LoanConcept.Principal, c1.Capital),
            (2, LoanConcept.CurrentInterest, 20_069.30m), (2, LoanConcept.Principal, c2.Capital),
            (3, LoanConcept.CurrentInterest, 11_000m), (3, LoanConcept.Principal, c3.Capital),
            (4, LoanConcept.Principal, 5_000m));
        d.Anticipo.Should().Be(0m);
        CuadraElValor(d);
    }

    [Fact]
    public void Sin_la_bandera_la_cuota_del_periodo_sigue_quedando_como_anticipo()
    {
        var d = Distribuir(AlDia(), PaymentModality.CycleInstallment, 50_000m, inmediato: false);

        d.Lineas.Should().BeEmpty();
        d.Anticipo.Should().Be(50_000m);
        d.CuotaDelAnticipo.Should().Be(1);
    }

    [Fact]
    public void La_modalidad_anticipo_sigue_siendo_anticipo_con_la_bandera()
    {
        var d = Distribuir(AlDia(), PaymentModality.Advance, 50_000m);

        d.Lineas.Should().BeEmpty();
        d.Anticipo.Should().Be(50_000m);
    }

    [Fact]
    public void La_cuota_especifica_abona_a_su_cuota_aunque_no_haya_vencido()
    {
        var c5 = Plan.Cuotas[4];

        var d = Distribuir(AlDia(), PaymentModality.SpecificInstallment, c5.Capital + 1_000m, cuota: 5);

        d.Lineas.Select(l => (l.Cuota, l.Concepto, l.Monto)).Should().Equal((5, LoanConcept.Principal, c5.Capital));
        d.Anticipo.Should().Be(1_000m, "el interés de la cuota 5 todavía no está en el libro: lo cubre al vencer");
        d.CuotaDelAnticipo.Should().Be(5);
        d.Excedente.Should().Be(0m);
        CuadraElValor(d);
    }

    /// <summary>
    /// 2026-12-02 (COOFLOPAL, crédito 65-83226): la cuota específica completa de un período que no ha empezado —la del descuento por pago anticipado—. El
    /// capital se abona de una vez y el interés, que la causación todavía no reconoció, queda como anticipo de la cuota; antes volvía como excedente y la
    /// caja rechazaba el recibo. Sólo lo que pasa del valor de la cuota vuelve al recaudador.
    /// </summary>
    [Fact]
    public void La_cuota_especifica_completa_de_un_periodo_sin_empezar_deja_su_interes_como_anticipo()
    {
        var estado = AlDia();
        var c5 = Plan.Cuotas[4];
        var valor = AplicadorDePagos.ValorDeCuota(estado, c5);

        var d = Distribuir(estado, PaymentModality.SpecificInstallment, valor, cuota: 5);

        d.Lineas.Select(l => (l.Cuota, l.Concepto, l.Monto)).Should().Equal((5, LoanConcept.Principal, c5.Capital));
        d.Anticipo.Should().Be(c5.Interes);
        d.CuotaDelAnticipo.Should().Be(5);
        d.Excedente.Should().Be(0m, "Cartera recibe la cuota completa");
        d.Cancela.Should().BeFalse();
        CuadraElValor(d);

        var conDeMas = Distribuir(estado, PaymentModality.SpecificInstallment, valor + 2_500m, cuota: 5);
        conDeMas.Anticipo.Should().Be(c5.Interes);
        conDeMas.Excedente.Should().Be(2_500m, "lo que pasa del valor de la cuota vuelve al recaudador");
    }

    [Fact]
    public void La_cuota_especifica_de_un_periodo_ya_reconocido_se_abona_entera_sin_anticipo()
    {
        var c1 = Plan.Cuotas[0];
        var conTodoElInteres = EstadoDelCredito.Armado(AntesDelPrimerVencimiento, Plan,
            [.. Plan.Cuotas.Select(c => new SaldoDeCuota(c.Numero, LoanConcept.Principal, c.Capital)), new SaldoDeCuota(1, LoanConcept.CurrentInterest, c1.Interes)]);

        var d = Distribuir(conTodoElInteres, PaymentModality.SpecificInstallment, AplicadorDePagos.ValorDeCuota(conTodoElInteres, c1), cuota: 1);

        d.Lineas.Sum(l => l.Monto).Should().Be(c1.Capital + c1.Interes);
        d.Anticipo.Should().Be(0m);
        d.Excedente.Should().Be(0m);
    }

    /// <summary>
    /// 2026-12-03 (COOFLOPAL, 65-10859): la cuota que lleva el último capital del crédito. Pagado ese capital no corre más interés: el interés del plan que la
    /// causación todavía no reconoció no se cobra, el crédito queda cancelado y lo que pase vuelve al recaudador (antes quedaba como anticipo de una cuota ya
    /// pagada y terminaba a favor del deudor). La caja la ofrece por lo que trae el libro.
    /// </summary>
    [Fact]
    public void La_cuota_especifica_con_el_ultimo_capital_cancela_sin_cobrar_el_interes_que_ya_no_corre()
    {
        var ultima = Plan.Cuotas[^1];
        var soloLaUltima = EstadoDelCredito.Armado(AntesDelPrimerVencimiento, Plan,
            [new SaldoDeCuota(ultima.Numero, LoanConcept.Principal, ultima.Capital), new SaldoDeCuota(ultima.Numero, LoanConcept.CurrentInterest, 1_000m)]);

        AplicadorDePagos.ValorParaAnticipar(soloLaUltima, ultima.Numero, abonoInmediato: true).Should().Be(ultima.Capital + 1_000m, "lo que trae el libro");
        AplicadorDePagos.ValorParaAnticipar(soloLaUltima, ultima.Numero, abonoInmediato: false)
            .Should().Be(AplicadorDePagos.ValorDeCuota(soloLaUltima, ultima), "dejando anticipo, el interés corre hasta el vencimiento");

        var d = Distribuir(soloLaUltima, PaymentModality.SpecificInstallment, ultima.Capital + ultima.Interes + 1_000m, cuota: ultima.Numero);

        d.Lineas.Sum(l => l.Monto).Should().Be(ultima.Capital + 1_000m);
        d.Anticipo.Should().Be(0m, "no queda nada por reconocer");
        d.Excedente.Should().Be(ultima.Interes, "vuelve al recaudador; no queda a favor del deudor");
        d.Cancela.Should().BeTrue();
        CuadraElValor(d);
    }

    [Fact]
    public void Una_cuota_que_no_lleva_el_ultimo_capital_vale_como_siempre()
    {
        var estado = AlDia();
        var c5 = Plan.Cuotas[4];

        AplicadorDePagos.LlevaElUltimoCapital(estado, 5).Should().BeFalse();
        AplicadorDePagos.ValorParaAnticipar(estado, 5, abonoInmediato: true).Should().Be(AplicadorDePagos.ValorParaAnticipar(estado, 5));
        AplicadorDePagos.ValorParaAnticipar(estado, c5.Numero).Should().Be(AplicadorDePagos.ValorDeCuota(estado, c5));
    }

    [Fact]
    public void Si_el_valor_cubre_todo_es_una_cancelacion()
    {
        var estado = AlDia();
        var todo = Plan.Cuotas.Sum(c => c.Capital) + 10_000m;

        var d = Distribuir(estado, PaymentModality.FreeAmount, todo + 3_000m);

        d.Cancela.Should().BeTrue();
        d.Lineas.Sum(l => l.Monto).Should().Be(todo);
        d.Excedente.Should().Be(3_000m);
        CuadraElValor(d);
    }
}
