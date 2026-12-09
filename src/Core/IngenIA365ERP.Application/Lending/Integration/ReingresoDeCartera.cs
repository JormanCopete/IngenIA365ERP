using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Deposits.Withdrawals;
using IngenIA365ERP.Application.Lending.Payments;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes;
using IngenIA365ERP.Domain.Enums.Lending;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Integration;

/// <summary>
/// La implementación de <see cref="IReingresoEnCartera"/> (decisión del dueño del 2026-12-09): corre en la transacción de quien llama, toma el cerrojo
/// del deudor (el mismo orden que el trámite del retiro: primero <c>LND_Setup</c> compartido, después el deudor) y, sin guardar, desiste el retiro vivo
/// sin liquidar y levanta los bloqueos por retiro. Un retiro liquidado o por rehacer lo rechaza sin tocar nada. (nuevo)
/// </summary>
public sealed class ReingresoDeCartera(
    IApplicationDbContext db,
    ITransaccionDelRecaudador transaccion,
    ICerrojoDeCartera cerrojo,
    IActorActual actorActual,
    IDateTimeService reloj) : IReingresoEnCartera
{
    /// <summary>El motivo con que el reingreso levanta el bloqueo por retiro (el mismo que usa el ciclo diario).</summary>
    public const string MotivoDelLevantamiento = Accrual.CicloDiarioDeCartera.MotivoDeReingreso;

    public async Task<Result<ReingresoEnCarteraDto>> ReingresarAsync(SolicitudDeReingresoEnCartera solicitud, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ArgumentException.ThrowIfNullOrWhiteSpace(solicitud.Reason);
        if (!transaccion.HayEnCurso()) return Result.Failure<ReingresoEnCarteraDto>(ErroresDePagos.TransaccionRequerida());

        var personaId = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => p.PublicId == solicitud.PersonPublicId)
            .Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        if (personaId is not { } persona) return Result.Failure<ReingresoEnCarteraDto>(ErroresDeGobierno.PersonaInexistente());

        await cerrojo.TomarSetupAsync(exclusivo: false, ct);
        await cerrojo.BloquearDeudoresAsync([persona], ModoDeEspera.Esperar, ct);

        var vivos = MembershipWithdrawal.Vivos.ToArray();
        var retiro = await db.MembershipWithdrawals.Where(w => w.PersonId == persona && !w.IsDeleted && vivos.Contains(w.Status))
            .OrderByDescending(w => w.Id).FirstOrDefaultAsync(ct);
        if (retiro is { LoDesisteElReingreso: false })
            return Result.Failure<ReingresoEnCarteraDto>(ErroresDeRetiro.LiquidadoImpideReingreso(retiro.Number, retiro.Status));

        var ahora = reloj.UtcNow;
        var motivo = $"Reingreso del asociado el {ErroresDeRetiro.Fecha(solicitud.RejoinDate)}: {solicitud.Reason.Trim()}";
        retiro?.DesistirPorReingreso(motivo, ahora);

        var actor = await actorActual.ObtenerAsync(ct);
        var bloqueos = await db.DebtorBlocks
            .Where(b => b.PersonId == persona && b.Reason == DebtorBlockReason.AssociateWithdrawal && b.LiftedAt == null && !b.IsDeleted)
            .ToListAsync(ct);
        foreach (var bloqueo in bloqueos) bloqueo.Levantar(reloj.HoyLocal, ahora, actor.UserId, $"{MotivoDelLevantamiento}: {solicitud.Reason.Trim()}");

        var conCuenta = await db.MemberAccounts.AsNoTracking().IgnoreQueryFilters()
            .AnyAsync(a => a.HolderPersonId == persona && a.Nature == LineNature.Contribution && !a.IsDeleted && a.Status != MemberAccountStatus.Closed, ct);

        return Result.Success(new ReingresoEnCarteraDto(retiro?.Number, bloqueos.Count, conCuenta));
    }
}
