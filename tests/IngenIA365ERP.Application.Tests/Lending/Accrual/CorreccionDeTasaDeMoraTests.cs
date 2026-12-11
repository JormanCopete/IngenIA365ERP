using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Contracts.Lending;
using IngenIA365ERP.Application.Lending.Accrual;
using IngenIA365ERP.Application.Lending.Configuration;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Tests.Lending.Origination;
using IngenIA365ERP.Application.Tests.Lending.Payments;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Tests.Lending.Accrual;

/// <summary>
/// 2026-12-11 (decisión del dueño): una línea quedó con la mora fija en 0 % por error y sus créditos vivos causaron días sin mora. La corrección de la tasa
/// de mora (<see cref="CorrectDefaultRateCommand"/>) sella una versión de condiciones <c>DefaultRateCorrection</c> y causa con fecha valor la mora que
/// faltó desde la fecha pedida, como la corrección por valor nacional: el ajuste de causación por día, el reparto de un pago de esos días hacia la mora, y
/// repetirla no duplica nada. El crédito de Ana (20 % EA, 3.000.000 a 24 cuotas, primera cuota el 2027-01-01) en una línea con la mora fija en 0 %.
/// </summary>
public sealed class CorreccionDeTasaDeMoraTests : IAsyncLifetime
{
    private const decimal MoraCorregida = 0.2m;
    private static readonly DateOnly Hoy = CausacionDePrueba.Hoy;
    private PagosDePrueba _p = null!;
    private CausacionDePrueba C => _p.C;

    /// <summary>La línea de consumo de siempre, con la mora fija en 0 % (el error).</summary>
    private static CreditLineVersionInput SinMora() => OriginacionDePrueba.VersionDeLinea() with
    {
        Rates = new CreditLineRatesInput
        {
            Current = new CurrentRateInput(RateKind.Fixed, 0.20m),
            Default = new DefaultRateInput(DefaultRateKind.Fixed, 0m, null),
        },
    };

    public async Task InitializeAsync()
    {
        _p = await PagosDePrueba.CrearAsync(causacion: await CausacionDePrueba.CrearAsync(version: SinMora()));
        await C.SembrarTiposDeHechoAsync();
    }

    public Task DisposeAsync()
    {
        _p.Dispose();
        return Task.CompletedTask;
    }

    private async Task<DateOnly> PrimerVencimientoAsync() =>
        (await C.Db.RepaymentInstallments.AsNoTracking().OrderBy(i => i.Id).FirstAsync()).DueDate;

    private CorrectDefaultRateCommandHandler Corregir() =>
        new(C.Db, C.D.O.Cerrojo, C.AjustePorFechaValor(), C.D.Registro(), C.Tanda, C.ActorDelProceso, C.D.G.Reloj);

    private async Task<DefaultRateCorrectionDto> CorregirAsync(DateOnly desde)
    {
        var r = await Corregir().Handle(new CorrectDefaultRateCommand([C.Credito.PublicId], null, null, MoraCorregida, desde,
            "La línea quedó con la mora en 0 % por error"), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : string.Empty);
        C.Db.ChangeTracker.Clear();
        return r.Value;
    }

    [Fact]
    public async Task Un_credito_vencido_sin_pagos_causa_la_mora_de_cada_dia_desde_la_fecha()
    {
        var vencimiento = await PrimerVencimientoAsync();
        var causado = vencimiento.AddDays(14);
        var desde = vencimiento.AddDays(5);
        await _p.CausarHastaAsync(causado);
        (await C.Db.LoanTransactions.AnyAsync(t => t.Concept == LoanConcept.DefaultInterest && t.Amount != 0m)).Should()
            .BeFalse("con la mora en 0 % no se causó mora");

        var respuesta = await CorregirAsync(desde);

        respuesta.Should().BeEquivalentTo(new { Status = nameof(LendingProcessRunStatus.Completed), TotalLoans = 1, ProcessedLoans = 1, AdjustedLoans = 1,
            NewTermsVersions = 1 });
        respuesta.Skipped.Should().BeEmpty();
        var corrida = await C.Db.LendingProcessRuns.SingleAsync(r => r.Kind == LendingProcessKind.DefaultRateCorrection);
        var ajustes = await C.Db.LoanTransactions.Where(t => t.ProcessRunId == corrida.Id).ToListAsync();
        ajustes.Should().OnlyContain(t => t.Kind == LoanTransactionKind.AccrualAdjustment && t.Concept == LoanConcept.DefaultInterest && t.Amount > 0m
            && t.InstallmentNumber == 1 && t.AccountingDate == causado);
        ajustes.Select(t => t.ValueDate).Should().BeEquivalentTo(Enumerable.Range(0, causado.DayNumber - desde.DayNumber + 1).Select(i => desde.AddDays(i)),
            "la mora de cada día desde la fecha pedida, y ninguno antes");
        respuesta.AdjustmentTotal.Should().Be(ajustes.Sum(t => t.Amount));

        var version = await C.Db.LoanTermsVersions.SingleAsync(t => t.LoanId == C.Credito.Id && t.Cause == TermsVersionCause.DefaultRateCorrection);
        (version.DefaultRateKind, version.DefaultRate, version.EffectiveValueDate).Should().Be((DefaultRateKind.Fixed, (decimal?)MoraCorregida, desde));
        version.InputsSha256.Should().NotBe((await C.Db.LoanTermsVersions.SingleAsync(t => t.LoanId == C.Credito.Id && t.VersionNumber == 1)).InputsSha256);
        (await C.Db.LoanTermsVersions.SingleAsync(t => t.LoanId == C.Credito.Id && t.VersionNumber == 1)).DefaultRate.Should()
            .Be(0m, "las condiciones pactadas no se editan (Principio XI)");

        var parte = await C.Db.AccountingFactParts.SingleAsync(p => p.SourceKind == AccountingFactPartSource.DefaultRateCorrection);
        (parte.FactType, parte.TotalAmount).Should().Be((AjusteDeCausacionPorFechaValorV1.Type, ajustes.Sum(t => t.Amount)));
        var mensaje = await C.Db.IntegrationMessages.SingleAsync(m => m.PublicId == parte.MessagePublicId);
        mensaje.OriginNumber.Should().StartWith("CTM-");
        mensaje.PayloadJson.Should().Contain("\"cause\":\"DefaultRateCorrection\"").And.Contain("\"runKind\":\"DefaultRateCorrection\"");

        await _p.ElLibroCuadraAsync();

        // El ciclo sigue con la tasa nueva: el día siguiente causa mora sin otra corrección.
        await _p.CausarHastaAsync(causado.AddDays(1));
        (await C.Db.LoanTransactions.AnyAsync(t => t.Concept == LoanConcept.DefaultInterest && t.ValueDate == causado.AddDays(1)
            && t.Kind != LoanTransactionKind.AccrualAdjustment && t.Amount > 0m)).Should().BeTrue();
        await _p.ElLibroCuadraAsync();
    }

    [Fact]
    public async Task Un_pago_en_medio_queda_redistribuido_hacia_la_mora()
    {
        var vencimiento = await PrimerVencimientoAsync();
        await _p.CausarHastaAsync(vencimiento.AddDays(9));
        C.D.G.ActuarComo(C.D.Cajera);
        await _p.AplicadoAsync(_p.Pago(ModalidadDePago.FreeAmount, 100_000m, vencimiento.AddDays(7)));
        await _p.CausarHastaAsync(vencimiento.AddDays(12));

        var respuesta = await CorregirAsync(vencimiento.AddDays(2));

        respuesta.AdjustedLoans.Should().Be(1);
        var corrida = await C.Db.LendingProcessRuns.SingleAsync(r => r.Kind == LendingProcessKind.DefaultRateCorrection);
        var reparto = await C.Db.LoanTransactions.Where(t => t.ProcessRunId == corrida.Id && t.Kind == LoanTransactionKind.PaymentReallocation).ToListAsync();
        reparto.Should().NotBeEmpty("el pago del día ahora cubre la mora que se causó antes de él");
        reparto.Should().OnlyContain(t => t.ValueDate == vencimiento.AddDays(7), "el reparto va el día valor del pago");
        reparto.Where(t => t.Concept == LoanConcept.DefaultInterest).Sum(t => t.Amount).Should()
            .BeNegative("el pago se redistribuye hacia la mora: lo que un pago cubre baja el saldo del concepto");
        reparto.Sum(t => t.Amount).Should().Be(0m, "lo recibido por el pago no cambia");
        (await C.Db.AccountingFactParts.CountAsync(p => p.SourceKind == AccountingFactPartSource.DefaultRateCorrection
            && p.FactType == PagoRedistribuidoPorValorNacionalV1.Type)).Should().Be(1);
        (await C.Db.LoanTransactions.AnyAsync(t => t.ProcessRunId == corrida.Id && t.Kind == LoanTransactionKind.AccrualAdjustment
            && t.Concept == LoanConcept.DefaultInterest && t.ValueDate > vencimiento.AddDays(7))).Should().BeTrue("la mora después del pago también se causa");

        await _p.ElLibroCuadraAsync();
    }

    [Fact]
    public async Task Repetir_la_correccion_no_duplica_nada()
    {
        var vencimiento = await PrimerVencimientoAsync();
        await _p.CausarHastaAsync(vencimiento.AddDays(10));
        var primera = await CorregirAsync(vencimiento.AddDays(3));
        var filas = await C.Db.LoanTransactions.CountAsync();

        var segunda = await CorregirAsync(vencimiento.AddDays(3));

        primera.AdjustmentRows.Should().BePositive();
        segunda.Should().BeEquivalentTo(new { ProcessedLoans = 1, AdjustedLoans = 0, NewTermsVersions = 0, AdjustmentRows = 0, AdjustmentTotal = 0m });
        (await C.Db.LoanTransactions.CountAsync()).Should().Be(filas, "el libro ya cuadra: no hay nada más que causar");
        (await C.Db.LoanTermsVersions.CountAsync(t => t.LoanId == C.Credito.Id && t.Cause == TermsVersionCause.DefaultRateCorrection)).Should().Be(1);
        await _p.ElLibroCuadraAsync();
    }

    [Fact]
    public async Task Una_fecha_futura_o_un_credito_inexistente_no_corrigen_nada()
    {
        var futura = await Corregir().Handle(new CorrectDefaultRateCommand([C.Credito.PublicId], null, null, MoraCorregida, Hoy.AddDays(1), "x"), default);
        futura.Error.Code.Should().Be(ErroresDeCorreccionDeMora.CodigoFechaFutura);

        var nadie = await Corregir().Handle(new CorrectDefaultRateCommand([Guid.NewGuid()], null, null, MoraCorregida, Hoy, "x"), default);
        nadie.Error.Code.Should().Be(ErroresDeCorreccionDeMora.CodigoSinCreditos);
        (await C.Db.LendingProcessRuns.AnyAsync(r => r.Kind == LendingProcessKind.DefaultRateCorrection)).Should().BeFalse();
    }

    [Fact]
    public void El_validador_exige_creditos_tasa_pactable_y_motivo()
    {
        var v = new CorrectDefaultRateCommandValidator();
        v.Validate(new CorrectDefaultRateCommand(null, null, null, 0.268242m, Hoy, "motivo")).IsValid.Should().BeFalse("sin créditos");
        v.Validate(new CorrectDefaultRateCommand(null, ["CR-1"], null, 0.2682421m, Hoy, "motivo")).IsValid.Should().BeFalse("siete decimales");
        v.Validate(new CorrectDefaultRateCommand(null, null, "VENTAS", 0.268242m, Hoy, " ")).IsValid.Should().BeFalse("sin motivo");
        v.Validate(new CorrectDefaultRateCommand(null, null, "VENTAS", 0.268242m, Hoy, "motivo")).IsValid.Should().BeTrue();
    }
}
