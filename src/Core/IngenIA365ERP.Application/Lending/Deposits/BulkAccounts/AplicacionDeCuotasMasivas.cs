using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Deposits.Accrual;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Entities.Lending.Integration;
using IngenIA365ERP.Domain.Enums.Lending;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using M = IngenIA365ERP.Domain.Lending.Deposits.ReglasDeCorridasDeAportes.Motivos;

namespace IngenIA365ERP.Application.Lending.Deposits.BulkAccounts;

/// <summary>
/// La aplicación de una actualización masiva de la cuota de aportes (2026-12-01, pedido del dueño): al confirmarla, si rige desde el mes en curso, o el
/// primer día de su mes, si quedó programada (<see cref="CuotasMasivasProgramadas"/>). Cuenta por cuenta, en la transacción de quien llama: si la cuenta se
/// cerró o su cuota o su canal cambiaron desde la vista previa, queda fuera con su motivo; si no, toma la cuota y el canal nuevos y la línea guarda el
/// último período con cuota generada, que es lo que decide si se puede deshacer. Rige para las cuotas que todavía no se generaron: la ya generada del mes
/// en curso no cambia. (nuevo)
/// </summary>
public sealed class AplicacionDeCuotasMasivas(IApplicationDbContext db, CorridasMasivasDeAportes corridas)
{
    /// <summary>Aplica las líneas incluidas y cierra la corrida; devuelve cuántas cuentas cambiaron.</summary>
    public async Task<int> AplicarAsync(ContributionBulkRun run, DateTime ahora, CancellationToken ct)
    {
        var lineas = await db.ContributionBulkRunLines.Where(l => l.RunId == run.Id && !l.IsDeleted && l.Status == ContributionBulkLineStatus.Included)
            .OrderBy(l => l.Id).ToListAsync(ct);
        var ids = lineas.Select(l => l.MemberAccountId).OfType<int>().Distinct().ToList();
        var cuentas = new Dictionary<int, MemberAccount>();
        var periodos = new Dictionary<int, string?>();
        foreach (var trozo in ids.Chunk(1000))
        {
            foreach (var c in await db.MemberAccounts.Where(a => trozo.Contains(a.Id)).ToListAsync(ct)) cuentas[c.Id] = c;
            foreach (var p in await db.MemberAccountControls.AsNoTracking().Where(c => trozo.Contains(c.MemberAccountId))
                         .Select(c => new { c.MemberAccountId, c.LastInstallmentPeriod }).ToListAsync(ct))
                periodos[p.MemberAccountId] = p.LastInstallmentPeriod;
        }

        var aplicadas = 0;
        foreach (var l in lineas)
        {
            var cuenta = l.MemberAccountId is { } id && cuentas.TryGetValue(id, out var c) ? c : null;
            if (cuenta is null || cuenta.IsDeleted)
                l.Omitir(M.CuentaInexistente, null);
            else if (cuenta.Status is not (MemberAccountStatus.Active or MemberAccountStatus.Inactive))
                l.Omitir(M.CuentaCerrada, null);
            else if (cuenta.ContributionInstallmentAmount != l.BeforeAmount || cuenta.ContributionPaymentChannel != l.BeforeChannel)
                l.Omitir(M.Cambiada, $"En la vista previa tenía {Texto(l.BeforeAmount)}; al aplicar tenía {Texto(cuenta.ContributionInstallmentAmount)}.");
            else
            {
                cuenta.ContributionInstallmentAmount = l.AfterAmount;
                cuenta.ContributionPaymentChannel = l.AfterChannel;
                l.Aplicar(ahora, periodos.GetValueOrDefault(cuenta.Id));
                aplicadas++;
            }
        }
        await db.SaveChangesAsync(ct);
        await corridas.RecontarAsync(run, ct);
        run.Completar(ahora);
        await db.SaveChangesAsync(ct);
        return aplicadas;
    }

    /// <summary>
    /// Deshace una actualización aplicada: cada cuenta vuelve a la cuota y el canal de antes. No se deshace si alguna de sus cuentas ya generó una cuota
    /// después de aplicarla (cobró con el valor nuevo); la cuenta cuya cuota o canal cambió después por otra vía se queda como está y la línea lo dice.
    /// </summary>
    public async Task<Result<int>> DeshacerAsync(ContributionBulkRun run, int usuario, string motivo, DateTime ahora, CancellationToken ct)
    {
        var lineas = await db.ContributionBulkRunLines.Where(l => l.RunId == run.Id && !l.IsDeleted && l.Status == ContributionBulkLineStatus.Applied)
            .OrderBy(l => l.Id).ToListAsync(ct);
        var ids = lineas.Select(l => l.MemberAccountId).OfType<int>().Distinct().ToList();
        var cuentas = new Dictionary<int, MemberAccount>();
        var periodos = new Dictionary<int, string?>();
        foreach (var trozo in ids.Chunk(1000))
        {
            foreach (var c in await db.MemberAccounts.Where(a => trozo.Contains(a.Id)).ToListAsync(ct)) cuentas[c.Id] = c;
            foreach (var p in await db.MemberAccountControls.AsNoTracking().Where(c => trozo.Contains(c.MemberAccountId))
                         .Select(c => new { c.MemberAccountId, c.LastInstallmentPeriod }).ToListAsync(ct))
                periodos[p.MemberAccountId] = p.LastInstallmentPeriod;
        }
        var conCuotaNueva = lineas.Count(l => l.MemberAccountId is { } id
            && string.CompareOrdinal(periodos.GetValueOrDefault(id) ?? string.Empty, l.LastPeriodAtApply ?? string.Empty) > 0);
        if (conCuotaNueva > 0) return Result.Failure<int>(ErroresDeCorridasDeAportes.NoSeDeshace(conCuotaNueva));

        var deshechas = 0;
        foreach (var l in lineas)
        {
            var cuenta = l.MemberAccountId is { } id && cuentas.TryGetValue(id, out var c) ? c : null;
            if (cuenta is null || cuenta.IsDeleted || cuenta.Status is not (MemberAccountStatus.Active or MemberAccountStatus.Inactive))
            {
                l.NoSeDeshizo(M.CuentaCerrada, "La cuenta ya no está viva: queda como quedó.");
                continue;
            }
            if (cuenta.ContributionInstallmentAmount != l.AfterAmount || cuenta.ContributionPaymentChannel != l.AfterChannel)
            {
                l.NoSeDeshizo(M.Cambiada, $"Después de la corrida la cuenta pasó a {Texto(cuenta.ContributionInstallmentAmount)}: se deja como está.");
                continue;
            }
            cuenta.ContributionInstallmentAmount = l.BeforeAmount;
            cuenta.ContributionPaymentChannel = l.BeforeChannel;
            l.Deshacer();
            deshechas++;
        }
        await db.SaveChangesAsync(ct);
        await corridas.RecontarAsync(run, ct);
        run.Deshacer(usuario, motivo, ahora);
        await db.SaveChangesAsync(ct);
        return Result.Success(deshechas);
    }

    private static string Texto(decimal? cuota) => cuota is { } v ? $"una cuota propia de {v:N0}" : "la cuota de la línea";
}

/// <summary>
/// Aplica las actualizaciones masivas de la cuota programadas para un mes que ya empezó (2026-12-01, pedido del dueño): el primer día de ese mes, antes de
/// que el generador de cuotas genere la del mes. Cada corrida en su transacción, una a la vez en la cooperativa; la que falla se registra y se reintenta el
/// día siguiente. (nuevo)
/// </summary>
public sealed class CuotasMasivasProgramadas(
    IApplicationDbContext db,
    AplicacionDeCuotasMasivas aplicacion,
    NumeradorDeCartera numerador,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj,
    ILogger<CuotasMasivasProgramadas>? logger = null) : IInicioDelDiaDeCaptaciones
{
    private readonly ILogger _log = logger ?? (ILogger)NullLogger.Instance;

    public string Nombre => "CuotasMasivasProgramadas";

    public async Task EjecutarAsync(LendingProcessRun corrida, DateOnly d, CancellationToken ct)
    {
        var pendientes = await db.ContributionBulkRuns.AsNoTracking()
            .Where(r => r.Status == ContributionBulkRunStatus.Scheduled && !r.IsDeleted && r.EffectiveFrom != null && r.EffectiveFrom <= d)
            .OrderBy(r => r.EffectiveFrom).ThenBy(r => r.Id).Select(r => r.Id).ToListAsync(ct);
        foreach (var id in pendientes)
        {
            try
            {
                var aplicada = await TransaccionExplicita.EjecutarAsync(db, async () =>
                {
                    await numerador.SerializarCorridasDeAportesAsync(ct);
                    var run = await db.ContributionBulkRuns.FirstAsync(r => r.Id == id, ct);
                    if (run.Status != ContributionBulkRunStatus.Scheduled) return ((ContributionBulkRun?)null, 0);
                    return ((ContributionBulkRun?)run, await aplicacion.AplicarAsync(run, reloj.UtcNow, ct));
                }, ct);
                if (aplicada.Item1 is { } hecha)
                    await auditoria.EmitirCorridaDeAportesAsync(AuditEventTypes.LendingContributionBulkApplied, hecha.PublicId,
                        new { hecha.Number, kind = hecha.Kind.ToString(), hecha.EffectiveFrom, applied = aplicada.Item2, scheduled = true, day = d }, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                db.DescartarCambiosSalvo(corrida);
                _log.LogWarning(ex, "[Cartera.CuotasMasivasProgramadasFallidas] La corrida {Corrida} no se pudo aplicar el {Fecha}.", id, d);
            }
        }
    }
}
