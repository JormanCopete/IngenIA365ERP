using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Egresos;
using IngenIA365ERP.Application.Tests.Receipts;
using IngenIA365ERP.Application.Treasury.Common;
using IngenIA365ERP.Application.Treasury.Orders;
using IngenIA365ERP.Application.Treasury.Payables;
using IngenIA365ERP.Domain.Enums.Treasury;
using IngenIA365ERP.Domain.Treasury.Lotes;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Treasury.Payables;

/// <summary>
/// Feature 034 (2026-12-04, pedido del dueño): «Pagar lo causado» en una ventana. Lo ya pagado por PSE o débito no pide la cuenta destino registrada y va en un
/// lote del portal; la revisión compara cada cuenta con lo pendiente y, por el portal sin cuenta registrada, sugiere «Ya pagado». (nuevo)
/// </summary>
public class PagoDeLoCausadoTests
{
    private readonly EscenarioDeTesoreria _t = new();
    private readonly ISender _sender = Substitute.For<ISender>();

    private AuditoriaDeTesoreria Auditoria => new(_t.E.Servicios, NullLogger<AuditoriaDeTesoreria>.Instance);

    private static readonly string[] Todos =
    [
        ReglasDelEgresoDirecto.PermisoPagar, ReglasDelEgresoDirecto.PermisoPrepararLotes, ReglasDelEgresoDirecto.PermisoAprobarLotes,
        ReglasDelEgresoDirecto.PermisoMarcarEnviado, ReglasDelPagoDeLoCausado.PermisoRegistrarResultados,
    ];

    private ReglasDelPagoDeLoCausado Reglas(params string[] permisos)
    {
        var mios = Substitute.For<ICurrentUserPermissions>();
        mios.ListAsync(Arg.Any<CancellationToken>()).Returns(permisos);
        return new ReglasDelPagoDeLoCausado(_t.E.Db, _t.Parametros, mios, _t.CuentasDePersona, _t.Alcance, _sender, _t.E.Reloj);
    }

    private void Pendientes(params (string Cruce, decimal Pendiente, decimal EnOrdenes)[] cuentas) =>
        _sender.Send(Arg.Any<ListPayablesQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<PayableDto>>(cuentas
            .Select(c => new PayableDto(CuentasPorPagarDeTesoreria.ClaseContable, null, null, Guid.NewGuid(), c.Cruce, _t.Beneficiaria.PublicId, "Berta Beneficiaria",
                EscenarioDeRecaudo.Hoy, c.Pendiente, c.EnOrdenes, null)).ToList()));

    private PagoDeLoCausadoInput Pago(PayAccruedMode modo, params (string Cruce, decimal Valor)[] lineas) => new(
        _t.Beneficiaria.PublicId, EscenarioDeRecaudo.Hoy, null, _t.Pagos.PublicId, modo,
        lineas.Select(l => new LineaDeLoCausadoInput(CuentasPorPagarDeTesoreria.ClaseContable, l.Cruce, null, l.Valor)).ToList());

    [Fact]
    public void Cada_modo_tiene_su_forma_de_orden_y_de_lote_y_lo_ya_pagado_solo_cabe_por_el_portal()
    {
        ReglasDelPagoDeLoCausado.FormaDeOrden(PayAccruedMode.AlreadyPaid).Should().Be(PaymentForm.AlreadyPaid);
        ReglasDelPagoDeLoCausado.FormaDeLote(PayAccruedMode.AlreadyPaid).Should().Be(PaymentBatchForm.BankPortal);
        ReglasDelPagoDeLoCausado.FormaDeOrden(PayAccruedMode.Check).Should().Be(PaymentForm.Check);
        ReglasDelPagoDeLoCausado.FormaDeLote(PayAccruedMode.File).Should().Be(PaymentBatchForm.File);
        ArmadoDeLote.FormaCabe(PaymentForm.AlreadyPaid, PaymentBatchForm.BankPortal).Should().BeTrue();
        ArmadoDeLote.FormaCabe(PaymentForm.AlreadyPaid, PaymentBatchForm.File).Should().BeFalse("un archivo plano necesita la cuenta destino");
        ArmadoDeLote.FormaCabe(PaymentForm.AlreadyPaid, PaymentBatchForm.Checks).Should().BeFalse();
    }

    [Fact]
    public void Una_factura_de_proveedor_sin_cuenta_cambia_de_forma_y_una_lista_no()
    {
        ReglasDelPagoDeLoCausado.HayQueCambiarLaForma(PaymentForm.Transfer, PaymentOrderState.Pending, PayAccruedMode.AlreadyPaid).Should().BeTrue();
        ReglasDelPagoDeLoCausado.HayQueCambiarLaForma(PaymentForm.Transfer, PaymentOrderState.Ready, PayAccruedMode.AlreadyPaid).Should().BeFalse();
        ReglasDelPagoDeLoCausado.HayQueCambiarLaForma(PaymentForm.Transfer, PaymentOrderState.Pending, PayAccruedMode.BankPortal).Should().BeFalse();
    }

    [Fact]
    public void Sin_concepto_se_arma_con_los_documentos()
    {
        ReglasDelPagoDeLoCausado.Concepto(Pago(PayAccruedMode.AlreadyPaid, ("CG#12", 1m), ("CG#13", 1m))).Should().Be("Pago de CG#12, CG#13");
    }

    [Fact]
    public async Task Una_orden_ya_pagada_no_lleva_cuenta_destino_y_queda_lista_aunque_el_beneficiario_no_tenga_cuenta()
    {
        _t.E.Db.PersonBankAccounts.Remove(_t.CuentaDeLaBeneficiaria);
        await _t.E.Db.SaveChangesAsync();
        _t.Contabilidad.CuentasPorPagarAsync(Arg.Any<FiltroDeCuentasPorPagar>(), Arg.Any<CancellationToken>())
            .Returns([new CuentaPorPagarDto(Guid.NewGuid(), _t.Beneficiaria.PublicId, "CXP-PSE", EscenarioDeRecaudo.Hoy, 250_000m)]);
        _t.E.Como(_t.E.Cajera);

        var r = await new ConvertAccountingPayableCommandHandler(_t.E.Db, _t.Contabilidad, _t.E.Actor, _t.Cerrojo, _t.Numerador, _t.Validador, _t.Parametros, Auditoria, _t.E.Reloj)
            .Handle(new ConvertAccountingPayableCommand(_t.Beneficiaria.PublicId, "CXP-PSE", 250_000m, Form: PaymentForm.AlreadyPaid) { OperationKey = Guid.NewGuid() }, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        var orden = await _t.E.Db.PaymentOrders.SingleAsync(o => o.OriginOrderNumber == "CXP-PSE");
        orden.Form.Should().Be(PaymentForm.AlreadyPaid);
        orden.DestinationAccountNumber.Should().BeNull();
        ValidadorDeOrdenes.Motivos(orden).Should().NotContain(m => m == ErroresDeTesoreria.CodigoSinCuentaDestino || m == ErroresDeTesoreria.CodigoDestinoNoRegistrado);
    }

    [Fact]
    public async Task Ya_pagado_no_pide_la_cuenta_del_beneficiario_y_el_portal_si_y_sugiere_ya_pagado()
    {
        _t.E.Db.PersonBankAccounts.Remove(_t.CuentaDeLaBeneficiaria);
        await _t.E.Db.SaveChangesAsync();
        Pendientes(("CXP-1", 400_000m, 0m));

        var yaPagado = await Reglas(Todos).RevisarAsync(Pago(PayAccruedMode.AlreadyPaid, ("CXP-1", 400_000m)), default);
        yaPagado.Problems.Should().NotContain(p => p.Field == "beneficiary");
        yaPagado.Problems.Where(p => p.Field == "items").Should().BeEmpty();
        yaPagado.Total.Should().Be(400_000m);

        var portal = await Reglas(Todos).RevisarAsync(Pago(PayAccruedMode.BankPortal, ("CXP-1", 400_000m)) with { UploadedAtBankBy = "A", AuthorizedAtBankBy = "B" }, default);
        portal.CanRegister.Should().BeFalse();
        portal.Problems.Should().Contain(p => p.Field == "beneficiary" && p.Message.Contains("Ya pagado"));
    }

    [Fact]
    public async Task La_revision_no_deja_pagar_mas_de_lo_pendiente_ni_un_documento_que_no_esta_pendiente()
    {
        Pendientes(("CXP-1", 400_000m, 100_000m));

        var revision = await Reglas(Todos).RevisarAsync(Pago(PayAccruedMode.AlreadyPaid, ("CXP-1", 350_000m), ("CXP-9", 10m)), default);

        revision.CanRegister.Should().BeFalse();
        revision.Problems.Should().Contain(p => p.Field == "items" && p.Line == 1 && p.Code == "Treasury.Payable.OverPending");
        revision.Problems.Should().Contain(p => p.Field == "items" && p.Line == 2 && p.Code == "Treasury.Payable.NotFound");
        (await _t.E.Db.PaymentOrders.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Sin_permisos_para_terminar_se_registra_pero_avisa_que_queda_a_mitad()
    {
        Pendientes(("CXP-1", 400_000m, 0m));

        var revision = await Reglas(ReglasDelEgresoDirecto.PermisoPagar, ReglasDelEgresoDirecto.PermisoPrepararLotes)
            .RevisarAsync(Pago(PayAccruedMode.AlreadyPaid, ("CXP-1", 400_000m)), default);

        revision.WillSend.Should().BeFalse();
        revision.Problems.Should().Contain(p => p.Code == "Treasury.PayAccrued.WillNotFinish" && !p.Blocking);
        revision.Problems.Should().NotContain(p => p.Field == "permissions" && p.Blocking);
    }
}
