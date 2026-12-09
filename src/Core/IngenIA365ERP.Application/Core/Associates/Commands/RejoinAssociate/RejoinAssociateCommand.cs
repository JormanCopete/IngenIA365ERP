using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Concurrencia;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Core.Associates.Commands.SaveAssociateWithPerson;
using IngenIA365ERP.Domain.Entities.Core;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Core.Associates.Commands.RejoinAssociate;

/// <summary>
/// El reingreso de un asociado retirado (Asociados › Registro, pestaña Afiliación, «Reingresar…»; pedido y decisiones del dueño del 2026-12-09):
/// <c>POST /api/core/associates/{id}/rejoin</c>, permiso <c>Core.Associates.Rejoin</c>, con <c>Idempotency-Key</c> y motivo. Deja la ficha vigente
/// (<c>Status = "A"</c>) con <c>RejoinDate</c> y <b>conserva</b> <c>WithdrawalDate</c>: la historia del retiro no se borra. Cambiar el estado de
/// «retirado» a otro en la edición de la ficha ya no se puede (<c>Associate.UseRejoin</c>).
/// <list type="bullet">
/// <item>sólo un asociado retirado hoy por la regla de la ficha (<see cref="Associate.RetiradoEn(DateOnly)"/>): <c>Associate.NotWithdrawn</c>;</item>
/// <item>la fecha no es futura ni anterior al retiro (ni al ingreso, si no hay fecha de retiro): <c>Associate.RejoinDateInFuture</c>,
/// <c>Associate.RejoinBeforeWithdrawal</c>, <c>Associate.RejoinBeforeJoin</c>;</item>
/// <item>en la misma transacción, la Cartera desiste el retiro radicado o aprobado sin liquidar y levanta el bloqueo por retiro
/// (<see cref="IReingresoEnCartera"/>); un retiro liquidado o por rehacer lo impide;</item>
/// <item>con el cerrojo del deudor ya tomado por la Cartera, la ficha se relee de la base: un segundo reingreso simultáneo encuentra al asociado
/// vigente y responde <c>Associate.NotWithdrawn</c> (nada de reingreso doble);</item>
/// <item>la cuenta de aportes no se toca: la respuesta dice si tiene una viva para que la pantalla avise.</item>
/// </list>
/// La auditoría la deja <c>AuditBehavior</c> con el motivo (<see cref="IConMotivo"/>). (nuevo)
/// </summary>
public sealed record RejoinAssociateCommand(Guid AssociatePublicId, DateOnly RejoinDate, string Reason)
    : IRequest<Result<RejoinAssociateResult>>, IConMotivo, IOperacionIdempotente
{
    /// <summary>La versión de la ficha que se leyó (<see cref="VersionDeRegistro"/>); sin ella no se comprueba.</summary>
    public string? AssociateVersion { get; init; }

    public Guid OperationKey { get; init; }
}

/// <summary>
/// Lo que quedó: la fecha de reingreso, el retiro de Cartera desistido (si había), los bloqueos por retiro levantados, si tiene cuenta de aportes viva
/// y la versión nueva de la ficha. (nuevo)
/// </summary>
public sealed record RejoinAssociateResult(
    DateOnly RejoinDate,
    DateOnly? WithdrawalDate,
    string? DesistedWithdrawalNumber,
    int LiftedBlocks,
    bool HasActiveContributionAccount,
    string Version);

public sealed class RejoinAssociateCommandValidator : ValidadorConMotivo<RejoinAssociateCommand>
{
    public RejoinAssociateCommandValidator()
    {
        RuleFor(x => x.AssociatePublicId).NotEmpty();
        RuleFor(x => x.RejoinDate).NotEqual(default(DateOnly)).WithMessage("Indicá la fecha de reingreso.");
    }
}

public sealed class RejoinAssociateCommandHandler(
    IApplicationDbContext db,
    IReingresoEnCartera cartera,
    IDateTimeService reloj,
    ICurrentUserService usuario) : IRequestHandler<RejoinAssociateCommand, Result<RejoinAssociateResult>>
{
    public const string CodigoInexistente = "Associate.NotFound";
    public const string CodigoNoRetirado = "Associate.NotWithdrawn";
    public const string CodigoFechaFutura = "Associate.RejoinDateInFuture";
    public const string CodigoAntesDelRetiro = "Associate.RejoinBeforeWithdrawal";
    public const string CodigoAntesDelIngreso = "Associate.RejoinBeforeJoin";

    public static Error Inexistente() => new(CodigoInexistente, "Asociado no encontrado.");

    public static Error NoRetirado() => new(CodigoNoRetirado,
        "El asociado no está retirado: sólo se reingresa a un retirado. Si alguien lo reingresó mientras tanto, recargue la ficha.");

    public static Error FechaFutura(DateOnly hoy) => new ErrorConDatos(CodigoFechaFutura,
        $"La fecha de reingreso no puede ser posterior a hoy ({Fecha(hoy)}).", new { today = hoy });

    public static Error AntesDelRetiro(DateOnly retiro) => new ErrorConDatos(CodigoAntesDelRetiro,
        $"La fecha de reingreso no puede ser anterior a la de retiro ({Fecha(retiro)}).", new { withdrawalDate = retiro });

    public static Error AntesDelIngreso(DateOnly ingreso) => new ErrorConDatos(CodigoAntesDelIngreso,
        $"La fecha de reingreso no puede ser anterior a la de ingreso ({Fecha(ingreso)}).", new { joinDate = ingreso });

    private static string Fecha(DateOnly d) => d.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);

    public Task<Result<RejoinAssociateResult>> Handle(RejoinAssociateCommand request, CancellationToken ct) =>
        TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var asociado = await db.Associates.FirstOrDefaultAsync(a => a.PublicId == request.AssociatePublicId && !a.IsDeleted, ct);
            if (asociado is null) return Result.Failure<RejoinAssociateResult>(Inexistente());
            if (!VersionDeRegistro.SigueVigente(request.AssociateVersion, asociado.CreatedAt, asociado.UpdatedAt))
                return Result.Failure<RejoinAssociateResult>(UpdateAssociateWithPersonCommandHandler.AsociadoCambiado());

            var hoy = reloj.HoyLocal;
            var fecha = request.RejoinDate;
            if (fecha > hoy) return Result.Failure<RejoinAssociateResult>(FechaFutura(hoy));
            if (!asociado.RetiradoEn(hoy)) return Result.Failure<RejoinAssociateResult>(NoRetirado());
            if (asociado.WithdrawalDate is { } retiro && fecha < retiro) return Result.Failure<RejoinAssociateResult>(AntesDelRetiro(retiro));
            if (asociado.WithdrawalDate is null && asociado.JoinDate is { } ingreso && fecha < ingreso)
                return Result.Failure<RejoinAssociateResult>(AntesDelIngreso(ingreso));

            var persona = await db.People.IgnoreQueryFilters().FirstAsync(p => p.Id == asociado.PersonId, ct);
            var motivo = request.Reason.Trim();
            var enCartera = await cartera.ReingresarAsync(new SolicitudDeReingresoEnCartera(persona.PublicId, fecha, motivo), ct);
            if (enCartera.IsFailure) return Result.Failure<RejoinAssociateResult>(enCartera.Error);

            // La Cartera ya tomó el cerrojo del deudor: un reingreso simultáneo esperó aquí y, al seguir, lee de la base lo que el primero guardó.
            var guardado = await db.Associates.AsNoTracking().Where(a => a.Id == asociado.Id)
                .Select(a => new { a.Status, a.WithdrawalDate, a.RejoinDate }).FirstAsync(ct);
            if (!Associate.RetiradoEn(guardado.Status, guardado.WithdrawalDate, guardado.RejoinDate, hoy))
                return Result.Failure<RejoinAssociateResult>(NoRetirado());

            asociado.Reingresar(fecha);
            asociado.UpdatedAt = reloj.UtcNow;
            asociado.UpdatedBy = usuario.UserName;
            // La bandera de la persona la escribe quien da el rol (feature 008): el reingreso lo devuelve si alguien la había apagado.
            if (!persona.IsAssociate) persona.IsAssociate = true;
            await db.SaveChangesAsync(ct);

            // La versión, como la lee la ficha: de la base (PostgreSQL guarda microsegundos; la de memoria trae ticks y no coincidiría).
            var sello = await db.Associates.AsNoTracking().Where(a => a.Id == asociado.Id).Select(a => new { a.CreatedAt, a.UpdatedAt }).FirstAsync(ct);
            return Result.Success(new RejoinAssociateResult(fecha, asociado.WithdrawalDate, enCartera.Value.DesistedWithdrawalNumber,
                enCartera.Value.LiftedBlocks, enCartera.Value.HasActiveContributionAccount, VersionDeRegistro.De(sello.CreatedAt, sello.UpdatedAt)));
        }, ct);
}
