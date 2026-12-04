using FluentAssertions;
using IngenIA365ERP.Application.Accounting.RecaudoYTesoreria;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.Sessions;

/// <summary>
/// 2026-12-04 (pedido del dueño): la diferencia de arqueo de un medio bancario salía sin cuenta bancaria propia en su línea <c>BancoRecaudo</c> y Contabilidad la
/// rechazaba (<c>Accounting.OwnBankAccount.NotLinked</c>). Ahora lleva la cuenta de los recibos de la sesión con ese medio (o la única habilitada en la caja), y
/// sin ninguna aprobarla se rechaza antes de emitir.
/// </summary>
public class DiferenciaDeMedioBancarioTests
{
    private async Task<CashCountDto> ContarAsync(CajaDePrueba c, CashSessionDto sesion, params ConteoDeMedioDto[] conteos)
    {
        c.E.Como(c.E.Cajera);
        var r = await c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId, conteos), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code + ": " + r.Error.Message : string.Empty);
        return r.Value;
    }

    /// <summary>Un recibo de la sesión pagado por transferencia a <paramref name="cuenta"/>.</summary>
    private static async Task ReciboPorTransferenciaAsync(CajaDePrueba c, CashSessionDto sesion, decimal valor, Guid cuenta)
    {
        var s = await c.E.Db.ReceiptsCashSessions.SingleAsync(x => x.PublicId == sesion.PublicId);
        var recibo = new Receipt
        {
            Number = "RC-1", BranchId = c.E.OficinaA.Id, CashBoxId = c.C1.Id, CashSessionId = s.Id, PayerPersonId = 1, ValueDate = EscenarioDeRecaudo.Hoy,
            ProposedAccountingDate = EscenarioDeRecaudo.Hoy, TotalApplied = valor, TotalMeans = valor, OwnBankAccountPublicId = cuenta,
        };
        c.E.Db.IssuedReceipts.Add(recibo);
        await c.E.Db.SaveChangesAsync();
        c.E.Db.ReceiptMeans.Add(new ReceiptMeans
        {
            ReceiptId = recibo.Id, Ordinal = 1, PaymentMeansId = c.Transferencia.Id, MeansClass = PaymentMeansClass.Transfer, Amount = valor, Reference = "T-1",
            OwnBankAccountPublicId = cuenta,
        });
        await c.E.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task El_faltante_de_una_transferencia_lleva_la_cuenta_propia_de_sus_recibos()
    {
        var c = new CajaDePrueba();
        var sesion = await c.AbrirAsync();
        var cuentaDelRecibo = Guid.NewGuid();
        await ReciboPorTransferenciaAsync(c, sesion, 98_000, cuentaDelRecibo);
        var linea = (await ContarAsync(c, sesion, c.EnBilletes(null, (c.B50, 10)), c.Total(c.Transferencia, 0m, "No llegó la transferencia")))
            .Lines.Single(l => l.PendingApproval);
        linea.Difference.Should().Be(-98_000);

        c.E.Como(c.E.Supervisor);
        var r = await c.Aprobar().Handle(new ApproveCountDifferenceCommand(sesion.PublicId, linea.PublicId, "Revisado", CountTreatment.CashierReceivable), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code + ": " + r.Error.Message : string.Empty);
        var hecho = await c.E.Db.IntegrationMessages.SingleAsync(m => m.Type == DiferenciaDeArqueoDeRecaudoAprobadaV1.Type);
        hecho.PayloadJson.Should().Contain(RolesDeRecaudo.BancoRecaudo);
        hecho.PayloadJson.Should().Contain(cuentaDelRecibo.ToString(), "la cuenta es la del recibo, no la habilitada en el punto");
    }

    [Fact]
    public async Task Sin_recibos_usa_la_unica_cuenta_habilitada_para_el_medio()
    {
        var c = new CajaDePrueba();
        var sesion = await c.AbrirAsync();
        var linea = (await ContarAsync(c, sesion, c.EnBilletes(null, (c.B50, 10)), c.Total(c.Transferencia, 98_000m, "Sobró una transferencia")))
            .Lines.Single(l => l.PendingApproval);

        c.E.Como(c.E.Supervisor);
        var r = await c.Aprobar().Handle(new ApproveCountDifferenceCommand(sesion.PublicId, linea.PublicId, "Revisado"), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code + ": " + r.Error.Message : string.Empty);
        (await c.E.Db.IntegrationMessages.SingleAsync()).PayloadJson.Should().Contain(c.CuentaDeTransferencia.ToString());
    }

    [Fact]
    public async Task Sin_cuenta_propia_aprobar_se_rechaza_antes_de_emitir()
    {
        var c = new CajaDePrueba();
        c.E.Db.TransferAccounts.RemoveRange(c.E.Db.TransferAccounts);
        await c.E.Db.SaveChangesAsync();
        var sesion = await c.AbrirAsync();
        var linea = (await ContarAsync(c, sesion, c.EnBilletes(null, (c.B50, 10)), c.Total(c.Transferencia, 98_000m, "Sobró una transferencia")))
            .Lines.Single(l => l.PendingApproval);

        c.E.Como(c.E.Supervisor);
        var r = await c.Aprobar().Handle(new ApproveCountDifferenceCommand(sesion.PublicId, linea.PublicId, "Revisado"), default);

        r.Error.Code.Should().Be(EmisionDeRecaudo.CodigoDiferenciaSinCuentaPropia);
        r.Error.Message.Should().Contain("TR");
        (await c.E.Db.IntegrationMessages.CountAsync()).Should().Be(0);
        (await c.E.Db.ReceiptsCashCountLines.SingleAsync(l => l.PublicId == linea.PublicId)).ApprovedAt.Should().BeNull();
    }

    [Fact]
    public async Task La_bandeja_de_Recaudo_lista_los_hechos_rechazados_y_los_de_validacion_fallida()
    {
        // 2026-12-04: «Lotes de Recaudo» abre la bandeja de Recaudo (VistaDeBandejaDeRecaudo) en los que fallaron, con su error, para reprocesarlos.
        var c = new CajaDePrueba();
        var sesion = await c.AbrirAsync();
        await ContarAsync(c, sesion, c.EnBilletes("Faltó una moneda", (c.B50, 9), (c.B20, 2), (c.B1, 9)));
        await ContarAsync(c, await c.AbrirAsync(c.C2, c.E.OtroCajero), c.EnBilletes("Faltó otra", (c.B50, 9), (c.B20, 2), (c.B1, 9)));
        var entregas = await c.E.Db.IntegrationMessageDeliveries.OrderBy(d => d.Id).ToListAsync();
        entregas.Should().HaveCount(2);
        entregas[0].Status = DeliveryStatus.Rejected;
        entregas[1].Status = DeliveryStatus.ValidationFailed;
        await c.E.Db.SaveChangesAsync();
        var bandeja = new ListIntegrationMessagesQueryHandler(c.E.Db, [new VistaDeBandejaDeRecaudo(c.E.Db)], []);

        var conFalla = await bandeja.Handle(new ListIntegrationMessagesQuery(Destination: IntegrationDestinations.Accounting, Modulo: ModulosDeOrigen.Recaudo,
            OnlyFailed: true), default);
        var procesados = await bandeja.Handle(new ListIntegrationMessagesQuery(Modulo: ModulosDeOrigen.Recaudo, Status: DeliveryStatus.Processed), default);

        conFalla.IsSuccess.Should().BeTrue();
        conFalla.Value.Messages.TotalCount.Should().Be(2);
        conFalla.Value.CountsByStatus.Rejected.Should().Be(1);
        conFalla.Value.CountsByStatus.ValidationFailed.Should().Be(1);
        procesados.Value.Messages.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task Con_el_arqueo_sencillo_el_cierre_se_rechaza_sin_escribir()
    {
        var c = new CajaDePrueba(estricto: false);
        c.E.Db.TransferAccounts.RemoveRange(c.E.Db.TransferAccounts);
        await c.E.Db.SaveChangesAsync();
        var sesion = await c.AbrirAsync();

        var r = await c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId,
            [c.EnBilletes(null, (c.B50, 10)), c.Total(c.Transferencia, 98_000m, "Sobró una transferencia")]), default);

        r.Error.Code.Should().Be(EmisionDeRecaudo.CodigoDiferenciaSinCuentaPropia);
        (await c.E.Db.ReceiptsCashCounts.CountAsync()).Should().Be(0);
        (await c.E.Db.IntegrationMessages.CountAsync()).Should().Be(0);
    }
}
