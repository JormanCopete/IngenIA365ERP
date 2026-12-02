using FluentAssertions;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Vaults;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.Sessions;

/// <summary>
/// 2026-12-01 (pedido del dueño): a dónde llevan los cajeros su efectivo. Con «caja principal» le entregan a la caja principal (un traslado a su sesión
/// del día) y la bóveda queda como caja fuerte; Caja.QuienUsaLaBoveda dice si las demás cajas la usan y Caja.BovedaConCustodio si quien la usa es su
/// custodio o nombra al que recibe. Sin bóveda, el mensaje dice dónde configurarla. El traslado es dentro de la misma oficina. (nuevo)
/// </summary>
public class CajaPrincipalYCajaFuerteTests
{
    private readonly CajaDePrueba _c = new(estricto: false);

    private Task<Result<CashMovementDto>> MoverAsync(CashSessionDto sesion, CashMovementKindR clase, Guid? contraparte = null, Guid? custodio = null, int billetes = 2) =>
        _c.Mover().Handle(new RegisterCashMovementCommand(sesion.PublicId, clase, CajaDePrueba.Billetes((_c.B50, billetes)), "prueba", contraparte, custodio), default);

    private async Task<CashDestinationsDto> DestinosAsync(CashSessionDto sesion)
    {
        var r = await new GetCashDestinationsQueryHandler(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Parametros, _c.E.Reloj)
            .Handle(new GetCashDestinationsQuery(sesion.PublicId), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        return r.Value;
    }

    private async Task<IReadOnlyList<MovimientoDeEfectivoDto>> MovimientosAsync(CashSessionDto sesion) =>
        (await new ListSessionCashMovesQueryHandler(_c.E.Db, _c.E.Alcance).Handle(new ListSessionCashMovesQuery(sesion.PublicId), default)).Value;

    private async Task ConCajaPrincipalAsync()
    {
        _c.C2.IsMainCashBox = true;
        _c.Boveda.Mode = VaultMode.MainCashBox;
        _c.Boveda.MainCashBoxId = _c.C2.Id;
        await _c.E.Db.SaveChangesAsync();
    }

    private async Task<decimal> EfectivoAsync(CashSessionDto sesion) =>
        await SesionesDeCaja.EfectivoAsync(_c.E.Db, await _c.E.Db.ReceiptsCashSessions.SingleAsync(s => s.PublicId == sesion.PublicId), default);

    [Fact]
    public async Task Con_caja_principal_el_cajero_le_entrega_el_efectivo_y_los_dos_lo_ven_en_su_arqueo()
    {
        await ConCajaPrincipalAsync();
        var cajera = await _c.AbrirAsync();
        var principal = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);
        _c.E.Como(_c.E.Cajera);

        var destinos = await DestinosAsync(cajera);
        destinos.Mode.Should().Be(VaultMode.MainCashBox);
        destinos.MainCashBox!.SessionPublicId.Should().Be(principal.PublicId);
        destinos.MainCashBox.IsThisSession.Should().BeFalse();
        destinos.Vault!.Usable.Should().BeTrue("por defecto todas las cajas usan la caja fuerte");

        var r = await MoverAsync(cajera, CashMovementKindR.TransferBetweenBoxes, destinos.MainCashBox.SessionPublicId);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.Kind.Should().Be(CashMovementKindR.DeliveryToBox, "por defecto la recibe quien la cuenta");
        _c.E.Como(_c.E.OtroCajero);
        (await _c.Recibir().Handle(new ReceiveCashDeliveryCommand(principal.PublicId, r.Value.PublicId, CajaDePrueba.Billetes((_c.B50, 2))), default))
            .IsSuccess.Should().BeTrue();
        (await EfectivoAsync(cajera)).Should().Be(400_000);
        (await EfectivoAsync(principal)).Should().Be(600_000);
        var propios = await MovimientosAsync(cajera);
        propios.Should().ContainSingle().Which.Should().Match<MovimientoDeEfectivoDto>(m =>
            m.Description == "Entregado a la caja principal" && m.Amount == -100_000 && m.Counterpart!.StartsWith("C2 · "));
        (await MovimientosAsync(principal)).Should().ContainSingle().Which.Amount.Should().Be(100_000);
    }

    [Fact]
    public async Task La_caja_principal_se_ve_a_si_misma_y_lleva_el_efectivo_a_la_caja_fuerte()
    {
        await ConCajaPrincipalAsync();
        var principal = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);

        (await DestinosAsync(principal)).MainCashBox!.IsThisSession.Should().BeTrue();
        (await MoverAsync(principal, CashMovementKindR.WithdrawToVault, billetes: 4)).IsSuccess.Should().BeTrue();

        (await DestinosAsync(principal)).Vault!.Balance.Should().Be(200_000, "el saldo de la caja fuerte queda como referencia");
        (await MovimientosAsync(principal)).Single().Description.Should().Be("Llevado a la caja fuerte");
    }

    [Fact]
    public async Task Con_solo_la_caja_principal_las_demas_no_usan_la_caja_fuerte()
    {
        await ConCajaPrincipalAsync();
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaQuienUsaLaBoveda, ParametrosDeRecaudoYTesoreria.BovedaSoloCajaPrincipal);
        var cajera = await _c.AbrirAsync();
        var principal = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);

        _c.E.Como(_c.E.Cajera);
        (await DestinosAsync(cajera)).Vault!.Usable.Should().BeFalse();
        (await MoverAsync(cajera, CashMovementKindR.WithdrawToVault)).Error.Code.Should().Be(ErroresDeRecaudo.CodigoMovimientoInvalido);
        _c.E.Como(_c.E.OtroCajero);
        (await MoverAsync(principal, CashMovementKindR.WithdrawToVault)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Sin_boveda_el_mensaje_dice_donde_configurarla()
    {
        _c.E.Db.Vaults.Remove(_c.Boveda);
        await _c.E.Db.SaveChangesAsync();
        var sesion = await _c.AbrirAsync();

        var destinos = await DestinosAsync(sesion);
        destinos.Mode.Should().BeNull();
        destinos.Message.Should().Be(DestinosDelEfectivo.SinBoveda);
        var r = await MoverAsync(sesion, CashMovementKindR.WithdrawToVault);
        r.Error.Message.Should().Be(DestinosDelEfectivo.SinBoveda);
    }

    [Fact]
    public async Task Con_custodio_quien_no_es_custodio_nombra_al_que_recibe()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaBovedaConCustodio, "true");
        var cajera = await _c.AbrirAsync();
        // La cajera es custodio: lleva sola.
        (await MoverAsync(cajera, CashMovementKindR.WithdrawToVault)).IsSuccess.Should().BeTrue();

        var suya = await _c.E.Db.VaultCustodians.SingleAsync(c => c.UserId == _c.E.Cajera.Id);
        _c.E.Db.VaultCustodians.Remove(suya);
        await _c.E.Db.SaveChangesAsync();

        (await MoverAsync(cajera, CashMovementKindR.WithdrawToVault)).Error.Code.Should().Be(ErroresDeRecaudo.CodigoMovimientoInvalido);
        (await MoverAsync(cajera, CashMovementKindR.WithdrawToVault, custodio: _c.E.CajeraBis.PublicId)).Error.Code
            .Should().Be(ErroresDeRecaudo.CodigoMovimientoInvalido, "no es custodio");
        var r = await MoverAsync(cajera, CashMovementKindR.WithdrawToVault, custodio: _c.E.Supervisor.PublicId);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        (await _c.E.Db.CashMovements.SingleAsync(m => m.PublicId == r.Value.PublicId)).SecondCustodianUserId.Should().Be(_c.E.Supervisor.Id);
    }

    [Fact]
    public async Task Sin_custodio_cualquier_cajero_usa_la_caja_fuerte()
    {
        _c.E.AsignarCajero(_c.C2, _c.E.CajeraBis);
        var sesion = await _c.AbrirAsync(_c.C2, _c.E.CajeraBis);

        (await MoverAsync(sesion, CashMovementKindR.WithdrawToVault)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task El_traslado_no_cruza_de_oficina()
    {
        var puntoB = _c.E.Punto("PB", _c.E.OficinaB);
        var cajaB = _c.E.Caja(puntoB, "CB");
        _c.E.Ofrecer(puntoB, _c.Efectivo, _c.Transferencia);
        _c.E.AsignarCajero(cajaB, _c.E.OtroCajero);
        var origen = await _c.AbrirAsync();
        var otraOficina = await _c.AbrirAsync(cajaB, _c.E.OtroCajero);
        _c.E.Como(_c.E.Cajera);

        var r = await MoverAsync(origen, CashMovementKindR.TransferBetweenBoxes, otraOficina.PublicId);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoMovimientoInvalido);
        r.Error.Message.Should().Contain("otra oficina");
    }
}
