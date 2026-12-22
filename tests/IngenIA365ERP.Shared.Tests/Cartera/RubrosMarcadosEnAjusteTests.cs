using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Cartera;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Recaudo;
using IngenIA365ERP.Shared.Tests.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Cartera;

/// <summary>
/// 2026-12-20 (pedido del dueño): en el estado de cuenta de la nota de ajuste, «Ver cuotas» muestra todos los rubros de las cuotas sin «COP» y la línea
/// toma la suma de los rubros marcados como valor libre; el pie de la nota da débitos, créditos y diferencia sin símbolo.
/// </summary>
public class RubrosMarcadosEnAjusteTests : PruebaDelKit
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

    private static DetalleDeObligacionDto Detalle(params CuotaDeObligacionDto[] cuotas) =>
        new(Guid.NewGuid(), "CR-77", "Consumo", "Vigente", 45, 0m, 0m, 2_345_678_901.23m, 0m, 0m, null, null,
            [new SaldoPorConceptoDto("DefaultInterest", "Interés de mora", 155_000m)], cuotas, [], false, []);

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

    [Fact]
    public void Ver_cuotas_muestra_los_seis_rubros_sin_COP_y_usa_la_suma_de_lo_marcado()
    {
        decimal? usado = null;
        var vista = Render<CuotasEnAjuste>(p => p.Add(x => x.Detalle, Detalle(Vencida(1, DeLaUno), PorVencer(2))).Add(x => x.AlUsar, v => usado = v));

        foreach (var rubro in (string[])["Capital", "Interés corriente", "Interés de mora", "Seguro", "Administración", "Otros"])
            vista.FindAll("th").Select(th => th.TextContent.Trim()).Should().Contain(rubro);
        vista.Markup.Should().NotContain("COP").And.NotContain("$").And.Contain("prelación");
        vista.Find(".suma-de-lo-marcado").TextContent.Should().Contain("1,415,000.00");

        vista.FindAll("button").Single(b => b.TextContent.Contains("Usar lo marcado")).Click();
        usado.Should().Be(1_415_000m);
    }

    [Fact]
    public void El_pie_de_la_nota_da_las_cifras_enteras_sin_simbolo()
    {
        var pie = Render<PieDeLaNotaDeAjuste>(p => p.Add(x => x.Debitos, 9_876_543_210.55m).Add(x => x.Creditos, 9_012_345_667.89m).Add(x => x.Lineas, 3));

        var cifras = pie.FindAll(".cifra-del-pie").Select(c => c.TextContent.Trim()).ToList();
        cifras.Should().HaveCount(3);
        cifras[0].Should().Contain("9,876,543,210.55");
        cifras[1].Should().Contain("9,012,345,667.89");
        cifras[2].Should().Contain("Diferencia").And.Contain("864,197,542.66").And.Contain("faltan créditos").And.NotContain("-");
        pie.Markup.Should().NotContain("COP").And.NotContain("$");

        Render<PieDeLaNotaDeAjuste>(p => p.Add(x => x.Debitos, 5m).Add(x => x.Creditos, 5m)).Find(".cuadrado").TextContent.Should().Contain("Cuadrada");
    }
}
