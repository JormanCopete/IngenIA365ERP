using FluentAssertions;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Receipts.Reports;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Receipts;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.Reports;

/// <summary>
/// 2026-12-01 (pedido del dueño): «Movimiento de caja» parte del saldo inicial (la base), lista cada comprobante con su saldo y termina en lo mismo que espera el
/// arqueo de la sesión (<see cref="SesionesDeCaja.EsperadoAsync"/>): el efectivo neto de las vueltas, el recibo anulado y su anulación, el egreso y el traslado a
/// la bóveda.
/// </summary>
public class MovimientoDeCajaTests
{
    private readonly EscenarioDeRecaudo _e = new();

    private ReceiptsReportQueryHandler Handler() => new(_e.Db, _e.Alcance, _e.Reloj);

    private static FiltrosDeInformeDeRecaudoYTesoreria Filtros() => new() { From = EscenarioDeRecaudo.Hoy, To = EscenarioDeRecaudo.Hoy };

    private CashSession Sesion()
    {
        var punto = _e.Punto("P1");
        var caja = _e.Caja(punto, "C1");
        var efectivo = _e.Medio("EF", PaymentMeansClass.Cash);
        var transferencia = _e.Medio("TR", PaymentMeansClass.Transfer);
        var sellados = new ValoresSelladosDeLaSesion(CashBoxBaseMode.DailyBase, 0m, null, null, null, false, false, false, CountTreatment.None, null, efectivo.Id,
        [
            new MedioSellado(efectivo.Id, efectivo.PublicId, "EF", "Efectivo", PaymentMeansClass.Cash, CashCountMethod.PhysicalCount, 0m),
            new MedioSellado(transferencia.Id, transferencia.PublicId, "TR", "Transferencia", PaymentMeansClass.Transfer, CashCountMethod.ByReference, 0m),
        ]);
        var dia = new CollectionPointDay { CollectionPointId = punto.Id, BusinessDate = EscenarioDeRecaudo.Hoy };
        _e.Db.CollectionPointDays.Add(dia);
        _e.Db.SaveChanges();
        var abre = new DateTime(2026, 12, 1, 13, 0, 0, DateTimeKind.Utc);
        var sesion = new CashSession
        {
            CashBoxId = caja.Id, CashierUserId = _e.Cajera.Id, CollectionPointDayId = dia.Id, OpenedAt = abre, OpeningBase = 200_000m, SealedSettingsJson = sellados.Json(),
        };
        _e.Db.ReceiptsCashSessions.Add(sesion);
        _e.Db.SaveChanges();
        Receipt Recibo(string numero, decimal aplicado, decimal vueltas, ReceiptState estado, int minuto) => new()
        {
            Number = numero, BranchId = _e.OficinaA.Id, CollectionPointId = punto.Id, CashBoxId = caja.Id, CashSessionId = sesion.Id, CashierUserId = _e.Cajera.Id,
            PayerPersonId = _e.PersonaCajera.Id, ValueDate = EscenarioDeRecaudo.Hoy, ProposedAccountingDate = EscenarioDeRecaudo.Hoy, TotalApplied = aplicado,
            TotalMeans = aplicado + vueltas, ChangeGiven = vueltas, Status = estado, OperationKey = Guid.NewGuid(), RegisteredAt = abre.AddMinutes(minuto),
        };
        var r1 = Recibo("RC-1", 100_000m, 20_000m, ReceiptState.Valid, 10);
        var r2 = Recibo("RC-2", 50_000m, 0m, ReceiptState.Valid, 20);
        var r3 = Recibo("RC-3", 70_000m, 0m, ReceiptState.Voided, 30);
        _e.Db.IssuedReceipts.AddRange(r1, r2, r3);
        _e.Db.SaveChanges();
        _e.Db.ReceiptMeans.AddRange(
            new ReceiptMeans { ReceiptId = r1.Id, Ordinal = 1, PaymentMeansId = efectivo.Id, MeansClass = PaymentMeansClass.Cash, Amount = 120_000m },
            new ReceiptMeans { ReceiptId = r2.Id, Ordinal = 1, PaymentMeansId = transferencia.Id, MeansClass = PaymentMeansClass.Transfer, Amount = 50_000m },
            new ReceiptMeans { ReceiptId = r3.Id, Ordinal = 1, PaymentMeansId = efectivo.Id, MeansClass = PaymentMeansClass.Cash, Amount = 70_000m });
        _e.Db.ReceiptVoidings.Add(new ReceiptVoiding
        {
            Number = "AN-1", ReceiptId = r3.Id, Reason = "Error", RequestedByUserId = _e.Cajera.Id, RequestedAt = abre.AddMinutes(40), DecidedAt = abre.AddMinutes(41),
            Status = ReceiptVoidingState.Applied,
        });
        _e.Db.CashDisbursements.Add(new CashDisbursement
        {
            Number = "EG-1", CashSessionId = sesion.Id, CashBoxId = caja.Id, CollectionPointId = punto.Id, BranchId = _e.OficinaA.Id, CashierUserId = _e.Cajera.Id,
            BeneficiaryPersonId = _e.PersonaCajera.Id, Amount = 30_000m, OperationDate = EscenarioDeRecaudo.Hoy, RegisteredAt = abre.AddMinutes(50), IdempotencyKey = "k",
        });
        _e.Db.CashMovements.Add(new CashMovement
        {
            Number = "MV-1", Kind = CashMovementKindR.WithdrawToVault, CashSessionId = sesion.Id, Amount = 100_000m, Reason = "Al cofre", MovedAt = abre.AddMinutes(60),
            RegisteredByUserId = _e.Cajera.Id,
        });
        _e.Db.SaveChanges();
        return sesion;
    }

    [Fact]
    public void Esta_registrada()
    {
        VistasDeRecaudo.Todas.Should().Contain(v => v.Key == "cash-box-movement" && v.FileName == "movimiento-de-caja");
    }

    [Fact]
    public async Task Parte_de_la_base_y_termina_en_lo_que_espera_el_arqueo()
    {
        var sesion = Sesion();

        var r = await Handler().Handle(new ReceiptsReportQuery(VistasDeRecaudo.MovimientoDeCaja, Filtros()), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        var filas = r.Value.Filas;
        filas[0].Valores[1].Should().Be("Saldo inicial (base de apertura)");
        filas[0].Valores[7].Should().Be(200_000m);
        filas.Select(f => (string?)f.Valores[2]).Should().ContainInOrder("RC-1", "RC-2", "RC-3", "AN-1", "EG-1", "MV-1");
        filas.Single(f => (string?)f.Valores[2] == "RC-1").Valores[5].Should().Be(100_000m, "el efectivo va neto de las vueltas");
        var esperado = (await SesionesDeCaja.EsperadoAsync(_e.Db, sesion, default)).Sum(x => x.Expected);
        esperado.Should().Be(220_000m);
        filas[^1].Valores[7].Should().Be(esperado, "el último saldo de la sesión es lo que espera el arqueo");
        r.Value.Totales!.Valores[5].Should().Be(220_000m);
        r.Value.Totales!.Valores[6].Should().Be(200_000m);
    }

    [Fact]
    public async Task Con_arqueo_de_cierre_muestra_esperado_contado_y_diferencia_por_medio()
    {
        var sesion = Sesion();
        var efectivo = _e.Db.PaymentMeans.Single(m => m.Code == "EF");
        var arqueo = new CashCount { CashSessionId = sesion.Id, Kind = CashCountKind.Closing, CountedAt = sesion.OpenedAt.AddHours(5), CountedByUserId = _e.Cajera.Id };
        _e.Db.ReceiptsCashCounts.Add(arqueo);
        _e.Db.SaveChanges();
        _e.Db.ReceiptsCashCountLines.Add(new CashCountLine
        {
            CashCountId = arqueo.Id, PaymentMeansId = efectivo.Id, Expected = 170_000m, Counted = 165_000m, Difference = -5_000m,
        });
        _e.Db.SaveChanges();

        var r = await Handler().Handle(new ReceiptsReportQuery(VistasDeRecaudo.MovimientoDeCaja, Filtros()), default);

        var linea = r.Value.Filas.Single(f => (string?)f.Valores[1] == "Arqueo de cierre");
        linea.Valores[8].Should().Be(165_000m);
        linea.Valores[9].Should().Be(-5_000m);
        linea.Resaltada.Should().BeTrue();
        r.Value.Totales!.Valores[9].Should().Be(-5_000m);
    }
}
