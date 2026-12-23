using IngenIA365ERP.Domain.Entities.Core.Taxes;
using IngenIA365ERP.Domain.Entities.Inventory.Catalog;
using IngenIA365ERP.Domain.Entities.Inventory.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IngenIA365ERP.Persistence.Configurations.Inventory.Purchasing;

/// <summary><c>INV_PriorSupplierInvoiceLines</c> (feature 039). Única por factura y número de línea entre las vivas.</summary>
public class PriorSupplierInvoiceLineConfiguration : IEntityTypeConfiguration<PriorSupplierInvoiceLine>
{
    public void Configure(EntityTypeBuilder<PriorSupplierInvoiceLine> builder)
    {
        builder.ComoEntidadDeInventario("INV_PriorSupplierInvoiceLines");
        builder.Property(e => e.LineNumber).IsRequired();
        builder.Property(e => e.Quantity).Cantidad().IsRequired();
        builder.Property(e => e.Factor).Factor().IsRequired();
        builder.Property(e => e.QuantityBase).Cantidad().IsRequired();
        builder.Property(e => e.UnitPrice).PrecioUnitario().IsRequired();
        builder.Property(e => e.GrossAmount).Monto().IsRequired();
        builder.Property(e => e.DiscountAmount).Monto().IsRequired();
        builder.Property(e => e.NetAmount).Monto().IsRequired();
        builder.Property(e => e.VatRate).Tarifa();
        builder.Property(e => e.VatAmount).Monto().IsRequired();
        builder.Property(e => e.VatAddedToCost).HasDefaultValue(false).IsRequired();
        builder.Property(e => e.WithholdingRate).Tarifa();
        builder.Property(e => e.WithholdingAmount).Monto().IsRequired();

        builder.HasOne<Product>().WithMany().HasForeignKey(e => e.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(e => e.UnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TaxRate>().WithMany().HasForeignKey(e => e.VatTaxRateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TaxRate>().WithMany().HasForeignKey(e => e.WithholdingTaxRateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.PriorSupplierInvoiceId, e.LineNumber }).IsUnique().HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UK_INV_PriorSupplierInvoiceLines_Invoice_LineNumber");
    }
}
