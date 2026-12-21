using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Catalogos;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.AjustesDeCartera;

// 2026-12-04 (feature 035, D3): los motivos de las notas de ajuste. El motivo propone la cuenta contable de la contrapartida y puede exigir soporte; usar otra
// cuenta pide Lending.Adjustments.FreeAccount. Se administran con Lending.Adjustments.Register. (nuevos)

/// <summary><c>GET /api/lending/adjustments/reasons?includeInactive=</c> (<c>Lending.Adjustments.Read</c>): los motivos, por código. (nuevo)</summary>
public sealed record ListAdjustmentReasonsQuery(bool IncludeInactive = false) : IRequest<Result<IReadOnlyList<AdjustmentReasonDto>>>;

public sealed class ListAdjustmentReasonsQueryHandler(IApplicationDbContext db) : IRequestHandler<ListAdjustmentReasonsQuery, Result<IReadOnlyList<AdjustmentReasonDto>>>
{
    public async Task<Result<IReadOnlyList<AdjustmentReasonDto>>> Handle(ListAdjustmentReasonsQuery request, CancellationToken ct)
    {
        var motivos = await db.AdjustmentReasons.AsNoTracking().Where(r => !r.IsDeleted && (request.IncludeInactive || r.IsActive)).OrderBy(r => r.Code)
            .ToListAsync(ct);
        return Result.Success(await MotivosDeAjuste.DtosAsync(db, motivos, ct));
    }
}

/// <summary>
/// <c>POST /api/lending/adjustments/reasons</c> y <c>PUT /api/lending/adjustments/reasons/{id}</c> (<c>Lending.Adjustments.Register</c>): crea o cambia un
/// motivo. El código sigue la regla de los catálogos y es único; la cuenta propuesta tiene que ser de movimiento, activa y habilitada para Ajustes. (nuevo)
/// </summary>
public sealed record SaveAdjustmentReasonCommand(Guid? ReasonPublicId, AdjustmentReasonInput Reason) : IRequest<Result<AdjustmentReasonDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class SaveAdjustmentReasonCommandValidator : AbstractValidator<SaveAdjustmentReasonCommand>
{
    public SaveAdjustmentReasonCommandValidator()
    {
        RuleFor(x => x.Reason).NotNull();
        RuleFor(x => x.Reason.Code).NotEmpty().WithMessage("Diga el código.").MaximumLength(CodigoDeCatalogo.LargoCorto)
            .Matches(CodigoDeCatalogo.Patron).WithMessage(CodigoDeCatalogo.MensajeDePatron).When(x => x.Reason is not null);
        RuleFor(x => x.Reason.Name).NotEmpty().WithMessage("Diga el nombre.").MaximumLength(120).When(x => x.Reason is not null);
        RuleFor(x => x.Reason.Description).MaximumLength(500).When(x => x.Reason is not null);
    }
}

public sealed class SaveAdjustmentReasonCommandHandler(IApplicationDbContext db, LendingAuditEmitter auditoria, ILectorDeParametros lector, IDateTimeService reloj)
    : IRequestHandler<SaveAdjustmentReasonCommand, Result<AdjustmentReasonDto>>
{
    public async Task<Result<AdjustmentReasonDto>> Handle(SaveAdjustmentReasonCommand request, CancellationToken ct)
    {
        var entrada = request.Reason;
        var codigo = CodigoDeCatalogo.Normalizar(entrada.Code)!;
        AdjustmentReason? motivo = null;
        if (request.ReasonPublicId is { } id)
        {
            motivo = await db.AdjustmentReasons.FirstOrDefaultAsync(r => r.PublicId == id && !r.IsDeleted, ct);
            if (motivo is null) return Result.Failure<AdjustmentReasonDto>(ErroresDeAjustes.MotivoInexistente());
        }
        var otro = await db.AdjustmentReasons.AsNoTracking().Where(r => r.Code == codigo && !r.IsDeleted && (motivo == null || r.Id != motivo.Id))
            .Select(r => new { r.PublicId, r.Name }).FirstOrDefaultAsync(ct);
        if (otro is not null) return Result.Failure<AdjustmentReasonDto>(CodigoDeCatalogo.Duplicado("un motivo de ajuste", codigo, otro.Name, otro.PublicId));

        int? cuenta = null;
        if (entrada.ProposedAccountPublicId is { } c)
        {
            var leida = await db.ChartOfAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.PublicId == c && !a.IsDeleted, ct);
            if (leida is null) return Result.Failure<AdjustmentReasonDto>(new Error(ErroresDeAjustes.CodigoCuentaNoElegible, "La cuenta contable no existe."));
            if (MotivosDeAjuste.PorQueNoSirve(leida, await CuentaDeAjuste.CualquierCuentaDelPlanAsync(lector, reloj.HoyLocal, ct)) is { } porQue) return Result.Failure<AdjustmentReasonDto>(ErroresDeAjustes.CuentaNoElegible(leida.Code, porQue));
            cuenta = leida.Id;
        }

        var nuevo = motivo is null;
        motivo ??= new AdjustmentReason();
        motivo.Code = codigo;
        motivo.Name = entrada.Name.Trim();
        motivo.Description = string.IsNullOrWhiteSpace(entrada.Description) ? null : entrada.Description.Trim();
        motivo.ProposedAccountId = cuenta;
        motivo.RequiresSupport = entrada.RequiresSupport;
        motivo.IsActive = entrada.IsActive;
        if (nuevo) db.AdjustmentReasons.Add(motivo);
        await auditoria.EmitirMotivoDeAjusteAsync(motivo.PublicId, new
        {
            code = motivo.Code,
            name = motivo.Name,
            proposedAccount = entrada.ProposedAccountPublicId,
            requiresSupport = motivo.RequiresSupport,
            active = motivo.IsActive,
            created = nuevo,
        }, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success((await MotivosDeAjuste.DtosAsync(db, [motivo], ct))[0]);
    }
}

/// <summary>Lo común de los motivos. (nuevo)</summary>
public static class MotivosDeAjuste
{
    /// <summary>
    /// Por qué la cuenta no sirve para una nota de ajuste, o nulo si sirve: de movimiento, activa y habilitada para el módulo Ajustes. Con
    /// <paramref name="cualquierCuenta"/> (2026-12-20, «Ajustes.CualquierCuentaDelPlan» en «Sí»; el motivo propone con el mismo criterio que la nota acepta),
    /// sólo de movimiento.
    /// </summary>
    public static string? PorQueNoSirve(ChartOfAccount cuenta, bool cualquierCuenta = false)
    {
        ArgumentNullException.ThrowIfNull(cuenta);
        return CuentaDeAjuste.Rechazo(cuenta.IsActive, cuenta.IsMovement, cuenta.EnabledModules, cualquierCuenta) switch
        {
            RechazoDeCuentaDeAjuste.Inactiva => "está inactiva.",
            RechazoDeCuentaDeAjuste.NoDeMovimiento => "no es de movimiento.",
            RechazoDeCuentaDeAjuste.NoHabilitada => "no está habilitada para el módulo «Ajustes de cartera» en el plan de cuentas.",
            _ => null,
        };
    }

    public static async Task<IReadOnlyList<AdjustmentReasonDto>> DtosAsync(IApplicationDbContext db, IReadOnlyList<AdjustmentReason> motivos, CancellationToken ct)
    {
        var ids = motivos.Where(m => m.ProposedAccountId is not null).Select(m => m.ProposedAccountId!.Value).Distinct().ToList();
        var cuentas = ids.Count == 0
            ? new Dictionary<int, (Guid, string, string)>()
            : (await db.ChartOfAccounts.AsNoTracking().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.PublicId, c.Code, c.Name }).ToListAsync(ct))
            .ToDictionary(c => c.Id, c => (c.PublicId, c.Code, c.Name));
        return motivos.Select(m =>
        {
            (Guid PublicId, string Code, string Name)? cuenta = m.ProposedAccountId is { } id && cuentas.TryGetValue(id, out var cu) ? cu : null;
            return new AdjustmentReasonDto(m.PublicId, m.Code, m.Name, m.Description, cuenta?.PublicId, cuenta?.Code, cuenta?.Name, m.RequiresSupport, m.IsActive);
        }).ToList();
    }
}
