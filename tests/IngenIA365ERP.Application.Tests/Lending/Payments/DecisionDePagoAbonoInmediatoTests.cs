using FluentAssertions;
using IngenIA365ERP.Application.Lending.Payments;

namespace IngenIA365ERP.Application.Tests.Lending.Payments;

/// <summary>
/// 2026-12-01 (pedido del dueño): la decisión del pago sella el abono inmediato (<c>Prepayment = AbonoInmediato</c>) y la reconstrucción lo lee; sin él —lo
/// de siempre, o un pago anterior— la decisión se serializa igual que antes y el contenido deja anticipo.
/// </summary>
public class DecisionDePagoAbonoInmediatoTests
{
    private static DecisionDePago Decision(string? prepago) => new()
    {
        Modality = "CycleInstallment", Received = 100m, Applied = 100m, ValueDate = new DateOnly(2026, 12, 1), Prepayment = prepago,
    };

    [Fact]
    public void El_sello_viaja_y_la_reconstruccion_lo_lee()
    {
        var leida = DecisionDePago.Leer(Decision(DecisionDePago.AbonoInmediato).Serializar());

        leida!.Prepayment.Should().Be(DecisionDePago.AbonoInmediato);
        leida.Contenido().AbonoInmediato.Should().BeTrue();
    }

    [Fact]
    public void Sin_el_sello_la_decision_se_escribe_como_antes_y_deja_anticipo()
    {
        var json = Decision(null).Serializar();

        json.Should().NotContain("prepayment");
        DecisionDePago.Leer(json)!.Contenido().AbonoInmediato.Should().BeFalse();
    }
}
