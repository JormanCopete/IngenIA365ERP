using FluentAssertions;
using IngenIA365ERP.Shared.Components.Comunes;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Comunes;

/// <summary>
/// 2026-12-03 (pedido del dueño): en el arqueo, tarjetas, transferencias y cheques (los medios que se cuentan con un total) vienen llenos con lo esperado,
/// así el cajero corrige sólo lo que no cuadra. El efectivo, lo que se cuenta por lote o pago a pago y lo que se cuenta a ciegas empiezan en cero.
/// </summary>
public sealed class ConteoInicialDelArqueoTests
{
    [Fact]
    public void Un_medio_que_se_cuenta_con_un_total_viene_con_lo_esperado() =>
        MedioAContar.ContadoInicial(FormaDeContar.Total, 350_000m).Should().Be(350_000m);

    [Fact]
    public void Un_medio_que_se_cuenta_a_ciegas_empieza_en_cero() =>
        MedioAContar.ContadoInicial(FormaDeContar.Total, null).Should().Be(0m);

    [Theory]
    [InlineData(FormaDeContar.Efectivo)]
    [InlineData(FormaDeContar.Lotes)]
    [InlineData(FormaDeContar.Referencias)]
    public void El_efectivo_y_lo_que_se_cuenta_por_partes_empiezan_en_cero(FormaDeContar forma) =>
        MedioAContar.ContadoInicial(forma, 350_000m).Should().Be(0m);
}
