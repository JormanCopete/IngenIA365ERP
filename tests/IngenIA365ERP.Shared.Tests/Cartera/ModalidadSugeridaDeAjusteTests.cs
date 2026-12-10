using FluentAssertions;
using IngenIA365ERP.Shared.Services.Cartera;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Cartera;

/// <summary>
/// 2026-12-09 (feature 035, entrega E; pedido del dueño: «sugerir la modalidad más adecuada sin restringir lo que decida»): la modalidad que la nota de ajuste
/// propone para un abono a un crédito o una consignación a una cuenta, y la operación que dice la columna donde se digita el valor.
/// </summary>
public class ModalidadSugeridaDeAjusteTests
{
    private static readonly ProductoDePersonaEnAjusteDto CreditoAlDia =
        new("Loan", Guid.NewGuid(), "CR-1", "Consumo", 1_000_000m) { CycleInstallment = 120_000m, PastDue = 0m };

    private static readonly ProductoDePersonaEnAjusteDto CreditoEnMora =
        new("Loan", Guid.NewGuid(), "CR-2", "Consumo", 1_000_000m) { CycleInstallment = 120_000m, PastDue = 240_000m };

    [Theory]
    [InlineData(1_000_000, TextosDeNotasDeAjuste.CancelacionTotal)]
    [InlineData(1_200_000, TextosDeNotasDeAjuste.CancelacionTotal)]
    [InlineData(120_000, TextosDeNotasDeAjuste.CuotaDelCiclo)]
    [InlineData(50_000, null)]
    [InlineData(300_000, null)]
    public void Al_credito_al_dia(int valor, int? esperada) =>
        TextosDeNotasDeAjuste.ModalidadDeCreditoSugerida(valor, CreditoAlDia).Should().Be(esperada);

    [Theory]
    [InlineData(240_000, TextosDeNotasDeAjuste.LoVencido)]
    [InlineData(100_000, TextosDeNotasDeAjuste.LoVencido)]
    [InlineData(120_000, TextosDeNotasDeAjuste.LoVencido)]
    [InlineData(500_000, null)]
    [InlineData(1_000_000, TextosDeNotasDeAjuste.CancelacionTotal)]
    public void Al_credito_en_mora_lo_vencido_va_primero(int valor, int? esperada) =>
        TextosDeNotasDeAjuste.ModalidadDeCreditoSugerida(valor, CreditoEnMora).Should().Be(esperada);

    [Fact]
    public void Sin_valor_o_sin_producto_no_sugiere()
    {
        TextosDeNotasDeAjuste.ModalidadDeCreditoSugerida(null, CreditoAlDia).Should().BeNull();
        TextosDeNotasDeAjuste.ModalidadDeCreditoSugerida(0m, CreditoAlDia).Should().BeNull();
        TextosDeNotasDeAjuste.ModalidadDeCreditoSugerida(100m, null).Should().BeNull();
        TextosDeNotasDeAjuste.ModalidadDeCuentaSugerida(100m, null).Should().BeNull();
    }

    [Fact]
    public void A_la_cuenta_por_cuotas_si_tiene_cuotas_y_el_valor_cabe()
    {
        var conCuotas = new ProductoDePersonaEnAjusteDto("Account", Guid.NewGuid(), "AP-1", "Aportes", 500_000m) { PendingInstallments = 70_000m };
        var sinCuotas = conCuotas with { PendingInstallments = null };

        TextosDeNotasDeAjuste.ModalidadDeCuentaSugerida(35_000m, conCuotas).Should().Be(TextosDeNotasDeAjuste.Cuotas);
        TextosDeNotasDeAjuste.ModalidadDeCuentaSugerida(70_000m, conCuotas).Should().Be(TextosDeNotasDeAjuste.Cuotas);
        TextosDeNotasDeAjuste.ModalidadDeCuentaSugerida(90_000m, conCuotas).Should().BeNull("lo que pasa de las cuotas va libre");
        TextosDeNotasDeAjuste.ModalidadDeCuentaSugerida(35_000m, sinCuotas).Should().BeNull();
    }

    [Theory]
    [InlineData("LedgerAccount", "Debit", "Credit")]
    [InlineData("CreditBalance", "Use", "Create")]
    [InlineData("Advance", "Use", "Create")]
    [InlineData("Loan", null, "Pay")]
    [InlineData("Account", "Withdraw", "Pay")]
    [InlineData("Invoice", null, "Pay")]
    [InlineData("MiscConcept", null, "Pay")]
    [InlineData("", null, null)]
    public void La_columna_dice_la_operacion(string clase, string? alDebito, string? alCredito)
    {
        TextosDeNotasDeAjuste.OperacionAlDebito(clase).Should().Be(alDebito);
        TextosDeNotasDeAjuste.OperacionAlCredito(clase).Should().Be(alCredito);
        // La operación de cada columna va del lado de esa columna, con la misma regla del cuadre.
        if (alDebito is not null) TextosDeNotasDeAjuste.VaAlDebito(clase, alDebito).Should().BeTrue();
        if (alCredito is not null) TextosDeNotasDeAjuste.VaAlDebito(clase, alCredito).Should().BeFalse();
    }

    [Fact]
    public void Las_operaciones_de_las_columnas_son_las_que_admite_la_clase()
    {
        foreach (var (clase, _) in TextosDeNotasDeAjuste.Clases)
        {
            var admitidas = TextosDeNotasDeAjuste.Operaciones(clase).Select(o => o.Valor).ToList();
            new[] { TextosDeNotasDeAjuste.OperacionAlDebito(clase), TextosDeNotasDeAjuste.OperacionAlCredito(clase) }
                .Where(o => o is not null).Should().OnlyContain(o => admitidas.Contains(o!));
        }
    }
}
