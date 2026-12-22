using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Integration;
using IngenIA365ERP.Application.Lending.Ledger;
using IngenIA365ERP.Application.Lending.Processes;
using IngenIA365ERP.Domain.Entities.Lending.Integration;
using IngenIA365ERP.Domain.Entities.Lending.Loans;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Rates;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Accrual;

/// <summary>
/// La corrección de la <b>tasa de mora fija</b> de unos créditos vivos con fecha valor (decisión del dueño del 2026-12-11): una línea quedó con la mora
/// en 0 % por error, se corrigió para los créditos nuevos, y los vivos tienen que liquidar la mora de los días que ya se causaron sin ella. Cambiar sólo la
/// tasa no basta: el ciclo diario causa cada día una sola vez (marca de agua <c>LND_LoanControls.LastAccruedDate</c>) y esos días quedarían sin causar.
/// <para>
/// Por cada crédito activo de la lista (o de la línea), bajo su cerrojo y en una transacción por tanda:
/// <list type="number">
/// <item>sella una versión de condiciones nueva, causa <see cref="TermsVersionCause.DefaultRateCorrection"/>, copia de la vigente con
/// <c>DefaultRateKind = Fixed</c>, la tasa nueva y <c>EffectiveValueDate</c> = <see cref="CorrectDefaultRateCommand.FromDate"/>, y su huella
/// recalculada. La versión 1 no se edita (Principio XI); la reconstrucción aplica la tasa nueva <b>día por día</b> desde esa fecha
/// (<see cref="Engine.CargadorDeReconstruccion.ConLasCorreccionesDeMora"/>), así que los días anteriores siguen igual y el ciclo diario sigue con
/// la tasa nueva;</item>
/// <item>registra la diferencia de los días ya causados desde esa fecha con <see cref="AjusteDeCorreccionPorFechaValor"/>, lo mismo que hace la
/// corrección por valor nacional: la mora que faltó como <c>AccrualAdjustment</c> con <c>AjusteDeCausacionPorFechaValor</c> (causa
/// <c>DefaultRateCorrection</c>), el reparto de un pago de esos días como <c>PaymentReallocation</c> con <c>PagoRedistribuidoPorValorNacional</c> (el
/// pago y su comprobante no se tocan), con la fecha contable del período abierto, y una versión nueva de la posición de cada día cambiado.</item>
/// </list>
/// Todo queda en una corrida <see cref="LendingProcessKind.DefaultRateCorrection"/> con quién la pidió y el motivo. Repetirla con la misma tasa y fecha no
/// sella otra versión ni registra nada: el libro ya cuadra. Un crédito que no está activo, o que otro proceso tiene ocupado, queda fuera y se informa.
/// </para>
/// </summary>
public sealed record CorrectDefaultRateCommand(
    IReadOnlyList<Guid>? LoanPublicIds,
    IReadOnlyList<string>? LoanNumbers,
    string? CreditLineCode,
    decimal DefaultRate,
    DateOnly FromDate,
    string Reason) : IRequest<Result<DefaultRateCorrectionDto>>;

/// <summary>Lo que responde la corrección: la corrida, cuántos créditos se recorrieron y cuáles quedaron fuera (con su motivo).</summary>
public sealed record DefaultRateCorrectionDto(
    Guid ProcessRunPublicId,
    string Status,
    int TotalLoans,
    int ProcessedLoans,
    int AdjustedLoans,
    int NewTermsVersions,
    int AdjustmentRows,
    decimal AdjustmentTotal,
    IReadOnlyList<DefaultRateCorrectionSkippedDto> Skipped);

/// <summary>
/// Un crédito que no se corrigió: su número (o el identificador pedido) y por qué (<c>NotFound</c>, <c>NotActive</c>, <c>Locked</c>). Uno que no se pudo
/// reconstruir (le falta la usura o sus condiciones) cuenta en <c>FailedLoans</c> de la corrida, que queda <c>CompletedWithErrors</c>.
/// </summary>
public sealed record DefaultRateCorrectionSkippedDto(string Loan, string Reason);

public static class ErroresDeCorreccionDeMora
{
    public const string CodigoSinCreditos = "Lending.DefaultRateCorrection.NoLoans";
    public const string CodigoFechaFutura = "Lending.DefaultRateCorrection.FutureDate";
    public const string CodigoLineaInexistente = "Lending.DefaultRateCorrection.CreditLineNotFound";

    public static Error SinCreditos() => new(CodigoSinCreditos, "No hay ningún crédito que corregir: ninguno de los pedidos existe.");

    public static Error FechaFutura(DateOnly fecha, DateOnly hoy) => new ErrorConDatos(CodigoFechaFutura,
        $"La tasa se corrige desde un día que ya pasó: el {fecha:yyyy-MM-dd} todavía no llega (hoy es {hoy:yyyy-MM-dd}).", new { fromDate = fecha, today = hoy });

    public static Error LineaInexistente(string codigo) => new ErrorConDatos(CodigoLineaInexistente, $"La línea de crédito {codigo} no existe.",
        new { creditLineCode = codigo });
}

public sealed class CorrectDefaultRateCommandValidator : AbstractValidator<CorrectDefaultRateCommand>
{
    public CorrectDefaultRateCommandValidator()
    {
        RuleFor(x => x).Must(x => (x.LoanPublicIds?.Count ?? 0) + (x.LoanNumbers?.Count ?? 0) > 0 || !string.IsNullOrWhiteSpace(x.CreditLineCode))
            .WithName("loans").WithMessage("Diga qué créditos se corrigen: loanPublicIds, loanNumbers o creditLineCode.");
        RuleFor(x => x.DefaultRate).GreaterThanOrEqualTo(0m).WithMessage("La tasa de mora es una EA como fracción (0.268242 = 26.8242 %).")
            .Must(EquivalenciaDeTasas.EsTasaPactable).WithMessage("La tasa de mora lleva a lo sumo seis decimales de fracción.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Diga por qué se corrige la tasa de mora.").MaximumLength(500);
    }
}

public sealed class CorrectDefaultRateCommandHandler(
    IApplicationDbContext db,
    ICerrojoDeCartera cerrojo,
    AjusteDeCorreccionPorFechaValor ajuste,
    RegistroDeCartera registro,
    ParametrosDeLaTandaDeCartera tanda,
    IActorActual actorActual,
    IDateTimeService reloj,
    ValidacionPreviaDeProceso? validacionDeProceso = null) : IRequestHandler<CorrectDefaultRateCommand, Result<DefaultRateCorrectionDto>>
{
    public async Task<Result<DefaultRateCorrectionDto>> Handle(CorrectDefaultRateCommand request, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        if (request.FromDate > hoy) return Result.Failure<DefaultRateCorrectionDto>(ErroresDeCorreccionDeMora.FechaFutura(request.FromDate, hoy));

        // Los créditos pedidos: por PublicId, por número o todos los de la línea.
        var fuera = new List<DefaultRateCorrectionSkippedDto>();
        var ids = new List<Guid>(request.LoanPublicIds ?? []);
        var numeros = (request.LoanNumbers ?? []).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).Distinct().ToList();
        var consulta = db.Loans.AsNoTracking().Where(l => !l.IsDeleted && (ids.Contains(l.PublicId) || numeros.Contains(l.Number)));
        if (!string.IsNullOrWhiteSpace(request.CreditLineCode))
        {
            var codigo = request.CreditLineCode.Trim();
            var linea = await db.CreditLines.AsNoTracking().Where(c => c.Code == codigo).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
            if (linea is null) return Result.Failure<DefaultRateCorrectionDto>(ErroresDeCorreccionDeMora.LineaInexistente(codigo));
            consulta = db.Loans.AsNoTracking().Where(l => !l.IsDeleted && (ids.Contains(l.PublicId) || numeros.Contains(l.Number) || l.CreditLineId == linea));
        }
        var creditos = await consulta.Select(l => new { l.Id, l.PublicId, l.Number, l.Status }).ToListAsync(ct);
        fuera.AddRange(ids.Where(i => creditos.All(c => c.PublicId != i)).Select(i => new DefaultRateCorrectionSkippedDto(i.ToString("D"), "NotFound")));
        fuera.AddRange(numeros.Where(n => creditos.All(c => c.Number != n)).Select(n => new DefaultRateCorrectionSkippedDto(n, "NotFound")));
        fuera.AddRange(creditos.Where(c => c.Status != LoanStatus.Active).Select(c => new DefaultRateCorrectionSkippedDto(c.Number, "NotActive")));
        var activos = creditos.Where(c => c.Status == LoanStatus.Active).OrderBy(c => c.Id).ToList();
        if (creditos.Count == 0) return Result.Failure<DefaultRateCorrectionDto>(ErroresDeCorreccionDeMora.SinCreditos());

        // La corrida que escribe (pedida mientras corre; el procesador no la toma).
        var actor = await actorActual.ObtenerAsync(ct);
        var ahora = reloj.UtcNow;
        var corrida = new LendingProcessRun
        {
            Kind = LendingProcessKind.DefaultRateCorrection, ProcessDate = hoy, Status = LendingProcessRunStatus.Requested,
            RequestedByKind = actor.Kind == ActorKind.Person ? ActorKind.Person : ActorKind.Process, RequestedByUserId = actor.UserId,
            RequestedByCentralUserId = actor.CentralUserId, RequestedByName = RequestLendingProcessRunCommandHandler.Recortar(actor.Clave, 150),
            RequestedByIp = RequestLendingProcessRunCommandHandler.Recortar(actor.Ip, 45),
            ExecutionOrigin = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"Soporte: tasa de mora {request.DefaultRate} EA desde {request.FromDate:yyyy-MM-dd}"),
            Reason = RequestLendingProcessRunCommandHandler.Recortar(request.Reason.Trim(), 500), InformationCutoffAt = ahora, RequestedAt = ahora,
            StartedAt = ahora, AffectedFrom = request.FromDate, AffectedTo = hoy, TotalLoans = activos.Count,
        };
        db.LendingProcessRuns.Add(corrida);
        await db.SaveChangesAsync(ct);

        var versiones = 0;
        var ajustados = 0;
        try
        {
            foreach (var trozo in activos.Select(c => c.Id).Chunk(Math.Max(1, tanda.TamanoDeTanda)))
            {
                DecisionDeValidacionPrevia? detenida = null;
                var versionesDeLaTanda = 0;
                var ajustadosDeLaTanda = 0;
                var procesados = corrida.ProcessedLoans;
                var fallidos = corrida.FailedLoans;
                var saltados = corrida.SkippedLoans;
                IReadOnlyList<int> ocupados = [];
                await TransaccionExplicita.EjecutarAsync(db, async () =>
                {
                    // Una repetición de la estrategia empieza de nuevo: los conteos vuelven a los de antes de la tanda.
                    (corrida.ProcessedLoans, corrida.FailedLoans, corrida.SkippedLoans) = (procesados, fallidos, saltados);
                    versionesDeLaTanda = ajustadosDeLaTanda = 0;
                    await cerrojo.TomarSetupAsync(exclusivo: false, ct);
                    // Espera a que el ciclo diario suelte el crédito (como poner en firme un proceso de causación): una corrección pedida a mano no deja créditos atrás.
                    var bloqueados = await cerrojo.BloquearCreditosAsync(trozo, ModoDeEspera.Esperar, ct);
                    corrida.SkippedLoans += trozo.Length - bloqueados.Count;
                    ocupados = trozo.Except(bloqueados).ToList();
                    if (bloqueados.Count == 0) return Result.Success();

                    // 1. La tasa nueva: una versión de condiciones por crédito, salvo que la última corrección ya diga lo mismo.
                    var condiciones = (await db.LoanTermsVersions.AsNoTracking().Where(t => bloqueados.Contains(t.LoanId)).ToListAsync(ct))
                        .GroupBy(t => t.LoanId).ToDictionary(g => g.Key, g => g.OrderBy(t => t.VersionNumber).ToList());
                    var sellado = reloj.UtcNow;
                    foreach (var id in bloqueados)
                    {
                        if (!condiciones.TryGetValue(id, out var suyas) || suyas.Count == 0) continue;
                        var ultima = suyas.LastOrDefault(t => t.Cause == TermsVersionCause.DefaultRateCorrection);
                        if (ultima is not null && ultima.DefaultRate == request.DefaultRate && ultima.EffectiveValueDate == request.FromDate) continue;
                        registro.RegistrarVersionDeCondiciones(ConLaMoraCorregida(suyas[^1], request.DefaultRate, request.FromDate, request.Reason.Trim(), sellado));
                        versionesDeLaTanda += 1;
                    }
                    if (versionesDeLaTanda > 0) await db.SaveChangesAsync(ct);

                    // 2. La mora de los días ya causados desde la fecha, como la corrección por valor nacional.
                    ajustadosDeLaTanda = await ajuste.RegistrarAsync(corrida, bloqueados, request.FromDate, hoy, AccountingFactPartSource.DefaultRateCorrection,
                        null, ct);
                    if (ajustadosDeLaTanda > 0 && validacionDeProceso is not null && await validacionDeProceso.BloqueoAsync(ct) is { } bloqueo)
                    {
                        detenida = bloqueo;
                        return Result.Failure(bloqueo.Bloqueo!);
                    }
                    await db.SaveChangesAsync(ct);
                    return Result.Success();
                }, ct);

                if (detenida is not null)
                {
                    db.DescartarCambiosSalvo(corrida);
                    corrida.Status = LendingProcessRunStatus.Failed;
                    corrida.FinishedAt = reloj.UtcNow;
                    await db.SaveChangesAsync(ct);
                    return Result.Failure<DefaultRateCorrectionDto>(detenida.Bloqueo!);
                }
                db.DescartarCambiosSalvo(corrida);
                fuera.AddRange(activos.Where(c => ocupados.Contains(c.Id)).Select(c => new DefaultRateCorrectionSkippedDto(c.Number, "Locked")));
                versiones += versionesDeLaTanda;
                ajustados += ajustadosDeLaTanda;
                corrida.BatchCount += 1;
                corrida.LastHeartbeatAt = reloj.UtcNow;
                await db.SaveChangesAsync(ct);
            }
        }
        catch
        {
            // Una tanda que falla deja la corrida fallida (lo de las tandas anteriores queda: repetir la corrección completa lo que falta).
            db.DescartarCambiosSalvo(corrida);
            corrida.Status = LendingProcessRunStatus.Failed;
            corrida.FinishedAt = reloj.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }

        corrida.Status = corrida.FailedLoans > 0 || corrida.SkippedLoans > 0 ? LendingProcessRunStatus.CompletedWithErrors : LendingProcessRunStatus.Completed;
        corrida.FinishedAt = reloj.UtcNow;
        await db.SaveChangesAsync(ct);

        var filas = await db.LoanTransactions.AsNoTracking().Where(t => t.ProcessRunId == corrida.Id).Select(t => new { t.Kind, t.Amount }).ToListAsync(ct);
        return Result.Success(new DefaultRateCorrectionDto(corrida.PublicId, corrida.Status.ToString(), corrida.TotalLoans, corrida.ProcessedLoans, ajustados,
            versiones, filas.Count, filas.Where(f => f.Kind == LoanTransactionKind.AccrualAdjustment).Sum(f => f.Amount), fuera));
    }

    /// <summary>
    /// La versión de condiciones con la mora corregida: copia de <paramref name="v"/> (la vigente) con la mora fija en <paramref name="tasa"/> desde
    /// <paramref name="desde"/>, cuelga de la misma operación que la vigente (no hay operación nueva: no cambia saldos por sí misma) y su huella es la de la
    /// vigente más la corrección.
    /// </summary>
    public static LoanTermsVersion ConLaMoraCorregida(LoanTermsVersion v, decimal tasa, DateOnly desde, string motivo, DateTime ahora)
    {
        ArgumentNullException.ThrowIfNull(v);
        return new LoanTermsVersion
        {
            LoanId = v.LoanId, VersionNumber = v.VersionNumber + 1, OperationId = v.OperationId, EffectiveValueDate = desde, RegisteredAt = ahora,
            Cause = TermsVersionCause.DefaultRateCorrection, NoveltyId = null, RulesVersion = v.RulesVersion, CreditLineVersionId = v.CreditLineVersionId,
            ModalityCode = v.ModalityCode, SubsegmentCode = v.SubsegmentCode, ForEmployees = v.ForEmployees, InterestTaxTreatment = v.InterestTaxTreatment,
            RateKind = v.RateKind, AnnualRate = v.AnnualRate, RateBasis = v.RateBasis, MonthlyRate = v.MonthlyRate, IndexCode = v.IndexCode,
            IndexKey = v.IndexKey, Margin = v.Margin, RateFloor = v.RateFloor, RateCeiling = v.RateCeiling, ResetPeriodicity = v.ResetPeriodicity,
            NextResetDate = v.NextResetDate, DefaultRateKind = DefaultRateKind.Fixed, DefaultRate = tasa, DefaultRateFactor = null,
            DefaultOnInterestAllowed = v.DefaultOnInterestAllowed, DayCount = v.DayCount, RateEquivalence = v.RateEquivalence,
            AmortizationSystem = v.AmortizationSystem, Periodicity = v.Periodicity, Installments = v.Installments, TermMonths = v.TermMonths,
            FirstDueDate = v.FirstDueDate, PaymentDay = v.PaymentDay, GraceKind = v.GraceKind, GraceInstallments = v.GraceInstallments,
            GraceInterestTreatment = v.GraceInterestTreatment, GraceDistributionInstallments = v.GraceDistributionInstallments,
            ExtraordinaryInstallments = v.ExtraordinaryInstallments, RoundingUnit = v.RoundingUnit, RoundingMode = v.RoundingMode,
            RoundingMoment = v.RoundingMoment, DenominationUnit = v.DenominationUnit, AllocationOrder = v.AllocationOrder, ConceptPriority = v.ConceptPriority,
            SuspenseWithItsConcept = v.SuspenseWithItsConcept, AllowsSpecificInstallmentOutOfOrder = v.AllowsSpecificInstallmentOutOfOrder,
            NoteRecalculation = v.NoteRecalculation, Insurances = v.Insurances, SubsidizedPurchase = v.SubsidizedPurchase,
            ResultingEffectiveRate = v.ResultingEffectiveRate, ChargesSpread = v.ChargesSpread, UsuryValuePublicId = v.UsuryValuePublicId,
            RestructuringCount = v.RestructuringCount, RestructuredOn = v.RestructuredOn,
            InputsSha256 = new HuellaDeCartera().Texto("base", v.InputsSha256).Texto("cause", nameof(TermsVersionCause.DefaultRateCorrection))
                .Enumeracion("defaultRateKind", (DefaultRateKind?)DefaultRateKind.Fixed).Decimal("defaultRate", tasa).Fecha("effectiveValueDate", desde)
                .Texto("reason", motivo).Calcular(),
        };
    }
}
