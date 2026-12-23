using FluentValidation;
using IngenIA365ERP.Application.Accounting.Budgets.FollowUp;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;

namespace IngenIA365ERP.Application.Accounting.Budgets;

/// <summary>
/// Guarda sólo las filas que cambiaron (feature 042, H4 y H5): las demás quedan como estaban. Una fila con los doce meses en cero se retira.
/// <see cref="Revision"/> es la que se leyó: si otra persona guardó entretanto, 409 y no se guarda nada. Si el año no tiene presupuesto nace el
/// borrador; sobre un aprobado exige motivo y crea la versión siguiente, como <see cref="UpdateBudgetCommand"/>.
/// </summary>
public sealed record SaveBudgetLinesCommand(int Year, string Revision, IReadOnlyList<BudgetLineInput> Changes, string? Reason) : IRequest<Result<BudgetDto>>;

public sealed class SaveBudgetLinesCommandValidator : AbstractValidator<SaveBudgetLinesCommand>
{
    public SaveBudgetLinesCommandValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(DateTime.UnixEpoch.Year, DateTime.MaxValue.Year);
        RuleFor(x => x.Revision).NotEmpty().WithMessage("Falta la revisión del presupuesto que se leyó: actualice la pantalla.");
        RuleFor(x => x.Changes).NotEmpty().WithMessage("No hay cambios que guardar.");
        RuleForEach(x => x.Changes).ChildRules(l => l.RuleFor(x => x.Amounts).NotNull());
        RuleFor(x => x.Reason).MaximumLength(200);
    }
}

public sealed class SaveBudgetLinesCommandHandler(IApplicationDbContext db, IUserBranchScope alcance, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit, GuardaDelPresupuesto guarda)
    : IRequestHandler<SaveBudgetLinesCommand, Result<BudgetDto>>
{
    public async Task<Result<BudgetDto>> Handle(SaveBudgetLinesCommand request, CancellationToken ct)
    {
        var ejercicio = await EscrituraDePresupuesto.EjercicioAsync(db, request.Year, ct);
        if (ejercicio is null) return Result.Failure<BudgetDto>(BudgetErrors.FiscalYearNotFound);
        var vigente = await ArmadoDePresupuesto.VigenteAsync(db, ejercicio.Id, ct);
        if (EscrituraDePresupuesto.Cambiado(vigente, request.Revision) is { } cambiado) return Result.Failure<BudgetDto>(cambiado);

        var ahora = clock.UtcNow;
        var quien = user.UserName ?? "system";
        var sucursales = await alcance.ObtenerAsync(ct);
        var resueltas = await LineasDePresupuesto.ResolverConClavesAsync(db, request.Changes, sucursales, ahora, quien, ct);
        if (resueltas.IsFailure) return Result.Failure<BudgetDto>(resueltas.Error);
        var (nuevas, claves) = resueltas.Value;

        var tocadas = vigente?.Lineas.Where(l => claves.Contains((l.AccountId, l.BranchId, l.CostCenterId))).ToList() ?? [];
        var permiso = await guarda.RevisarAsync(vigente, tocadas, nuevas, ct);
        if (permiso.IsFailure) return Result.Failure<BudgetDto>(permiso.Error);
        Budget destino;
        if (vigente is null)
        {
            destino = EscrituraDePresupuesto.NuevaVersion(ejercicio, 1, BudgetStatus.Draft, null, nuevas, ahora, quien);
            db.Budgets.Add(destino);
        }
        else
        {
            var r = EscrituraDePresupuesto.Aplicar(db, ejercicio, vigente, conservar: vigente.Lineas.Except(tocadas).ToList(), retirar: tocadas, agregar: nuevas,
                request.Reason, permitirVersionar: true, ahora, quien, comoBorrador: permiso.Value);
            if (r.IsFailure) return Result.Failure<BudgetDto>(r.Error);
            destino = r.Value;
        }
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.Budget.LinesSaved", nameof(Budget), destino.PublicId,
            new { revision = request.Revision },
            new { request.Year, version = destino.Version, status = destino.Status.ToString(), reason = destino.ChangeReason, changed = request.Changes.Count }, ct);
        return await ArmadoDePresupuesto.ArmarAsync(db, request.Year, null, sucursales, ct);
    }
}
