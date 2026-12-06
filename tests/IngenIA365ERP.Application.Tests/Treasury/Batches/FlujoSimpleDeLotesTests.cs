using FluentAssertions;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Tests.Receipts;
using IngenIA365ERP.Application.Treasury.Batches;
using IngenIA365ERP.Application.Treasury.PaymentFiles;
using IngenIA365ERP.Application.Treasury.Results;
using IngenIA365ERP.Domain.Enums.Treasury;
using MediatR;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Treasury.Batches;

/// <summary>
/// Feature 034 (flujo simple, 2026-12-05, pedido del dueño): «Pagar» arma, envía y —si la persona puede— aprueba en un paso, y «Confirmar pagado» marca enviado
/// el lote del portal y registra giradas sus órdenes con la constancia. Aquí, las reglas que no necesitan base: qué sigue, los validadores y los rechazos. (nuevo)
/// </summary>
public class FlujoSimpleDeLotesTests
{
    private readonly EscenarioDeTesoreria _t = new();
    private readonly ISender _sender = Substitute.For<ISender>();

    private static PaymentBatchDto Lote(PaymentBatchState estado, PaymentBatchForm forma) => new(
        Guid.NewGuid(), "LP000001", Guid.NewGuid(), "BANCO-1", forma, null, EscenarioDeRecaudo.Hoy, 0, 100_000m, 0m, estado, null, "Preparó", DateTime.UtcNow,
        null, null, null, null, [], [], []);

    private ConfirmBatchPaidCommandHandler Confirmar(params string[] permisos)
    {
        var mios = Substitute.For<ICurrentUserPermissions>();
        mios.ListAsync(Arg.Any<CancellationToken>()).Returns(permisos);
        return new ConfirmBatchPaidCommandHandler(_t.E.Db, _sender, _t.E.Reloj, _t.E.Actor, new PermisosDelFlujoSimple(mios, _t.Parametros), _t.Cerrojo);
    }

    private static ConfirmBatchPaidCommand Pedido(DateOnly fecha) => new(Guid.NewGuid(), fecha, "REF-1", Guid.NewGuid()) { OperationKey = Guid.NewGuid() };

    private void Devuelve(PaymentBatchDto lote) =>
        _sender.Send(Arg.Any<GetPaymentBatchQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(lote));

    [Fact]
    public void Que_sigue_lleva_al_portal_y_a_confirmar_pagado()
    {
        PermisosDelFlujoSimple.QueSigue(Lote(PaymentBatchState.Approved, PaymentBatchForm.BankPortal)).Should().Contain("Confirmar pagado");
        PermisosDelFlujoSimple.QueSigue(Lote(PaymentBatchState.Sent, PaymentBatchForm.File)).Should().Contain("Confirmar pagado");
        PermisosDelFlujoSimple.QueSigue(Lote(PaymentBatchState.Approved, PaymentBatchForm.File)).Should().Contain("archivo");
        PermisosDelFlujoSimple.QueSigue(Lote(PaymentBatchState.PendingApproval, PaymentBatchForm.BankPortal)).Should().Contain("Aprobar");
    }

    [Fact]
    public void Pagar_exige_cuenta_y_ordenes_y_confirmar_exige_la_constancia()
    {
        new PayOrdersNowCommandValidator().Validate(new PayOrdersNowCommand(Guid.Empty, PaymentBatchForm.BankPortal, EscenarioDeRecaudo.Hoy, []))
            .Errors.Select(e => e.PropertyName).Should().Contain([nameof(PayOrdersNowCommand.BankAccountPublicId), nameof(PayOrdersNowCommand.OrderPublicIds)]);
        new PayOrdersNowCommandValidator().Validate(new PayOrdersNowCommand(Guid.NewGuid(), PaymentBatchForm.BankPortal, EscenarioDeRecaudo.Hoy, [Guid.NewGuid()]))
            .IsValid.Should().BeTrue();
        new ConfirmBatchPaidCommandValidator().Validate(new ConfirmBatchPaidCommand(Guid.NewGuid(), EscenarioDeRecaudo.Hoy, null, null))
            .Errors.Should().Contain(e => e.PropertyName == nameof(ConfirmBatchPaidCommand.SupportAttachmentPublicId));
    }

    [Fact]
    public async Task Confirmar_no_admite_una_fecha_futura()
    {
        var r = await Confirmar(PermisosDelFlujoSimple.MarcarEnviado).Handle(Pedido(EscenarioDeRecaudo.Hoy.AddDays(1)), default);

        r.Error.Code.Should().Be("Treasury.ConfirmPaid.FutureDate");
        await _sender.DidNotReceiveWithAnyArgs().Send(default(GetPaymentBatchQuery)!, default);
    }

    [Theory]
    [InlineData(PaymentBatchState.Approved, PaymentBatchForm.File)]
    [InlineData(PaymentBatchState.Draft, PaymentBatchForm.BankPortal)]
    [InlineData(PaymentBatchState.PendingApproval, PaymentBatchForm.BankPortal)]
    public async Task Un_lote_sin_enviar_que_no_es_del_portal_aprobado_no_se_confirma(PaymentBatchState estado, PaymentBatchForm forma)
    {
        Devuelve(Lote(estado, forma));

        var r = await Confirmar(PermisosDelFlujoSimple.MarcarEnviado).Handle(Pedido(EscenarioDeRecaudo.Hoy), default);

        r.Error.Code.Should().Be("Treasury.ConfirmPaid.NotSent");
    }

    [Theory]
    [InlineData(PaymentBatchState.Approved)]
    [InlineData(PaymentBatchState.Sent)]
    [InlineData(PaymentBatchState.PartiallyConfirmed)]
    public async Task Un_lote_de_cheques_no_se_confirma_en_ningun_estado(PaymentBatchState estado)
    {
        Devuelve(Lote(estado, PaymentBatchForm.Checks));

        var r = await Confirmar(PermisosDelFlujoSimple.MarcarEnviado, PermisosDelFlujoSimple.RegistrarResultados).Handle(Pedido(EscenarioDeRecaudo.Hoy), default);

        r.Error.Code.Should().Be("Treasury.ConfirmPaid.Checks", "cada cheque se confirma al entregarlo, con su constancia de entrega");
        await _sender.DidNotReceive().Send(Arg.Any<RegisterDisbursementResultsBulkCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Un_lote_confirmado_en_parte_se_puede_confirmar()
    {
        Devuelve(Lote(PaymentBatchState.PartiallyConfirmed, PaymentBatchForm.File));

        var r = await Confirmar(PermisosDelFlujoSimple.RegistrarResultados).Handle(Pedido(EscenarioDeRecaudo.Hoy), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        r.Value.Pending.Should().Contain("Ninguna orden", "sin órdenes enviadas no hay nada que registrar");
    }

    [Fact]
    public void Que_sigue_con_cheques_enviados_lleva_a_entregarlos()
    {
        PermisosDelFlujoSimple.QueSigue(Lote(PaymentBatchState.Sent, PaymentBatchForm.Checks)).Should().Contain("Cheques girados").And.NotContain("Confirmar pagado");
    }

    [Fact]
    public async Task Sin_permiso_de_marcar_enviado_el_lote_del_portal_aprobado_no_se_confirma()
    {
        Devuelve(Lote(PaymentBatchState.Approved, PaymentBatchForm.BankPortal));

        var r = await Confirmar(PermisosDelFlujoSimple.RegistrarResultados).Handle(Pedido(EscenarioDeRecaudo.Hoy), default);

        r.Error.Code.Should().Be("Treasury.ConfirmPaid.PermissionMissing");
        await _sender.DidNotReceive().Send(Arg.Any<MarkPaymentBatchSentByPortalCommand>(), Arg.Any<CancellationToken>());
    }
}
