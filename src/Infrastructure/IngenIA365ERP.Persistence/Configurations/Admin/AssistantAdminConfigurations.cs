using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Entities.Admin;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IngenIA365ERP.Persistence.Configurations.Admin;

// Feature 041 (plan §4): tarifas, ajustes por cooperativa, aceptaciones y consumo del asistente, en la base administrativa.

internal static class AssistantAdminBase
{
    public static void Base<T>(this EntityTypeBuilder<T> builder, string tabla) where T : AuditableEntity
    {
        builder.ToTable(tabla);
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).UseIdentityColumn();
        builder.HasIndex(e => e.PublicId).IsUnique();
        builder.Property(e => e.RowVersion).IsRowVersion();
        builder.HasQueryFilter(e => !e.IsDeleted);
    }
}

public class AssistantModelRateConfiguration : IEntityTypeConfiguration<AssistantModelRate>
{
    public void Configure(EntityTypeBuilder<AssistantModelRate> builder)
    {
        builder.Base("ADM_AssistantModelRates");
        builder.Property(e => e.Model).HasMaxLength(60).IsRequired();
        builder.Property(e => e.InputPerMillion).HasPrecision(18, 6);
        builder.Property(e => e.CacheWritePerMillion).HasPrecision(18, 6);
        builder.Property(e => e.CacheReadPerMillion).HasPrecision(18, 6);
        builder.Property(e => e.OutputPerMillion).HasPrecision(18, 6);
        builder.Property(e => e.LongRequestFactor).HasPrecision(9, 4);
        builder.HasIndex(e => new { e.Model, e.ValidFrom }).IsUnique().HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UX_ADM_AssistantModelRates_Model_From");
    }
}

public class AssistantTenantSettingConfiguration : IEntityTypeConfiguration<AssistantTenantSetting>
{
    public void Configure(EntityTypeBuilder<AssistantTenantSetting> builder)
    {
        builder.Base("ADM_AssistantTenantSettings");
        builder.Property(e => e.Model).HasMaxLength(60).IsRequired();
        builder.Property(e => e.HardMonthlyLimitUsd).HasPrecision(18, 2);
        builder.HasIndex(e => e.TenantId).IsUnique().HasFilter("[IsDeleted] = 0").HasDatabaseName("UX_ADM_AssistantTenantSettings_Tenant");
    }
}

public class AssistantAcceptanceConfiguration : IEntityTypeConfiguration<AssistantAcceptance>
{
    public void Configure(EntityTypeBuilder<AssistantAcceptance> builder)
    {
        builder.Base("ADM_AssistantAcceptances");
        builder.Property(e => e.TextVersion).HasMaxLength(20).IsRequired();
        builder.Property(e => e.AcceptedBy).HasMaxLength(150).IsRequired();
        builder.Property(e => e.AcceptedByRole).HasMaxLength(100).IsRequired();
        builder.Property(e => e.RegisteredBy).HasMaxLength(150).IsRequired();
        builder.HasIndex(e => new { e.TenantId, e.TextVersion }).HasDatabaseName("IX_ADM_AssistantAcceptances_Tenant_Version");
    }
}

public class AssistantUsageConfiguration : IEntityTypeConfiguration<AssistantUsage>
{
    public void Configure(EntityTypeBuilder<AssistantUsage> builder)
    {
        builder.Base("ADM_AssistantUsage");
        builder.Property(e => e.Model).HasMaxLength(60).IsRequired();
        builder.Property(e => e.CostUsd).HasPrecision(18, 8);
        builder.HasIndex(e => new { e.TenantId, e.Day, e.Model, e.Level }).IsUnique().HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UX_ADM_AssistantUsage_Tenant_Day_Model_Level");
        builder.HasIndex(e => e.Day).HasDatabaseName("IX_ADM_AssistantUsage_Day");
    }
}
