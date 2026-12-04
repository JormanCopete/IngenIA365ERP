using FluentAssertions;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.Sessions;

/// <summary>
/// 2026-12-03 (pedido del dueño al probar la entrega de la caja auxiliar a la principal): la entrega a otra caja y su recepción también se cuentan con un
/// solo valor (Caja.FormaDeConteoDelEfectivo, «a elegir» por defecto), lo que toca la caja fuerte sigue por billetes, y cada movimiento tiene su comprobante
/// con de qué caja salió y a dónde fue. (nuevo)
/// </summary>
public class MovimientosConUnSoloValorTests
{
    private readonly CajaDePrueba _c = new(estricto: false);

    private async Task<decimal> EfectivoAsync(CashSessionDto sesion) =>
        await SesionesDeCaja.EfectivoAsync(_c.E.Db, await _c.E.Db.ReceiptsCashSessions.SingleAsync(s => s.PublicId == sesion.PublicId), default);

    [Fact]
    public async Task La_entrega_y_su_recepcion_se_cuentan_con_un_solo_valor()
    {
        var origen = await _c.AbrirAsync();
        var destino = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);
        _c.E.Como(_c.E.Cajera);

        var entrega = await _c.Mover().Handle(new RegisterCashMovementCommand(origen.PublicId, CashMovementKindR.TransferBetweenBoxes, [], "Entrega",
            destino.PublicId, Total: 30_000), default);

        entrega.IsSuccess.Should().BeTrue(entrega.IsFailure ? entrega.Error.Message : string.Empty);
        entrega.Value.Amount.Should().Be(30_000);
        (await EfectivoAsync(origen)).Should().Be(470_000);

        _c.E.Como(_c.E.OtroCajero);
        var recibida = await _c.Recibir().Handle(new ReceiveCashDeliveryCommand(destino.PublicId, entrega.Value.PublicId, [], null, 30_000), default);

        recibida.IsSuccess.Should().BeTrue(recibida.IsFailure ? recibida.Error.Message : string.Empty);
        (await EfectivoAsync(destino)).Should().Be(530_000);
    }

    [Fact]
    public void La_caja_fuerte_se_sigue_contando_por_billetes()
    {
        var validador = new RegisterCashMovementCommandValidator();

        validador.Validate(new RegisterCashMovementCommand(Guid.NewGuid(), CashMovementKindR.WithdrawToVault, [], "A la caja fuerte", Total: 50_000))
            .IsValid.Should().BeFalse();
        validador.Validate(new RegisterCashMovementCommand(Guid.NewGuid(), CashMovementKindR.TransferBetweenBoxes, [], "Entrega", Guid.NewGuid(), Total: 50_000))
            .IsValid.Should().BeTrue();
        new ReceiveCashDeliveryCommandValidator().Validate(new ReceiveCashDeliveryCommand(Guid.NewGuid(), Guid.NewGuid(), [], null, 50_000))
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task El_comprobante_dice_de_que_caja_salio_y_a_donde_fue()
    {
        var origen = await _c.AbrirAsync();
        var destino = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);
        _c.E.Como(_c.E.Cajera);
        var entrega = (await _c.Mover().Handle(new RegisterCashMovementCommand(origen.PublicId, CashMovementKindR.TransferBetweenBoxes,
            CajaDePrueba.Billetes((_c.B50, 2)), "Entrega del cierre", destino.PublicId), default)).Value;

        var documento = await new GetCashMoveDocumentQueryHandler(_c.E.Db, _c.E.Alcance).Handle(new GetCashMoveDocumentQuery(origen.PublicId, entrega.PublicId), default);

        documento.IsSuccess.Should().BeTrue(documento.IsFailure ? documento.Error.Message : string.Empty);
        var m = documento.Value;
        m.Title.Should().Be("Entrega de efectivo a otra caja");
        m.Amount.Should().Be(100_000);
        m.From.Should().NotBe(m.To);
        m.State.Should().StartWith("Por recibir");
        m.Denominations.Should().ContainSingle().Which.Quantity.Should().Be(2);

        // La caja que recibe también lo ve (es su contraparte); una sesión ajena no.
        (await new GetCashMoveDocumentQueryHandler(_c.E.Db, _c.E.Alcance).Handle(new GetCashMoveDocumentQuery(destino.PublicId, entrega.PublicId), default))
            .IsSuccess.Should().BeTrue();
    }
}
