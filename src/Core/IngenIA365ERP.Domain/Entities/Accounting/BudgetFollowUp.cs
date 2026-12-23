using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Entities.Core;

namespace IngenIA365ERP.Domain.Entities.Accounting;

/// <summary>Quién responde por unas cuentas, sucursal o centro (feature 042, D-04). Sólo cuenta con <c>Presupuesto.UsaResponsables</c> encendido.</summary>
public class BudgetOwner : AuditableEntity
{
    /// <summary>El usuario, por su correo.</summary>
    public string UserEmail { get; set; } = string.Empty;

    /// <summary>Clase, grupo, prefijo o cuenta completa; vacío: todas.</summary>
    public string AccountPrefix { get; set; } = string.Empty;
    public int? BranchId { get; set; }
    public Branch? Branch { get; set; }
    public int? CostCenterId { get; set; }
    public CostCenter? CostCenter { get; set; }
}

/// <summary>Por qué se desvió una cuenta en un mes. Sale en el informe de desviaciones.</summary>
public class BudgetNote : AuditableEntity
{
    public int Year { get; set; }
    public byte Month { get; set; }
    public int AccountId { get; set; }
    public ChartOfAccount? Account { get; set; }
    public int? BranchId { get; set; }
    public Branch? Branch { get; set; }
    public int? CostCenterId { get; set; }
    public CostCenter? CostCenter { get; set; }
    public string Text { get; set; } = string.Empty;
}

/// <summary>Los filtros y columnas de un informe, con nombre. Personal, o compartida con la empresa.</summary>
public class ReportView : AuditableEntity
{
    public string ReportKey { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string OwnerEmail { get; set; } = string.Empty;
    public bool IsShared { get; set; }

    /// <summary>Los filtros como los manda la pantalla (<c>month=3&amp;level=4</c>).</summary>
    public string Settings { get; set; } = string.Empty;
}
