using IngenIA365ERP.Domain.Accounting.Budgeting;
using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Domain.Entities.Accounting;

/// <summary>
/// El movimiento de una cuenta en un mes de un año anterior al ERP (feature 042, D-02). Es <b>informativo</b>: sirve para proyectar y comparar, nunca toca
/// el libro ni los estados financieros. <see cref="Month"/> nulo: sólo se tiene el total del año.
/// </summary>
public class BudgetHistory : AuditableEntity
{
    public int Year { get; set; }
    public byte? Month { get; set; }
    public int AccountId { get; set; }
    public ChartOfAccount? Account { get; set; }
    public int? BranchId { get; set; }
    public Branch? Branch { get; set; }
    public int? CostCenterId { get; set; }
    public CostCenter? CostCenter { get; set; }

    /// <summary>Por la naturaleza de la cuenta; puede ser negativo si en el mes se devolvió más de lo que se causó.</summary>
    public decimal Amount { get; set; }
    public string FileName { get; set; } = string.Empty;
}

/// <summary>
/// Una proyección del año (feature 042, plan §5.5): se ajusta y se compara con otras, y una se convierte en presupuesto. Mientras tanto no cambia nada.
/// </summary>
public class BudgetScenario : AuditableEntity
{
    public int Year { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public BudgetDetail Detail { get; set; } = BudgetDetail.Company;

    /// <summary>El primer año de historia que se mira.</summary>
    public int HistoryFromYear { get; set; }

    /// <summary>El último mes de historia que se toma del libro, por su último día: el mes en curso está a medias.</summary>
    public DateOnly HistoryUntil { get; set; }

    /// <summary>Meses atípicos que no se usan: <c>2026-03;2026-07</c>.</summary>
    public string ExcludedMonths { get; set; } = string.Empty;

    /// <summary>Comprobantes atípicos que no se usan: <c>CG-15;NM-8</c>.</summary>
    public string ExcludedVouchers { get; set; } = string.Empty;

    /// <summary>A cuántos pesos se redondea cada mes: 1 o 1.000.</summary>
    public int RoundTo { get; set; } = 1;
    public DateTime? CalculatedAt { get; set; }
    public DateTime? ConvertedAt { get; set; }
    public string? ConvertedBy { get; set; }

    /// <summary>Cuántas veces se ha escrito: quien edita manda la que leyó.</summary>
    public int Revision { get; set; }

    public ICollection<BudgetAssumption> Assumptions { get; set; } = [];
    public ICollection<BudgetRule> Rules { get; set; } = [];
    public ICollection<BudgetScenarioLine> Lines { get; set; } = [];
}

/// <summary>Lo proyectado para una cuenta, con su explicación. Lo que vale es <see cref="Current"/>: el ajuste manual si lo hay.</summary>
public class BudgetScenarioLine : AuditableEntity
{
    public int ScenarioId { get; set; }
    public BudgetScenario? Scenario { get; set; }
    public int AccountId { get; set; }
    public ChartOfAccount? Account { get; set; }
    public int? BranchId { get; set; }
    public Branch? Branch { get; set; }
    public int? CostCenterId { get; set; }
    public CostCenter? CostCenter { get; set; }

    public decimal[] Calculated { get; set; } = new decimal[MotorDeProyeccion.Meses];

    /// <summary>Lo escrito a mano; recalcular lo conserva salvo que se pida lo contrario.</summary>
    public decimal[]? Manual { get; set; }
    public decimal BaseAmount { get; set; }

    /// <summary>No se pudo calcular con lo que hay; no pasa al presupuesto hasta que alguien escriba el valor.</summary>
    public bool NeedsReview { get; set; }

    /// <summary>De dónde salió: regla, años, meses, aumento y notas.</summary>
    public string Explanation { get; set; } = string.Empty;

    public decimal[] Current => Manual ?? Calculated;
    public bool Pending => NeedsReview && Manual is null;
}

/// <summary>
/// Un supuesto del escenario. El IPC es una variación (<see cref="Value"/> en puntos porcentuales); los demás son el valor del año base y el del año
/// nuevo, en pesos. Lo que no está publicado va como estimado: el sistema no lo inventa ni lo cambia solo.
/// </summary>
public class BudgetAssumption : AuditableEntity
{
    public int ScenarioId { get; set; }
    public BudgetScenario? Scenario { get; set; }
    public BudgetFactor Kind { get; set; }
    public decimal? BaseValue { get; set; }
    public decimal Value { get; set; }
    public bool IsEstimated { get; set; }
    public string? Source { get; set; }

    /// <summary>El aumento en fracción (0,0662 = 6,62 %).</summary>
    public decimal Increase => Kind == BudgetFactor.Ipc ? Value / 100m : BaseValue is > 0m ? Value / BaseValue.Value - 1m : 0m;
}

/// <summary>Con qué método y qué aumento se proyectan unas cuentas. Sin escenario es la plantilla de la empresa para el año siguiente.</summary>
public class BudgetRule : AuditableEntity
{
    public int? ScenarioId { get; set; }
    public BudgetScenario? Scenario { get; set; }

    /// <summary>Clase, grupo, prefijo o cuenta completa.</summary>
    public string AccountPrefix { get; set; } = string.Empty;
    public int? BranchId { get; set; }
    public Branch? Branch { get; set; }
    public int? CostCenterId { get; set; }
    public CostCenter? CostCenter { get; set; }
    public MetodoDeProyeccion Method { get; set; }
    public BudgetFactor Factor { get; set; }

    /// <summary>Puntos porcentuales: el aumento mismo si no hay factor, o lo que se suma a él (IPC + 2).</summary>
    public decimal ExtraPercent { get; set; }
    public byte FromMonth { get; set; } = 1;
    public RepartoMensual Spread { get; set; } = RepartoMensual.Seasonal;
    public decimal[]? SpreadPercents { get; set; }
    public decimal? FixedAmount { get; set; }
    public byte? LastMonths { get; set; }

    /// <summary>El peso de cada año en el promedio: <c>2024:20;2025:30;2026:50</c>.</summary>
    public string YearWeights { get; set; } = string.Empty;
}
