using FluentAssertions;
using IngenIA365ERP.Shared.Services.Recaudo;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Recaudo;

/// <summary>2026-12-03 (pedido del dueño): la caja dice de una cuenta de aportes lo vencido con sus días y lo por vencer, como de un crédito.</summary>
public class CuotasDeCuentaEnCajaTests
{
    private static readonly DateOnly Hoy = new(2026, 12, 3);
    private static string V(decimal v) => v.ToString("N0", IngenIA365ERP.Shared.Configuration.CulturaDelProducto.Cultura);

    private static ExigiblePagableDto Cuota(string periodo, DateOnly vence, decimal debe) => new(Guid.Empty, "AP-1", Guid.NewGuid(), periodo, vence, debe);

    [Fact]
    public void Dice_lo_vencido_con_sus_dias_y_lo_por_vencer()
    {
        var texto = CuotasDeCuentaEnCaja.Detalle(
            [Cuota("2026-11", new DateOnly(2026, 11, 30), 35_018m), Cuota("2026-10", new DateOnly(2026, 10, 31), 35_018m), Cuota("2026-12", new DateOnly(2026, 12, 31), 35_018m)],
            Hoy, V);

        texto.Should().Be("vencido 70,036 · 33 días · por vencer 35,018 · 3 cuota(s): 2026-10 35,018 · 2026-11 35,018 · 2026-12 35,018");
    }

    [Fact]
    public void Sin_vencidas_solo_dice_lo_por_vencer() =>
        CuotasDeCuentaEnCaja.Detalle([Cuota("2026-12", new DateOnly(2026, 12, 3), 35_018m)], Hoy, V)
            .Should().Be("por vencer 35,018 · 1 cuota(s): 2026-12 35,018");

    [Fact]
    public void Sin_cuotas_es_consignacion_libre() =>
        CuotasDeCuentaEnCaja.Detalle([], Hoy, V).Should().Be("sin cuotas pendientes · consignación libre");
}
