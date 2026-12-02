using FluentAssertions;
using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Payments;
using IngenIA365ERP.Domain.Lending.Replay;
using IngenIA365ERP.Domain.Lending.Schedules;

namespace IngenIA365ERP.Domain.Tests.Lending.Replay;

/// <summary>
/// 2026-12-02 (pedido del dueño, COOFLOPAL): la corrección de un crédito de la carga (<c>MigratedLoadCorrection</c>). El plano traía la fecha de primer
/// descuento y la carga tomó otra: las cuotas pendientes se corren a la fecha correcta con su mismo capital. Y una línea sin interés se cargó con interés
/// corriente en suspenso: sale del saldo inicial.
/// </summary>
public class CorreccionDeLaCargaEnLaReconstruccionTests
{
    private static readonly DateOnly Corte = new(2026, 11, 30);

    private static CondicionesDeCredito Condiciones(decimal ea) =>
        new(VersionesDeReglas.Vigente, ea, DefaultRateKind.RelativeToCurrent, DayCountConvention.Thirty360, RateEquivalence.Linear,
            RepaymentPeriodicity.Monthly, RedondeoDeCartera.AlCentavo) { FactorDeMora = 1.5m };

    /// <summary>Un crédito migrado al corte con <paramref name="cuotas"/> cuotas mensuales de 100.000; la primera vence el 28 de diciembre.</summary>
    private static EntradaDeReconstruccion Migrado(int cuotas = 1, decimal ea = 0m, decimal interesEnSuspenso = 0m)
    {
        var plan = Enumerable.Range(1, cuotas).Select(i => new CuotaMigrada(i, new DateOnly(2026, 12, 28).AddMonths(i - 1), 100_000m)).ToList();
        IReadOnlyList<SaldoInicialDeCredito> saldos = interesEnSuspenso > 0m
            ? [new(LoanConcept.Principal, null, 100_000m * cuotas), new(LoanConcept.CurrentInterestInSuspense, 1, interesEnSuspenso)]
            : [new(LoanConcept.Principal, null, 100_000m * cuotas)];
        var apertura = new EntradaDeOperacion("O1", LoanOperationKind.OpeningBalance, Corte, CreditosDePrueba.Instante(Corte), 1)
        {
            Saldos = saldos,
            CuotasMigradas = plan,
        };
        return new EntradaDeReconstruccion(Condiciones(ea), null, [apertura], CreditosDePrueba.Siempre)
        {
            Usura = CreditosDePrueba.UsuraMensual(new DateOnly(2026, 6, 1), 18, 0.30m),
            UmbralesDeSuspension = [new ValorConVigencia<int>(new DateOnly(2020, 1, 1), 61)],
        };
    }

    private static EntradaDeReconstruccion Corregido(EntradaDeReconstruccion e, DateOnly? primerVencimiento, bool quitarInteres = false) => e with
    {
        Operaciones = [.. e.Operaciones, new EntradaDeOperacion("K1", LoanOperationKind.MigratedLoadCorrection, Corte, CreditosDePrueba.Instante(Corte, 18), 2)
        {
            Contenido = new ContenidoDeCorreccionDeLaCarga(primerVencimiento, quitarInteres),
        }],
    };

    [Fact]
    public void La_cuota_unica_se_corre_a_la_fecha_de_primer_descuento()
    {
        var antes = MotorDeCartera.Reconstruir(Migrado(), new DateOnly(2027, 1, 15));
        var despues = MotorDeCartera.Reconstruir(Corregido(Migrado(), new DateOnly(2027, 2, 28)), new DateOnly(2027, 1, 15));

        antes.CapitalVencido.Should().Be(100_000m, "con el vencimiento cargado el 15 de enero ya está vencida");
        despues.Plan!.Cuotas.Single().Vencimiento.Should().Be(new DateOnly(2027, 2, 28));
        despues.Plan.Cuotas.Single().Capital.Should().Be(100_000m);
        despues.CapitalVencido.Should().Be(0m, "vence el 28 de febrero, como el primer descuento del plano");
    }

    /// <summary>
    /// 2026-12-02 (producción): la venta con el primer descuento corrido se cargó con su vencimiento antes del corte (7 de noviembre) y quedó vencida sin
    /// estarlo. La corrección también la corre: vence en el primer descuento del plano y deja de estar en mora.
    /// </summary>
    [Fact]
    public void La_cuota_cargada_vencida_antes_del_corte_tambien_se_corre()
    {
        var e = Migrado();
        var vencida = e with
        {
            Operaciones = [e.Operaciones[0] with
            {
                CuotasMigradas = [new CuotaMigrada(1, new DateOnly(2026, 11, 7), 100_000m)],
            }],
        };

        var antes = MotorDeCartera.Reconstruir(vencida, new DateOnly(2026, 12, 2));
        var despues = MotorDeCartera.Reconstruir(Corregido(vencida, new DateOnly(2027, 1, 6)), new DateOnly(2026, 12, 2));

        antes.CapitalVencido.Should().Be(100_000m, "se cargó vencida el 7 de noviembre");
        despues.Plan!.Cuotas.Single().Vencimiento.Should().Be(new DateOnly(2027, 1, 6));
        despues.CapitalVencido.Should().Be(0m, "vence en el primer descuento del plano");
    }

    /// <summary>
    /// 2026-12-02 (producción): el interés del período al corte (firmado a las 06:00), un pago del mismo día que lo cubrió (a las 15:00) y su reversa al
    /// corregir la carga (a las 20:00). La reversa lo anula desde su origen: el pago no cubre interés y nada queda negativo.
    /// </summary>
    [Fact]
    public void La_reversa_del_interes_del_corte_lo_anula_antes_de_un_pago_del_mismo_dia()
    {
        var dia = Corte.AddDays(1);
        var pago = new EntradaDeOperacion("P1", LoanOperationKind.Payment, dia, CreditosDePrueba.Instante(dia, 15), 3)
        {
            Contenido = new ContenidoDePago(PaymentModality.FullPayoff, 101_000m),
        };
        var e = Migrado() with { Operaciones = [.. Migrado().Operaciones, pago] };
        var conAjuste = e with { AjustesDelCorte = [new AjusteDelCorte(dia, 1, 1_000m, CreditosDePrueba.Instante(dia, 6))] };
        var reversado = conAjuste with
        {
            AjustesDelCorte = [.. conAjuste.AjustesDelCorte, new AjusteDelCorte(dia, 1, -1_000m, CreditosDePrueba.Instante(dia, 20))],
        };

        var antes = MotorDeCartera.Reconstruir(conAjuste, dia);
        var despues = MotorDeCartera.Reconstruir(reversado, dia);

        antes.Pagos["P1"].Lineas.Where(l => l.Concepto == LoanConcept.CurrentInterest).Sum(l => l.Monto).Should().Be(1_000m, "el pago cubrió el interés del corte");
        despues.Pagos["P1"].Lineas.Where(l => l.Concepto == LoanConcept.CurrentInterest).Sum(l => l.Monto).Should().Be(0m, "reversado, nunca existió");
        despues.Saldo(LoanConcept.CurrentInterest).Should().Be(0m, "nada queda negativo");
    }

    [Fact]
    public void Varias_cuotas_pendientes_quedan_mensuales_desde_la_fecha_nueva()
    {
        var despues = MotorDeCartera.Reconstruir(Corregido(Migrado(cuotas: 3), new DateOnly(2027, 1, 6)), Corte).Plan!;

        despues.Cuotas.Select(c => c.Vencimiento).Should().Equal(new DateOnly(2027, 1, 6), new DateOnly(2027, 2, 6), new DateOnly(2027, 3, 6));
        despues.Cuotas.Select(c => c.Capital).Should().Equal(100_000m, 100_000m, 100_000m);
    }

    [Fact]
    public void El_interes_corriente_cargado_sale_con_un_saldo_inicial_negativo_de_la_operacion()
    {
        var e = Corregido(Migrado(interesEnSuspenso: 2_950m), null, quitarInteres: true);

        var estado = MotorDeCartera.Reconstruir(e, Corte);

        estado.Saldo(LoanConcept.CurrentInterestInSuspense).Should().Be(0m);
        estado.Saldo(LoanConcept.Principal).Should().Be(100_000m, "el capital no cambia");
        estado.Libro.Movimientos.Where(m => m.OperacionId == "K1").Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new { Clase = LoanTransactionKind.OpeningBalance, Concepto = LoanConcept.CurrentInterestInSuspense, Cuota = (int?)1, Monto = -2_950m },
                o => o.ExcludingMissingMembers());
    }

    [Fact]
    public void Sin_corregir_la_fecha_el_plan_no_cambia()
    {
        var antes = MotorDeCartera.Reconstruir(Migrado(cuotas: 2), Corte).Plan!;
        var despues = MotorDeCartera.Reconstruir(Corregido(Migrado(cuotas: 2), null, quitarInteres: true), Corte).Plan!;

        despues.Cuotas.Select(c => (c.Vencimiento, c.Capital)).Should().Equal(antes.Cuotas.Select(c => (c.Vencimiento, c.Capital)));
    }

    [Fact]
    public void El_primer_vencimiento_no_puede_ser_anterior_al_corte()
    {
        var plan = MotorDeCartera.Reconstruir(Migrado(), Corte).Plan!;

        var accion = () => InterpreteDeCorreccionDeLaCarga.Correr(plan, Corte, Condiciones(0m), AmortizationSystem.LevelPayment, null);

        accion.Should().Throw<ReglaDeCarteraException>().Which.Problema.Codigo.Should().Be(InterpreteDeCorreccionDeLaCarga.CodigoInvalido);
    }

    [Fact]
    public void Con_la_tasa_en_cero_la_cuota_corrida_no_lleva_interes()
    {
        var conTasa = Migrado(ea: 0.238721m);
        var sinTasa = Corregido(conTasa with { Condiciones = conTasa.Condiciones with { TasaEfectivaAnual = 0m } }, new DateOnly(2027, 2, 28));

        var estado = MotorDeCartera.Reconstruir(sinTasa, new DateOnly(2027, 2, 28), Corte);

        estado.Plan!.Cuotas.Single().Interes.Should().Be(0m);
        estado.Saldo(LoanConcept.CurrentInterest).Should().Be(0m, "sin tasa no se causa interés corriente");
    }
}
