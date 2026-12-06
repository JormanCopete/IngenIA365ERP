using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.Sessions;

/// <summary>
/// 2026-11-24 (pedido del dueño): con <c>Caja.ArqueoEstricto</c> apagado —el de fábrica— el arqueo de la caja de Recaudo es sencillo: se ve lo esperado
/// aunque la caja tenga arqueo ciego, el motivo se pide sólo fuera de la tolerancia, la diferencia queda resuelta al cerrar con el faltante al gasto, la
/// sesión olvidada la cierra su cajero o un supervisor sin testigo, y el arqueo sorpresivo y el ajuste no exigen adjunto.
/// </summary>
public class ArqueoSencilloTests
{
    private readonly CajaDePrueba _c = new(estricto: false);

    [Fact]
    public async Task El_parametro_viene_apagado()
    {
        (await ArqueoEstricto.EsAsync(_c.E.Parametros, EscenarioDeRecaudo.Hoy, default)).Should().BeFalse();
        (await new GetCashCountPolicyQueryHandler(_c.E.Parametros, _c.E.Reloj).Handle(new GetCashCountPolicyQuery(), default)).Value.Strict.Should().BeFalse();
    }

    [Fact]
    public async Task Se_ve_lo_esperado_aunque_la_caja_tenga_arqueo_ciego()
    {
        var sesion = await _c.AbrirAsync();

        var esperado = await _c.Esperado().Handle(new GetSessionExpectedQuery(sesion.PublicId), default);

        esperado.Value.Hidden.Should().BeFalse("Caja.ArqueoCiego viene encendido, pero sólo rige con el arqueo estricto");
        esperado.Value.Means.Should().Contain(m => m.Code == "EF" && m.Expected == 500_000);
    }

    [Fact]
    public async Task Con_el_cierre_ciego_el_cajero_cuenta_sin_ver_lo_esperado_y_lo_ve_al_registrar_el_conteo()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCierreCiego, ParametrosDeRecaudoYTesoreria.CierreCiegoTodosLosMedios);
        var sesion = await _c.AbrirAsync();

        var antes = await _c.Esperado().Handle(new GetSessionExpectedQuery(sesion.PublicId), default);
        (antes.Value.Hidden, antes.Value.Means.Count, antes.Value.Total).Should().Be((true, 0, (decimal?)null));

        var r = await _c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId,
            [_c.EnBilletes(null, (_c.B50, 9), (_c.B20, 2), (_c.B1, 9))]), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.SessionStatus.Should().Be(CashSessionState.Closed, "lo demás del arqueo sencillo sigue igual");
        r.Value.Lines.Should().Contain(l => l.Expected == 500_000, "el resultado del conteo trae lo esperado");
        (await _c.E.Db.ReceiptsCashCounts.SingleAsync()).IsBlind.Should().BeTrue();

        var despues = await _c.Esperado().Handle(new GetSessionExpectedQuery(sesion.PublicId), default);
        despues.Value.Hidden.Should().BeFalse("ya contó");
    }

    [Fact]
    public async Task Con_el_cierre_ciego_solo_del_efectivo_se_ven_los_demas_medios_sin_el_efectivo_ni_el_total()
    {
        // 2026-12-03 (pedido del dueño): contar a ciegas tarjetas y transferencias era demorado; sólo el efectivo se cuenta sin ver lo esperado.
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCierreCiego, ParametrosDeRecaudoYTesoreria.CierreCiegoSoloEfectivo);
        var sesion = await _c.AbrirAsync();

        var antes = await _c.Esperado().Handle(new GetSessionExpectedQuery(sesion.PublicId), default);
        (antes.Value.Hidden, antes.Value.CashHidden, antes.Value.Total).Should().Be((false, true, (decimal?)null));
        antes.Value.Means.Should().NotContain(m => m.Code == "EF").And.Contain(m => m.Code == "TR");

        var r = await _c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId,
            [_c.EnBilletes(null, (_c.B50, 9), (_c.B20, 2), (_c.B1, 9)), _c.Total(_c.Transferencia, 0m)]), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        (await _c.E.Db.ReceiptsCashCounts.SingleAsync()).IsBlind.Should().BeTrue("el efectivo se contó a ciegas");

        var despues = await _c.Esperado().Handle(new GetSessionExpectedQuery(sesion.PublicId), default);
        (despues.Value.Hidden, despues.Value.CashHidden).Should().Be((false, false), "ya contó");
        despues.Value.Means.Should().Contain(m => m.Code == "EF" && m.Expected == 500_000);
    }

    [Theory]
    [InlineData("No", AlcanceDelCierreCiego.Ninguno)]
    [InlineData("SoloEfectivo", AlcanceDelCierreCiego.SoloEfectivo)]
    [InlineData("TodosLosMedios", AlcanceDelCierreCiego.TodosLosMedios)]
    [InlineData("true", AlcanceDelCierreCiego.Ninguno)]
    [InlineData(null, AlcanceDelCierreCiego.Ninguno)]
    public void El_valor_guardado_dice_que_medios_se_ocultan(string? valor, AlcanceDelCierreCiego alcance) =>
        CierreCiego.Interpretar(valor).Should().Be(alcance);

    [Theory]
    [InlineData(AlcanceDelCierreCiego.Ninguno, true, false)]
    [InlineData(AlcanceDelCierreCiego.Ninguno, false, false)]
    [InlineData(AlcanceDelCierreCiego.SoloEfectivo, true, true)]
    [InlineData(AlcanceDelCierreCiego.SoloEfectivo, false, false)]
    [InlineData(AlcanceDelCierreCiego.TodosLosMedios, true, true)]
    [InlineData(AlcanceDelCierreCiego.TodosLosMedios, false, true)]
    public void Solo_el_efectivo_se_oculta_con_SoloEfectivo(AlcanceDelCierreCiego alcance, bool esEfectivo, bool oculta) =>
        CierreCiego.Oculta(alcance, esEfectivo).Should().Be(oculta);

    [Fact]
    public async Task Con_el_arqueo_estricto_manda_lo_sellado_aunque_el_cierre_ciego_diga_solo_el_efectivo()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCierreCiego, ParametrosDeRecaudoYTesoreria.CierreCiegoSoloEfectivo);
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaArqueoEstricto, "true");

        (await CierreCiego.AlcanceAsync(_c.E.Parametros, true, EscenarioDeRecaudo.Hoy, default)).Should().Be(AlcanceDelCierreCiego.TodosLosMedios);
        (await CierreCiego.AlcanceAsync(_c.E.Parametros, false, EscenarioDeRecaudo.Hoy, default)).Should().Be(AlcanceDelCierreCiego.Ninguno);
    }

    [Fact]
    public async Task Con_el_cierre_ciego_fuera_de_la_tolerancia_igual_pide_el_motivo()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCierreCiego, ParametrosDeRecaudoYTesoreria.CierreCiegoTodosLosMedios);
        var sesion = await _c.AbrirAsync();

        var r = await _c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId, [_c.EnBilletes(null, (_c.B50, 9))]), default);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoSinMotivo);
        (await _c.E.Db.ReceiptsCashCounts.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Dentro_de_la_tolerancia_no_pide_motivo()
    {
        var sesion = await _c.AbrirAsync();

        var r = await _c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId,
            [_c.EnBilletes(null, (_c.B50, 9), (_c.B20, 2), (_c.B1, 9))]), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.SessionStatus.Should().Be(CashSessionState.Closed);
        (await _c.E.Db.ReceiptsCashCounts.SingleAsync()).IsBlind.Should().BeFalse();
    }

    [Fact]
    public async Task Fuera_de_la_tolerancia_pide_motivo()
    {
        var sesion = await _c.AbrirAsync();

        var r = await _c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId, [_c.EnBilletes(null, (_c.B50, 9))]), default);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoSinMotivo);
    }

    [Fact]
    public async Task La_diferencia_queda_resuelta_al_cerrar_con_el_faltante_al_gasto()
    {
        var sesion = await _c.AbrirAsync();

        var r = await _c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId, [_c.EnBilletes("Faltó un billete", (_c.B50, 9))]), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.SessionStatus.Should().Be(CashSessionState.Closed, "nadie más tiene que aprobarla");
        r.Value.Lines.Should().NotContain(l => l.PendingApproval);
        var linea = await _c.E.Db.ReceiptsCashCountLines.SingleAsync(l => l.Difference != 0m);
        linea.Treatment.Should().Be(CountTreatment.Expense);
        linea.ApprovedByUserId.Should().Be(_c.E.Cajera.Id);
        linea.ApprovalReason.Should().Contain("arqueo sencillo");
        (await _c.E.Db.CashierReceivables.CountAsync()).Should().Be(0, "el faltante va al gasto, no al cajero");
        (await _c.E.Db.IntegrationMessages.CountAsync()).Should().Be(1, "el hecho de la diferencia sale igual");
    }

    [Fact]
    public async Task Con_el_parametro_en_Cajero_el_faltante_va_a_la_cuenta_por_cobrar_al_cajero()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaFaltanteDelArqueoSencillo, ParametrosDeRecaudoYTesoreria.FaltanteAlCajero);
        var sesion = await _c.AbrirAsync();

        var r = await _c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId, [_c.EnBilletes("Faltó un billete", (_c.B50, 9))]), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.SessionStatus.Should().Be(CashSessionState.Closed);
        var linea = await _c.E.Db.ReceiptsCashCountLines.SingleAsync(l => l.Difference != 0m);
        linea.Treatment.Should().Be(CountTreatment.CashierReceivable);
        (await _c.E.Db.CashierReceivables.SingleAsync()).Amount.Should().Be(50_000);
        var hecho = Hecho(await _c.E.Db.IntegrationMessages.SingleAsync());
        hecho.Lines.Should().Contain(l => l.Role == RolesDeRecaudo.CuentaPorCobrarCajero && l.ThirdPartyPersonPublicId == _c.E.PersonaCajera.PublicId);
    }

    [Fact]
    public async Task El_sobrante_lleva_al_cajero_como_tercero()
    {
        var sesion = await _c.AbrirAsync();

        var r = await _c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId, [_c.EnBilletes("Sobró un billete", (_c.B50, 11))]), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        var hecho = Hecho(await _c.E.Db.IntegrationMessages.SingleAsync());
        hecho.Lines.Should().Contain(l => l.Role == RolesDeRecaudo.SobrantesDeCaja && l.ThirdPartyPersonPublicId == _c.E.PersonaCajera.PublicId);
    }

    private static DiferenciaDeArqueoDeRecaudoAprobadaV1 Hecho(IngenIA365ERP.Domain.Entities.Integration.Transactions.IntegrationMessage m) =>
        System.Text.Json.JsonSerializer.Deserialize<DiferenciaDeArqueoDeRecaudoAprobadaV1>(m.PayloadJson,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

    [Fact]
    public async Task El_cajero_cierra_su_sesion_olvidada()
    {
        var sesion = await _c.AbrirAsync();
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.RecaudoHoraDeCorte, "09:00");
        await _c.Olvidadas().MarcarAsync(default);

        var r = await _c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId, [_c.EnBilletes(null, (_c.B50, 10))]), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.Kind.Should().Be(CashCountKind.Deferred);
    }

    [Fact]
    public async Task El_supervisor_cierra_la_olvidada_sin_testigo()
    {
        var sesion = await _c.AbrirAsync();
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.RecaudoHoraDeCorte, "09:00");
        await _c.Olvidadas().MarcarAsync(default);
        _c.E.Como(_c.E.Supervisor);

        var r = await _c.CerrarOlvidada().Handle(new CloseForgottenSessionCommand(sesion.PublicId, null, [_c.EnBilletes("Faltan", (_c.B50, 9))]), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        r.Value.SessionStatus.Should().Be(CashSessionState.Closed);
    }

    [Fact]
    public async Task El_arqueo_sorpresivo_no_exige_acta()
    {
        var sesion = await _c.AbrirAsync();
        _c.E.Como(_c.E.Supervisor);

        var r = await _c.Sorpresivo().Handle(new RegisterSurpriseCountCommand(sesion.PublicId, null, [_c.EnBilletes(null, (_c.B50, 10))]), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
    }

    [Fact]
    public async Task Con_el_arqueo_estricto_el_sorpresivo_exige_acta()
    {
        var sesion = await _c.AbrirAsync();
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaArqueoEstricto, "true");
        _c.E.Como(_c.E.Supervisor);

        var r = await _c.Sorpresivo().Handle(new RegisterSurpriseCountCommand(sesion.PublicId, null, [_c.EnBilletes(null, (_c.B50, 10))]), default);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoActaRequerida);
    }
}
