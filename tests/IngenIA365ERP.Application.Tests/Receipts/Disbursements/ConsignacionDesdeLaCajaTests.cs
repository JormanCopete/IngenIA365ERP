using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Common.Integration.Treasury;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Disbursements;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Application.Tests.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Configuration;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.Disbursements;

/// <summary>
/// 2026-12-04 (pedido del dueño; <c>Caja.ConsignacionDesdeLaCaja</c>): la caja principal consigna efectivo directo al banco desde Egresos. Sale del efectivo de la
/// sesión, deja la remesa en tránsito en Tesorería con el egreso de origen, emite <c>EfectivoEnTransito</c> ← <c>Caja</c> sin tercero y se ve en el cuadro del
/// arqueo; se anula sólo en su sesión, con la remesa todavía en tránsito. (nuevo)
/// </summary>
public sealed class ConsignacionDesdeLaCajaTests
{
    private readonly CajaDePrueba _c = new(estricto: false);
    private readonly ICuentasBancariasPropias _cuentas = Substitute.For<ICuentasBancariasPropias>();
    private readonly IRemesasDeTesoreria _remesas = Substitute.For<IRemesasDeTesoreria>();
    private readonly Guid _cuenta = Guid.NewGuid();
    private readonly Guid _remesa = Guid.NewGuid();

    public ConsignacionDesdeLaCajaTests()
    {
        _c.E.Db.ReceiptDocumentTypes.AddRange(
            new ReceiptDocumentType { Code = "EG", Name = "Egreso de caja", Kind = ReceiptDocumentKind.CashDisbursement },
            new ReceiptDocumentType { Code = "AN", Name = "Anulación", Kind = ReceiptDocumentKind.Voiding });
        _c.C2.IsMainCashBox = true;
        _c.Boveda.Mode = VaultMode.MainCashBox;
        _c.Boveda.MainCashBoxId = _c.C2.Id;
        _c.E.Db.SaveChanges();
        _cuentas.DeRecaudoAsync(_c.E.OficinaA.PublicId, Arg.Any<CancellationToken>())
            .Returns([new CuentaBancariaPropiaDto(_cuenta, "CTA-REC", "Banco", "1007", "Ahorros", "****1234", _c.E.OficinaA.PublicId, true, true)]);
        _remesas.RegistrarAsync(Arg.Any<SolicitudDeRemesa>(), Arg.Any<CancellationToken>()).Returns(new RemesaRegistradaDto(_remesa, "RM-7"));
        _remesas.AnularAsync(_remesa, Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new EstadoDeRemesaDto(_remesa, "RM-7", "Voided", null));
    }

    private AuditoriaDeRecaudo Auditoria => new(_c.E.Servicios, NullLogger<AuditoriaDeRecaudo>.Instance);

    private RegisterCashBankDepositCommandHandler Consignar() => new(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Reloj, _c.Cerrojo, _c.Numerador, _c.E.Parametros,
        _cuentas, _remesas, _c.Emision, Auditoria);

    private VoidCashDisbursementCommandHandler Anular() => new(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Reloj, _c.Cerrojo, _c.Numerador, _c.Presente,
        Substitute.For<Application.Common.Integration.Lending.IContratoDeCuentas>(), Substitute.For<Application.Common.Integration.Lending.IContratoDeObligaciones>(),
        _c.Emision, Auditoria, null, _remesas);

    private Task<Result<CashDisbursementDto>> ConsignarAsync(CashSessionDto sesion, decimal valor, Guid? cuenta = null) =>
        Consignar().Handle(new RegisterCashBankDepositCommand(sesion.PublicId, cuenta ?? _cuenta, valor, BagSeal: "B-1") { OperationKey = Guid.NewGuid() }, default);

    private async Task<CashSessionDto> PrincipalAsync()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaConsignacionDesdeLaCaja, ParametrosDeRecaudoYTesoreria.ConsignacionSoloCajaPrincipal);
        return await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);
    }

    private async Task<OpcionesDeConsignacionDto> ConsultaDeOpcionesAsync(CashSessionDto sesion) =>
        (await new GetBankDepositOptionsQueryHandler(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Reloj, _c.E.Parametros, _cuentas)
            .Handle(new GetBankDepositOptionsQuery(sesion.PublicId), default)).Value;

    private async Task<decimal> EfectivoAsync(CashSessionDto sesion) =>
        await SesionesDeCaja.EfectivoAsync(_c.E.Db, await _c.E.Db.ReceiptsCashSessions.SingleAsync(s => s.PublicId == sesion.PublicId), default);

    [Fact]
    public async Task De_fabrica_ninguna_caja_consigna()
    {
        var principal = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);
        var r = await ConsignarAsync(principal, 100_000m);
        r.Error.Code.Should().Be(ErroresDeConsignacion.CodigoNoPermitida);
        await _remesas.DidNotReceive().RegistrarAsync(Arg.Any<SolicitudDeRemesa>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Con_solo_la_caja_principal_otra_caja_no_consigna()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaConsignacionDesdeLaCaja, ParametrosDeRecaudoYTesoreria.ConsignacionSoloCajaPrincipal);
        var cajera = await _c.AbrirAsync();
        var r = await ConsignarAsync(cajera, 100_000m);
        r.Error.Code.Should().Be(ErroresDeConsignacion.CodigoNoPermitida);
    }

    [Fact]
    public async Task La_caja_principal_consigna_sale_del_efectivo_deja_la_remesa_y_el_asiento_va_al_transito()
    {
        var principal = await PrincipalAsync();

        var r = await ConsignarAsync(principal, 300_000m);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        r.Value.Kind.Should().Be(CashDisbursementKind.BankDeposit);
        r.Value.ModuleVoucherNumber.Should().Be("RM-7");
        r.Value.ProductNumber.Should().Be("CTA-REC");
        r.Value.BeneficiaryPersonPublicId.Should().Be(_c.E.PersonaOtroCajero.PublicId, "sin portador, lo lleva la persona del cajero");
        (await EfectivoAsync(principal)).Should().Be(200_000m);
        await _remesas.Received(1).RegistrarAsync(Arg.Is<SolicitudDeRemesa>(s => s.Amount == 300_000m && s.OwnBankAccountPublicId == _cuenta
            && s.SourceDocumentPublicId == r.Value.PublicId && s.VaultPublicId == _c.Boveda.PublicId && s.BagSeal == "B-1"), Arg.Any<CancellationToken>());

        var hecho = await _c.E.Db.IntegrationMessages.SingleAsync(m => m.Type == EgresoDeCajaEntregadoV1.Type);
        var contenido = JsonSerializer.Deserialize<EgresoDeCajaEntregadoV1>(hecho.PayloadJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        contenido.Lines.Should().HaveCount(2);
        contenido.Lines.Should().ContainSingle(l => l.Role == RolesDeRecaudo.EfectivoEnTransito && l.Side == RolesDeRecaudo.Debito && l.Amount == 300_000m
                                                    && l.CrossDocument == "RM-7");
        contenido.Lines.Should().ContainSingle(l => l.Role == RolesDeRecaudo.Caja && l.Side == RolesDeRecaudo.Credito && l.Amount == 300_000m);

        var movimientos = (await new ListSessionCashMovesQueryHandler(_c.E.Db, _c.E.Alcance).Handle(new ListSessionCashMovesQuery(principal.PublicId), default)).Value;
        movimientos.Should().ContainSingle(m => m.Amount == -300_000m && m.Description.StartsWith("Consignado al banco"));
    }

    [Fact]
    public async Task Confirmar_con_constancia_exige_el_parametro_y_la_constancia()
    {
        var principal = await PrincipalAsync();
        var sinParametro = await Consignar().Handle(new RegisterCashBankDepositCommand(principal.PublicId, _cuenta, 100_000m, SupportAttachmentPublicId: Guid.NewGuid(),
            ConfirmWithBankSlip: true) { OperationKey = Guid.NewGuid() }, default);
        sinParametro.Error.Code.Should().Be(ErroresDeConsignacion.CodigoConstanciaNoPermitida);

        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaConsignacionConfirmaConConstancia, "true");
        var sinConstancia = await Consignar().Handle(new RegisterCashBankDepositCommand(principal.PublicId, _cuenta, 100_000m, ConfirmWithBankSlip: true)
        {
            OperationKey = Guid.NewGuid(),
        }, default);
        sinConstancia.Error.Code.Should().Be(ErroresDeConsignacion.CodigoSinConstancia);
        await _remesas.DidNotReceive().RegistrarAsync(Arg.Any<SolicitudDeRemesa>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Con_la_constancia_la_remesa_queda_confirmada_en_la_misma_operacion()
    {
        var principal = await PrincipalAsync();
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaConsignacionConfirmaConConstancia, "true");
        var constancia = Guid.NewGuid();

        var r = await Consignar().Handle(new RegisterCashBankDepositCommand(principal.PublicId, _cuenta, 300_000m, SupportAttachmentPublicId: constancia,
            ConfirmWithBankSlip: true) { OperationKey = Guid.NewGuid() }, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        await _remesas.Received(1).ConfirmarConConstanciaAsync(_remesa, r.Value.PublicId, constancia, Arg.Any<int>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>());
        (await EfectivoAsync(principal)).Should().Be(200_000m);
        (await ConsultaDeOpcionesAsync(principal)).ConfirmWithBankSlipAllowed.Should().BeTrue();
    }

    [Fact]
    public async Task Si_Tesoreria_no_confirma_con_la_constancia_no_queda_nada()
    {
        var principal = await PrincipalAsync();
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaConsignacionConfirmaConConstancia, "true");
        _remesas.ConfirmarConConstanciaAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("Falta la regla contable."));

        var r = await Consignar().Handle(new RegisterCashBankDepositCommand(principal.PublicId, _cuenta, 100_000m, SupportAttachmentPublicId: Guid.NewGuid(),
            ConfirmWithBankSlip: true) { OperationKey = Guid.NewGuid() }, default);

        r.Error.Code.Should().Be(ErroresDeConsignacion.CodigoRemesaRechazada);
        (await _c.E.Db.CashDisbursements.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task La_consignacion_no_cuenta_para_el_tope_diario_de_egresos_de_la_caja()
    {
        var principal = await PrincipalAsync();

        var r = await ConsignarAsync(principal, 300_000m);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        (await EgresosDeCaja.EntregadoHoyAsync(_c.E.Db, _c.C2.Id, _c.E.Reloj.HoyLocal, default)).Should().Be(0m,
            "lo consignado al banco no agota el tope diario de egresos de la caja");
    }

    [Fact]
    public async Task Al_cajero_que_cuenta_a_ciegas_la_consignacion_no_le_dice_cuanto_efectivo_hay()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCierreCiego, ParametrosDeRecaudoYTesoreria.CierreCiegoSoloEfectivo);
        var principal = await PrincipalAsync();

        var opciones = await ConsultaDeOpcionesAsync(principal);
        var r = await ConsignarAsync(principal, 600_000m);

        opciones.Allowed.Should().BeTrue();
        opciones.ExpectedCash.Should().BeNull("con el cierre ciego el cajero no ve el efectivo esperado ni «Todo el efectivo»");
        r.Error.Code.Should().Be(ErroresDeEgreso.CodigoEfectivoInsuficiente);
        r.Error.Message.Should().NotContain("500").And.NotContain("600");
    }

    [Fact]
    public async Task La_comprobacion_previa_tampoco_le_dice_la_cifra_al_cajero_que_cuenta_a_ciegas()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCierreCiego, ParametrosDeRecaudoYTesoreria.CierreCiegoSoloEfectivo);
        var principal = await PrincipalAsync();
        var consignacion = new RegisterCashBankDepositCommand(principal.PublicId, _cuenta, 900_000m) { OperationKey = Guid.NewGuid() };
        var comprobar = new CheckCashBankDepositQueryHandler(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Reloj, _c.E.Parametros, _cuentas);

        var r = await comprobar.Handle(new CheckCashBankDepositQuery(consignacion, 100_000m), default);

        r.Error.Code.Should().Be(ErroresDeEgreso.CodigoEfectivoInsuficiente);
        r.Error.Message.Should().NotContain("600").And.NotContain("900", "lo que entraría del punto de venta tampoco se revela");
    }

    [Fact]
    public async Task No_consigna_mas_del_efectivo_de_la_caja()
    {
        var principal = await PrincipalAsync();
        var r = await ConsignarAsync(principal, 600_000m);
        r.Error.Code.Should().Be(ErroresDeEgreso.CodigoEfectivoInsuficiente);
    }

    [Fact]
    public async Task La_comprobacion_de_la_consignacion_cuenta_lo_que_entraria_del_punto_de_venta_y_no_escribe()
    {
        var principal = await PrincipalAsync();
        var consignacion = new RegisterCashBankDepositCommand(principal.PublicId, _cuenta, 600_000m) { OperationKey = Guid.NewGuid() };
        var comprobar = new CheckCashBankDepositQueryHandler(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Reloj, _c.E.Parametros, _cuentas);

        var sinTraspaso = await comprobar.Handle(new CheckCashBankDepositQuery(consignacion, 0m), default);
        var conTraspaso = await comprobar.Handle(new CheckCashBankDepositQuery(consignacion, 100_000m), default);
        var otraCuenta = await comprobar.Handle(new CheckCashBankDepositQuery(consignacion with { OwnBankAccountPublicId = Guid.NewGuid() }, 100_000m), default);

        sinTraspaso.Error.Code.Should().Be(ErroresDeEgreso.CodigoEfectivoInsuficiente);
        conTraspaso.IsSuccess.Should().BeTrue(conTraspaso.IsFailure ? $"{conTraspaso.Error.Code}: {conTraspaso.Error.Message}" : null);
        otraCuenta.Error.Code.Should().Be(ErroresDeConsignacion.CodigoCuentaInvalida, "las mismas reglas que la consignación");
        (await _c.E.Db.CashDisbursements.CountAsync()).Should().Be(0, "comprobar no escribe");
        await _remesas.DidNotReceive().RegistrarAsync(Arg.Any<SolicitudDeRemesa>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Con_movimiento_sin_tope_consigna_aunque_pase_del_efectivo()
    {
        var principal = await PrincipalAsync();
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaMovimientoSinTopeDeEfectivo, "true");
        (await ConsignarAsync(principal, 600_000m)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Solo_a_una_cuenta_de_recaudo_de_la_oficina()
    {
        var principal = await PrincipalAsync();
        var r = await ConsignarAsync(principal, 100_000m, Guid.NewGuid());
        r.Error.Code.Should().Be(ErroresDeConsignacion.CodigoCuentaInvalida);
    }

    [Fact]
    public async Task Si_Tesoreria_rechaza_la_remesa_no_queda_nada()
    {
        var principal = await PrincipalAsync();
        _remesas.RegistrarAsync(Arg.Any<SolicitudDeRemesa>(), Arg.Any<CancellationToken>()).Throws(new InvalidOperationException("La cuenta no está activa."));
        var r = await ConsignarAsync(principal, 100_000m);
        r.Error.Code.Should().Be(ErroresDeConsignacion.CodigoRemesaRechazada);
        (await _c.E.Db.CashDisbursements.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Anular_devuelve_el_efectivo_y_anula_la_remesa()
    {
        var principal = await PrincipalAsync();
        var consignacion = (await ConsignarAsync(principal, 300_000m)).Value;

        var r = await Anular().Handle(new VoidCashDisbursementCommand(consignacion.PublicId, principal.PublicId, "No se alcanzó a llevar")
        {
            OperationKey = Guid.NewGuid(),
        }, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        await _remesas.Received(1).AnularAsync(_remesa, consignacion.PublicId, "No se alcanzó a llevar", Arg.Any<CancellationToken>());
        (await EfectivoAsync(principal)).Should().Be(500_000m);
    }

    [Fact]
    public async Task Si_la_remesa_ya_no_esta_en_transito_no_se_anula()
    {
        var principal = await PrincipalAsync();
        var consignacion = (await ConsignarAsync(principal, 300_000m)).Value;
        _remesas.AnularAsync(_remesa, Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("La remesa ya no está en tránsito."));

        var r = await Anular().Handle(new VoidCashDisbursementCommand(consignacion.PublicId, principal.PublicId, "Tarde") { OperationKey = Guid.NewGuid() }, default);

        r.Error.Code.Should().Be(ErroresDeConsignacion.CodigoRemesaRechazada);
        (await _c.E.Db.CashDisbursements.SingleAsync()).Status.Should().Be(CashDisbursementStatus.Delivered);
    }
}
