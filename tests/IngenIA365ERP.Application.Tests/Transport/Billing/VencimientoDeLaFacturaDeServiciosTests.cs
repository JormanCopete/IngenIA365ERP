using FluentAssertions;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Application.Transport.Billing;
using IngenIA365ERP.Domain.Entities.Core.Payments;
using IngenIA365ERP.Domain.Entities.Transport;
using IngenIA365ERP.Domain.Transport;

namespace IngenIA365ERP.Application.Tests.Transport.Billing;

/// <summary>
/// 2026-11-30 (pedido del dueño: la facturación masiva se corre cualquier día; la administración es una cuota y vence a los días que diga la
/// política). Facturando el 30/11 el vencimiento quedaba en la fecha de la factura, el plazo en 0 y Comercial rechazaba cada crédito con
/// «Las condiciones del crédito … están fuera de lo que admite el medio». La cuota vence siempre después de la factura y cabe en el medio. (nuevo)
/// </summary>
public sealed class VencimientoDeLaFacturaDeServiciosTests
{
    private static readonly PeriodoDeServicio Noviembre = new(2026, 11);
    private static readonly PaymentMeans Credaso = new() { Code = "CREDASO", MaxInstallments = 12, MaxTermDays = 360 };

    [Theory]
    [InlineData(10, "2026-11-30", "2026-12-10")]
    [InlineData(10, "2026-11-01", "2026-11-11")]
    [InlineData(1, "2026-11-30", "2026-12-01")]
    public void Con_dias_para_vencer_la_cuota_vence_esos_dias_despues_de_la_factura(short dias, string factura, string esperado)
    {
        var politica = new BillingPolicy { DueDay = 10, DueInDays = dias };

        FacturadorDeVehiculo.Vencimiento(politica, Noviembre, DateOnly.Parse(factura)).Should().Be(DateOnly.Parse(esperado));
    }

    [Theory]
    [InlineData(10, "2026-11-05", "2026-11-10")]
    [InlineData(10, "2026-11-10", "2026-12-10")]
    [InlineData(10, "2026-11-30", "2026-12-10")]
    [InlineData(0, "2026-11-15", "2026-11-30")]
    [InlineData(0, "2026-11-30", "2026-12-31")]
    public void Sin_dias_para_vencer_el_dia_que_ya_llego_pasa_al_mes_siguiente(short dia, string factura, string esperado)
    {
        var politica = new BillingPolicy { DueDay = dia };

        FacturadorDeVehiculo.Vencimiento(politica, Noviembre, DateOnly.Parse(factura)).Should().Be(DateOnly.Parse(esperado));
    }

    [Theory]
    [InlineData(null, "2026-11-30")]
    [InlineData((short)10, "2026-11-30")]
    [InlineData((short)10, "2026-11-01")]
    public void La_cuota_de_la_factura_cabe_en_el_medio_a_credito(short? dias, string factura)
    {
        var fecha = DateOnly.Parse(factura);
        var vence = FacturadorDeVehiculo.Vencimiento(new BillingPolicy { DueDay = 0, DueInDays = dias }, Noviembre, fecha);
        var plazo = (short)(vence.DayNumber - fecha.DayNumber);

        CreditoEnLaVenta.Condiciones(Credaso, 1, plazo, plazo, vence, fecha).Should().NotBeNull();
    }
}
