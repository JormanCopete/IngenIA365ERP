using FluentValidation;
using IngenIA365ERP.Application.Common.Integration.Contracts.Lending;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Engine;
using IngenIA365ERP.Application.Lending.Integration;
using IngenIA365ERP.Application.Lending.Ledger;
using IngenIA365ERP.Application.Lending.Processes;
using IngenIA365ERP.Domain.Entities.Lending.Integration;
using IngenIA365ERP.Domain.Entities.Lending.Transactions;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Replay;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Accrual;

/// <summary>
/// Una tanda de la corrida <c>NationalValueCorrection</c> (feature 013, US4, T0500; T28, C02, C03, C05; mensajes.md §10.5, §10.12): para cada
/// crédito con días causados en <c>AffectedFrom..AffectedTo</c>, verifica el libro contra la reconstrucción con la información de ahora (que ya ve la
/// usura corregida) y registra cada diferencia por (día valor, concepto, cuota) como <c>AccrualAdjustment</c> de la corrida (<c>ProcessRunId</c>),
/// con fecha contable del período abierto; sus partes <c>NationalValueCorrectionBatch</c> emiten <c>AjusteDeCausacionPorFechaValor</c> (por lotes,
/// <c>Confirmation:{parte:N}</c>, <c>cause = NationalValueCorrection</c>, <c>correctedNationalValue</c>). Si la reconstrucción deja un saldo a favor
/// (desde US5, un interés ya pagado que la corrección baja), lo reconoce como <c>CreditBalanceRecognized</c> con <c>SaldoAFavorReconocido</c> por
/// crédito. Una liquidación con R anterior a la corrección no cambia (la reconstrucción es bitemporal). Cada día cambiado deja una versión nueva de
/// su posición. (nuevo)
/// <para>K6b (fase 24): la corrección de una <c>UVR</c> recorre sólo los créditos en UVR
/// (<see cref="EfectoDeReplicacionCorreccionDeValorNacional.CreditosAfectados"/>), y la diferencia de su corrección monetaria se registra como
/// <c>MonetaryCorrection</c> con el hecho <c>CorreccionMonetariaUvrCausada</c> (la corrida en <c>runKind</c>), no como ajuste de causación: el
/// ajuste de causación no tiene rol para el capital y la corrección monetaria sí.</para>
/// <para>K6b (decisión del dueño del 2026-10-17): en la corrección de una <c>UVR</c>, el <b>reparto de los pagos</b> se compara aparte
/// (<see cref="DiferenciaDeLibro.DePago"/>): un pago aplicado en el día corregido es el mismo en pesos pero cubre otra mezcla de conceptos. Su
/// diferencia se registra como <c>PaymentReallocation</c> de la corrida con el hecho <c>PagoRedistribuidoPorValorNacional</c> (una parte por
/// sucursal, una línea por crédito y día valor del pago), con la fecha contable del período abierto: el pago y su comprobante no se tocan.</para>
/// <para>Decisión del dueño del 2026-10-18: la corrección de una <c>USURA</c> separa el reparto igual. Antes, el capital que un pago cubre de más
/// o de menos quedaba en el ajuste de causación, que no tiene rol para él. Efecto sobre el saldo a favor de C93: el que deja un pago (filas
/// <c>CreditBalanceRecognized</c> de la operación) es parte de su reparto y viaja en <c>PagoRedistribuidoPorValorNacional</c> —<c>SaldoAFavor</c>
/// al crédito, el interés que el pago deja de cubrir al débito de <c>InteresPorCobrar</c>, que el ajuste baja contra el <c>Ingreso</c>: el mismo
/// asiento neto que hacía <c>SaldoAFavorReconocido</c> con causa <c>NationalValueCorrection</c>—. Ese hecho por crédito queda sólo para un saldo
/// a favor que no nazca de un reparto.</para>
/// </summary>
public sealed class CorreccionDeValorNacional(
    IApplicationDbContext db,
    ICerrojoDeCartera cerrojo,
    AjusteDeCorreccionPorFechaValor ajuste,
    ParametrosDeLaTandaDeCartera tanda,
    IngenIA365ERP.Application.Common.NationalValues.IValoresNacionales valores,
    IDateTimeService reloj,
    ValidacionPreviaDeProceso? validacionDeProceso = null)
{
    public async Task<AvanceDeCorrida> TandaAsync(LendingProcessRun corrida, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(corrida);
        if (corrida.Kind != LendingProcessKind.NationalValueCorrection || corrida.AffectedFrom is not { } desde || corrida.AffectedTo is not { } hasta)
            throw new InvalidOperationException("La tanda de la corrección es de una corrida NationalValueCorrection con los días que toca.");

        var valor = await ValorCorregidoAsync(corrida, ct);
        if (corrida.InformationCutoffAt is null)
        {
            corrida.InformationCutoffAt = reloj.UtcNow;
            corrida.NationalValueReplicationId ??= valor.ReplicationId;
            corrida.TotalLoans = await EfectoDeReplicacionCorreccionDeValorNacional.CreditosAfectados(db, valor.Code).CountAsync(c => c.LastAccruedDate >= desde, ct);
        }
        var ids = await EfectoDeReplicacionCorreccionDeValorNacional.CreditosAfectados(db, valor.Code)
            .Where(c => c.LastAccruedDate >= desde && (corrida.CursorLoanId == null || c.LoanId > corrida.CursorLoanId))
            .OrderBy(c => c.LoanId).Select(c => c.LoanId).Take(Math.Max(1, tanda.TamanoDeTanda)).ToListAsync(ct);
        if (ids.Count == 0) return AvanceDeCorrida.Terminada;

        DecisionDeValidacionPrevia? detenida = null;
        await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            await cerrojo.TomarSetupAsync(exclusivo: false, ct);
            var bloqueados = await cerrojo.BloquearCreditosAsync(ids, ModoDeEspera.Saltar, ct);
            corrida.SkippedLoans += ids.Count - bloqueados.Count;
            if (bloqueados.Count == 0) return Result.Success();

            var corregido = new CorrectedNationalValueV1
            {
                Code = valor.Code, Key = valor.Key, ValidFrom = valor.ValidFrom, SourcePublicId = valor.SourcePublicId, SourceSequence = valor.SourceSequence,
            };
            // K6b (decisión del dueño del 2026-10-17): en la corrección de una UVR el reparto de los pagos va en su propio hecho; desde la del
            // 2026-10-18, también en la de una usura (un pago en un día con la usura corregida cubre menos interés y más capital).
            var conAjuste = await ajuste.RegistrarAsync(corrida, bloqueados, desde, hasta, AccountingFactPartSource.NationalValueCorrectionBatch, corregido, ct);
            if (conAjuste == 0) return Result.Success();

            // A8 = «Bloquear todo» (2026-10-14): con la política en Bloquear, una tanda con ajustes que Contabilidad no puede registrar no se guarda.
            if (validacionDeProceso is not null && await validacionDeProceso.BloqueoAsync(ct) is { } bloqueo)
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
            throw await validacionDeProceso!.DetenerAsync(detenida, $"la corrección por {valor.Code}", ct);
        }

        db.DescartarCambiosSalvo(corrida);
        corrida.CursorLoanId = ids.Max();
        return AvanceDeCorrida.Pendiente;
    }

    private sealed record ValorLeido(string Code, string Key, DateOnly ValidFrom, Guid SourcePublicId, long SourceSequence, int? ReplicationId);

    private async Task<ValorLeido> ValorCorregidoAsync(LendingProcessRun corrida, CancellationToken ct)
    {
        var texto = corrida.ExecutionOrigin.StartsWith(EfectoDeReplicacionCorreccionDeValorNacional.PrefijoDeOrigen, StringComparison.Ordinal)
            ? corrida.ExecutionOrigin[EfectoDeReplicacionCorreccionDeValorNacional.PrefijoDeOrigen.Length..]
            : string.Empty;
        if (!Guid.TryParse(texto, out var fuente))
            throw new InvalidOperationException($"La corrida {corrida.PublicId} no dice qué valor nacional la provocó (ExecutionOrigin «{corrida.ExecutionOrigin}»).");
        var copia = await valores.LeerCopiaAsync(fuente, ct)
                    ?? throw new InvalidOperationException($"El valor nacional {fuente} de la corrida {corrida.PublicId} no está replicado.");
        return new ValorLeido(copia.Codigo, copia.Clave, copia.ValidFrom, copia.SourcePublicId, copia.Sequence, copia.ReplicationId);
    }
}

/// <summary>Una tanda de la corrida <c>NationalValueCorrection</c> (sin ruta; la corre el procesador). (nuevo)</summary>
public sealed record RunNationalValueCorrectionCommand(Guid ProcessRunPublicId) : IRequest<Result<AvanceDeCorrida>>;

public sealed class RunNationalValueCorrectionCommandValidator : AbstractValidator<RunNationalValueCorrectionCommand>
{
    public RunNationalValueCorrectionCommandValidator() => RuleFor(x => x.ProcessRunPublicId).NotEmpty();
}

public sealed class RunNationalValueCorrectionCommandHandler(IApplicationDbContext db, CorreccionDeValorNacional correccion, IDateTimeService reloj)
    : IRequestHandler<RunNationalValueCorrectionCommand, Result<AvanceDeCorrida>>
{
    public async Task<Result<AvanceDeCorrida>> Handle(RunNationalValueCorrectionCommand request, CancellationToken ct)
    {
        var corrida = db.LendingProcessRuns.Local.FirstOrDefault(r => r.PublicId == request.ProcessRunPublicId)
                      ?? await db.LendingProcessRuns.FirstOrDefaultAsync(r => r.PublicId == request.ProcessRunPublicId && !r.IsDeleted, ct);
        if (corrida is null || corrida.Kind != LendingProcessKind.NationalValueCorrection) return Result.Failure<AvanceDeCorrida>(ErroresDeCorridas.Inexistente());
        if (corrida.Status == LendingProcessRunStatus.Requested)
        {
            corrida.Status = LendingProcessRunStatus.Running;
            corrida.StartedAt ??= reloj.UtcNow;
        }
        var avance = await correccion.TandaAsync(corrida, ct);
        corrida.BatchCount += 1;
        corrida.LastHeartbeatAt = reloj.UtcNow;
        if (avance == AvanceDeCorrida.Terminada)
        {
            corrida.Status = corrida.FailedLoans > 0 ? LendingProcessRunStatus.CompletedWithErrors : LendingProcessRunStatus.Completed;
            corrida.FinishedAt = reloj.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        return Result.Success(avance);
    }
}

/// <summary>El ejecutor de las corridas <c>NationalValueCorrection</c> que conduce <see cref="ConductorDeCorridasDeCartera"/>. (nuevo)</summary>
public sealed class EjecutorDeLaCorreccionDeValorNacional(CorreccionDeValorNacional correccion) : IEjecutorDeCorridaDeCartera
{
    public LendingProcessKind Clase => LendingProcessKind.NationalValueCorrection;

    public Task<AvanceDeCorrida> EjecutarTandaAsync(LendingProcessRun corrida, TimeSpan presupuesto, CancellationToken ct) => correccion.TandaAsync(corrida, ct);
}
