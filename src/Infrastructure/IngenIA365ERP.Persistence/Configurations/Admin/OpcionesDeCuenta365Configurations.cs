using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IngenIA365ERP.Persistence.Configurations.Admin;

// Feature 039 (data-model.md, «M1 · ERP»): lo que la plataforma decide de Cuenta365, en la base administrativa.

/// <summary><c>ADM_ChannelOptionAvailability</c>: una fila por cooperativa y opción.</summary>
public class ChannelOptionAvailabilityConfiguration : IEntityTypeConfiguration<ChannelOptionAvailability>
{
    public void Configure(EntityTypeBuilder<ChannelOptionAvailability> builder)
    {
        builder.ToTable("ADM_ChannelOptionAvailability");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).UseIdentityColumn();
        builder.HasIndex(e => e.PublicId).IsUnique();
        builder.Property(e => e.OptionCode).HasMaxLength(40).IsRequired();
        builder.Property(e => e.ChangedBy).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Reason).HasMaxLength(500).IsRequired();
        builder.HasIndex(e => new { e.TenantId, e.OptionCode })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UX_ADM_ChannelOptionAvailability_Tenant_Option");
        builder.Property(e => e.RowVersion).IsRowVersion();
        builder.HasQueryFilter(e => !e.IsDeleted);
    }
}

/// <summary><c>ADM_ChannelPlatformOptions</c>: los enlaces, páginas y funciones de las zonas pública y personal.</summary>
public class ChannelPlatformOptionConfiguration : IEntityTypeConfiguration<ChannelPlatformOption>
{
    public void Configure(EntityTypeBuilder<ChannelPlatformOption> builder)
    {
        builder.ToTable("ADM_ChannelPlatformOptions");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).UseIdentityColumn();
        builder.HasIndex(e => e.PublicId).IsUnique();
        builder.Property(e => e.Zone).HasConversion<int>();
        builder.Property(e => e.Kind).HasConversion<int>();
        builder.Property(e => e.Code).HasMaxLength(40);
        builder.HasIndex(e => new { e.Zone, e.Code })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0 AND [Code] IS NOT NULL")
            .HasDatabaseName("UX_ADM_ChannelPlatformOptions_Zone_Code");
        builder.Property(e => e.Name).HasMaxLength(OpcionPropia.MaximoDelNombre).IsRequired();
        builder.Property(e => e.Icon).HasMaxLength(30).IsRequired();
        builder.Property(e => e.Url).HasMaxLength(OpcionPropia.MaximoDelEnlace);
        builder.HasIndex(e => new { e.Zone, e.SortOrder }).HasDatabaseName("IX_ADM_ChannelPlatformOptions_Zone_Order");
        builder.Property(e => e.RowVersion).IsRowVersion();
        builder.HasQueryFilter(e => !e.IsDeleted);
    }
}

/// <summary><c>ADM_ChannelPlatformLegalTexts</c> (M2): una fila por tipo y versión publicada; nunca se edita.</summary>
public class ChannelPlatformLegalTextConfiguration : IEntityTypeConfiguration<ChannelPlatformLegalText>
{
    public void Configure(EntityTypeBuilder<ChannelPlatformLegalText> builder)
    {
        builder.ToTable("ADM_ChannelPlatformLegalTexts");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).UseIdentityColumn();
        builder.HasIndex(e => e.PublicId).IsUnique();
        builder.Property(e => e.Kind).HasConversion<int>();
        builder.Property(e => e.Content).IsRequired();
        builder.Property(e => e.PublishedBy).HasMaxLength(150).IsRequired();
        builder.HasIndex(e => new { e.Kind, e.Version }).IsUnique().HasDatabaseName("UK_ADM_ChannelPlatformLegalTexts_Kind_Version");
        builder.Property(e => e.RowVersion).IsRowVersion();
        builder.HasQueryFilter(e => !e.IsDeleted);
    }
}
