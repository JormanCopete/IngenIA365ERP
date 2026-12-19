using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;
using ListPosWithdrawalsToSafeQuery = IngenIA365ERP.Application.Inventory.Cash.ListPosWithdrawalsToSafeQuery;
using MarkPosWithdrawalForReturnCommand = IngenIA365ERP.Application.Inventory.Cash.MarkPosWithdrawalForReturnCommand;
using RetiroDelPuntoDeVentaDto = IngenIA365ERP.Application.Inventory.Cash.RetiroDelPuntoDeVentaDto;

namespace IngenIA365ERP.Application.Tests.Receipts.Sessions;

/// <summary>
/// 2026-12-19, Caja.RechazoDeEntregasDelPuntoDeVenta: la caja principal (o un supervisor) rechaza una entrega del punto de venta que no le llegó y dice dónde
/// quedó el dinero: en la caja del punto de venta (vuelve al abrir), en la caja fuerte (contado por billetes) o a cargo del cajero. Se rechaza una vez, ya no
/// se recibe, nunca la rechaza quien la entregó y con el parámetro vacío (de fábrica) no se rechaza.
/// </summary>
public class RechazoDeEntregasDelPuntoDeVentaTests
{
    private readonly CajaDePrueba _c = new(estricto: false);
    private readonly List<RetiroDelPuntoDeVentaDto> _retiros = [];
    private readonly List<Guid> _marcados = [];

    public RechazoDeEntregasDelPuntoDeVentaTests()
    {
        _c.Sender.Send(Arg.Any<ListPosWithdrawalsToSafeQuery>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            var q = ci.Arg<ListPosWithdrawalsToSafeQuery>();
            IReadOnlyList<RetiroDelPuntoDeVentaDto> lista = _retiros.Where(r => q.DocumentPublicId is null || r.DocumentPublicId == q.DocumentPublicId).ToList();
            return Task.FromResult(Result.Success(lista));
        });
        _c.Sender.Send(Arg.Any<MarkPosWithdrawalForReturnCommand>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            _marcados.Add(ci.Arg<MarkPosWithdrawalForReturnCommand>().DocumentPublicId);
            return Task.FromResult(Result.Success());
        });
    }

    private RechazarHandler Rechazar() => new(_c);

    private sealed class RechazarHandler(CajaDePrueba c)
    {
        public Task<Result<PosDeliveryRejectionDto>> Handle(RejectPosDeliveryCommand cmd) =>
            new RejectPosDeliveryCommandHandler(c.E.Db, c.E.Alcance, c.E.Actor, c.E.Reloj, c.Cerrojo, c.Numerador, c.E.Segregacion, c.Emision, c.Sender, c.E.Parametros)
                .Handle(cmd, default);
    }

    private RetiroDelPuntoDeVentaDto Retiro(decimal valor)
    {
        var r = new RetiroDelPuntoDeVentaDto(Guid.NewGuid(), "MC-47", EscenarioDeRecaudo.Hoy, valor, _c.Efectivo.Id, "CAJA1", "ALMACEN", _c.E.CajeraBis.Id,
            "Cajera del almacén", true, DateTime.UtcNow, false);
        _retiros.Add(r);
        return r;
    }

    private async Task<CashSessionDto> PrincipalAsync(string salidas = "VuelveALaCaja,CajaFuerte,ACargoDelCajero")
    {
        _c.C2.IsMainCashBox = true;
        _c.Boveda.Mode = VaultMode.MainCashBox;
        _c.Boveda.MainCashBoxId = _c.C2.Id;
        await _c.E.Db.SaveChangesAsync();
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaPuntoDeVentaEntregaALaCajaPrincipal, "true");
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaRechazoDeEntregasDelPuntoDeVenta, salidas);
        var principal = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);
        _c.E.Como(_c.E.OtroCajero);
        return principal;
    }

    private static RejectPosDeliveryCommand Comando(CashSessionDto s, RetiroDelPuntoDeVentaDto r, PosDeliveryRejectionOutcome salida,
        IReadOnlyList<DenominacionContadaDto>? billetes = null) =>
        new(r.DocumentPublicId, salida, "El dinero no llegó a la caja principal", billetes, SessionPublicId: s.PublicId);

    private async Task<IReadOnlyList<EntregaPorRecibirDto>> PendientesAsync(CashSessionDto s) =>
        (await _c.Pendientes().Handle(new ListPendingDeliveriesQuery(s.PublicId), default)).Value;

    [Fact]
    public void El_parametro_lee_sus_nombres_y_su_patron_admite_vacio()
    {
        RechazoDeEntregasDelPuntoDeVenta.Leer("").Should().BeEmpty();
        RechazoDeEntregasDelPuntoDeVenta.Leer("CajaFuerte,VuelveALaCaja,Otra").Should()
            .Equal(PosDeliveryRejectionOutcome.BackToRegister, PosDeliveryRejectionOutcome.Vault);
        System.Text.RegularExpressions.Regex.IsMatch("", RechazoDeEntregasDelPuntoDeVenta.Patron).Should().BeTrue();
        System.Text.RegularExpressions.Regex.IsMatch("VuelveALaCaja,ACargoDelCajero", RechazoDeEntregasDelPuntoDeVenta.Patron).Should().BeTrue();
        System.Text.RegularExpressions.Regex.IsMatch("Otra", RechazoDeEntregasDelPuntoDeVenta.Patron).Should().BeFalse();
    }

    [Fact]
    public async Task Con_el_parametro_vacio_no_se_rechaza()
    {
        var principal = await PrincipalAsync(salidas: "");
        var retiro = Retiro(100_000);

        var r = await Rechazar().Handle(Comando(principal, retiro, PosDeliveryRejectionOutcome.ChargedToCashier));

        r.IsFailure.Should().BeTrue();
        (await PendientesAsync(principal)).Should().ContainSingle("sigue por recibir");
    }

    [Fact]
    public async Task Queda_en_la_caja_del_punto_de_venta_se_marca_para_volver_y_ya_no_se_recibe()
    {
        var principal = await PrincipalAsync();
        var retiro = Retiro(100_000);

        var r = await Rechazar().Handle(Comando(principal, retiro, PosDeliveryRejectionOutcome.BackToRegister));

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        _marcados.Should().ContainSingle().Which.Should().Be(retiro.DocumentPublicId);
        (await PendientesAsync(principal)).Should().BeEmpty();
        (await _c.Recibir().Handle(new ReceiveCashDeliveryCommand(principal.PublicId, retiro.DocumentPublicId, CajaDePrueba.Billetes((_c.B50, 2)), null), default))
            .IsFailure.Should().BeTrue("una entrega rechazada no se recibe");
        (await Rechazar().Handle(Comando(principal, retiro, PosDeliveryRejectionOutcome.ChargedToCashier))).IsFailure.Should().BeTrue("se rechaza una vez");
    }

    [Fact]
    public async Task En_la_caja_fuerte_entra_contada_y_contabiliza_contra_el_puente()
    {
        var principal = await PrincipalAsync();
        var retiro = Retiro(100_000);

        (await Rechazar().Handle(Comando(principal, retiro, PosDeliveryRejectionOutcome.Vault))).IsFailure.Should().BeTrue("sin billetes");
        var r = await Rechazar().Handle(Comando(principal, retiro, PosDeliveryRejectionOutcome.Vault, CajaDePrueba.Billetes((_c.B50, 2))));

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.VaultMovementNumber.Should().NotBeNullOrEmpty();
        var movimiento = await _c.E.Db.VaultMovements.SingleAsync(m => m.Kind == VaultMovementKind.ReceiveFromPointOfSale);
        movimiento.Amount.Should().Be(100_000);
        var hecho = await _c.E.Db.IntegrationMessages.SingleAsync(m => m.Type == MovimientoDeCajaDeRecaudoRegistradoV1.Type && m.OriginPublicId == movimiento.PublicId);
        hecho.PayloadJson.Should().Contain(RolesDeRecaudo.PuenteDelPuntoDeVenta).And.Contain(RolesDeRecaudo.Boveda);
    }

    [Fact]
    public async Task A_cargo_del_cajero_queda_como_su_faltante()
    {
        var principal = await PrincipalAsync();
        var retiro = Retiro(100_000);

        var r = await Rechazar().Handle(Comando(principal, retiro, PosDeliveryRejectionOutcome.ChargedToCashier));

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        var faltante = await _c.E.Db.CashierReceivables.SingleAsync();
        faltante.Amount.Should().Be(100_000);
        faltante.CashCountLineId.Should().BeNull();
        faltante.PosDeliveryRejectionId.Should().NotBeNull();
        var hecho = await _c.E.Db.IntegrationMessages.SingleAsync(m => m.Type == MovimientoDeCajaDeRecaudoRegistradoV1.Type && m.OriginPublicId == r.Value.PublicId);
        hecho.PayloadJson.Should().Contain(RolesDeRecaudo.CuentaPorCobrarCajero).And.Contain(RolesDeRecaudo.PuenteDelPuntoDeVenta);
    }

    [Fact]
    public async Task Quien_entrego_no_la_rechaza()
    {
        var principal = await PrincipalAsync();
        var retiro = Retiro(100_000) with { CashierUserId = _c.E.OtroCajero.Id };
        _retiros[^1] = retiro;

        (await Rechazar().Handle(Comando(principal, retiro, PosDeliveryRejectionOutcome.ChargedToCashier))).IsFailure.Should().BeTrue();
    }
}
