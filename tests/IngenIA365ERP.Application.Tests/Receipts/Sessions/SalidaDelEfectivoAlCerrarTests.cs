using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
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
/// 2026-12-03 (pedido del dueño): al arquear para cerrar, el cajero elige a dónde va el efectivo contado. A la caja principal: su caja cierra de una vez y la
/// entrega queda por recibir en la principal, que la cuenta; la diferencia queda a cargo de quien entregó; la principal no cierra mientras la tenga y no se
/// devuelve. A la caja fuerte: contado por billetes. El cierre del día no cuenta dos veces lo entregado al cerrar. (nuevo)
/// </summary>
public class SalidaDelEfectivoAlCerrarTests
{
    private readonly CajaDePrueba _c = new(estricto: false);

    private async Task ConCajaPrincipalAsync()
    {
        _c.C2.IsMainCashBox = true;
        _c.Boveda.Mode = VaultMode.MainCashBox;
        _c.Boveda.MainCashBoxId = _c.C2.Id;
        await _c.E.Db.SaveChangesAsync();
    }

    private Task<Result<CashCountDto>> CerrarAsync(CashSessionDto sesion, ConteoDeMedioDto conteo, SalidaDelEfectivoDto? salida) =>
        _c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId, [conteo], salida), default);

    private static SalidaDelEfectivoDto ALaPrincipal => new(DestinoDelEfectivoAlCerrar.MainCashBox);

    private async Task<IReadOnlyList<EntregaPorRecibirDto>> PendientesAsync(CashSessionDto s) =>
        (await _c.Pendientes().Handle(new ListPendingDeliveriesQuery(s.PublicId), default)).Value;

    private async Task<decimal> EfectivoAsync(CashSessionDto s) =>
        await SesionesDeCaja.EfectivoAsync(_c.E.Db, await _c.E.Db.ReceiptsCashSessions.SingleAsync(x => x.PublicId == s.PublicId), default);

    private async Task<CashSessionState> EstadoAsync(CashSessionDto s) =>
        (await _c.E.Db.ReceiptsCashSessions.AsNoTracking().SingleAsync(x => x.PublicId == s.PublicId)).Status;

    /// <summary>La cajera (C1) y la caja principal (C2, el otro cajero), abiertas con 500.000; la cajera cierra y le entrega todo a la principal.</summary>
    private async Task<(CashSessionDto Cajera, CashSessionDto Principal, EntregaPorRecibirDto Entrega)> EntregadaAlCerrarAsync()
    {
        await ConCajaPrincipalAsync();
        var cajera = await _c.AbrirAsync();
        var principal = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);
        _c.E.Como(_c.E.Cajera);
        var r = await CerrarAsync(cajera, _c.EnBilletes(null, (_c.B50, 10)), ALaPrincipal);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.TotalDifference.Should().Be(0);
        _c.E.Como(_c.E.OtroCajero);
        var entrega = (await PendientesAsync(principal)).Should().ContainSingle().Subject;
        return (cajera, principal, entrega);
    }

    [Fact]
    public async Task Al_cerrar_entrega_el_efectivo_a_la_caja_principal_que_lo_recibe_contandolo()
    {
        var (cajera, principal, entrega) = await EntregadaAlCerrarAsync();

        (await EstadoAsync(cajera)).Should().Be(CashSessionState.Closed, "la caja cierra sin esperar a la principal");
        entrega.Should().Match<EntregaPorRecibirDto>(e => e.Incoming && e.FromClosing && e.Amount == 500_000);
        var r = await _c.Recibir().Handle(new ReceiveCashDeliveryCommand(principal.PublicId, entrega.PublicId, CajaDePrueba.Billetes((_c.B50, 10))), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        (await EfectivoAsync(principal)).Should().Be(1_000_000);
        (await PendientesAsync(principal)).Should().BeEmpty();
    }

    [Fact]
    public async Task Si_la_principal_cuenta_menos_el_faltante_queda_a_cargo_de_quien_entrego()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaFaltanteDelArqueoSencillo, ParametrosDeRecaudoYTesoreria.FaltanteAlCajero);
        var (_, principal, entrega) = await EntregadaAlCerrarAsync();

        var r = await _c.Recibir().Handle(new ReceiveCashDeliveryCommand(principal.PublicId, entrega.PublicId, CajaDePrueba.Billetes((_c.B50, 9)),
            "Faltó un billete"), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        (await EfectivoAsync(principal)).Should().Be(950_000);
        var hecho = await _c.E.Db.IntegrationMessages.SingleAsync(m => m.OriginPublicId == r.Value.PublicId);
        hecho.PayloadJson.Should().Contain(RolesDeRecaudo.CuentaPorCobrarCajero);
    }

    [Fact]
    public async Task La_principal_no_cierra_con_la_entrega_por_recibir_y_la_entrega_del_cierre_no_se_devuelve()
    {
        var (_, principal, entrega) = await EntregadaAlCerrarAsync();

        (await CerrarAsync(principal, _c.EnBilletes(null, (_c.B50, 10)), null)).Error.Code.Should().Be(ErroresDeRecaudo.CodigoMovimientoInvalido);
        (await _c.Devolver().Handle(new ReturnCashDeliveryCommand(entrega.PublicId, "No la quiero"), default)).IsFailure.Should().BeTrue();
        (await EstadoAsync(principal)).Should().Be(CashSessionState.Open);
    }

    [Fact]
    public async Task Sin_la_caja_principal_abierta_no_entrega_y_la_caja_no_cierra()
    {
        await ConCajaPrincipalAsync();
        var cajera = await _c.AbrirAsync();
        _c.E.Como(_c.E.Cajera);

        var r = await CerrarAsync(cajera, _c.EnBilletes(null, (_c.B50, 10)), ALaPrincipal);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoMovimientoInvalido);
        (await EstadoAsync(cajera)).Should().Be(CashSessionState.Open);
    }

    [Fact]
    public async Task Al_dia_siguiente_con_las_dos_cajas_olvidadas_entrega_a_la_principal_y_ella_no_cierra_sin_recibir()
    {
        // 2026-12-17 (pedido del dueño): un corte de energía dejó las cajas para cerrar al día siguiente y el efectivo se quedó sin entregar.
        await ConCajaPrincipalAsync();
        var cajera = await _c.AbrirAsync();
        var principal = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.RecaudoHoraDeCorte, "09:00");
        (await _c.Olvidadas().MarcarAsync(default)).Should().Be(2);
        _c.E.Como(_c.E.Cajera);

        var destino = (await DestinosAsync(cajera)).MainCashBox!;
        destino.SessionPublicId.Should().BeNull("con la caja olvidada no hay movimientos de efectivo, sólo el cierre");
        destino.ClosingSessionPublicId.Should().Be(principal.PublicId);
        destino.ClosingCashierName.Should().NotBeNullOrWhiteSpace();
        var cierre = await CerrarAsync(cajera, _c.EnBilletes(null, (_c.B50, 10)), ALaPrincipal);
        cierre.IsSuccess.Should().BeTrue(cierre.IsFailure ? cierre.Error.Message : string.Empty);

        _c.E.Como(_c.E.OtroCajero);
        (await CerrarAsync(principal, _c.EnBilletes(null, (_c.B50, 10)), null)).Error.Message.Should().Contain("por recibir");
        var entrega = (await PendientesAsync(principal)).Should().ContainSingle().Subject;
        (await _c.Recibir().Handle(new ReceiveCashDeliveryCommand(principal.PublicId, entrega.PublicId, CajaDePrueba.Billetes((_c.B50, 10))), default))
            .IsSuccess.Should().BeTrue();
        var r = await CerrarAsync(principal, _c.EnBilletes(null, (_c.B50, 20)), null);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.TotalDifference.Should().Be(0);
    }

    [Fact]
    public async Task Si_la_principal_de_su_dia_ya_cerro_entrega_a_la_que_abrio_despues_y_nunca_a_una_de_antes()
    {
        await ConCajaPrincipalAsync();
        var cajera = await _c.AbrirAsync();
        var principal = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);
        _c.E.Como(_c.E.Cajera);
        var dia = new IngenIA365ERP.Domain.Entities.Receipts.Sessions.CollectionPointDay { CollectionPointId = _c.Punto.Id, BusinessDate = EscenarioDeRecaudo.Hoy.AddDays(1) };
        _c.E.Db.CollectionPointDays.Add(dia);
        await _c.E.Db.SaveChangesAsync();
        var sesion = await _c.E.Db.ReceiptsCashSessions.SingleAsync(s => s.PublicId == principal.PublicId);
        sesion.CollectionPointDayId = dia.Id;
        await _c.E.Db.SaveChangesAsync();

        (await DestinosAsync(cajera)).MainCashBox!.Should().Match<CajaPrincipalDestinoDto>(p =>
            p.SessionPublicId == null && p.ClosingSessionPublicId == principal.PublicId);

        dia.BusinessDate = EscenarioDeRecaudo.Hoy.AddDays(-1);
        await _c.E.Db.SaveChangesAsync();
        (await DestinosAsync(cajera)).MainCashBox!.ClosingSessionPublicId.Should().BeNull("la de un día anterior no recibe lo de hoy");
    }

    private async Task<CashDestinationsDto> DestinosAsync(CashSessionDto s) =>
        (await new GetCashDestinationsQueryHandler(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Parametros, _c.E.Reloj)
            .Handle(new GetCashDestinationsQuery(s.PublicId), default)).Value;

    [Fact]
    public async Task A_la_caja_fuerte_se_lleva_contado_por_billetes()
    {
        var cajera = await _c.AbrirAsync();
        _c.E.Como(_c.E.Cajera);
        var aLaBoveda = new SalidaDelEfectivoDto(DestinoDelEfectivoAlCerrar.Vault);

        (await CerrarAsync(cajera, _c.Total(_c.Efectivo, 500_000), aLaBoveda)).Error.Code.Should().Be(ErroresDeRecaudo.CodigoMovimientoInvalido);
        (await EstadoAsync(cajera)).Should().Be(CashSessionState.Open);
        var r = await CerrarAsync(cajera, _c.EnBilletes(null, (_c.B50, 10)), aLaBoveda);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        (await EstadoAsync(cajera)).Should().Be(CashSessionState.Closed);
        (await _c.E.Db.VaultMovements.SingleAsync(v => v.VaultId == _c.Boveda.Id)).Should().Match<VaultMovement>(v =>
            v.Kind == VaultMovementKind.ReceiveFromBox && v.Amount == 500_000);
    }

    [Fact]
    public async Task El_cierre_del_dia_no_cuenta_dos_veces_lo_entregado_al_cerrar()
    {
        var (_, principal, entrega) = await EntregadaAlCerrarAsync();
        (await _c.Recibir().Handle(new ReceiveCashDeliveryCommand(principal.PublicId, entrega.PublicId, CajaDePrueba.Billetes((_c.B50, 10))), default))
            .IsSuccess.Should().BeTrue();
        (await CerrarAsync(principal, _c.EnBilletes(null, (_c.B50, 20)), null)).IsSuccess.Should().BeTrue();
        _c.E.Como(_c.E.Supervisor);

        var dia = await _c.CerrarDia().Handle(new CloseCollectionPointDayCommand(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy), default);

        dia.IsSuccess.Should().BeTrue(dia.IsFailure ? dia.Error.Message : string.Empty);
        dia.Value.Counted.Should().Be(1_000_000, "los 500.000 de la cajera se cuentan en la principal, no también en su caja");
        dia.Value.Expected.Should().Be(1_000_000);
        dia.Value.Difference.Should().Be(0);
    }
}
