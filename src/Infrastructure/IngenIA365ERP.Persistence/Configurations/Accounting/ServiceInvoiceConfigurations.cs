using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IngenIA365ERP.Persistence.Configurations.Accounting;

// Feature 039 (frente D): la factura de servicios y gastos de Contabilidad, sus líneas y sus impuestos y retenciones. Todo es nuevo (aditivo).

/// <summary>
/// <c>ACC_ServiceInvoices</c>: la misma factura del proveedor no se registra dos veces (proveedor, clase, prefijo y número; y el CUFE), entre las
/// que siguen vivas. La colisión con Compras la revisa el puerto entre los dos módulos. (nuevo)
/// </summary>
public class ServiceInvoiceConfiguration : IEntityTypeConfiguration<ServiceInvoice>
{
    public const string Tabla = "ACC_ServiceInvoices";

    public void Configure(EntityTypeBuilder<ServiceInvoice> builder)
    {
        DeFacturaDeServicios.Comun(builder, Tabla);
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(25);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(10);
        builder.Property(e => e.Source).HasConversion<string>().HasMaxLength(10);
        builder.Property(e => e.Prefix).HasMaxLength(ServiceInvoice.LargoDelPrefijo).IsRequired();
        builder.Property(e => e.Number).HasMaxLength(ServiceInvoice.LargoDelNumero);
        builder.Property(e => e.Cufe).HasMaxLength(ServiceInvoice.LargoDelCufe);
        builder.Property(e => e.MunicipalityDaneCode).HasMaxLength(5);
        builder.Property(e => e.Description).HasMaxLength(200).IsRequired();
        builder.Property(e => e.RegisteredBy).HasMaxLength(100).IsRequired();
        builder.Property(e => e.ConfirmedBy).HasMaxLength(100);
        builder.Property(e => e.VoidedBy).HasMaxLength(100);
        builder.Property(e => e.VoidReason).HasMaxLength(200);
        builder.Property(e => e.Subtotal).HasPrecision(18, 2);
        builder.Property(e => e.TaxTotal).HasPrecision(18, 2);
        builder.Property(e => e.HeaderDiscount).HasPrecision(18, 2);
        builder.Property(e => e.HeaderCharge).HasPrecision(18, 2);
        builder.Property(e => e.Prepaid).HasPrecision(18, 2);
        builder.Property(e => e.DeclaredTotal).HasPrecision(18, 2);
        builder.Property(e => e.Total).HasPrecision(18, 2);
        builder.Property(e => e.RoundingDifference).HasPrecision(18, 2);
        builder.Property(e => e.WithholdingTotal).HasPrecision(18, 2);
        builder.Property(e => e.AmountDue).HasPrecision(18, 2);
        builder.Property(e => e.IsReleased).HasDefaultValue(false);
        builder.Property(e => e.CorrectionConceptCode).HasMaxLength(5);
        builder.HasOne<ServiceInvoice>().WithMany().HasForeignKey(e => e.ReplacesInvoiceId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Supplier).WithMany().HasForeignKey(e => e.SupplierPersonId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.Branch).WithMany().HasForeignKey(e => e.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.AccountingDocument).WithMany().HasForeignKey(e => e.AccountingDocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.CorrectsInvoice).WithMany().HasForeignKey(e => e.CorrectsInvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ChartOfAccount>().WithMany().HasForeignKey(e => e.PayableAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ChartOfAccount>().WithMany().HasForeignKey(e => e.DiscountAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ChartOfAccount>().WithMany().HasForeignKey(e => e.ChargeAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ChartOfAccount>().WithMany().HasForeignKey(e => e.PrepaidAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Lines).WithOne(l => l.ServiceInvoice).HasForeignKey(l => l.ServiceInvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Taxes).WithOne(t => t.ServiceInvoice).HasForeignKey(t => t.ServiceInvoiceId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.SupplierPersonId, e.Kind, e.Prefix, e.Number }).IsUnique()
            .HasFilter("[Number] IS NOT NULL AND [IsReleased] = 0 AND [IsDeleted] = 0").HasDatabaseName($"UK_{Tabla}_Supplier_Kind_Number");
        builder.HasIndex(e => e.Cufe).IsUnique()
            .HasFilter("[Cufe] IS NOT NULL AND [IsReleased] = 0 AND [IsDeleted] = 0").HasDatabaseName($"UK_{Tabla}_Cufe");
        builder.HasIndex(e => new { e.Status, e.IssueDate }).HasDatabaseName($"IX_{Tabla}_Status_IssueDate");
    }
}

/// <summary><c>ACC_ServiceInvoiceLines</c>, con el índice por descripción con que se propone la última cuenta usada. (nuevo)</summary>
public class ServiceInvoiceLineConfiguration : IEntityTypeConfiguration<ServiceInvoiceLine>
{
    public const string Tabla = "ACC_ServiceInvoiceLines";

    public void Configure(EntityTypeBuilder<ServiceInvoiceLine> builder)
    {
        DeFacturaDeServicios.Comun(builder, Tabla);
        builder.Property(e => e.Description).HasMaxLength(ServiceInvoiceLine.LargoDeDescripcion).IsRequired();
        builder.Property(e => e.DescriptionKey).HasMaxLength(ServiceInvoiceLine.LargoDeDescripcion).IsRequired();
        builder.Property(e => e.Quantity).HasPrecision(18, 4);
        builder.Property(e => e.UnitPrice).HasPrecision(18, 6);
        builder.Property(e => e.Discount).HasPrecision(18, 2);
        builder.Property(e => e.NetAmount).HasPrecision(18, 2);
        builder.HasOne(e => e.Account).WithMany().HasForeignKey(e => e.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.CostCenter).WithMany().HasForeignKey(e => e.CostCenterId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => e.DescriptionKey).HasDatabaseName($"IX_{Tabla}_DescriptionKey");
    }
}

/// <summary><c>ACC_ServiceInvoiceTaxes</c>: los impuestos de las líneas y las retenciones del documento. (nuevo)</summary>
public class ServiceInvoiceTaxConfiguration : IEntityTypeConfiguration<ServiceInvoiceTax>
{
    public const string Tabla = "ACC_ServiceInvoiceTaxes";

    public void Configure(EntityTypeBuilder<ServiceInvoiceTax> builder)
    {
        DeFacturaDeServicios.Comun(builder, Tabla);
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(15);
        builder.Property(e => e.Treatment).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.TaxRateCode).HasMaxLength(20);
        builder.Property(e => e.DianTaxCode).HasMaxLength(10);
        builder.Property(e => e.Name).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Base).HasPrecision(18, 2);
        builder.Property(e => e.Rate).HasPrecision(9, 6);
        builder.Property(e => e.Amount).HasPrecision(18, 2);
        builder.HasOne(e => e.Account).WithMany().HasForeignKey(e => e.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary><c>ACC_ServiceInvoicePartySnapshots</c>: la copia fiscal del proveedor de un documento soporte, por versiones. (nuevo)</summary>
public class ServiceInvoicePartySnapshotConfiguration : IEntityTypeConfiguration<ServiceInvoicePartySnapshot>
{
    public const string Tabla = "ACC_ServiceInvoicePartySnapshots";

    public void Configure(EntityTypeBuilder<ServiceInvoicePartySnapshot> builder)
    {
        DeFacturaDeServicios.Comun(builder, Tabla);
        builder.Property(e => e.TaxId).HasMaxLength(20).IsRequired();
        builder.Property(e => e.LegalName).HasMaxLength(200).IsRequired();
        builder.Property(e => e.PartyJson).IsRequired();
        builder.Property(e => e.ChangeReason).HasMaxLength(ServiceInvoicePartySnapshot.LargoDelMotivo);
        builder.HasOne(e => e.ServiceInvoice).WithMany().HasForeignKey(e => e.ServiceInvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.ServiceInvoiceId, e.Version }).IsUnique().HasDatabaseName($"UK_{Tabla}_Invoice_Version");
    }
}

/// <summary><c>ACC_ServiceInvoiceRadianEvents</c>: un evento de cada código por factura. (nuevo)</summary>
public class ServiceInvoiceRadianEventConfiguration : IEntityTypeConfiguration<ServiceInvoiceRadianEvent>
{
    public const string Tabla = "ACC_ServiceInvoiceRadianEvents";

    public void Configure(EntityTypeBuilder<ServiceInvoiceRadianEvent> builder)
    {
        DeFacturaDeServicios.Comun(builder, Tabla);
        builder.Property(e => e.EventCode).HasConversion<int>();
        builder.Property(e => e.Status).HasConversion<int>();
        builder.Property(e => e.Source).HasMaxLength(ServiceInvoiceRadianEvent.LargoDeLaFuente);
        builder.Property(e => e.Cude).HasMaxLength(ServiceInvoiceRadianEvent.LargoDelCude);
        builder.Property(e => e.RegisteredBy).HasMaxLength(100);
        builder.Property(e => e.Notes).HasMaxLength(ServiceInvoiceRadianEvent.LargoDeLasNotas);
        builder.HasOne(e => e.ServiceInvoice).WithMany().HasForeignKey(e => e.ServiceInvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.ServiceInvoiceId, e.EventCode }).IsUnique().HasDatabaseName($"UK_{Tabla}_Invoice_Event");
    }
}

/// <summary><c>ACC_ServiceInvoiceDefaults</c>: los valores propuestos de cada proveedor, una fila por persona. (nuevo)</summary>
public class ServiceInvoiceDefaultConfiguration : IEntityTypeConfiguration<ServiceInvoiceDefault>
{
    public const string Tabla = "ACC_ServiceInvoiceDefaults";

    public void Configure(EntityTypeBuilder<ServiceInvoiceDefault> builder)
    {
        DeFacturaDeServicios.Comun(builder, Tabla);
        builder.HasOne<IngenIA365ERP.Domain.Entities.Core.Person>().WithMany().HasForeignKey(e => e.SupplierPersonId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.Account).WithMany().HasForeignKey(e => e.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.CostCenter).WithMany().HasForeignKey(e => e.CostCenterId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(e => e.WithholdingConcept).WithMany().HasForeignKey(e => e.WithholdingConceptId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => e.SupplierPersonId).IsUnique().HasDatabaseName($"UK_{Tabla}_Supplier");
    }
}

internal static class DeFacturaDeServicios
{
    public static void Comun<T>(EntityTypeBuilder<T> builder, string tabla) where T : AuditableEntity
    {
        builder.ToTable(tabla);
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).UseIdentityColumn();
        builder.HasIndex(e => e.PublicId).IsUnique().HasDatabaseName($"UK_{tabla}_PublicId");
        builder.Property(e => e.RowVersion).IsRowVersion();
        builder.Property(e => e.CreatedBy).HasMaxLength(100);
        builder.Property(e => e.UpdatedBy).HasMaxLength(100);
        builder.Property(e => e.DeletedBy).HasMaxLength(100);
        builder.Property(e => e.IsDeleted).HasDefaultValue(false);
        builder.HasQueryFilter(e => !e.IsDeleted);
    }
}
