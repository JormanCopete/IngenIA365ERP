using FluentAssertions;
using IngenIA365ERP.Domain.Enums.Treasury;
using IngenIA365ERP.Domain.Treasury.Resultados;

namespace IngenIA365ERP.Domain.Tests.Treasury;

/// <summary>
/// Feature 034, D-04 (2026-12-04, pedido del dueño): qué pago confirmado se reversa desde Tesorería. Sólo la cuenta por pagar contable y la orden manual pagadas
/// por transferencia o a tercero; la de un origen sigue FR-199 de la 015, el cheque va por Cheques girados, la factura de proveedor queda para otra entrega y la
/// agrupada se reversa con su agrupadora. La fecha va entre la del pago y hoy, y el espejo cambia el lado de cada línea. (nuevo)
/// </summary>
public class ReversoDelPagoTests
{
    [Theory]
    [InlineData(PaymentOrderOrigin.AccountingPayable, PaymentForm.Transfer)]
    [InlineData(PaymentOrderOrigin.Manual, PaymentForm.Transfer)]
    [InlineData(PaymentOrderOrigin.AccountingPayable, PaymentForm.ThirdPartyPayment)]
    public void La_cuenta_por_pagar_contable_y_la_orden_manual_pagadas_se_reversan(PaymentOrderOrigin origen, PaymentForm forma) =>
        ReversoDelPago.Evaluar(PaymentOrderState.Disbursed, forma, origen, esAgrupada: false, []).Should().BeNull();

    [Theory]
    [InlineData(PaymentOrderOrigin.LendingDisbursement)]
    [InlineData(PaymentOrderOrigin.DepositsPayout)]
    [InlineData(PaymentOrderOrigin.Receipts)]
    public void El_pago_de_un_origen_sigue_FR199(PaymentOrderOrigin origen) =>
        ReversoDelPago.Evaluar(PaymentOrderState.Disbursed, PaymentForm.Transfer, origen, esAgrupada: false, []).Should().Be(ReversoDelPago.CodigoDeUnOrigen);

    [Fact]
    public void La_factura_de_proveedor_queda_para_otra_entrega() =>
        ReversoDelPago.Evaluar(PaymentOrderState.Disbursed, PaymentForm.Transfer, PaymentOrderOrigin.SupplierInvoice, esAgrupada: false, [])
            .Should().Be(ReversoDelPago.CodigoFacturaDeProveedor);

    [Fact]
    public void El_cheque_tiene_su_propio_camino() =>
        ReversoDelPago.Evaluar(PaymentOrderState.Disbursed, PaymentForm.Check, PaymentOrderOrigin.AccountingPayable, esAgrupada: false, [])
            .Should().Be(ReversoDelPago.CodigoCheque);

    [Theory]
    [InlineData(PaymentOrderState.Sent)]
    [InlineData(PaymentOrderState.Rejected)]
    [InlineData(PaymentOrderState.Ready)]
    [InlineData(PaymentOrderState.Reversed)]
    public void Solo_se_reversa_un_pago_confirmado(PaymentOrderState estado) =>
        ReversoDelPago.Evaluar(estado, PaymentForm.Transfer, PaymentOrderOrigin.AccountingPayable, esAgrupada: false, []).Should().Be(ReversoDelPago.CodigoNoPagada);

    [Fact]
    public void La_agrupada_se_reversa_con_su_agrupadora() =>
        ReversoDelPago.Evaluar(PaymentOrderState.Disbursed, PaymentForm.Transfer, PaymentOrderOrigin.AccountingPayable, esAgrupada: true, [])
            .Should().Be(ReversoDelPago.CodigoAgrupada);

    [Fact]
    public void La_agrupadora_se_reversa_si_todas_sus_agrupadas_se_reversan()
    {
        ReversoDelPago.Evaluar(PaymentOrderState.Disbursed, PaymentForm.Transfer, PaymentOrderOrigin.Manual, esAgrupada: false,
            [PaymentOrderOrigin.AccountingPayable, PaymentOrderOrigin.Manual]).Should().BeNull();
        ReversoDelPago.Evaluar(PaymentOrderState.Disbursed, PaymentForm.Transfer, PaymentOrderOrigin.Manual, esAgrupada: false,
            [PaymentOrderOrigin.AccountingPayable, PaymentOrderOrigin.LendingDisbursement]).Should().Be(ReversoDelPago.CodigoDeUnOrigen);
        ReversoDelPago.Evaluar(PaymentOrderState.Disbursed, PaymentForm.Transfer, PaymentOrderOrigin.Manual, esAgrupada: false,
            [PaymentOrderOrigin.SupplierInvoice]).Should().Be(ReversoDelPago.CodigoFacturaDeProveedor);
    }

    [Fact]
    public void La_fecha_va_entre_la_del_pago_y_hoy()
    {
        var pagado = new DateOnly(2026, 12, 1);
        var hoy = new DateOnly(2026, 12, 4);
        ReversoDelPago.EvaluarFecha(pagado, pagado, hoy).Should().BeNull();
        ReversoDelPago.EvaluarFecha(pagado, hoy, hoy).Should().BeNull();
        ReversoDelPago.EvaluarFecha(pagado, pagado.AddDays(-1), hoy).Should().Be(ReversoDelPago.CodigoFechaAntesDelPago);
        ReversoDelPago.EvaluarFecha(pagado, hoy.AddDays(1), hoy).Should().Be(ReversoDelPago.CodigoFechaFutura);
    }

    [Fact]
    public void El_espejo_cambia_el_lado()
    {
        ReversoDelPago.LadoContrario("Debit").Should().Be("Credit");
        ReversoDelPago.LadoContrario("Credit").Should().Be("Debit");
        FluentActions.Invoking(() => ReversoDelPago.LadoContrario("Otro")).Should().Throw<ArgumentException>();
    }
}
