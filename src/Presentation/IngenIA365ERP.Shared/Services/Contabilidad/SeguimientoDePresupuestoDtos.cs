namespace IngenIA365ERP.Shared.Services.Contabilidad;

// Feature 042, P3 y P4: informes, vistas guardadas, explicaciones, responsables y configuración del presupuesto.

public sealed record ColumnaDeInformeDto(string Key, string Name, bool ByDefault);
public sealed record InformeDePresupuestoDto(string Key, string Name, string Description, IReadOnlyList<ColumnaDeInformeDto> Columns);
public sealed record VistaDelPresupuestoDto(Guid PublicId, string Name, string Settings, bool IsShared, string OwnerEmail, bool Mine);
public sealed record ExplicacionDto(Guid PublicId, int Month, string Text, string? BranchName, string? CostCenterName, string? CreatedBy, DateTime CreatedAt, bool Mine);
public sealed record ResponsableDto(Guid PublicId, string UserEmail, string AccountPrefix, string? AccountName, Guid? BranchPublicId, string? BranchName, Guid? CostCenterPublicId, string? CostCenterName);
/// <summary><c>MyAccounts</c>: las cuentas de quien consulta si es responsable de un área; vacío: trabaja sobre todas.</summary>
public sealed record ConfiguracionDelPresupuestoDto(bool UsesOwners, bool RequiresOtherApprover, IReadOnlyList<string> MyAccounts, decimal WarningPercent, decimal DeviationPercent, decimal MinimumAmount);
