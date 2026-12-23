using IngenIA365ERP.Application.Accounting.Budgets.Reports;
using IngenIA365ERP.Application.Common.Models;
using MediatR;

namespace IngenIA365ERP.Application.Accounting.Budgets.FollowUp;

/// <summary>Lo que la pantalla necesita saber de la configuración: si se envía para aprobar y de qué cuentas responde quien consulta. (nuevo)</summary>
public sealed record BudgetSettingsDto(bool UsesOwners, bool RequiresOtherApprover, IReadOnlyList<string> MyAccounts, decimal WarningPercent, decimal DeviationPercent, decimal MinimumAmount);

public sealed record GetBudgetSettingsQuery : IRequest<Result<BudgetSettingsDto>>;

public sealed class GetBudgetSettingsQueryHandler(ConfiguracionDePresupuesto configuracion, GuardaDelPresupuesto guarda) : IRequestHandler<GetBudgetSettingsQuery, Result<BudgetSettingsDto>>
{
    public async Task<Result<BudgetSettingsDto>> Handle(GetBudgetSettingsQuery request, CancellationToken ct)
    {
        var r = await configuracion.LeerAsync(ct);
        if (r.IsFailure) return Result.Failure<BudgetSettingsDto>(r.Error);
        var mias = r.Value.UsaResponsables ? (await guarda.MiasAsync(ct)).Select(o => o.AccountPrefix.Length == 0 ? "todas" : o.AccountPrefix).Distinct().Order(StringComparer.Ordinal).ToList() : [];
        var u = r.Value.Umbrales;
        return Result.Success(new BudgetSettingsDto(r.Value.UsaResponsables, r.Value.ExigeOtroAprobador, mias, u.Atencion, u.Desviacion, u.MinimoEnPesos));
    }
}
