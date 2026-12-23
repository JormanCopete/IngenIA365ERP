using IngenIA365ERP.Application.Accounting.Budgets.Projection;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Budgets.Reports;

public sealed record LineaPresupuestada(int AccountId, int? BranchId, int? CostCenterId, int Month, decimal Amount);

public sealed record MovimientoDelMes(int AccountId, int BranchId, int? CostCenterId, int Month, decimal Debitos, decimal Creditos)
{
    /// <summary>El movimiento con el signo de la naturaleza de la cuenta.</summary>
    public decimal Neto(AccountNature naturaleza) => naturaleza == AccountNature.Debit ? Debitos - Creditos : Creditos - Debitos;
}

/// <summary>
/// De dónde salen lo presupuestado y lo ejecutado (feature 042, P3), en un solo sitio: la ejecución de siempre y los ocho informes leen de aquí y por eso
/// dan lo mismo. Lo ejecutado es el libro (<see cref="MovimientosContables"/>), con el alcance de sucursal de quien consulta. (nuevo)
/// </summary>
public static class FuenteDeEjecucion
{
    /// <summary>
    /// El contexto del libro para unos meses de un año. Un presupuesto se mira también a futuro (el del año que viene se aprueba en diciembre), y el
    /// libro sólo admite fechas hasta un año adelante: el rango se recorta ahí, donde todavía no hay nada contabilizado.
    /// </summary>
    public static Task<Result<MovimientosContables.Contexto>> ContextoAsync(IApplicationDbContext db, IUserBranchScope alcance, IDateTimeService clock,
        FiltrosDeInforme filtros, int anio, int hastaMes, CancellationToken ct)
    {
        var desde = new DateOnly(anio, 1, 1);
        var hasta = new DateOnly(anio, hastaMes, DateTime.DaysInMonth(anio, hastaMes));
        var maxima = MovimientosContables.FechaMaxima(clock.HoyLocal);
        return MovimientosContables.PrepararAsync(db, alcance, clock, filtros with { From = desde, To = hasta > maxima && desde <= maxima ? maxima : hasta }, ct);
    }

    /// <summary>El libro por cuenta, sucursal, centro y mes, para poder respetar el alcance de cada línea presupuestada.</summary>
    public static Task<List<MovimientoDelMes>> MovimientosAsync(IApplicationDbContext db, MovimientosContables.Contexto c, CancellationToken ct) =>
        MovimientosContables.DelRango(MovimientosContables.Base(db, c), c)
            .GroupBy(e => new { e.AccountId, e.BranchId, e.CostCenterId, e.Date.Month })
            .Select(g => new MovimientoDelMes(g.Key.AccountId, g.Key.BranchId, g.Key.CostCenterId, g.Key.Month, g.Sum(e => e.Debit), g.Sum(e => e.Credit)))
            .ToListAsync(ct);

    /// <summary>
    /// H7: lo que la empresa ya había ejecutado en el año cuando entró al ERP. Está en el comprobante de apertura como saldo de las cuentas de
    /// resultado; no se sabe de qué mes es cada peso, sólo que va de enero al corte. El mes que se devuelve es el del corte.
    /// </summary>
    public static Task<List<MovimientoDelMes>> AperturaAsync(IApplicationDbContext db, MovimientosContables.Contexto c, CancellationToken ct) =>
        MovimientosContables.Base(db, c)
            .Where(e => e.Date >= c.Desde && e.Date <= c.Hasta && e.Document!.Kind == DocumentKind.Opening && e.Document.Status == DocumentStatus.Posted
                        && e.Document.ReversesDocumentId == null && HistoriaParaProyectar.ClasesDeResultado.Contains(e.Account!.Code.Substring(0, 1)))
            .GroupBy(e => new { e.AccountId, e.BranchId, e.CostCenterId, e.Date.Month })
            .Select(g => new MovimientoDelMes(g.Key.AccountId, g.Key.BranchId, g.Key.CostCenterId, g.Key.Month, g.Sum(e => e.Debit), g.Sum(e => e.Credit)))
            .ToListAsync(ct);

    /// <summary>
    /// Las líneas vivas de una versión, restringidas a la sucursal y al centro del filtro cuando vienen y siempre al alcance de quien consulta
    /// (FR-035): una línea sin sucursal es de la empresa y se ve; una de otra sucursal, no. Sin este recorte el usuario de Norte veía el presupuesto
    /// de Sur con ejecución cero, un informe falso además de filtrado.
    /// </summary>
    public static Task<List<LineaPresupuestada>> LineasAsync(IApplicationDbContext db, int budgetId, MovimientosContables.Contexto c, CancellationToken ct)
    {
        var q = Visibles(db, budgetId, c.Alcance);
        if (c.SucursalId is { } sucursal) q = q.Where(l => l.BranchId == sucursal);
        if (c.CentroDeCostoId is { } centro) q = q.Where(l => l.CostCenterId == centro);
        return q.Select(l => new LineaPresupuestada(l.AccountId, l.BranchId, l.CostCenterId, l.Month, l.Amount)).ToListAsync(ct);
    }

    /// <summary>
    /// H9: con filtro de sucursal o centro, las líneas que no dicen esa dimensión (son de toda la empresa) antes desaparecían y el informe parecía
    /// no tener presupuesto. Salen aparte, sin ejecutado: no se sabe qué parte le toca a la sucursal y no se inventa.
    /// </summary>
    public static async Task<List<LineaPresupuestada>> SinAsignarAsync(IApplicationDbContext db, int? budgetId, MovimientosContables.Contexto c, CancellationToken ct)
    {
        if (budgetId is null || (c.SucursalId is null && c.CentroDeCostoId is null)) return [];
        var q = Visibles(db, budgetId.Value, c.Alcance);
        if (c.SucursalId is { } sucursal) q = q.Where(l => l.BranchId == null || l.BranchId == sucursal);
        if (c.CentroDeCostoId is { } centro) q = q.Where(l => l.CostCenterId == null || l.CostCenterId == centro);
        var conSucursal = c.SucursalId is not null;
        var conCentro = c.CentroDeCostoId is not null;
        q = q.Where(l => (conSucursal && l.BranchId == null) || (conCentro && l.CostCenterId == null));
        return await q.Select(l => new LineaPresupuestada(l.AccountId, l.BranchId, l.CostCenterId, l.Month, l.Amount)).ToListAsync(ct);
    }

    private static IQueryable<Domain.Entities.Accounting.BudgetLine> Visibles(IApplicationDbContext db, int budgetId, AlcanceDeSucursales alcance)
    {
        var q = db.BudgetLines.AsNoTracking().Where(l => l.BudgetId == budgetId && !l.IsDeleted);
        if (!alcance.Restringido) return q;
        var permitidas = alcance.Sucursales.ToList();
        return q.Where(l => l.BranchId == null || permitidas.Contains(l.BranchId.Value));
    }

    /// <summary>El alcance de cada cuenta presupuestada: con alguna línea sin sucursal ni centro, todo su movimiento; si no, sólo lo que coincide.</summary>
    public static Dictionary<int, List<(int? BranchId, int? CostCenterId)>> Alcances(IEnumerable<LineaPresupuestada> lineas) =>
        lineas.GroupBy(l => l.AccountId).ToDictionary(g => g.Key, g => g.Select(l => (l.BranchId, l.CostCenterId)).Distinct().ToList());

    /// <summary>Si el movimiento entra en el ejecutado de su cuenta (todo, si la cuenta no tiene presupuesto).</summary>
    public static bool EntraEnElEjecutado(Dictionary<int, List<(int? BranchId, int? CostCenterId)>> alcances, MovimientoDelMes m) =>
        !alcances.TryGetValue(m.AccountId, out var ambitos)
        || ambitos.Any(a => (a.BranchId is null || a.BranchId == m.BranchId) && (a.CostCenterId is null || a.CostCenterId == m.CostCenterId));

    /// <summary>
    /// Con qué signo sube una cuenta a otra de arriba: una devolución en ventas (débito) resta de los ingresos (crédito), igual que en el balance de
    /// prueba.
    /// </summary>
    public static decimal Signo(JerarquiaDelPlan.Cuenta cuenta, JerarquiaDelPlan.Cuenta superior) => cuenta.Nature == superior.Nature ? 1m : -1m;

    public static decimal? Porcentaje(decimal ejecutado, decimal presupuestado) =>
        presupuestado == 0m ? null : Math.Round(ejecutado / presupuestado * 100m, 2, MidpointRounding.AwayFromZero);

    public static string Estado(BudgetStatus estado) => estado switch
    {
        BudgetStatus.Draft => "borrador",
        BudgetStatus.Approved => "aprobado",
        BudgetStatus.Superseded => "reemplazado",
        _ => estado.ToString(),
    };

    /// <summary>La nota de H8; nula si ninguna cuenta tiene presupuestos que se crucen.</summary>
    public static string? NotaDeCruzadas(IEnumerable<LineaPresupuestada> lineas, JerarquiaDelPlan plan)
    {
        var cruzadas = AlcancesCruzados.Cuentas(lineas.Select(l => (l.AccountId, l.BranchId, l.CostCenterId)))
            .Select(id => plan.PorId(id)?.Code).OfType<string>().Order(StringComparer.Ordinal).ToList();
        return cruzadas.Count == 0 ? null
            : $"Atención: {(cruzadas.Count == 1 ? "la cuenta" : "las cuentas")} {string.Join(", ", cruzadas.Take(10))}{(cruzadas.Count > 10 ? $" y {cruzadas.Count - 10} más" : string.Empty)} "
              + "tienen presupuesto de toda la empresa y también de una sucursal o centro: los dos se suman contra el mismo ejecutado.";
    }
}
