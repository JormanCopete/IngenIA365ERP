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
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Treasury.Payables;

/// <summary>
/// Feature 034 (2026-12-03, pedido del dueño): «Programar pago» de varias cuentas por pagar a la vez es todo o nada y dice el problema de cada línea; el
/// recorrido de una orden cuenta sus hitos y qué sigue; y la revisión del egreso directo exige el tipo de comprobante del parámetro y los permisos de cada paso,
/// sin grabar nada. (nuevo)
/// </summary>
public class FlujoClaroDeTesoreriaTests
{
    private readonly EscenarioDeTesoreria _t = new();

    private AuditoriaDeTesoreria Auditoria => new(_t.E.Servicios, NullLogger<AuditoriaDeTesoreria>.Instance);

    private ConvertAccountingPayablesCommandHandler Programar() =>
        new(_t.E.Db, _t.Contabilidad, _t.E.Actor, _t.Cerrojo, _t.Numerador, _t.Validador, _t.Parametros, Auditoria, _t.E.Reloj);

    private void Pendientes(params (string Cruce, decimal Pendiente)[] cuentas) =>
        _t.Contabilidad.CuentasPorPagarAsync(Arg.Any<FiltroDeCuentasPorPagar>(), Arg.Any<CancellationToken>())
            .Returns(cuentas.Select(c => new CuentaPorPagarDto(Guid.NewGuid(), _t.Beneficiaria.PublicId, c.Cruce, EscenarioDeRecaudo.Hoy.AddDays(10), c.Pendiente)).ToList());

    private ConversionDeCuentaPorPagar Linea(string cruce, decimal valor, DateOnly? fecha = null, Guid? cuenta = null) =>
        new(_t.Beneficiaria.PublicId, cruce, valor, fecha, null, cuenta);

    [Fact]
    public async Task Programar_varias_crea_una_orden_por_cuenta_con_su_valor_y_su_cuenta_de_salida()
    {
        _t.E.Como(_t.E.Cajera);
        Pendientes(("CXP-1", 500_000m), ("CXP-2", 300_000m));

        var r = await Programar().Handle(new ConvertAccountingPayablesCommand(
            [Linea("CXP-1", 200_000m, EscenarioDeRecaudo.Hoy.AddDays(2), _t.Pagos.PublicId), Linea("CXP-2", 300_000m)]) { OperationKey = Guid.NewGuid() }, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        r.Value.Should().HaveCount(2);
        var ordenes = await _t.E.Db.PaymentOrders.Where(o => o.Origin == PaymentOrderOrigin.AccountingPayable).OrderBy(o => o.OriginOrderNumber).ToListAsync();
        ordenes.Select(o => (o.OriginOrderNumber, o.NetAmount)).Should().Equal(("CXP-1", 200_000m), ("CXP-2", 300_000m));
        ordenes[0].PayDate.Should().Be(EscenarioDeRecaudo.Hoy.AddDays(2));
        ordenes[0].ScheduledBankAccountId.Should().Be(_t.Pagos.Id);
        ordenes[1].PayDate.Should().Be(EscenarioDeRecaudo.Hoy);
        ordenes[1].ScheduledBankAccountId.Should().BeNull();
    }

    [Fact]
    public async Task Si_una_linea_no_cabe_no_se_programa_ninguna_y_se_dice_cual_y_por_que()
    {
        _t.E.Como(_t.E.Cajera);
        Pendientes(("CXP-1", 500_000m), ("CXP-2", 300_000m));

        var r = await Programar().Handle(new ConvertAccountingPayablesCommand(
        [
            Linea("CXP-1", 100_000m), Linea("CXP-2", 300_001m), Linea("CXP-9", 1m), Linea("CXP-1", 1m, EscenarioDeRecaudo.Hoy.AddDays(-1)),
        ]) { OperationKey = Guid.NewGuid() }, default);

        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be(ConvertAccountingPayablesCommandHandler.CodigoLineasInvalidas);
        var lineas = r.Error.Should().BeOfType<ErrorConDatos>().Which.Data.GetType().GetProperty("lines")!.GetValue(((ErrorConDatos)r.Error).Data)
            as IEnumerable<ProblemaDeConversionDto>;
        lineas!.Select(l => (l.Index, l.Code)).Should().Equal((1, "Treasury.Payable.OverPending"), (2, "Treasury.Payable.NotFound"),
            (3, "Treasury.Order.PayDateInPast"));
        (await _t.E.Db.PaymentOrders.CountAsync()).Should().Be(0, "es todo o nada");
    }

    [Fact]
    public async Task Dos_lineas_del_mismo_documento_suman_contra_lo_pendiente()
    {
        _t.E.Como(_t.E.Cajera);
        Pendientes(("CXP-1", 500_000m));

        var r = await Programar().Handle(new ConvertAccountingPayablesCommand([Linea("CXP-1", 300_000m), Linea("CXP-1", 300_000m)])
            { OperationKey = Guid.NewGuid() }, default);

        r.Error.Code.Should().Be(ConvertAccountingPayablesCommandHandler.CodigoLineasInvalidas);
        r.Error.Message.Should().Contain("línea 2");
    }

    [Fact]
    public async Task El_recorrido_de_una_orden_lista_dice_de_donde_salio_y_que_sigue()
    {
        var orden = _t.Orden(750_000m, origen: PaymentOrderOrigin.AccountingPayable, clase: CuentasPorPagarDeTesoreria.ClaseContable);
        orden.OriginOrderNumber = "CG#7";
        orden.ValidatedAt = new DateTime(2026, 12, 1, 13, 0, 0, DateTimeKind.Utc);
        await _t.E.Db.SaveChangesAsync();

        var r = await new GetPaymentOrderTraceQueryHandler(_t.E.Db).Handle(new GetPaymentOrderTraceQuery(orden.PublicId), default);

        r.IsSuccess.Should().BeTrue();
        r.Value.Stage.Should().Be(NombresDeTesoreria.Programado);
        r.Value.NextStep.Should().Contain("Pagar seleccionadas");
        r.Value.Milestones.Should().HaveCount(2);
        r.Value.Milestones[0].Title.Should().Be($"Orden {orden.Number} creada");
        r.Value.Milestones[0].Detail.Should().Contain("De la cuenta por pagar CG#7");
        r.Value.Milestones[1].Title.Should().Be("Validada: lista para pagar");
        r.Value.Milestones.Should().OnlyContain(h => !h.Problem);
    }

    [Fact]
    public async Task El_recorrido_de_una_orden_que_no_existe_se_rechaza()
    {
        var r = await new GetPaymentOrderTraceQueryHandler(_t.E.Db).Handle(new GetPaymentOrderTraceQuery(Guid.NewGuid()), default);
        r.IsFailure.Should().BeTrue();
    }

    [Theory]
    [InlineData(PaymentOrderState.Sent, "Registrar el resultado")]
    [InlineData(PaymentOrderState.Rejected, "regiro")]
    [InlineData(PaymentOrderState.Disbursed, null)]
    public void Que_sigue_segun_el_estado_de_la_orden(PaymentOrderState estado, string? contiene)
    {
        var orden = _t.Orden(estado: estado);
        var siguiente = GetPaymentOrderTraceQueryHandler.QueSigue(orden, null);
        if (contiene is null) siguiente.Should().BeNull();
        else siguiente.Should().Contain(contiene);
    }

    // ---------------------------------------------------------------- Egreso directo --

    private ReglasDelEgresoDirecto Reglas(params string[] permisos)
    {
        var mios = Substitute.For<ICurrentUserPermissions>();
        mios.ListAsync(Arg.Any<CancellationToken>()).Returns(permisos);
        return new ReglasDelEgresoDirecto(_t.E.Db, _t.Parametros, mios, _t.CuentasDePersona, _t.Alcance, Substitute.For<ISender>(), _t.E.Reloj);
    }

    private EgresoDirectoInput Egreso(string tipo = "CG", PaymentBatchForm forma = PaymentBatchForm.File, LineaDeRetencionDelEgreso[]? retenciones = null) => new(
        _t.Beneficiaria.PublicId, EscenarioDeRecaudo.Hoy, "Honorarios", _t.Pagos.PublicId, forma, tipo, "23352501",
        [new LineaDeGastoDelEgreso("51101001", null, 1_000_000m)], retenciones);

    private static readonly string[] TodosLosPermisos =
    [
        ReglasDelEgresoDirecto.PermisoCrear, ReglasDelEgresoDirecto.PermisoContabilizar, ReglasDelEgresoDirecto.PermisoPagar,
        ReglasDelEgresoDirecto.PermisoPrepararLotes,
    ];

    [Fact]
    public async Task El_egreso_solo_admite_los_tipos_de_comprobante_del_parametro()
    {
        var revision = await Reglas(TodosLosPermisos).RevisarAsync(Egreso("CE"), default);

        revision.CanRegister.Should().BeFalse();
        revision.Problems.Should().ContainSingle(p => p.Field == "voucherType").Which.Code.Should().Be("Treasury.DirectPayment.VoucherTypeNotAllowed");
        (await Reglas(TodosLosPermisos).RevisarAsync(Egreso("CG"), default)).Problems.Should().NotContain(p => p.Field == "voucherType");
    }

    [Fact]
    public async Task La_revision_dice_cada_permiso_que_falta_sin_grabar_nada()
    {
        var revision = await Reglas(ReglasDelEgresoDirecto.PermisoPagar).RevisarAsync(Egreso(), default);

        revision.Problems.Where(p => p.Field == "permissions").Select(p => p.Message).Should().HaveCount(3)
            .And.Contain(m => m.Contains(ReglasDelEgresoDirecto.PermisoContabilizar));
        (await _t.E.Db.PaymentOrders.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task La_retencion_mayor_que_su_base_y_el_portal_sin_nombres_se_ubican_en_su_campo()
    {
        var revision = await Reglas(TodosLosPermisos).RevisarAsync(
            Egreso(forma: PaymentBatchForm.BankPortal, retenciones: [new LineaDeRetencionDelEgreso("23651501", 100m, 200m)]), default);

        revision.Problems.Should().Contain(p => p.Field == "withholdings" && p.Line == 1 && p.Code == "Treasury.DirectPayment.WithholdingOverBase");
        revision.Problems.Should().Contain(p => p.Field == "portal" && p.Code == "Treasury.DirectPayment.PortalNamesRequired");
        revision.Gross.Should().Be(1_000_000m);
        revision.Net.Should().Be(999_800m);
    }

    [Fact]
    public void La_causacion_debita_los_gastos_y_acredita_las_retenciones_con_su_base_y_el_neto_a_la_cuenta_por_pagar()
    {
        var lineas = ReglasDelEgresoDirecto.Lineas(Egreso(retenciones: [new LineaDeRetencionDelEgreso("23651501", 1_000_000m, 110_000m)]));

        lineas.Should().HaveCount(3);
        lineas[0].Should().Match<IngenIA365ERP.Application.Accounting.Documents.LineaDeBorradorInput>(l => l.AccountCode == "51101001" && l.Debit == 1_000_000m && l.Credit == 0m);
        lineas[1].Should().Match<IngenIA365ERP.Application.Accounting.Documents.LineaDeBorradorInput>(l => l.AccountCode == "23651501" && l.Credit == 110_000m && l.TaxBase == 1_000_000m);
        lineas[2].Should().Match<IngenIA365ERP.Application.Accounting.Documents.LineaDeBorradorInput>(l => l.AccountCode == "23352501" && l.Credit == 890_000m);
        lineas.Should().OnlyContain(l => l.PersonPublicId == _t.Beneficiaria.PublicId);
    }
}
