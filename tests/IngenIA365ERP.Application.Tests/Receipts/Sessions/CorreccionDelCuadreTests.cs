using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Integration.Transactions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.Sessions;

/// <summary>
/// 2026-12-04 (pedido del dueño, <c>Caja.CorreccionDelCuadre</c>): con la caja cerrada y el día abierto, el cajero corrige su arqueo (sin aprobación, con
/// motivo; el anterior queda reemplazado y en la contabilidad entra sólo la diferencia) o pide reabrir su caja, y la caja principal o un supervisor decide
/// (aprobada: la caja queda abierta y el arqueo de cierre se reversa). Con el arqueo sencillo de fábrica: el faltante va al gasto al cerrar. (nuevo)
/// </summary>
public class CorreccionDelCuadreTests
{
    private readonly CajaDePrueba _c = new(estricto: false);
    private readonly IPermissionChecker _permisos = Substitute.For<IPermissionChecker>();

    public CorreccionDelCuadreTests() =>
        _permisos.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);

    [Theory]
    [InlineData("SoloSupervisor", false, false)]
    [InlineData("ElCajeroCorrige", true, false)]
    [InlineData("ReaperturaConAprobacion", false, true)]
    [InlineData("Ambas", true, true)]
    [InlineData(" Ambas ", true, true)]
    [InlineData("otro", false, false)]
    [InlineData(null, false, false)]
    public void El_valor_guardado_dice_que_se_permite(string? valor, bool corregir, bool reabrir) =>
        CorreccionDelCuadre.Interpretar(valor).Should().Be((corregir, reabrir));

    [Fact]
    public void El_espejo_del_efecto_anterior_mas_el_nuevo_deja_solo_la_diferencia()
    {
        var anterior = new[] { Linea(RolesDeRecaudo.GastoFaltante, RolesDeRecaudo.Debito, 50_000m), Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Credito, 50_000m) };
        var nuevo = new[] { Linea(RolesDeRecaudo.GastoFaltante, RolesDeRecaudo.Debito, 20_000m), Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Credito, 20_000m) };

        EmisionDeRecaudo.Netear(EmisionDeRecaudo.Espejo(anterior).Concat(anterior)).Should().BeEmpty("el espejo exacto anula");
        var neto = EmisionDeRecaudo.Netear(EmisionDeRecaudo.Espejo(anterior).Concat(nuevo));
        neto.Should().HaveCount(2);
        neto.Should().ContainSingle(l => l.Role == RolesDeRecaudo.GastoFaltante && l.Side == RolesDeRecaudo.Credito && l.Amount == 30_000m);
        neto.Should().ContainSingle(l => l.Role == RolesDeRecaudo.Caja && l.Side == RolesDeRecaudo.Debito && l.Amount == 30_000m);
    }

    [Fact]
    public async Task Con_el_parametro_de_fabrica_el_cajero_no_corrige_ni_pide_reabrir()
    {
        var sesion = await CerrarAsync(9, "Faltó un billete");

        var corregir = await Corregir().Handle(new CorrectClosingCountCommand(sesion, [_c.EnBilletes(null, (_c.B50, 10))], "Encontré el billete"), default);
        var reabrir = await Pedir().Handle(new RequestSessionReopeningCommand(sesion, "Falta un recibo"), default);

        corregir.Error.Code.Should().Be(ErroresDeRecaudo.CodigoCorreccionNoPermitida);
        reabrir.Error.Code.Should().Be(ErroresDeRecaudo.CodigoReaperturaNoPermitida);
        var mias = await MisCajas().Handle(new ListMyClosedSessionsQuery(), default);
        mias.Value.Should().OnlyContain(m => !m.CanCorrect && !m.CanRequestReopening && m.Blocker == null, "con «Solo supervisor» el panel no dice nada");
    }

    [Fact]
    public async Task El_cajero_corrige_su_arqueo_y_en_la_contabilidad_entra_solo_la_diferencia()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCorreccionDelCuadre, ParametrosDeRecaudoYTesoreria.CorreccionAmbas);
        var sesion = await CerrarAsync(9, "Faltó un billete");
        var mia = (await MisCajas().Handle(new ListMyClosedSessionsQuery(), default)).Value.Single();
        (mia.CanCorrect, mia.CanRequestReopening).Should().Be((true, true));
        var aCorregir = await ACorregir().Handle(new GetCountCorrectionQuery(sesion), default);
        var efectivo = aCorregir.Value.Means.Single(m => m.PaymentMeansPublicId == _c.Efectivo.PublicId);
        (efectivo.Counted, efectivo.Reason).Should().Be((450_000m, "Faltó un billete"), "la corrección trae lo que contó");
        efectivo.Denominations.Should().ContainSingle(d => d.Quantity == 9);

        var r = await Corregir().Handle(new CorrectClosingCountCommand(sesion, [_c.EnBilletes(null, (_c.B50, 10))], "El billete estaba en el cajón"), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code + ": " + r.Error.Message : string.Empty);
        r.Value.Kind.Should().Be(CashCountKind.Correction);
        r.Value.SessionStatus.Should().Be(CashSessionState.Closed);
        r.Value.Lines.Should().OnlyContain(l => l.Difference == 0m);
        var arqueos = await _c.E.Db.ReceiptsCashCounts.OrderBy(a => a.Id).ToListAsync();
        arqueos.Select(a => (a.Kind, Reemplazado: a.ReplacedAt != null)).Should().Equal((CashCountKind.Closing, true), (CashCountKind.Correction, false));
        var ajuste = await _c.E.Db.CashSessionAdjustments.SingleAsync();
        (ajuste.Kind, ajuste.Amount).Should().Be((SessionAdjustmentKind.CashierCountCorrection, 50_000m));
        var hecho = Ajuste(await _c.E.Db.IntegrationMessages.SingleAsync(m => m.Type == AjusteDeSesionRegistradoV1.Type));
        hecho.Lines.Should().HaveCount(2, "sólo la diferencia: se devuelve el gasto del faltante y vuelve el efectivo");
        hecho.Lines.Should().ContainSingle(l => l.Role == RolesDeRecaudo.GastoFaltante && l.Side == RolesDeRecaudo.Credito && l.Amount == 50_000m);
        hecho.Lines.Should().ContainSingle(l => l.Role == RolesDeRecaudo.Caja && l.Side == RolesDeRecaudo.Debito && l.Amount == 50_000m);

        // Corregir otra vez con lo mismo no procede.
        var igual = await Corregir().Handle(new CorrectClosingCountCommand(sesion, [_c.EnBilletes(null, (_c.B50, 10))], "Otra vez"), default);
        igual.Error.Code.Should().Be(ErroresDeRecaudo.CodigoArqueoSinCambios);
    }

    [Fact]
    public async Task Otro_cajero_no_corrige_el_arqueo_ajeno()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCorreccionDelCuadre, ParametrosDeRecaudoYTesoreria.CorreccionAmbas);
        var sesion = await CerrarAsync(9, "Faltó un billete");
        _c.E.Como(_c.E.OtroCajero);

        var r = await Corregir().Handle(new CorrectClosingCountCommand(sesion, [_c.EnBilletes(null, (_c.B50, 10))], "No es mía"), default);

        r.IsFailure.Should().BeTrue();
        (await _c.E.Db.ReceiptsCashCounts.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Con_el_dia_cerrado_ya_no_se_corrige()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCorreccionDelCuadre, ParametrosDeRecaudoYTesoreria.CorreccionAmbas);
        var sesion = await CerrarAsync(10, null);
        _c.E.Como(_c.E.Supervisor);
        (await _c.CerrarDia().Handle(new CloseCollectionPointDayCommand(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy), default)).IsSuccess.Should().BeTrue();
        _c.E.Como(_c.E.Cajera);

        var r = await Corregir().Handle(new CorrectClosingCountCommand(sesion, [_c.EnBilletes("Sobra", (_c.B50, 11))], "Me equivoqué"), default);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoCorreccionNoPermitida);
    }

    [Fact]
    public async Task El_cajero_pide_reabrir_y_un_supervisor_lo_aprueba_la_caja_queda_abierta_y_el_cierre_se_reversa()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCorreccionDelCuadre, ParametrosDeRecaudoYTesoreria.CorreccionReaperturaConAprobacion);
        var sesion = await CerrarAsync(9, "Faltó un billete");

        var pedida = await Pedir().Handle(new RequestSessionReopeningCommand(sesion, "Falta registrar un recibo"), default);
        pedida.IsSuccess.Should().BeTrue(pedida.IsFailure ? pedida.Error.Code + ": " + pedida.Error.Message : string.Empty);
        (await Pedir().Handle(new RequestSessionReopeningCommand(sesion, "Otra vez"), default)).Error.Code.Should().Be(ErroresDeRecaudo.CodigoReaperturaYaPedida);

        // Mientras está pendiente el día no cierra, y quien la pidió no la decide.
        _c.E.Como(_c.E.Supervisor);
        (await _c.CerrarDia().Handle(new CloseCollectionPointDayCommand(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy), default)).Error.Code
            .Should().Be(ErroresDeRecaudo.CodigoDiaConReaperturasPendientes);
        _c.E.Como(_c.E.Cajera);
        (await Decidir().Handle(new DecideReopenRequestCommand(pedida.Value.PublicId, true, "Yo"), default)).Error.Code
            .Should().Be(ErroresDeRecaudo.CodigoNoDecideLaReapertura);

        // El supervisor la ve y la aprueba.
        _c.E.Como(_c.E.Supervisor);
        var pendientes = await Pendientes().Handle(new ListReopenRequestsQuery(), default);
        pendientes.Value.Should().ContainSingle(s => s.PublicId == pedida.Value.PublicId && s.CanDecide);
        var r = await Decidir().Handle(new DecideReopenRequestCommand(pedida.Value.PublicId, true, "Que registre el recibo"), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code + ": " + r.Error.Message : string.Empty);
        r.Value.Status.Should().Be(CashSessionReopenRequestState.Approved);
        var caja = await _c.E.Db.ReceiptsCashSessions.SingleAsync();
        (caja.Status, caja.ClosedAt).Should().Be((CashSessionState.Open, (DateTime?)null));
        (await _c.E.Db.ReceiptsCashCounts.SingleAsync()).ReplacedAt.Should().NotBeNull("el arqueo de cierre se anuló");
        var ajuste = await _c.E.Db.CashSessionAdjustments.SingleAsync();
        ajuste.Kind.Should().Be(SessionAdjustmentKind.ReopeningReversal);
        var hecho = Ajuste(await _c.E.Db.IntegrationMessages.SingleAsync(m => m.Type == AjusteDeSesionRegistradoV1.Type));
        hecho.Lines.Should().ContainSingle(l => l.Role == RolesDeRecaudo.GastoFaltante && l.Side == RolesDeRecaudo.Credito && l.Amount == 50_000m);
        hecho.Lines.Should().ContainSingle(l => l.Role == RolesDeRecaudo.Caja && l.Side == RolesDeRecaudo.Debito && l.Amount == 50_000m);

        // El cajero la cierra otra vez, ahora cuadrada: no nace otra diferencia.
        _c.E.Como(_c.E.Cajera);
        var esperado = await _c.Esperado().Handle(new GetSessionExpectedQuery(sesion), default);
        esperado.Value.Means.Should().Contain(m => m.Code == "EF" && m.Expected == 500_000m);
        var otra = await _c.Contar().Handle(new RegisterClosingCountCommand(sesion, [_c.EnBilletes(null, (_c.B50, 10))]), default);
        otra.IsSuccess.Should().BeTrue(otra.IsFailure ? otra.Error.Code + ": " + otra.Error.Message : string.Empty);
        otra.Value.SessionStatus.Should().Be(CashSessionState.Closed);
        (await _c.E.Db.IntegrationMessages.CountAsync(m => m.Type == DiferenciaDeArqueoDeRecaudoAprobadaV1.Type)).Should().Be(1, "sólo la del primer cierre");
    }

    [Fact]
    public async Task El_supervisor_rechaza_y_la_caja_sigue_cerrada()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCorreccionDelCuadre, ParametrosDeRecaudoYTesoreria.CorreccionReaperturaConAprobacion);
        var sesion = await CerrarAsync(10, null);
        var pedida = await Pedir().Handle(new RequestSessionReopeningCommand(sesion, "Falta un recibo"), default);
        _c.E.Como(_c.E.Supervisor);

        var r = await Decidir().Handle(new DecideReopenRequestCommand(pedida.Value.PublicId, false, "Regístrelo mañana"), default);

        r.Value.Status.Should().Be(CashSessionReopenRequestState.Rejected);
        (await _c.E.Db.ReceiptsCashSessions.SingleAsync()).Status.Should().Be(CashSessionState.Closed);
        (await _c.E.Db.CashSessionAdjustments.CountAsync()).Should().Be(0);
        (await _c.CerrarDia().Handle(new CloseCollectionPointDayCommand(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy), default)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task El_cajero_retira_su_solicitud()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCorreccionDelCuadre, ParametrosDeRecaudoYTesoreria.CorreccionReaperturaConAprobacion);
        var sesion = await CerrarAsync(10, null);
        var pedida = await Pedir().Handle(new RequestSessionReopeningCommand(sesion, "Falta un recibo"), default);

        var r = await new WithdrawReopenRequestCommandHandler(_c.E.Db, _c.E.Actor, _c.E.Reloj, _c.E.Segregacion)
            .Handle(new WithdrawReopenRequestCommand(pedida.Value.PublicId), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code + ": " + r.Error.Message : string.Empty);
        (await _c.E.Db.CashSessionReopenRequests.SingleAsync()).Status.Should().Be(CashSessionReopenRequestState.Withdrawn);
    }

    /// <summary>Abre la caja C1 de la cajera con 500.000 y la cierra contando <paramref name="billetes"/> de 50.000.</summary>
    private async Task<Guid> CerrarAsync(int billetes, string? motivo)
    {
        var sesion = await _c.AbrirAsync();
        var r = await _c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId, [_c.EnBilletes(motivo, (_c.B50, billetes))]), default);
        if (r.IsFailure) throw new InvalidOperationException(r.Error.Code + ": " + r.Error.Message);
        r.Value.SessionStatus.Should().Be(CashSessionState.Closed);
        return sesion.PublicId;
    }

    private CorrectClosingCountCommandHandler Corregir() => new(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Reloj, _c.Cerrojo, _c.Arqueos, _c.E.Alertas,
        _c.E.Parametros, _c.E.Segregacion, _c.Numerador, _c.Emision);

    private RequestSessionReopeningCommandHandler Pedir() => new(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Reloj, _c.E.Parametros, _c.E.Segregacion);

    private DecideReopenRequestCommandHandler Decidir() => new(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Reloj, _c.Cerrojo, _c.E.Alertas, _c.E.Parametros,
        _c.E.Segregacion, _permisos, _c.Numerador, _c.Emision);

    private ListReopenRequestsQueryHandler Pendientes() => new(_c.E.Db, _c.E.Alcance, _c.E.Actor, _permisos, _c.E.Segregacion);

    private ListMyClosedSessionsQueryHandler MisCajas() => new(_c.E.Db, _c.E.Actor, _c.E.Parametros, _c.E.Reloj);

    private GetCountCorrectionQueryHandler ACorregir() => new(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Parametros, _c.E.Segregacion, _c.E.Reloj);

    private static FactLineV1 Linea(string rol, string lado, decimal valor) => new() { Role = rol, Side = lado, Amount = valor };

    private static AjusteDeSesionRegistradoV1 Ajuste(IntegrationMessage m) =>
        System.Text.Json.JsonSerializer.Deserialize<AjusteDeSesionRegistradoV1>(m.PayloadJson,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
}
