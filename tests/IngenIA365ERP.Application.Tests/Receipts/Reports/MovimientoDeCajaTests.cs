using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Inventory;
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

    private ReceiptsReportQueryHandler Handler(IVentasDeLaCajaUnida? punto = null) => new(_e.Db, _e.Alcance, _e.Reloj, ventasDeLaCajaUnida: punto);

    private sealed class PuntoDeVentaFalso(params PagoDeLaCajaUnidaDto[] pagos) : IVentasDeLaCajaUnida
    {
        public Task<IReadOnlyList<PagoDeLaCajaUnidaDto>> PorSesionesDeRecaudoAsync(IReadOnlyCollection<Guid> sesionesDeRecaudo, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<PagoDeLaCajaUnidaDto>>(pagos.Where(p => sesionesDeRecaudo.Contains(p.ReceiptsSessionPublicId)).ToList());
    }

    private PuntoDeVentaFalso VentasDelPunto(CashSession sesion) => new(
        new PagoDeLaCajaUnidaDto(sesion.PublicId, sesion.OpenedAt.AddMinutes(15), "FV-10", _e.PersonaCajera.Id, "EF", false, 30_000m),
        new PagoDeLaCajaUnidaDto(sesion.PublicId, sesion.OpenedAt.AddMinutes(25), "FV-11", null, "EF", false, 20_000m),
        new PagoDeLaCajaUnidaDto(sesion.PublicId, sesion.OpenedAt.AddMinutes(35), "NC-1", null, "EF", true, 5_000m));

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

    [Fact]
    public void El_detalle_del_punto_de_venta_es_un_filtro_propio_apagado_por_defecto()
    {
        VistasDeRecaudo.Buscar(VistasDeRecaudo.MovimientoDeCaja)!.OwnFilters.Should().Contain("posDetail");
        new FiltrosDeInformeDeRecaudoYTesoreria().PosDetail.Should().BeNull();
    }

    [Fact]
    public async Task Sin_pedirlo_no_abre_las_ventas_del_punto_de_venta()
    {
        var sesion = Sesion();

        var r = await Handler(VentasDelPunto(sesion)).Handle(new ReceiptsReportQuery(VistasDeRecaudo.MovimientoDeCaja, Filtros()), default);

        r.Value.Filas.Should().NotContain(f => (string?)f.Valores[2] == "FV-10");
    }

    [Fact]
    public async Task Pedido_abre_las_ventas_debajo_de_lo_recibido_del_punto_sin_mover_el_saldo_ni_los_totales()
    {
        var sesion = Sesion();
        _e.Db.CashMovements.Add(new CashMovement
        {
            Number = "MV-2", Kind = CashMovementKindR.FromPointOfSale, CashSessionId = sesion.Id, Amount = 45_000m, Reason = "Punto de venta",
            MovedAt = sesion.OpenedAt.AddMinutes(70), RegisteredByUserId = _e.Cajera.Id,
        });
        _e.Db.SaveChanges();
        var sin = await Handler().Handle(new ReceiptsReportQuery(VistasDeRecaudo.MovimientoDeCaja, Filtros()), default);
        var filtros = Filtros();
        filtros.PosDetail = true;

        var r = await Handler(VentasDelPunto(sesion)).Handle(new ReceiptsReportQuery(VistasDeRecaudo.MovimientoDeCaja, filtros), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        var numeros = r.Value.Filas.Select(f => (string?)f.Valores[2]).ToList();
        numeros.Should().ContainInOrder("MV-2", "FV-10", "FV-11", "NC-1");
        var venta = r.Value.Filas.Single(f => (string?)f.Valores[2] == "FV-10");
        venta.Valores[5].Should().Be(30_000m);
        venta.Valores[7].Should().BeNull("el detalle es informativo y no mueve el saldo");
        r.Value.Filas.Single(f => (string?)f.Valores[2] == "NC-1").Valores[6].Should().Be(5_000m);
        var total = r.Value.Filas.Single(f => (string?)f.Valores[1] == "   Total del punto de venta");
        total.Valores[5].Should().Be(50_000m);
        total.Valores[6].Should().Be(5_000m);
        r.Value.Filas[^1].Valores[7].Should().Be(sin.Value.Filas[^1].Valores[7]);
        r.Value.Totales!.Valores.Should().BeEquivalentTo(sin.Value.Totales!.Valores);
    }

    [Fact]
    public async Task Con_la_sesion_del_punto_sin_recibir_las_muestra_al_final_como_pendientes()
    {
        var sesion = Sesion();
        var filtros = Filtros();
        filtros.PosDetail = true;

        var r = await Handler(VentasDelPunto(sesion)).Handle(new ReceiptsReportQuery(VistasDeRecaudo.MovimientoDeCaja, filtros), default);

        r.Value.Filas.Should().Contain(f => ((string?)f.Valores[1] ?? "").Contains("aún no recibidas"));
        r.Value.Filas.Select(f => (string?)f.Valores[2]).Should().ContainInOrder("MV-1", "FV-10");
    }
}
