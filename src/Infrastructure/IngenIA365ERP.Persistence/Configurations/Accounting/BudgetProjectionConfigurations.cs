using System.Globalization;
using IngenIA365ERP.Domain.Entities.Accounting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace IngenIA365ERP.Persistence.Configurations.Accounting;

// Feature 042: proyección, responsables, explicaciones y vistas del presupuesto.

/// <summary>Los doce meses en una sola columna, separados por punto y coma y con punto decimal: siempre se leen y se escriben juntos.</summary>
internal static class DoceMeses
{
    private const int Largo = 300;

    private static readonly ValueConverter<decimal[], string> Convertidor = new(v => Escribir(v), t => Leer(t));
    private static readonly ValueComparer<decimal[]> Comparador = new((a, b) => (a ?? Array.Empty<decimal>()).SequenceEqual(b ?? Array.Empty<decimal>()),
        v => v.Aggregate(0, (h, x) => HashCode.Combine(h, x)), v => v.ToArray());

    public static void EnDoceMeses(this PropertyBuilder<decimal[]> propiedad) => propiedad.HasConversion(Convertidor, Comparador).HasMaxLength(Largo);
    public static void EnDoceMesesOpcional(this PropertyBuilder<decimal[]?> propiedad) => propiedad.HasConversion(Convertidor!, Comparador!).HasMaxLength(Largo);

    private static string Escribir(decimal[] v) => string.Join(';', v.Select(x => x.ToString("0.####", CultureInfo.InvariantCulture)));
    private static decimal[] Leer(string t) => t.Split(';').Select(x => decimal.Parse(x, NumberStyles.Number, CultureInfo.InvariantCulture)).ToArray();
}

public class BudgetHistoryConfiguration : IEntityTypeConfiguration<BudgetHistory>
{
    public void Configure(EntityTypeBuilder<BudgetHistory> builder)
    {
        builder.ToTable("ACC_BudgetHistory");
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => e.PublicId).IsUnique().HasDatabaseName("UK_ACC_BudgetHistory_PublicId");
        builder.Property(e => e.Amount).HasPrecision(18, 2);
        builder.Property(e => e.FileName).HasMaxLength(260).IsRequired();
        builder.HasIndex(e => new { e.Year, e.AccountId, e.BranchId, e.CostCenterId, e.Month }).IsUnique().HasDatabaseName("UK_ACC_BudgetHistory_Key").HasFilter("[IsDeleted] = 0");
        builder.HasOne(e => e.Account).WithMany().HasForeignKey(e => e.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.Branch).WithMany().HasForeignKey(e => e.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.CostCenter).WithMany().HasForeignKey(e => e.CostCenterId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class BudgetScenarioConfiguration : IEntityTypeConfiguration<BudgetScenario>
{
    public void Configure(EntityTypeBuilder<BudgetScenario> builder)
    {
        builder.ToTable("ACC_BudgetScenarios");
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => e.PublicId).IsUnique().HasDatabaseName("UK_ACC_BudgetScenarios_PublicId");
        builder.Property(e => e.Name).HasMaxLength(80).IsRequired();
        builder.Property(e => e.Notes).HasMaxLength(500);
        builder.Property(e => e.Detail).HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.ExcludedMonths).HasMaxLength(500).IsRequired();
        builder.Property(e => e.ExcludedVouchers).HasMaxLength(2000).IsRequired();
        builder.Property(e => e.ConvertedBy).HasMaxLength(100);
        builder.HasIndex(e => new { e.Year, e.Name }).IsUnique().HasDatabaseName("UK_ACC_BudgetScenarios_Year_Name").HasFilter("[IsDeleted] = 0");
        builder.HasMany(e => e.Assumptions).WithOne(a => a.Scenario).HasForeignKey(a => a.ScenarioId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(e => e.Rules).WithOne(r => r.Scenario).HasForeignKey(r => r.ScenarioId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(e => e.Lines).WithOne(l => l.Scenario).HasForeignKey(l => l.ScenarioId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class BudgetScenarioLineConfiguration : IEntityTypeConfiguration<BudgetScenarioLine>
{
    public void Configure(EntityTypeBuilder<BudgetScenarioLine> builder)
    {
        builder.ToTable("ACC_BudgetScenarioLines");
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => e.PublicId).IsUnique().HasDatabaseName("UK_ACC_BudgetScenarioLines_PublicId");
        builder.Property(e => e.Calculated).EnDoceMeses();
        builder.Property(e => e.Manual).EnDoceMesesOpcional();
        builder.Property(e => e.BaseAmount).HasPrecision(18, 2);
        builder.Property(e => e.Explanation).HasMaxLength(1000).IsRequired();
        builder.Ignore(e => e.Current);
        builder.Ignore(e => e.Pending);
        builder.HasIndex(e => new { e.ScenarioId, e.AccountId, e.BranchId, e.CostCenterId }).IsUnique().HasDatabaseName("UK_ACC_BudgetScenarioLines_Key").HasFilter("[IsDeleted] = 0");
        builder.HasOne(e => e.Account).WithMany().HasForeignKey(e => e.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.Branch).WithMany().HasForeignKey(e => e.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.CostCenter).WithMany().HasForeignKey(e => e.CostCenterId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class BudgetAssumptionConfiguration : IEntityTypeConfiguration<BudgetAssumption>
{
    public void Configure(EntityTypeBuilder<BudgetAssumption> builder)
    {
        builder.ToTable("ACC_BudgetAssumptions");
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => e.PublicId).IsUnique().HasDatabaseName("UK_ACC_BudgetAssumptions_PublicId");
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.BaseValue).HasPrecision(18, 4);
        builder.Property(e => e.Value).HasPrecision(18, 4);
        builder.Property(e => e.Source).HasMaxLength(200);
        builder.Ignore(e => e.Increase);
        builder.HasIndex(e => new { e.ScenarioId, e.Kind }).IsUnique().HasDatabaseName("UK_ACC_BudgetAssumptions_Kind").HasFilter("[IsDeleted] = 0");
    }
}

public class BudgetRuleConfiguration : IEntityTypeConfiguration<BudgetRule>
{
    public void Configure(EntityTypeBuilder<BudgetRule> builder)
    {
        builder.ToTable("ACC_BudgetRules");
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => e.PublicId).IsUnique().HasDatabaseName("UK_ACC_BudgetRules_PublicId");
        builder.Property(e => e.AccountPrefix).HasMaxLength(20).IsRequired();
        builder.Property(e => e.Method).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Factor).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.ExtraPercent).HasPrecision(9, 4);
        builder.Property(e => e.Spread).HasConversion<string>().HasMaxLength(12);
        builder.Property(e => e.SpreadPercents).EnDoceMesesOpcional();
        builder.Property(e => e.FixedAmount).HasPrecision(18, 2);
        builder.Property(e => e.YearWeights).HasMaxLength(300).IsRequired();
        builder.HasOne(e => e.Branch).WithMany().HasForeignKey(e => e.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.CostCenter).WithMany().HasForeignKey(e => e.CostCenterId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class BudgetOwnerConfiguration : IEntityTypeConfiguration<BudgetOwner>
{
    public void Configure(EntityTypeBuilder<BudgetOwner> builder)
    {
        builder.ToTable("ACC_BudgetOwners");
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => e.PublicId).IsUnique().HasDatabaseName("UK_ACC_BudgetOwners_PublicId");
        builder.Property(e => e.UserEmail).HasMaxLength(256).IsRequired();
        builder.Property(e => e.AccountPrefix).HasMaxLength(20).IsRequired();
        builder.HasOne(e => e.Branch).WithMany().HasForeignKey(e => e.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.CostCenter).WithMany().HasForeignKey(e => e.CostCenterId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class BudgetNoteConfiguration : IEntityTypeConfiguration<BudgetNote>
{
    public void Configure(EntityTypeBuilder<BudgetNote> builder)
    {
        builder.ToTable("ACC_BudgetNotes");
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => e.PublicId).IsUnique().HasDatabaseName("UK_ACC_BudgetNotes_PublicId");
        builder.Property(e => e.Text).HasMaxLength(500).IsRequired();
        builder.HasIndex(e => new { e.Year, e.Month, e.AccountId }).HasDatabaseName("IX_ACC_BudgetNotes_Period_Account");
        builder.HasOne(e => e.Account).WithMany().HasForeignKey(e => e.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.Branch).WithMany().HasForeignKey(e => e.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.CostCenter).WithMany().HasForeignKey(e => e.CostCenterId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ReportViewConfiguration : IEntityTypeConfiguration<ReportView>
{
    public void Configure(EntityTypeBuilder<ReportView> builder)
    {
        builder.ToTable("ACC_ReportViews");
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => e.PublicId).IsUnique().HasDatabaseName("UK_ACC_ReportViews_PublicId");
        builder.Property(e => e.ReportKey).HasMaxLength(60).IsRequired();
        builder.Property(e => e.Name).HasMaxLength(80).IsRequired();
        builder.Property(e => e.OwnerEmail).HasMaxLength(256).IsRequired();
        builder.Property(e => e.Settings).HasMaxLength(2000).IsRequired();
        builder.HasIndex(e => new { e.ReportKey, e.OwnerEmail, e.Name }).IsUnique().HasDatabaseName("UK_ACC_ReportViews_Owner_Name").HasFilter("[IsDeleted] = 0");
    }
}
