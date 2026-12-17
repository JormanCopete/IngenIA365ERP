using FluentAssertions;
using IngenIA365ERP.Application.Lending.Deposits.Contributions;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Enums.Lending;

namespace IngenIA365ERP.Application.Tests.Lending.Deposits.Contributions;

/// <summary>
/// 2026-12-01 (pedido del dueño): lo que el estado de cuenta de la persona muestra de una cuenta de aportes —la cuota y la periodicidad que rigen, el primer
/// vencimiento, la próxima cuota y lo vencido— sale de <see cref="CondicionesDeCuotaDeAportes.Resumir"/>. Los aportes no causan mora: sólo se cuenta lo vencido.
/// </summary>
public sealed class CondicionesDeCuotaDeAportesTests
{
    private static readonly CondicionesDeCuota Mensual10 =
        new(true, 35_018m, RepaymentPeriodicity.Monthly, 10, new DateOnly(2018, 1, 10), RepaymentChannel.Cashier);

    private static CuotaLeida Cuota(int anio, int mes, DateOnly vence, decimal valor, decimal pagado) =>
        new(new AccountInstallment
        {
            MemberAccountId = 1, PeriodYear = (short)anio, PeriodMonth = (byte)mes, SubPeriodNumber = 1, DueDate = vence, Amount = valor,
        }, pagado, null, null);

    [Fact]
    public void Sin_cuota_pendiente_por_vencer_la_proxima_es_la_del_periodo_siguiente_al_ultimo_generado()
    {
        var cuotas = new[]
        {
            Cuota(2026, 11, new DateOnly(2026, 11, 10), 35_018m, 0m),
            Cuota(2026, 12, new DateOnly(2026, 12, 10), 35_018m, 35_018m),
        };

        var r = CondicionesDeCuotaDeAportes.Resumir(Mensual10, cuotas, "2026-12-1", new DateOnly(2026, 12, 15));

        r.Should().Be(new ResumenDeCuotasDeAportes(35_018m, RepaymentPeriodicity.Monthly, new DateOnly(2018, 1, 10), new DateOnly(2027, 1, 10), 35_018m,
            CuotasPagadas: 1, CuotasPendientes: 1, CuotasVencidas: 1, ValorVencido: 35_018m, DiasVencido: 35)
            { ValorPendiente = 35_018m });
    }

    /// <summary>2026-12-03 (pedido del dueño): los días de lo vencido se cuentan desde la cuota más antigua sin pagar, como la mora de un crédito.</summary>
    [Fact]
    public void Los_dias_vencidos_se_cuentan_desde_la_cuota_mas_antigua_sin_pagar()
    {
        var cuotas = new[]
        {
            Cuota(2026, 9, new DateOnly(2026, 9, 10), 35_018m, 35_018m),
            Cuota(2026, 10, new DateOnly(2026, 10, 10), 35_018m, 5_000m),
            Cuota(2026, 11, new DateOnly(2026, 11, 10), 35_018m, 0m),
        };

        var r = CondicionesDeCuotaDeAportes.Resumir(Mensual10, cuotas, "2026-11-1", new DateOnly(2026, 11, 20));

        (r.CuotasVencidas, r.ValorVencido, r.DiasVencido).Should().Be((2, 65_036m, 41));
    }

    [Fact]
    public void Sin_vencidas_no_hay_dias_vencidos() =>
        CondicionesDeCuotaDeAportes.Resumir(Mensual10, [Cuota(2026, 12, new DateOnly(2026, 12, 10), 35_018m, 0m)], "2026-12-1", new DateOnly(2026, 12, 10))
            .DiasVencido.Should().Be(0);

    [Fact]
    public void La_proxima_es_la_primera_pendiente_que_no_ha_vencido_con_lo_que_falta()
    {
        var cuotas = new[] { Cuota(2026, 12, new DateOnly(2026, 12, 10), 35_018m, 10_000m) };

        var r = CondicionesDeCuotaDeAportes.Resumir(Mensual10, cuotas, "2026-12-1", new DateOnly(2026, 12, 1));

        (r.ProximoVencimiento, r.ValorProximaCuota, r.CuotasVencidas, r.ValorVencido).Should().Be((new DateOnly(2026, 12, 10), 25_018m, 0, 0m));
        // 2026-12-17: la generada que no ha vencido también se paga para cancelar, como en la caja.
        r.ValorPendiente.Should().Be(25_018m);
    }

    [Fact]
    public void Antes_del_primer_descuento_la_proxima_es_la_de_ese_dia_y_el_primer_vencimiento_es_esa_fecha()
    {
        var condiciones = Mensual10 with { PrimerPago = new DateOnly(2027, 2, 10) };

        var r = CondicionesDeCuotaDeAportes.Resumir(condiciones, [], null, new DateOnly(2026, 12, 1));

        (r.PrimerVencimiento, r.ProximoVencimiento, r.ValorProximaCuota).Should().Be((new DateOnly(2027, 2, 10), new DateOnly(2027, 2, 10), 35_018m));
    }

    [Fact]
    public void Una_cuenta_con_cuota_cero_no_tiene_proxima_cuota()
    {
        var r = CondicionesDeCuotaDeAportes.Resumir(Mensual10 with { Valor = 0m }, [], null, new DateOnly(2026, 12, 1));

        (r.Cuota, r.ProximoVencimiento, r.ValorProximaCuota).Should().Be((0m, (DateOnly?)null, (decimal?)null));
    }

    [Fact]
    public void Sin_fecha_del_primer_descuento_el_primer_vencimiento_es_la_primera_cuota()
    {
        var condiciones = new CondicionesDeCuota(false, 50_000m, RepaymentPeriodicity.Monthly, null, null, null);
        var cuotas = new[] { Cuota(2026, 12, new DateOnly(2026, 12, 31), 50_000m, 0m) };

        var r = CondicionesDeCuotaDeAportes.Resumir(condiciones, cuotas, "2026-12-1", new DateOnly(2026, 12, 1));

        (r.PrimerVencimiento, r.ProximoVencimiento).Should().Be((new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 31)));
    }
}
