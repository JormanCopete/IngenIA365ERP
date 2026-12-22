using IngenIA365ERP.Application.Inventory.Purchasing;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Inventory.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IngenIA365ERP.Persistence.Configurations.Inventory.Purchasing;

/// <summary>
/// <c>INV_PriorSupplierInvoices</c> (feature 039): única por proveedor, prefijo y número entre las vivas; el nombre del índice lo conoce
/// <see cref="ErroresDeFacturaAnterior"/>, que traduce la carrera entre dos usuarios.
/// </summary>
public class PriorSupplierInvoiceConfiguration : IEntityTypeConfiguration<PriorSupplierInvoice>
{
    public void Configure(EntityTypeBuilder<PriorSupplierInvoice> builder)
    {
        builder.ComoEntidadDeInventario("INV_PriorSupplierInvoices");
        builder.Property(e => e.SupplierPrefix).HasMaxLength(SupplierInvoiceDetail.LargoDelPrefijo).IsRequired();
        builder.Property(e => e.SupplierNumber).HasMaxLength(SupplierInvoiceDetail.LargoDelNumero).IsRequired();
        builder.Property(e => e.Cufe).HasMaxLength(SupplierInvoiceDetail.LargoDelCufe);
        builder.Property(e => e.CrossDocumentNumber).HasMaxLength(PriorSupplierInvoice.LargoDelCruce).IsRequired();
        builder.Property(e => e.Notes).HasMaxLength(500);
        builder.Property(e => e.Subtotal).Monto().IsRequired();
        builder.Property(e => e.DiscountTotal).Monto().IsRequired();
        builder.Property(e => e.TaxTotal).Monto().IsRequired();
        builder.Property(e => e.WithholdingTotal).Monto().IsRequired();
        builder.Property(e => e.Total).Monto().IsRequired();
        builder.Property(e => e.AmountDue).Monto().IsRequired();
        builder.Ignore(e => e.NumeroVisible);

        builder.HasOne<Person>().WithMany().HasForeignKey(e => e.SupplierPersonId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Lines).WithOne(l => l.Invoice).HasForeignKey(l => l.PriorSupplierInvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.SupplierPersonId, e.SupplierPrefix, e.SupplierNumber }).IsUnique().HasFilter("[IsDeleted] = 0")
            .HasDatabaseName(ErroresDeFacturaAnterior.IndiceDelNumero);
        builder.HasIndex(e => e.Cufe).IsUnique().HasFilter("[Cufe] IS NOT NULL AND [IsDeleted] = 0").HasDatabaseName(ErroresDeFacturaAnterior.IndiceDelCufe);
    }
}
