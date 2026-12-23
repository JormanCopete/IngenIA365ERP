using FluentValidation;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using MediatR;

namespace IngenIA365ERP.Application.Accounting.Budgets.Reports;

/// <summary>Los ocho informes del presupuesto (feature 042, plan §6), por el nombre de su ruta. (nuevo)</summary>
public static class VistasDePresupuesto
{
    public const string Ejecucion = "execution", MesAMes = "monthly", Desviaciones = "deviations", Cierre = "forecast", AniosAnteriores = "previous-years",
        PorDimension = "by-dimension", Comparativo = "comparison", Aprobado = "approved";

    private const string Ubicacion = "Contabilidad › Presupuesto";
    private static readonly VistaContable DelPeriodo = new(Ubicacion) { ConNotaDeSignos = false };
    private static readonly VistaContable DelAnio = new(Ubicacion) { Acumulable = false, ConNotaDeSignos = false };

    public sealed record Vista(string Clave, string Nombre, string Responde, VistaContable Presentacion);

    public static IReadOnlyList<Vista> Todas { get; } =
    [
        new(Ejecucion, "Ejecución presupuestal", "¿Cómo vamos? Lo presupuestado contra lo ejecutado de un mes, un trimestre, un rango o el acumulado del año.",
            DelPeriodo with { Comparacion = ModoDeComparacion.PorFila, Medida = ColumnasDePresupuesto.NombreDeEjecutado }),
        new(MesAMes, "Ejecución mes a mes", "Los meses en columnas, con lo ejecutado, lo presupuestado o la diferencia.", DelPeriodo),
        new(Desviaciones, "Desviaciones", "¿Qué se salió? Las cuentas que pasan los límites, de la mayor diferencia a la menor, con su explicación.", DelPeriodo),
        new(Cierre, "Proyección de cierre", "¿Cómo terminamos el año? Lo ejecutado más lo que falta, según el presupuesto o según la tendencia.", DelAnio),
        new(AniosAnteriores, "Presupuesto contra años anteriores", "El presupuesto del año al lado de lo ejecutado en los años anteriores.", DelAnio),
        new(PorDimension, "Por sucursal o centro de costo", "Una columna por cada sucursal o centro, con el total.", DelPeriodo),
        new(Comparativo, "Comparativo de versiones y escenarios", "Qué cambió entre dos versiones, o entre una versión y un escenario, cuánto y por qué.", DelAnio),
        new(Aprobado, "Presupuesto aprobado", "El documento para el consejo: el presupuesto del año, sus supuestos y las firmas.", DelAnio),
    ];

    public static Vista? Buscar(string? clave) => Todas.FirstOrDefault(v => string.Equals(v.Clave, clave, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Lo propio de los informes del presupuesto, además de los filtros comunes.</summary>
public sealed record OpcionesDelInforme
{
    public const string Todas = "all", ConPresupuesto = "budgeted", Desviadas = "deviated", SinMovimiento = "no-movement", SinPresupuesto = "unbudgeted";
    public const string Ejecutado = "executed", Presupuestado = "budget", Diferencia = "variance";
    public const string Sucursal = "branch", Centro = "cost-center";
    public const string PresupuestoRestante = "remaining", Tendencia = "trend";

    /// <summary>Número de versión o identificador de un escenario; nulo: la vigente.</summary>
    public string? Version { get; init; }
    /// <summary>Con qué se compara en el comparativo; nulo: la versión anterior.</summary>
    public string? Against { get; init; }
    public string? Show { get; init; }
    /// <summary>H7: suma lo ejecutado en el año antes de entrar al ERP, que está en la apertura.</summary>
    public bool IncludeOpening { get; init; }
    public string? Measure { get; init; }
    public string? By { get; init; }
    public string? ClosingMethod { get; init; }
    public int? Years { get; init; }
    public decimal? MinPercent { get; init; }
    public decimal? MinAmount { get; init; }
}

public sealed record BudgetReportQuery(string Vista, OpcionesDelInforme Opciones, FiltrosDeInforme Filtros) : IRequest<Result<TablaExportable>>
{
    /// <summary>
    /// El informe con la presentación común. Un presupuesto va por meses completos: el rango se lleva al primer y al último día de sus meses antes de
    /// presentarlo, para que el encabezado diga lo mismo que se sumó. Al comparar con otro año se usa la versión vigente de ese año.
    /// </summary>
    public static PresentedReportQuery Presentado(VistasDePresupuesto.Vista vista, OpcionesDelInforme opciones, FiltrosDeInforme filtros, DateOnly hoy)
    {
        var (desde, hasta) = (filtros.Desde(hoy), filtros.Hasta(hoy));
        var f = filtros with
        {
            From = new DateOnly(desde.Year, desde.Month, 1), To = new DateOnly(hasta.Year, hasta.Month, DateTime.DaysInMonth(hasta.Year, hasta.Month)),
            Person = null, CrossDocument = null, VoucherType = null, Origin = null, User = null, WithThirdParties = false,
        };
        return new(vista.Presentacion, f, x => new BudgetReportQuery(vista.Clave, x.To!.Value.Year == f.To.Value.Year ? opciones : opciones with { Version = null }, x));
    }
}

public sealed class BudgetReportQueryValidator : AbstractValidator<BudgetReportQuery>
{
    private static readonly HashSet<string> Formatos = new(StringComparer.OrdinalIgnoreCase) { "json", "xlsx", "pdf", "docx" };
    public const int MaximoDeAnios = 5;

    public BudgetReportQueryValidator()
    {
        RuleFor(x => x.Vista).Must(v => VistasDePresupuesto.Buscar(v) is not null).WithMessage("Ese informe de presupuesto no existe.");
        RuleFor(x => x.Filtros).NotNull();
        RuleFor(x => x.Opciones).NotNull();
        RuleFor(x => x.Filtros.Level).InclusiveBetween(1, 6).When(x => x.Filtros?.Level is not null);
        RuleFor(x => x.Filtros.Format).Must(f => Formatos.Contains(f!)).When(x => !string.IsNullOrWhiteSpace(x.Filtros?.Format)).WithMessage("El formato es json, xlsx, pdf o docx.");
        RuleFor(x => x.Filtros).Must(f => f.From is not { } d || f.To is not { } h || d.Year == h.Year).When(x => x.Filtros is not null)
            .WithMessage("Un informe de presupuesto es de un solo año: elija fechas del mismo año.");
        Uno(x => x.Opciones.Show, "Las cuentas a mostrar son all, budgeted, deviated, no-movement o unbudgeted.",
            OpcionesDelInforme.Todas, OpcionesDelInforme.ConPresupuesto, OpcionesDelInforme.Desviadas, OpcionesDelInforme.SinMovimiento, OpcionesDelInforme.SinPresupuesto);
        Uno(x => x.Opciones.Measure, "La cifra es executed, budget o variance.", OpcionesDelInforme.Ejecutado, OpcionesDelInforme.Presupuestado, OpcionesDelInforme.Diferencia);
        Uno(x => x.Opciones.By, "Las columnas van por branch o cost-center.", OpcionesDelInforme.Sucursal, OpcionesDelInforme.Centro);
        Uno(x => x.Opciones.ClosingMethod, "El cierre se proyecta con remaining o trend.", OpcionesDelInforme.PresupuestoRestante, OpcionesDelInforme.Tendencia);
        RuleFor(x => x.Opciones.Years).InclusiveBetween(1, MaximoDeAnios).When(x => x.Opciones?.Years is not null);
        RuleFor(x => x.Opciones.MinPercent).GreaterThanOrEqualTo(0m).When(x => x.Opciones?.MinPercent is not null);
        RuleFor(x => x.Opciones.MinAmount).GreaterThanOrEqualTo(0m).When(x => x.Opciones?.MinAmount is not null);
    }

    private void Uno(System.Linq.Expressions.Expression<Func<BudgetReportQuery, string?>> campo, string mensaje, params string[] valores) =>
        RuleFor(campo).Must(v => string.IsNullOrWhiteSpace(v) || valores.Contains(v)).When(x => x.Opciones is not null).WithMessage(mensaje);
}

// ------------------------------------------------------------------------------------------------------------------------------------- catálogo --

public sealed record BudgetReportColumnDto(string Key, string Name, bool ByDefault);
public sealed record BudgetReportDto(string Key, string Name, string Description, IReadOnlyList<BudgetReportColumnDto> Columns);

/// <summary>Los informes y las columnas que se pueden elegir en cada uno: la pantalla no los repite.</summary>
public sealed record ListBudgetReportsQuery : IRequest<Result<IReadOnlyList<BudgetReportDto>>>;

public sealed class ListBudgetReportsQueryHandler : IRequestHandler<ListBudgetReportsQuery, Result<IReadOnlyList<BudgetReportDto>>>
{
    public Task<Result<IReadOnlyList<BudgetReportDto>>> Handle(ListBudgetReportsQuery request, CancellationToken ct) =>
        Task.FromResult(Result.Success<IReadOnlyList<BudgetReportDto>>(VistasDePresupuesto.Todas.Select(v => new BudgetReportDto(v.Clave, v.Nombre, v.Responde,
            ColumnasDePresupuesto.De(v.Clave).Select(c => new BudgetReportColumnDto(c.Clave, c.Nombre, c.PorDefecto)).ToList())).ToList()));
}
