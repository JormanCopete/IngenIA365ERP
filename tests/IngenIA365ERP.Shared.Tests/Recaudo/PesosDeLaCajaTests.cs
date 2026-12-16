using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Components.Recaudo.SesionesDeCajaConElKit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Recaudo;

/// <summary>Feature 036 (T426): las ayudas de la versión con el kit de Sesiones de caja.</summary>
public class PesosDeLaCajaTests
{
    [Fact]
    public void Los_centavos_se_ven_en_toda_la_columna_solo_si_alguno_los_tiene()
    {
        PesosDeLaCaja.De([500000m, null, 0m]).Should().Be(FormatoDeColumna.Entero);
        PesosDeLaCaja.De([500000m, 1500.50m]).Should().Be(FormatoDeColumna.Dinero);
        PesosDeLaCaja.De([-0.01m]).Should().Be(FormatoDeColumna.Dinero);
        PesosDeLaCaja.De([]).Should().Be(FormatoDeColumna.Entero);
    }

    [Fact]
    public void Las_opciones_son_la_misma_lista_mientras_digan_lo_mismo()
    {
        var opciones = new OpcionesDeLaCaja();
        var primera = opciones.De([new("1", "Uno")]);

        opciones.De([new("1", "Uno")]).Should().BeSameAs(primera);
        opciones.De([new("1", "Uno"), new("2", "Dos")]).Should().NotBeSameAs(primera).And.HaveCount(2);
    }
}
