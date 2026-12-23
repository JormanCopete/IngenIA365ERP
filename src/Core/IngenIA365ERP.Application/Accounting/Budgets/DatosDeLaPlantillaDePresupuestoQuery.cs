using FluentValidation;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Budgets;

/// <summary>
/// La plantilla llena (feature 042): con <see cref="OnlyAccounts"/>, las cuentas de resultado del plan sin valores; si no, el presupuesto vigente del
/// año para corregirlo y volverlo a subir. La sucursal y el centro van con el nombre con que la carga los busca.
/// </summary>
public sealed record DatosDeLaPlantillaDePresupuestoQuery(int Year, bool OnlyAccounts) : IRequest<Result<DatosDePlantilla>>;

public sealed class DatosDeLaPlantillaDePresupuestoQueryValidator : AbstractValidator<DatosDeLaPlantillaDePresupuestoQuery>
{
    public DatosDeLaPlantillaDePresupuestoQueryValidator() => RuleFor(x => x.Year).InclusiveBetween(DateTime.UnixEpoch.Year, DateTime.MaxValue.Year);
}

public sealed class DatosDeLaPlantillaDePresupuestoQueryHandler(IApplicationDbContext db, IUserBranchScope alcance)
    : IRequestHandler<DatosDeLaPlantillaDePresupuestoQuery, Result<DatosDePlantilla>>
{
    /// <summary>Ingresos, gastos y costos: lo que normalmente se presupuesta. Una cuenta de balance se puede agregar a mano en el archivo.</summary>
    private static readonly string[] ClasesDeResultado = ["4", "5", "6", "7"];

    public async Task<Result<DatosDePlantilla>> Handle(DatosDeLaPlantillaDePresupuestoQuery request, CancellationToken ct)
    {
        List<IReadOnlyList<object?>> filas;
        if (request.OnlyAccounts)
        {
            var codigos = await db.ChartOfAccounts.AsNoTracking().Where(a => !a.IsDeleted && a.IsMovement && a.IsActive).Select(a => a.Code).ToListAsync(ct);
            filas = codigos.Where(c => ClasesDeResultado.Any(k => c.StartsWith(k, StringComparison.Ordinal))).Order(StringComparer.Ordinal)
                .Select(c => (IReadOnlyList<object?>)[c, .. Enumerable.Repeat<object?>(null, PlantillaDePresupuesto.Definicion.Hojas[0].Columnas.Count - 1)]).ToList();
        }
        else
        {
            var r = await ArmadoDePresupuesto.ArmarAsync(db, request.Year, null, await alcance.ObtenerAsync(ct), ct);
            if (r.IsFailure) return Result.Failure<DatosDePlantilla>(r.Error);
            var centros = await db.CostCenters.AsNoTracking().ToDictionaryAsync(c => c.PublicId, c => c.Name, ct);
            filas = r.Value.Lines.Select(l => (IReadOnlyList<object?>)
                [l.AccountCode, l.BranchName, l.CostCenterPublicId is { } c ? centros.GetValueOrDefault(c) : null, .. l.Amounts.Select(a => (object?)a), null]).ToList();
        }
        return Result.Success(new DatosDePlantilla(new Dictionary<string, IReadOnlyList<IReadOnlyList<object?>>> { ["Datos"] = filas }));
    }
}
