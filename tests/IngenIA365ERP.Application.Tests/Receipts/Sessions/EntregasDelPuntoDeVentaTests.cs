using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Common.Models;
using ListPosWithdrawalsToSafeQuery = IngenIA365ERP.Application.Inventory.Cash.ListPosWithdrawalsToSafeQuery;
using RetiroDelPuntoDeVentaDto = IngenIA365ERP.Application.Inventory.Cash.RetiroDelPuntoDeVentaDto;
using ListOpenPosSessionsOfBranchQuery = IngenIA365ERP.Application.Inventory.Cash.ListOpenPosSessionsOfBranchQuery;
using PuntoDeVentaAbiertoDto = IngenIA365ERP.Application.Inventory.Cash.PuntoDeVentaAbiertoDto;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.Sessions;

/// <summary>
/// 2026-12-01 (pedido del dueño), Caja.PuntoDeVentaEntregaALaCajaPrincipal: con caja principal en la oficina y el parámetro en «Sí», el retiro a la caja
/// fuerte de una caja del punto de venta (fuera de la caja única) lo recibe la caja principal contándolo; entra a su caja por lo contado y contabiliza lo
/// retirado del puente con la diferencia al cajero del punto de venta, al gasto o a sobrantes; no se recibe dos veces; sin el parámetro no aparece. (nuevo)
/// </summary>
public class EntregasDelPuntoDeVentaTests
{
    private readonly CajaDePrueba _c = new(estricto: false);
    private readonly List<RetiroDelPuntoDeVentaDto> _retiros = [];

    public EntregasDelPuntoDeVentaTests()
    {
        _c.Sender.Send(Arg.Any<ListPosWithdrawalsToSafeQuery>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            var q = ci.Arg<ListPosWithdrawalsToSafeQuery>();
            IReadOnlyList<RetiroDelPuntoDeVentaDto> lista = _retiros.Where(r => q.DocumentPublicId is null || r.DocumentPublicId == q.DocumentPublicId).ToList();
            return Task.FromResult(Result.Success(lista));
        });
    }

    private RetiroDelPuntoDeVentaDto Retiro(decimal valor, bool aLaBoveda = false)
    {
        var r = new RetiroDelPuntoDeVentaDto(Guid.NewGuid(), "MC-7", EscenarioDeRecaudo.Hoy, valor, _c.Efectivo.Id, "CAJA1", "ALMACEN", _c.E.CajeraBis.Id, "Cajera del almacén",
            true, DateTime.UtcNow, aLaBoveda);
        _retiros.Add(r);
        return r;
    }

    private async Task<CashSessionDto> PrincipalAsync(bool parametro = true)
    {
        _c.C2.IsMainCashBox = true;
        _c.Boveda.Mode = VaultMode.MainCashBox;
        _c.Boveda.MainCashBoxId = _c.C2.Id;
        await _c.E.Db.SaveChangesAsync();
        if (parametro) _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaPuntoDeVentaEntregaALaCajaPrincipal, "true");
        var principal = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);
        _c.E.Como(_c.E.OtroCajero);
        return principal;
    }

    private async Task<IReadOnlyList<EntregaPorRecibirDto>> PendientesAsync(CashSessionDto s) =>
        (await _c.Pendientes().Handle(new ListPendingDeliveriesQuery(s.PublicId), default)).Value;

    private Task<Result<CashMovementDto>> RecibirAsync(CashSessionDto s, RetiroDelPuntoDeVentaDto r, int billetes, string? motivo = null) =>
        _c.Recibir().Handle(new ReceiveCashDeliveryCommand(s.PublicId, r.DocumentPublicId, CajaDePrueba.Billetes((_c.B50, billetes)), motivo), default);

    private async Task<decimal> EfectivoAsync(CashSessionDto s) =>
        await SesionesDeCaja.EfectivoAsync(_c.E.Db, await _c.E.Db.ReceiptsCashSessions.SingleAsync(x => x.PublicId == s.PublicId), default);

    [Fact]
    public async Task La_entrega_del_punto_de_venta_llega_con_los_billetes_que_conto_el_cajero()
    {
        // 2026-12-07: lo que va a la caja fuerte se cuenta billete por billete en el punto de venta; la caja principal lo ve para contrastarlo.
        var principal = await PrincipalAsync();
        var retiro = Retiro(100_000, aLaBoveda: true) with
        {
            Denominations = [new IngenIA365ERP.Application.Inventory.Cash.BilleteDelRetiroDto(_c.B50.PublicId, 2, 100_000m)],
        };
        _retiros[^1] = retiro;

        var pendiente = (await PendientesAsync(principal)).Should().ContainSingle().Subject;

        pendiente.Denominations.Should().ContainSingle().Which.Should().Be(new DenominacionDeEntregaDto(_c.B50.PublicId, 50_000m, 2, 100_000m));
    }

    [Fact]
    public async Task La_caja_principal_recibe_el_retiro_del_punto_de_venta_y_lo_contabiliza_contra_el_puente()
    {
        var principal = await PrincipalAsync();
        var retiro = Retiro(100_000);

        (await PendientesAsync(principal)).Should().ContainSingle().Which.Should().Match<EntregaPorRecibirDto>(p =>
            p.FromPointOfSale && p.Incoming && p.Amount == 100_000 && p.Counterpart!.StartsWith("CAJA1 · ALMACEN"));
        var r = await RecibirAsync(principal, retiro, 2);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.Kind.Should().Be(CashMovementKindR.FromPointOfSaleDelivery);
        (await EfectivoAsync(principal)).Should().Be(600_000);
        (await PendientesAsync(principal)).Should().BeEmpty();
        var hecho = await _c.E.Db.IntegrationMessages.SingleAsync(m => m.Type == MovimientoDeCajaDeRecaudoRegistradoV1.Type && m.OriginPublicId == r.Value.PublicId);
        hecho.PayloadJson.Should().Contain(RolesDeRecaudo.PuenteDelPuntoDeVenta);
        (await RecibirAsync(principal, retiro, 2)).IsFailure.Should().BeTrue("no se recibe dos veces");
    }

    [Fact]
    public async Task Si_cuenta_menos_pide_motivo_y_el_faltante_va_al_cajero_del_punto_de_venta()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaFaltanteDelArqueoSencillo, ParametrosDeRecaudoYTesoreria.FaltanteAlCajero);
        var principal = await PrincipalAsync();
        var retiro = Retiro(100_000);

        (await RecibirAsync(principal, retiro, 1)).Error.Code.Should().Be(ErroresDeRecaudo.CodigoMovimientoInvalido, "sin motivo");
        var r = await RecibirAsync(principal, retiro, 1, "Faltó un billete");

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        (await EfectivoAsync(principal)).Should().Be(550_000);
        var hecho = await _c.E.Db.IntegrationMessages.SingleAsync(m => m.OriginPublicId == r.Value.PublicId);
        hecho.PayloadJson.Should().Contain(RolesDeRecaudo.CuentaPorCobrarCajero);
    }

    [Fact]
    public async Task Sin_el_parametro_o_fuera_de_la_caja_principal_no_aparece()
    {
        var principal = await PrincipalAsync(parametro: false);
        Retiro(100_000);
        (await PendientesAsync(principal)).Should().BeEmpty();

        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaPuntoDeVentaEntregaALaCajaPrincipal, "true");
        (await PendientesAsync(principal)).Should().ContainSingle();
        var otra = await _c.AbrirAsync();
        _c.E.Como(_c.E.Cajera);
        (await PendientesAsync(otra)).Should().BeEmpty("sólo la caja principal recibe");
    }

    [Fact]
    public async Task Lo_que_el_punto_de_venta_manda_a_la_caja_fuerte_lo_recibe_la_principal_y_pasa_a_la_caja_fuerte()
    {
        // 2026-12-03 (pedido del dueño): al cerrar, el cajero del punto de venta elige «Llevar a la caja fuerte»; la principal lo cuenta y pasa a la caja fuerte.
        var principal = await PrincipalAsync();
        var retiro = Retiro(100_000, aLaBoveda: true);

        (await PendientesAsync(principal)).Should().ContainSingle().Which.Should().Match<EntregaPorRecibirDto>(p => p.ToVault && p.FromClosing);
        var r = await RecibirAsync(principal, retiro, 2);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        (await EfectivoAsync(principal)).Should().Be(500_000, "entra y sale a la caja fuerte en el mismo paso");
        (await _c.E.Db.VaultMovements.SingleAsync(v => v.VaultId == _c.Boveda.Id)).Amount.Should().Be(100_000);
    }

    [Fact]
    public async Task La_principal_no_cierra_con_retiros_del_punto_de_venta_por_recibir()
    {
        var principal = await PrincipalAsync();
        var retiro = Retiro(100_000);

        var cerrar = await _c.Contar().Handle(new RegisterClosingCountCommand(principal.PublicId, [_c.EnBilletes(null, (_c.B50, 10))]), default);
        cerrar.Error.Code.Should().Be(ErroresDeRecaudo.CodigoMovimientoInvalido);
        cerrar.Error.Message.Should().Contain("punto de venta");

        (await RecibirAsync(principal, retiro, 2)).IsSuccess.Should().BeTrue();
        (await _c.Contar().Handle(new RegisterClosingCountCommand(principal.PublicId, [_c.EnBilletes(null, (_c.B50, 12))]), default))
            .IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task La_principal_olvidada_ve_el_retiro_lo_recibe_y_no_cierra_sin_el()
    {
        // 2026-12-17 (pedido del dueño): al cerrar al día siguiente no veía el retiro del punto de venta y cerró sin él.
        var principal = await PrincipalAsync();
        var retiro = Retiro(100_000);
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.RecaudoHoraDeCorte, "09:00");
        (await _c.Olvidadas().MarcarAsync(default)).Should().Be(1);

        (await PendientesAsync(principal)).Should().ContainSingle();
        var cerrar = await _c.Contar().Handle(new RegisterClosingCountCommand(principal.PublicId, [_c.EnBilletes(null, (_c.B50, 10))]), default);
        cerrar.Error.Message.Should().Contain("punto de venta");
        var r = await RecibirAsync(principal, retiro, 2);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        (await _c.Contar().Handle(new RegisterClosingCountCommand(principal.PublicId, [_c.EnBilletes(null, (_c.B50, 12))]), default))
            .IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task La_caja_principal_ve_los_puntos_de_venta_abiertos_con_lo_que_falta_por_recibir()
    {
        // 2026-12-03 (pedido del dueño): el panel «Puntos de venta abiertos» de Mi caja, sólo en la caja principal.
        var principal = await PrincipalAsync();
        Retiro(100_000);
        IReadOnlyList<PuntoDeVentaAbiertoDto> abiertos =
            [new PuntoDeVentaAbiertoDto(Guid.NewGuid(), "CAJA1", "ALMACEN", "Cajera del almacén", DateTime.UtcNow, 3, 250_000, 0, 180_000, 100_000, [])];
        _c.Sender.Send(Arg.Any<ListOpenPosSessionsOfBranchQuery>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success(abiertos)));
        var consulta = new ListOpenPointsOfSaleQueryHandler(_c.E.Db, _c.E.Alcance, _c.Sender, _c.E.Parametros, _c.E.Reloj);

        var r = await consulta.Handle(new ListOpenPointsOfSaleQuery(principal.PublicId), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.Applies.Should().BeTrue();
        r.Value.Points.Should().ContainSingle().Which.PendingToReceive.Should().Be(100_000);
        var otra = await _c.AbrirAsync();
        _c.E.Como(_c.E.Cajera);
        (await consulta.Handle(new ListOpenPointsOfSaleQuery(otra.PublicId), default)).Value.Applies.Should().BeFalse("sólo la caja principal lo ve");
    }

    [Fact]
    public async Task El_cajero_del_punto_de_venta_no_confirma_lo_que_retiro()
    {
        var principal = await PrincipalAsync();
        var retiro = Retiro(100_000);
        _c.E.Como(_c.E.CajeraBis);

        (await RecibirAsync(principal, retiro, 2)).IsFailure.Should().BeTrue();
    }
}
