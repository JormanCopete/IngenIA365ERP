using IngenIA365ERP.Domain.Entities.Accounting;

namespace IngenIA365ERP.Application.Accounting.Budgets;

/// <summary>
/// La marca de lo que se leyó (feature 042, H4): versión y número de escrituras de la vigente. Cambia con cualquier guardado, así que dos
/// personas con la grilla abierta no se borran lo digitado sin saberlo.
/// </summary>
public static class RevisionDePresupuesto
{
    public const string SinPresupuesto = "0.0";

    public static string De(int version, int revision) => FormattableString.Invariant($"{version}.{revision}");

    public static string De(Budget? vigente) => vigente is null ? SinPresupuesto : De(vigente.Version, vigente.Revision);
}

/// <summary>Las líneas de una misma cuenta cuyo alcance se cruza (H8). Puro.</summary>
public static class AlcancesCruzados
{
    /// <summary>Si todo movimiento de una de las dos puede caer también en la otra: en cada dimensión son iguales o alguna no la fija.</summary>
    public static bool SeCruzan((int? Sucursal, int? Centro) a, (int? Sucursal, int? Centro) b) =>
        (a.Sucursal is null || b.Sucursal is null || a.Sucursal == b.Sucursal) && (a.Centro is null || b.Centro is null || a.Centro == b.Centro);

    public static IReadOnlyList<int> Cuentas(IEnumerable<(int Cuenta, int? Sucursal, int? Centro)> lineas) =>
        lineas.Distinct().GroupBy(l => l.Cuenta)
            .Where(g =>
            {
                var alcances = g.Select(l => (l.Sucursal, l.Centro)).ToList();
                return alcances.Where((a, i) => alcances.Skip(i + 1).Any(b => SeCruzan(a, b))).Any();
            })
            .Select(g => g.Key).ToList();
}
