using FluentAssertions;
using IngenIA365ERP.Shared.Services.Cartera;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Cartera;

/// <summary>2026-11-30 (pedido del dueño): junto a «Cuotas» se ve el plazo en meses y el rango de la línea con la periodicidad elegida.</summary>
public class EquivalenciaDeCuotasTests
{
    [Fact]
    public void Quincenal_dice_los_meses_y_el_rango_en_cuotas() =>
        TextosDeOriginacion.EquivalenciaDeCuotas(48, 15, 1, 24, null)
            .Should().Be("48 cuotas quincenales = 24 meses · la línea admite de 2 a 48 cuotas (1 a 24 meses).");

    [Fact]
    public void Avisa_cuando_las_cuotas_quedan_fuera_del_rango() =>
        TextosDeOriginacion.EquivalenciaDeCuotas(60, 15, 1, 24, null).Should().Contain("60 cuotas quincenales = 30 meses").And.EndWith("quedan fuera del rango.");

    [Fact]
    public void Mensual_sólo_dice_el_rango_con_el_tope_de_cuotas() =>
        TextosDeOriginacion.EquivalenciaDeCuotas(24, 30, 1, 60, 36).Should().Be("La línea admite de 1 a 36 cuotas (1 a 60 meses).");

    [Fact]
    public void Semanal_no_exacta_da_los_meses_aproximados() =>
        TextosDeOriginacion.EquivalenciaDeCuotas(52, 7, null, null, null).Should().Be("52 cuotas semanales ≈ 12,1 meses.");

    [Fact]
    public void Pago_único_no_lleva_nota() => TextosDeOriginacion.EquivalenciaDeCuotas(1, 0, 1, 12, null).Should().BeEmpty();
}
