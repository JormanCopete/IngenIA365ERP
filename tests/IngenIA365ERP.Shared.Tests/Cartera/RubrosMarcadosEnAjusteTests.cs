using FluentAssertions;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Recaudo;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Cartera;

/// <summary>
/// 2026-12-20 (pedido del dueño): en el estado de cuenta de la nota de ajuste, «Ver cuotas» muestra todos los rubros de las cuotas sin «COP» y la línea
/// toma la suma de los rubros marcados como valor libre. En release, sin las de pantalla (release no tiene bUnit ni el kit).
/// </summary>
public class RubrosMarcadosEnAjusteTests
{
    private static CuotaDeObligacionDto Vencida(int numero, Dictionary<string, decimal> debe) =>
        new(numero, new DateOnly(2026, 11, 5), "PastDue", 1_000_000m, 200_000m, 30_000m, 10_000m, 1_260_000m, debe.Values.Sum(), 0m, 0m)
        {
            Administration = 20_000m, OwedByConcept = debe,
        };

    private static CuotaDeObligacionDto PorVencer(int numero) =>
        new(numero, new DateOnly(2027, 1, 5), "Upcoming", 1_100_000m, 180_000m, 30_000m, 0m, 1_330_000m, 1_330_000m, 0m, 1_330_000m) { Administration = 20_000m };

    private static readonly Dictionary<string, decimal> DeLaUno = new()
    {
        ["Principal"] = 1_000_000m, ["CurrentInterest"] = 200_000m, ["DefaultInterest"] = 150_000m, ["DefaultInterestInSuspense"] = 5_000m,
        ["Insurance"] = 30_000m, ["Administration"] = 20_000m, ["CollectionFee"] = 10_000m,
    };

    [Fact]
    public void Una_cuota_vencida_trae_todos_sus_rubros_con_la_mora_aparte()
    {
        var r = RubrosDeCuota.De(Vencida(1, DeLaUno));

        r.Should().Be(new RubrosDeCuota(1_000_000m, 200_000m, 155_000m, 30_000m, 20_000m, 10_000m));
        r.Total.Should().Be(1_415_000m);
    }

    [Fact]
    public void Una_cuota_por_vencer_trae_los_rubros_del_plan() =>
        RubrosDeCuota.De(PorVencer(2)).Should().Be(new RubrosDeCuota(1_100_000m, 180_000m, 0m, 30_000m, 20_000m, 0m));

    [Fact]
    public void Por_defecto_suma_todos_los_rubros_de_las_vencidas()
    {
        var s = new SeleccionDeRubros([Vencida(1, DeLaUno), PorVencer(2), Vencida(3, []) with { Status = "Paid" }]);

        s.Cuotas.Select(c => c.Dto.Number).Should().Equal([1, 2], "las pagadas no se muestran");
        s.CuotaMarcada(1).Should().BeTrue();
        s.CuotaMarcada(2).Should().BeFalse("la por vencer se marca a mano");
        s.Suma.Should().Be(1_415_000m);
    }

    [Fact]
    public void La_suma_es_la_de_los_rubros_y_las_cuotas_marcadas()
    {
        var s = new SeleccionDeRubros([Vencida(1, DeLaUno), PorVencer(2)]);

        s.MarcarRubro(RubroDeCuota.Capital, false);
        s.Suma.Should().Be(415_000m, "sin el capital de la vencida");
        s.MarcarCuota(2, true);
        s.Suma.Should().Be(415_000m + 230_000m, "más el interés, el seguro y la administración de la por vencer");
        s.DelRubro(RubroDeCuota.Capital).Should().Be(2_100_000m, "lo que sumaría el capital si se vuelve a marcar");
        s.MarcarRubro(RubroDeCuota.Mora, false);
        s.MarcarCuota(1, false);
        s.Suma.Should().Be(230_000m);
    }
}
