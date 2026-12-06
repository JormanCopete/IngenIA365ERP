using FluentAssertions;
using IngenIA365ERP.Application.AjustesDeCartera;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Lending.Integration.Contrato;
using IngenIA365ERP.Application.Receipts.Integration;
using Xunit;

namespace IngenIA365ERP.Application.Tests.AjustesDeCartera;

/// <summary>
/// Las porciones del recibo de una nota de ajuste entran a los contratos de Cartera y Captaciones con Recaudo como recaudador: su clave tiene que cumplir la
/// gramática de Recaudo (<c>REC:</c>, sin espacios), y también la de su reverso, que es la que usa la anulación. Hasta el 2026-12-05 iban como
/// <c>AJU:{nota}:{persona}:{orden}</c> y los contratos rechazaban todo abono de la nota a un crédito o a una cuenta (lo destapó la e2e T041). (nuevo)
/// </summary>
public sealed class ClavesDelReciboDeLaNotaTests
{
    [Fact]
    public void La_clave_de_cada_porcion_es_de_Recaudo_y_cabe_en_su_columna()
    {
        var recibo = AplicacionDeNotaDeAjuste.ClaveDelRecibo(Guid.NewGuid(), Guid.NewGuid());

        for (var orden = 1; orden <= 200; orden++)
        {
            var clave = AjustesEnRecaudo.ClaveDeLaParte(recibo, orden);
            GramaticaDeClaves.Cumple(ClaseDeRecaudador.Receipts, clave).Should().BeTrue(clave);
            GramaticaDeClaves.Cumple(ClaseDeRecaudador.Receipts, ClavesDeRecaudador.Reverso(clave)).Should().BeTrue("la anulación reversa con la clave derivada");
            clave.Length.Should().BeLessThanOrEqualTo(120, "RCD_ReceiptApplicationPortions.IdempotencyKey es de 120");
        }
    }

    [Fact]
    public void Cada_porcion_de_la_misma_nota_y_persona_tiene_su_clave_y_repetirla_da_la_misma()
    {
        var recibo = AplicacionDeNotaDeAjuste.ClaveDelRecibo(Guid.NewGuid(), Guid.NewGuid());

        AjustesEnRecaudo.ClaveDeLaParte(recibo, 1).Should().Be(AjustesEnRecaudo.ClaveDeLaParte(recibo, 1));
        AjustesEnRecaudo.ClaveDeLaParte(recibo, 1).Should().NotBe(AjustesEnRecaudo.ClaveDeLaParte(recibo, 2));
        AjustesEnRecaudo.ClaveDeLaParte(recibo, 1).Should().Be($"REC:{recibo}:1");
    }
}
