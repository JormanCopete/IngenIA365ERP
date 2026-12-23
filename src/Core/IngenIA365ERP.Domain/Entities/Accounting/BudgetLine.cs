using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Domain.Entities.Accounting;

/// <summary>Valor presupuestado de una cuenta de movimiento en un mes, opcionalmente por sucursal y centro de costo.</summary>
public class BudgetLine : AuditableEntity
{
    public int BudgetId { get; set; }
    public Budget? Budget { get; set; }
    public int AccountId { get; set; }
    public ChartOfAccount? Account { get; set; }
    public int? BranchId { get; set; }
    public Branch? Branch { get; set; }
    public int? CostCenterId { get; set; }
    public CostCenter? CostCenter { get; set; }
    public byte Month { get; set; }
    public decimal Amount { get; set; }

    /// <summary>De dónde salió el valor (feature 042). Nulo en lo guardado antes de la 042.</summary>
    public BudgetLineOrigin? Origin { get; set; }

    /// <summary>La línea del escenario de donde salió, con su explicación; nulo si no vino de una proyección.</summary>
    public int? ScenarioLineId { get; set; }
    public BudgetScenarioLine? ScenarioLine { get; set; }
}
