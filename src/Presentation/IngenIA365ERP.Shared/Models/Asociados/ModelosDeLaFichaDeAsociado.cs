namespace IngenIA365ERP.Shared.Models.Asociados;

// Los modelos de la lista y la ficha de Asociados › Registro (RegistroAsociado.razor). Feature 039: salieron de la pantalla sin cambios.

internal sealed class AssociateRow
{
    public Guid PublicId { get; set; }
    public Guid PersonPublicId { get; set; }
    public string IdentificationNumber { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Mobile { get; set; }
    public string? CityName { get; set; }
    public DateOnly? JoinDate { get; set; }
    public string? Status { get; set; }
    public decimal ContributionRate { get; set; }
    public decimal ExternalSalary { get; set; }
    public string? ExternalEmployerName { get; set; }
}

internal sealed class AssociateEditDto
{
    public Guid PublicId { get; set; }
    /// <summary>Feature 029 (FR-010): la versión de la afiliación que se leyó.</summary>
    public string? Version { get; set; }
    public Guid PersonPublicId { get; set; }
    public string PersonName { get; set; } = "";
    public string IdentificationNumber { get; set; } = "";
    public DateOnly? JoinDate { get; set; }
    public decimal ContributionRate { get; set; }
    public Guid? EmployerCompanyPublicId { get; set; }
    public Guid? BranchPublicId { get; set; }
    public Guid? SectionPublicId { get; set; }
    public string? Status { get; set; }
    public string? CategoryRating { get; set; }
    public Guid? CommitteePublicId { get; set; }
    public Guid? AssociateGroupPublicId { get; set; }
    public string? AssociateClass { get; set; }
    public string? PaymentType { get; set; }
    public decimal ContributionPledged { get; set; }
    public string? ExternalEmployerName { get; set; }
    public DateOnly? ExternalEmploymentStartDate { get; set; }
    public decimal ExternalSalary { get; set; }
    public string? ExternalSalaryType { get; set; }
    public decimal ExternalSeverance { get; set; }
    public string? ExternalSeveranceFund { get; set; }
    public Guid? DepositBankPublicId { get; set; }
    public string? DepositBankAccountNumber { get; set; }
    public string? DepositBankAccountType { get; set; }
    public string? SpouseEmployer { get; set; }
    public decimal SpouseSalary { get; set; }
    public string? SpousePosition { get; set; }
    public string? SpouseProfession { get; set; }
    // 2026-12-09: la historia del retiro y si hoy está retirado (la regla de la ficha, del servidor).
    public DateOnly? WithdrawalDate { get; set; }
    public string? WithdrawalReasonName { get; set; }
    public DateOnly? RejoinDate { get; set; }
    public bool IsWithdrawn { get; set; }
}

/// <summary>El retiro de la ficha abierta: si hoy está retirado, desde cuándo, por qué y el último reingreso (2026-12-09).</summary>
internal sealed record EstadoDeRetiro(bool Retirado, DateOnly? Fecha, string? Motivo, DateOnly? Reingreso)
{
    public static readonly EstadoDeRetiro Ninguno = new(false, null, null, null);
}

internal sealed class AssociateModel
{
    public DateTime? JoinDateDt { get; set; }
    public decimal ContributionRate { get; set; }
    public Guid? EmployerCompanyPublicId { get; set; }
    public Guid? BranchPublicId { get; set; }
    public Guid? SectionPublicId { get; set; }
    public Guid? CommitteePublicId { get; set; }
    public Guid? AssociateGroupPublicId { get; set; }
    public string? CategoryRating { get; set; }
    public string? AssociateClass { get; set; }
    public string? PaymentType { get; set; }
    public decimal ContributionPledged { get; set; }
    public string? Status { get; set; } = "A";
    public string? ExternalEmployerName { get; set; }
    public DateTime? ExternalEmploymentStartDateDt { get; set; }
    public decimal ExternalSalary { get; set; }
    public string? ExternalSalaryType { get; set; }
    public decimal ExternalSeverance { get; set; }
    public string? ExternalSeveranceFund { get; set; }
    public Guid? DepositBankPublicId { get; set; }
    public string? DepositBankAccountNumber { get; set; }
    public string? DepositBankAccountType { get; set; }
    public string? SpouseEmployer { get; set; }
    public decimal SpouseSalary { get; set; }
    public string? SpousePosition { get; set; }
    public string? SpouseProfession { get; set; }
}

/// <summary><c>AssociateInput</c> del servidor; <c>PersonPublicId</c> y <c>Status</c> sólo viajan cuando aplican.</summary>
internal sealed record PayloadAfiliacionDto(
    DateOnly? JoinDate, decimal ContributionRate, Guid? EmployerCompanyPublicId, Guid? BranchPublicId,
    Guid? SectionPublicId, Guid? CommitteePublicId, Guid? AssociateGroupPublicId, string? CategoryRating, string? AssociateClass, string? PaymentType,
    decimal ContributionPledged, string? ExternalEmployerName, DateOnly? ExternalEmploymentStartDate,
    decimal ExternalSalary, string? ExternalSalaryType, decimal ExternalSeverance, string? ExternalSeveranceFund,
    Guid? DepositBankPublicId, string? DepositBankAccountNumber, string? DepositBankAccountType,
    string? SpouseEmployer, decimal SpouseSalary, string? SpousePosition, string? SpouseProfession,
    Guid? PersonPublicId = null, string? Status = null);

internal sealed record Colision(string Mensaje, bool Eliminada);

internal sealed class LookupRaw
{
    public Guid PublicId { get; set; }
    public string Name { get; set; } = "";
}

internal sealed class LookupOption
{
    public Guid? PublicId { get; set; }
    public string Name { get; set; } = "";
    public LookupOption(Guid publicId, string name) { PublicId = publicId; Name = name; }
}

internal sealed record CodeOption(string Value, string Name);
