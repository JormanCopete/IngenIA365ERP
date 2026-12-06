using IngenIA365ERP.Domain.Common;

namespace IngenIA365ERP.Domain.Entities.Adjustments;

/// <summary>
/// <c>AJU_AdjustmentReasons</c> (feature 035, D3): los motivos de ajuste de la cooperativa. Un motivo propone la cuenta contable de la contrapartida (la persona
/// la cambia sólo con <c>Lending.Adjustments.FreeAccount</c>) y puede exigir soporte. Su código sigue la regla de los catálogos (<c>CodigoDeCatalogo</c>). (nuevo)
/// </summary>
public class AdjustmentReason : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>La cuenta contable que propone para las líneas contables (<c>ACC_ChartOfAccounts</c>, de movimiento y habilitada para Ajustes).</summary>
    public int? ProposedAccountId { get; set; }

    /// <summary>La nota con este motivo exige soporte aunque no alcance <c>Ajustes.SoporteDesdeMonto</c>.</summary>
    public bool RequiresSupport { get; set; }

    public bool IsActive { get; set; } = true;
}
