using FluentAssertions;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Payments;
using IngenIA365ERP.Domain.Lending.Replay;

namespace IngenIA365ERP.Domain.Tests.Lending.Replay;

/// <summary>
/// 2026-12-01 (pedido del dueño): un pago con el abono inmediato sellado (<see cref="ContenidoDePago.AbonoInmediato"/>) se reconstruye abonando de una vez
/// —sin anticipo— y el mismo pago sin el sello sigue dejando anticipo: los pagos de antes no cambian.
/// </summary>
public class AbonoInmediatoEnLaReconstruccionTests
{
    private static readonly DateOnly Desembolso = new(2027, 1, 15);
    private static readonly DateOnly DiaDelPago = new(2027, 1, 25);

    private static EntradaDeReconstruccion Credito(bool inmediato, PaymentModality modalidad = PaymentModality.CycleInstallment, decimal valor = 300_000m)
    {
        var e = CreditosDePrueba.Simple(desembolso: Desembolso, cuotas: 12);
        var pago = new EntradaDeOperacion("P1", LoanOperationKind.Payment, DiaDelPago, CreditosDePrueba.Instante(DiaDelPago, 16), 10)
        {
            Contenido = new ContenidoDePago(modalidad, valor) { AbonoInmediato = inmediato },
        };
        return e with { Operaciones = [.. e.Operaciones, pago] };
    }

    [Fact]
    public void Con_el_sello_el_pago_baja_el_capital_el_mismo_dia_y_no_deja_anticipo()
    {
        var antes = MotorDeCartera.Reconstruir(CreditosDePrueba.Simple(desembolso: Desembolso, cuotas: 12), DiaDelPago);
        var estado = MotorDeCartera.Reconstruir(Credito(inmediato: true), DiaDelPago);

        estado.Saldo(LoanConcept.Advance).Should().Be(0m);
        var pago = estado.Pagos["P1"];
        pago.Anticipo.Should().Be(0m);
        pago.Lineas.Sum(l => l.Monto).Should().Be(300_000m);
        var capital = pago.Lineas.Where(l => l.Concepto == LoanConcept.Principal).Sum(l => l.Monto);
        capital.Should().BeGreaterThan(0m);
        estado.Saldo(LoanConcept.Principal).Should().Be(antes.Saldo(LoanConcept.Principal) - capital, "el saldo de capital baja en el momento");
    }

    [Fact]
    public void Sin_el_sello_el_mismo_pago_sigue_siendo_anticipo()
    {
        var estado = MotorDeCartera.Reconstruir(Credito(inmediato: false), DiaDelPago);

        estado.Pagos["P1"].Anticipo.Should().BeGreaterThan(0m);
        estado.Saldo(LoanConcept.Advance).Should().BeGreaterThan(0m);
    }

    [Theory]
    [InlineData(PaymentModality.CycleInstallment)]
    [InlineData(PaymentModality.FreeAmount)]
    public void Despues_de_los_vencimientos_el_credito_cuadra_y_no_queda_anticipo(PaymentModality modalidad)
    {
        var entrada = Credito(inmediato: true, modalidad);
        var hasta = new DateOnly(2027, 4, 30);

        var estado = MotorDeCartera.Reconstruir(entrada, hasta);

        estado.Saldo(LoanConcept.Advance).Should().Be(0m);
        estado.Pagos["P1"].Lineas.Sum(l => l.Monto).Should().Be(300_000m);
        MotorDeCartera.Reconstruir(entrada, hasta).Huella.Should().Be(estado.Huella, "la misma entrada da el mismo estado");
    }
}
