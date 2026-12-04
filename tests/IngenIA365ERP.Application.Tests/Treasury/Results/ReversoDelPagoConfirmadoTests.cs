using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Integration.Contracts.Inventory;
using IngenIA365ERP.Application.Common.Integration.Contracts.Treasury;
using IngenIA365ERP.Application.Treasury.Accounting;
using IngenIA365ERP.Application.Treasury.Common;
using IngenIA365ERP.Application.Treasury.Orders;
using IngenIA365ERP.Application.Treasury.Results;
using IngenIA365ERP.Application.Tests.Receipts;
using IngenIA365ERP.Domain.Entities.Treasury.Payments;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Treasury;
using IngenIA365ERP.Domain.Treasury.Resultados;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Treasury.Results;

/// <summary>
/// Feature 034, D-04 (2026-12-04, pedido del dueño): el reverso controlado de un pago confirmado por error. Lo hace otra persona que la que confirmó, con motivo y una
/// fecha entre la del pago y hoy; deja un resultado «reversado» (la orden queda «Reversada»), el espejo exacto de los hechos del pago (PGR, con el lado contrario y el
/// hecho original de cada línea), el comprobante de pago anulado y el recorrido con el hito. No se reversa el pago de un origen (FR-199), ni el conciliado o confirmado
/// con el extracto, ni el que Contabilidad rechazó. (nuevo)
/// </summary>
public class ReversoDelPagoConfirmadoTests
{
    private readonly EscenarioDeResultados _r = new();

    private EscenarioDeTesoreria T => _r.T;

    private static readonly DateOnly Pagado = new(2026, 11, 28);

    private ReversePaymentCommandHandler Reversar() => new(T.E.Db, T.Alcance, T.E.Actor, T.Cerrojo, T.Segregacion, T.Resultados, T.Emision,
        new AuditoriaDeTesoreria(T.E.Servicios, NullLogger<AuditoriaDeTesoreria>.Instance), T.E.Reloj);

    private GetPaymentReversalQueryHandler Vista() => new(T.E.Db, T.Alcance, T.Emision, T.E.Reloj);

    private static ReversePaymentCommand Comando(Guid orden, DateOnly? fecha = null, string motivo = "Se confirmó la orden equivocada; el banco no debitó") =>
        new(orden, motivo, fecha) { OperationKey = Guid.NewGuid() };

    private IReadOnlyList<string> Eventos() => T.E.Auditoria.ReceivedCalls()
        .Select(c => c.GetArguments().OfType<Application.Common.Interfaces.AuditLogCommand>().FirstOrDefault()?.Action).OfType<string>().ToList();

    /// <summary>Una cuenta por pagar contable pagada por transferencia y confirmada por el supervisor.</summary>
    private async Task<PaymentOrder> PagadaAsync(PaymentOrderOrigin origen = PaymentOrderOrigin.AccountingPayable, PaymentForm forma = PaymentForm.Transfer,
        string clase = "AccountingPayable")
    {
        var orden = T.Orden(500_000m, forma: forma, origen: origen, clase: clase);
        orden.SourceDocumentPublicId = Guid.NewGuid();
        orden.OriginOrderNumber = "CXP-77";
        _r.LoteEnviado(orden);
        T.E.Como(T.E.Supervisor);
        var r = await _r.Registrar().Handle(new RegisterDisbursementResultCommand(orden.PublicId, "Disbursed", Pagado, "REF-1", null, null, _r.Soporte(orden.PublicId))
            { OperationKey = Guid.NewGuid() }, default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        T.E.Como(T.E.Cajera);
        return orden;
    }

    [Fact]
    public async Task Reversa_el_pago_con_el_espejo_exacto_de_sus_hechos()
    {
        var orden = await PagadaAsync();
        var original = await T.E.Db.IntegrationMessages.AsNoTracking().SingleAsync(m => m.Type == PagoDeCuentaPorPagarGiradoV1.Type);

        var r = await Reversar().Handle(Comando(orden.PublicId, EscenarioDeRecaudo.Hoy), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        var leida = await T.E.Db.PaymentOrders.AsNoTracking().SingleAsync(o => o.Id == orden.Id);
        leida.Status.Should().Be(PaymentOrderState.Reversed);
        var resultados = await T.E.Db.DisbursementResults.AsNoTracking().Where(x => x.PaymentOrderId == orden.Id).ToListAsync();
        resultados.Select(x => x.Outcome).Should().BeEquivalentTo([DisbursementOutcome.Disbursed, DisbursementOutcome.Reversed]);
        var reverso = resultados.Single(x => x.Outcome == DisbursementOutcome.Reversed);
        reverso.Amount.Should().Be(500_000m);
        reverso.OccurredOn.Should().Be(EscenarioDeRecaudo.Hoy);
        reverso.Reason.Should().Contain("orden equivocada");
        reverso.RecordedByUserId.Should().Be(T.E.Cajera.Id);

        var espejo = await T.E.Db.IntegrationMessages.AsNoTracking().SingleAsync(m => m.Type == PagoGiradoReversadoV1.Type);
        reverso.EmittedMessagePublicId.Should().Be(espejo.PublicId);
        espejo.OriginPublicId.Should().Be(reverso.PublicId);
        espejo.RelatedPublicId.Should().Be(orden.PublicId);
        var contenido = JsonSerializer.Deserialize<PagoGiradoReversadoV1>(espejo.PayloadJson, OpcionesDeMensajes.Opciones)!;
        contenido.ReversedMessagePublicIds.Should().Equal(original.PublicId);
        contenido.Amount.Should().Be(500_000m);
        contenido.PaidOn.Should().Be(Pagado);
        contenido.Lines.Should().HaveCount(2).And.OnlyContain(l => l.OriginalFactType == PagoDeCuentaPorPagarGiradoV1.Type);
        contenido.Lines.Single(l => l.Role == RolesDeTesoreria.Banco).Side.Should().Be("Debit");
        var cxp = contenido.Lines.Single(l => l.Role != RolesDeTesoreria.Banco);
        cxp.Side.Should().Be("Credit");
        cxp.CrossDocument.Should().Be("CXP-77");
        var entrega = await T.E.Db.IntegrationMessageDeliveries.AsNoTracking()
            .SingleAsync(d => d.MessageId == espejo.Id && d.Destination == IntegrationDestinations.Accounting);
        entrega.Mode.Should().Be(DeliveryMode.NotPosted, "el pago no pasó a Contabilidad (sin iniciar): el espejo tampoco");
        Eventos().Should().Contain(ReversePaymentCommandHandler.Evento);
    }

    [Fact]
    public async Task El_comprobante_queda_anulado_y_el_recorrido_lo_muestra()
    {
        var orden = await PagadaAsync();

        (await Reversar().Handle(Comando(orden.PublicId), default)).IsSuccess.Should().BeTrue();

        var v = await T.E.Db.PaymentVouchers.AsNoTracking().SingleAsync(x => x.PaymentOrderId == orden.Id);
        var dto = await ComprobantesDePago.DtoAsync(T.E.Db, v, default);
        dto.Voided.Should().BeTrue();
        dto.VoidReason.Should().Contain("orden equivocada");
        ComprobantesDePago.NotaDeAnulado(await ComprobantesDePago.ReversoAsync(T.E.Db, orden.Id, default)).Should().StartWith("ANULADO");

        var recorrido = await new GetPaymentOrderTraceQueryHandler(T.E.Db).Handle(new GetPaymentOrderTraceQuery(orden.PublicId), default);
        recorrido.IsSuccess.Should().BeTrue();
        recorrido.Value.Status.Should().Be("Reversada");
        recorrido.Value.Reversible.Should().BeFalse();
        recorrido.Value.NextStep.Should().Contain("Por pagar");
    }

    [Fact]
    public async Task La_vista_previa_dice_los_efectos_y_las_lineas_del_espejo()
    {
        var orden = await PagadaAsync();

        var r = await Vista().Handle(new GetPaymentReversalQuery(orden.PublicId), default);

        r.IsSuccess.Should().BeTrue();
        r.Value.CanReverse.Should().BeTrue(r.Value.Problem);
        r.Value.PaidOn.Should().Be(Pagado);
        r.Value.Effects.Should().NotBeEmpty();
        r.Value.Lines.Should().HaveCount(2);
        r.Value.PostsToAccounting.Should().BeFalse();
        r.Value.Today.Should().Be(EscenarioDeRecaudo.Hoy);
        T.E.Db.DisbursementResults.Count(x => x.Outcome == DisbursementOutcome.Reversed).Should().Be(0, "la vista previa no guarda nada");
    }

    [Fact]
    public async Task Quien_confirmo_el_pago_no_lo_reversa()
    {
        var orden = await PagadaAsync();
        T.E.Como(T.E.Supervisor);

        var r = await Reversar().Handle(Comando(orden.PublicId), default);

        r.Error.Code.Should().Be(ErroresDeTesoreria.CodigoReversoMismaPersona);
        T.E.Db.DisbursementResults.Count(x => x.Outcome == DisbursementOutcome.Reversed).Should().Be(0);
    }

    [Fact]
    public async Task El_pago_de_un_origen_sigue_FR199()
    {
        var orden = await PagadaAsync(PaymentOrderOrigin.LendingDisbursement, clase: "LoanDisbursement");

        var r = await Reversar().Handle(Comando(orden.PublicId), default);

        r.Error.Code.Should().Be(ReversoDelPago.CodigoDeUnOrigen);
        var vista = await Vista().Handle(new GetPaymentReversalQuery(orden.PublicId), default);
        vista.Value.CanReverse.Should().BeFalse();
        vista.Value.ProblemCode.Should().Be(ReversoDelPago.CodigoDeUnOrigen);
    }

    [Fact]
    public async Task La_fecha_va_entre_la_del_pago_y_hoy()
    {
        var orden = await PagadaAsync();

        (await Reversar().Handle(Comando(orden.PublicId, Pagado.AddDays(-1)), default)).Error.Code.Should().Be(ReversoDelPago.CodigoFechaAntesDelPago);
        (await Reversar().Handle(Comando(orden.PublicId, EscenarioDeRecaudo.Hoy.AddDays(1)), default)).Error.Code.Should().Be(ReversoDelPago.CodigoFechaFutura);
    }

    [Fact]
    public async Task Una_vez_reversada_no_se_reversa_otra_vez()
    {
        var orden = await PagadaAsync();
        (await Reversar().Handle(Comando(orden.PublicId), default)).IsSuccess.Should().BeTrue();

        var otra = await Reversar().Handle(Comando(orden.PublicId), default);

        otra.Error.Code.Should().Be(ErroresDeTesoreria.CodigoReversoYaReversada);
        T.E.Db.IntegrationMessages.Count(m => m.Type == PagoGiradoReversadoV1.Type).Should().Be(1);
    }

    [Fact]
    public async Task El_pago_conciliado_no_se_reversa()
    {
        var orden = await PagadaAsync();
        var girado = await T.E.Db.DisbursementResults.AsNoTracking().SingleAsync(x => x.PaymentOrderId == orden.Id);
        var conciliacion = new IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.Reconciliation
        {
            BankAccountId = T.Pagos.Id, PeriodYear = 2026, PeriodMonth = 11, Version = 1, Kind = ReconciliationKind.Complete, StatementBalance = 0m, LedgerBalance = 0m,
            Difference = 0m, ConciliatorUserId = T.E.Supervisor.Id,
        };
        T.E.Db.TreasuryReconciliations.Add(conciliacion);
        T.E.Db.SaveChanges();
        T.E.Db.TreasuryReconciliationMatches.Add(new IngenIA365ERP.Domain.Entities.Treasury.Reconciliation.ReconciliationMatch
        {
            ReconciliationId = conciliacion.Id, StatementLineId = 1, RecordKind = ReconciliationRecordKind.TreasuryPayment, RecordPublicId = girado.PublicId,
            Amount = 500_000m, Mode = ReconciliationMatchMode.Manual, Rule = "Manual", GroupKey = Guid.NewGuid(), MatchedByUserId = T.E.Supervisor.Id,
            MatchedAt = DateTime.UtcNow,
        });
        T.E.Db.SaveChanges();

        var r = await Reversar().Handle(Comando(orden.PublicId), default);

        r.Error.Code.Should().Be(ErroresDeTesoreria.CodigoReversoConciliado);
    }

    [Fact]
    public async Task El_cheque_no_se_reversa_por_aqui()
    {
        var orden = T.Orden(estado: PaymentOrderState.Disbursed, forma: PaymentForm.Check, origen: PaymentOrderOrigin.AccountingPayable, clase: "AccountingPayable");

        var vista = await Vista().Handle(new GetPaymentReversalQuery(orden.PublicId), default);

        vista.Value.CanReverse.Should().BeFalse();
        vista.Value.ProblemCode.Should().Be(ReversoDelPago.CodigoCheque);
    }

    [Fact]
    public void El_motivo_es_obligatorio_y_dice_que_paso()
    {
        var v = new ReversePaymentCommandValidator();
        v.Validate(new ReversePaymentCommand(Guid.NewGuid(), "")).IsValid.Should().BeFalse();
        v.Validate(new ReversePaymentCommand(Guid.NewGuid(), "error")).IsValid.Should().BeFalse();
        v.Validate(new ReversePaymentCommand(Guid.NewGuid(), "Se confirmó la orden equivocada")).IsValid.Should().BeTrue();
    }

    [Fact]
    public void El_espejo_cambia_el_lado_y_marca_el_hecho_original()
    {
        var payload = JsonSerializer.Serialize(new PagoDeCuentaPorPagarGiradoV1
        {
            Lines =
            [
                new TreasuryFactLineV1 { Role = "CuentaPorPagarContable", Side = "Debit", Amount = 10m, CrossDocument = "CXP-1" },
                new TreasuryFactLineV1 { Role = RolesDeTesoreria.Banco, Side = "Credit", Amount = 10m },
            ],
        }, OpcionesDeMensajes.Opciones);

        var espejo = EmisionDeTesoreria.Espejo(PagoDeCuentaPorPagarGiradoV1.Type, payload);

        espejo.Select(l => (l.Role, l.Side, l.Amount, l.OriginalFactType)).Should().Equal(
            ("CuentaPorPagarContable", "Credit", 10m, PagoDeCuentaPorPagarGiradoV1.Type),
            (RolesDeTesoreria.Banco, "Debit", 10m, PagoDeCuentaPorPagarGiradoV1.Type));
    }
}
