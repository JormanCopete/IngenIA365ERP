using IngenIA365ERP.Application.Accounting.Budgets.Projection;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Budgets.Reports;

/// <summary>El presupuesto que se mira: una versión o un escenario, con sus líneas ya recortadas al filtro.</summary>
public sealed record PresupuestoElegido(string Nombre, string Nota, IReadOnlyList<LineaPresupuestada> Lineas)
{
    public int? BudgetId { get; init; }
    public int? Version { get; init; }
    public int? ScenarioId { get; init; }
    public BudgetStatus? Estado { get; init; }
    public string? AprobadoPor { get; init; }
    public DateTime? AprobadoEl { get; init; }
    public string? Motivo { get; init; }
    /// <summary>De dónde salió el valor de cada cuenta, si vino de una proyección.</summary>
    public IReadOnlyDictionary<int, string> Explicaciones { get; init; } = new Dictionary<int, string>();
}

/// <summary>Lo que comparten los ocho informes: el contexto, el plan y las cifras de cada cuenta, y cómo suben a sus superiores. (nuevo)</summary>
public sealed class BaseDelInforme(IApplicationDbContext db, MovimientosContables.Contexto c, JerarquiaDelPlan plan, int anio)
{
    public MovimientosContables.Contexto C => c;
    public JerarquiaDelPlan Plan => plan;

    private readonly HashSet<int> _cuentas = plan.Cuentas.Where(a => EnElFiltro(a, c)).Select(a => a.Id).ToHashSet();

    /// <summary>Con cuenta, rango o rubro en el filtro no hay un resultado del período que calcular.</summary>
    public bool FiltraCuentas => _cuentas.Count != plan.Cuentas.Count;

    public static async Task<Result<BaseDelInforme>> PrepararAsync(IApplicationDbContext db, IUserBranchScope alcance, IDateTimeService clock, FiltrosDeInforme filtros,
        int anio, int hastaMes, CancellationToken ct)
    {
        var c = await FuenteDeEjecucion.ContextoAsync(db, alcance, clock, filtros, anio, hastaMes, ct);
        return c.IsFailure ? Result.Failure<BaseDelInforme>(c.Error) : Result.Success(new BaseDelInforme(db, c.Value, await JerarquiaDelPlan.CargarAsync(db, ct), anio));
    }

    /// <summary>La misma regla con que <see cref="MovimientosContables.Base"/> filtra el libro, para lo presupuestado.</summary>
    private static bool EnElFiltro(JerarquiaDelPlan.Cuenta a, MovimientosContables.Contexto c)
    {
        if (c.Cuenta is { } rama && !a.Code.StartsWith(rama.Code, StringComparison.Ordinal)) return false;
        if (c.Rubro is { } rubro && !rubro.Codigos.Contains(a.NiifItemCode, StringComparer.Ordinal)) return false;
        var (desde, hasta) = (c.Filtros.AccountFrom?.Trim(), c.Filtros.AccountTo?.Trim());
        if (!string.IsNullOrEmpty(desde) && string.IsNullOrEmpty(hasta)) return a.Code.StartsWith(desde, StringComparison.Ordinal);
        if (!string.IsNullOrEmpty(desde) && string.CompareOrdinal(a.Code, desde) < 0) return false;
        return string.IsNullOrEmpty(hasta) || a.Code.StartsWith(hasta, StringComparison.Ordinal) || string.CompareOrdinal(a.Code, hasta) <= 0;
    }

    public bool Entra(int cuenta) => _cuentas.Contains(cuenta);

    // -------------------------------------------------------------------------------------------------------------- qué presupuesto se mira --

    public sealed record Version(int Id, int Numero, BudgetStatus Estado, DateTime? AprobadoEl, string? AprobadoPor, string? Motivo);

    public async Task<IReadOnlyList<Version>> VersionesAsync(CancellationToken ct) =>
        await db.Budgets.AsNoTracking().Where(b => b.FiscalYear!.Year == anio && !b.FiscalYear.IsDeleted && !b.IsDeleted).OrderBy(b => b.Version)
            .Select(b => new Version(b.Id, b.Version, b.Status, b.ApprovedAt, b.ApprovedBy, b.ChangeReason)).ToListAsync(ct);

    /// <summary>La aprobada, aunque ya haya un borrador que la va a reemplazar; sin ninguna aprobada, el borrador.</summary>
    public static Version? Vigente(IReadOnlyList<Version> versiones) =>
        versiones.LastOrDefault(v => v.Estado == BudgetStatus.Approved) ?? versiones.LastOrDefault(v => v.Estado != BudgetStatus.Superseded);

    /// <summary><paramref name="cual"/>: número de versión, identificador de un escenario, o nulo para la vigente. Un año sin presupuesto da líneas vacías.</summary>
    public async Task<Result<PresupuestoElegido>> ElegirAsync(string? cual, IReadOnlyList<Version> versiones, CancellationToken ct)
    {
        if (Guid.TryParse(cual, out var escenario)) return await EscenarioAsync(escenario, ct);
        if (!string.IsNullOrWhiteSpace(cual) && !int.TryParse(cual, out _)) return Result.Failure<PresupuestoElegido>(BudgetErrors.NotFound);
        var v = int.TryParse(cual, out var numero)
            ? versiones.FirstOrDefault(x => x.Numero == numero)
            : Vigente(versiones);
        if (v is null)
            return string.IsNullOrWhiteSpace(cual)
                ? Result.Success(new PresupuestoElegido($"Presupuesto {anio}", $"El año {anio} no tiene presupuesto: las columnas presupuestadas van en cero.", []))
                : Result.Failure<PresupuestoElegido>(BudgetErrors.NotFound);
        var lineas = (await FuenteDeEjecucion.LineasAsync(db, v.Id, c, ct)).Where(l => Entra(l.AccountId)).ToList();
        var explicaciones = await db.BudgetLines.AsNoTracking().Where(l => l.BudgetId == v.Id && !l.IsDeleted && l.ScenarioLineId != null)
            .Select(l => new { l.AccountId, l.ScenarioLine!.Explanation, l.ScenarioLine.ScenarioId }).Distinct().ToListAsync(ct);
        return Result.Success(new PresupuestoElegido($"Versión {v.Numero}",
            $"Presupuesto versión {v.Numero} ({FuenteDeEjecucion.Estado(v.Estado)}{(v.AprobadoEl is { } a ? $", aprobado el {a:dd/MM/yyyy} por {v.AprobadoPor}" : string.Empty)}).", lineas)
        {
            BudgetId = v.Id, Version = v.Numero, Estado = v.Estado, AprobadoPor = v.AprobadoPor, AprobadoEl = v.AprobadoEl, Motivo = v.Motivo,
            ScenarioId = explicaciones.Count == 0 ? null : explicaciones.Max(e => e.ScenarioId),
            Explicaciones = Unir(explicaciones.Select(e => (e.AccountId, e.Explanation))),
        });
    }

    private async Task<Result<PresupuestoElegido>> EscenarioAsync(Guid id, CancellationToken ct)
    {
        // Un escenario proyecta toda la empresa: quien sólo ve algunas sucursales no lo consulta.
        if (c.Alcance.Restringido) return Result.Failure<PresupuestoElegido>(ScenarioErrors.ScopeRestricted);
        var e = await db.BudgetScenarios.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == id && x.Year == anio && !x.IsDeleted, ct);
        if (e is null) return Result.Failure<PresupuestoElegido>(ScenarioErrors.NotFound);
        var lineas = (await db.BudgetScenarioLines.AsNoTracking().Where(l => l.ScenarioId == e.Id && !l.IsDeleted).ToListAsync(ct))
            .Where(l => Entra(l.AccountId) && (c.SucursalId is null || l.BranchId == c.SucursalId) && (c.CentroDeCostoId is null || l.CostCenterId == c.CentroDeCostoId)).ToList();
        var pendientes = lineas.Count(l => l.Pending);
        return Result.Success(new PresupuestoElegido($"Escenario {e.Name}",
            $"Escenario «{e.Name}»: es una proyección, no un presupuesto{(pendientes > 0 ? $"; {pendientes} {(pendientes == 1 ? "cuenta está" : "cuentas están")} por revisar" : string.Empty)}.",
            lineas.SelectMany(l => l.Current.Select((v, i) => new LineaPresupuestada(l.AccountId, l.BranchId, l.CostCenterId, i + 1, v))).Where(l => l.Amount != 0m).ToList())
        {
            ScenarioId = e.Id, Explicaciones = Unir(lineas.Select(l => (l.AccountId, l.Explanation))),
        });
    }

    private static Dictionary<int, string> Unir(IEnumerable<(int Cuenta, string Texto)> textos) =>
        textos.Where(t => !string.IsNullOrWhiteSpace(t.Texto)).GroupBy(t => t.Cuenta).ToDictionary(g => g.Key, g => string.Join(" · ", g.Select(t => t.Texto).Distinct()));

    // --------------------------------------------------------------------------------------------------------------------- lo ejecutado --

    /// <summary>Lo del libro que se compara con <paramref name="lineas"/>, y lo de la apertura si se pide.</summary>
    public async Task<(List<MovimientoDelMes> Libro, List<MovimientoDelMes> Apertura)> EjecutadoAsync(IEnumerable<LineaPresupuestada> lineas, bool conApertura, CancellationToken ct)
    {
        var alcances = FuenteDeEjecucion.Alcances(lineas);
        // La caja, los bancos o la cartera se mueven todos los días: sin presupuesto no son ejecución de nada.
        bool SeEjecuta(MovimientoDelMes m) => alcances.ContainsKey(m.AccountId) || HistoriaParaProyectar.EsDeResultado(plan.PorId(m.AccountId)?.Code ?? string.Empty);
        var libro = (await FuenteDeEjecucion.MovimientosAsync(db, c, ct)).Where(m => SeEjecuta(m) && FuenteDeEjecucion.EntraEnElEjecutado(alcances, m)).ToList();
        var apertura = conApertura ? (await FuenteDeEjecucion.AperturaAsync(db, c, ct)).Where(m => FuenteDeEjecucion.EntraEnElEjecutado(alcances, m)).ToList() : [];
        return (libro, apertura);
    }

    public decimal Neto(MovimientoDelMes m) => m.Neto(plan.PorId(m.AccountId)?.Nature ?? AccountNature.Debit);

    /// <summary>Cada cuenta con lo suyo y lo de las que cuelgan de ella.</summary>
    public Dictionary<int, CifrasDeCuenta> Subir(IReadOnlyDictionary<int, CifrasDeCuenta> porCuenta, int otras)
    {
        var total = new Dictionary<int, CifrasDeCuenta>();
        foreach (var (id, cifras) in porCuenta)
        {
            En(total, id, otras).Sumar(cifras, 1m);
            if (plan.PorId(id) is not { } cuenta) continue;
            foreach (var superior in plan.Ancestros(cuenta)) En(total, superior.Id, otras).Sumar(cifras, FuenteDeEjecucion.Signo(cuenta, superior));
        }
        return total;
    }

    public static CifrasDeCuenta En(Dictionary<int, CifrasDeCuenta> d, int cuenta, int otras) => d.TryGetValue(cuenta, out var v) ? v : d[cuenta] = new CifrasDeCuenta(otras);
}
