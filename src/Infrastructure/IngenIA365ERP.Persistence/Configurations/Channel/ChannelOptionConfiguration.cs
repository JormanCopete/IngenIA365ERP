using IngenIA365ERP.Domain.Entities.Channel;
using IngenIA365ERP.Domain.Platform;
using IngenIA365ERP.Persistence.Configurations.Receipts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IngenIA365ERP.Persistence.Configurations.Channel;

/// <summary><c>CDG_ChannelOptions</c> (feature 039): una fila viva por opción del catálogo; las propias no llevan código.</summary>
public class ChannelOptionConfiguration : IEntityTypeConfiguration<ChannelOption>
{
    public const string Tabla = "CDG_ChannelOptions";

    public void Configure(EntityTypeBuilder<ChannelOption> builder)
    {
        builder.ComoEntidadDeRecaudo(Tabla);
        builder.Property(e => e.Code).HasMaxLength(40);
        builder.Property(e => e.Kind).HasConversion<int>();
        builder.Property(e => e.Name).HasMaxLength(OpcionPropia.MaximoDelNombre);
        builder.Property(e => e.Icon).HasMaxLength(30);
        builder.Property(e => e.Url).HasMaxLength(OpcionPropia.MaximoDelEnlace);
        builder.HasIndex(e => e.Code)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0 AND [Code] IS NOT NULL")
            .HasDatabaseName($"UK_{Tabla}_Code");
    }
}
