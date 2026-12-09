using FluentAssertions;
using IngenIA365ERP.Domain.Entities.Lending.Operations;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;

namespace IngenIA365ERP.Domain.Tests.Lending.Operations;

/// <summary>
/// 2026-12-07 (pedido del dueño: cada SOAT identificado en Tesorería): la orden de giro a un tercero que queda como cuenta por pagar
/// (<see cref="DisbursementOrder.AsPayable"/>). Nace girada y nunca va por archivo; sólo un giro a un tercero; se anula desde Cartera mientras siga vigente.
/// </summary>
public class GiroATerceroPorPagarTests
{
    private static readonly DateTime Ahora = new(2026, 12, 7, 10, 0, 0);

    private static DisbursementOrder Orden(DisbursementForm forma = DisbursementForm.ThirdPartyPayment, bool porArchivo = false) =>
        DisbursementOrder.Emitir(1, 1, forma, 7, "NIT", "900100200", "Aseguradora", null, null, null, 398_300m, 0m, new DateOnly(2026, 12, 7),
            new DateOnly(2026, 12, 14), porArchivo, Ahora, 3);

    [Fact]
    public void El_giro_a_un_tercero_queda_girado_como_cuenta_por_pagar_y_fuera_de_archivos()
    {
        var orden = Orden();

        orden.QuedarComoCuentaPorPagar(Ahora);

        orden.AsPayable.Should().BeTrue();
        orden.Status.Should().Be(DisbursementOrderStatus.Disbursed);
        orden.PaidByFile.Should().BeFalse();
        orden.StatusChangedAt.Should().Be(Ahora);
    }

    [Theory]
    [InlineData(DisbursementForm.Transfer)]
    [InlineData(DisbursementForm.Check)]
    public void Solo_un_giro_a_un_tercero_queda_como_cuenta_por_pagar(DisbursementForm forma)
    {
        var orden = Orden(forma);

        var accion = () => orden.QuedarComoCuentaPorPagar(Ahora);

        accion.Should().Throw<ReglaDeCarteraException>().Which.Codigo.Should().Be(DisbursementOrder.CodigoResultadoInvalido);
        orden.AsPayable.Should().BeFalse();
        orden.Status.Should().Be(DisbursementOrderStatus.Issued);
    }

    [Fact]
    public void La_cuenta_por_pagar_vigente_se_anula_con_motivo()
    {
        var orden = Orden();
        orden.QuedarComoCuentaPorPagar(Ahora);

        orden.PuedeAnularCuentaPorPagar().Should().BeNull();
        orden.AnularCuentaPorPagar(5, Ahora.AddHours(1), "  póliza mal digitada ");

        orden.Status.Should().Be(DisbursementOrderStatus.Voided);
        orden.VoidReason.Should().Be("póliza mal digitada");
        orden.VoidRequestedByUserId.Should().Be(5);
        orden.PuedeAnularCuentaPorPagar().Should().NotBeNull("ya no está vigente");
    }

    [Fact]
    public void Una_orden_que_espera_a_Tesoreria_no_se_anula_como_cuenta_por_pagar()
    {
        var orden = Orden();

        orden.PuedeAnularCuentaPorPagar()!.Codigo.Should().Be(DisbursementOrder.CodigoNoAnulable);
        var accion = () => orden.AnularCuentaPorPagar(5, Ahora, "motivo");
        accion.Should().Throw<ReglaDeCarteraException>();
        orden.Status.Should().Be(DisbursementOrderStatus.Issued);
    }
}
