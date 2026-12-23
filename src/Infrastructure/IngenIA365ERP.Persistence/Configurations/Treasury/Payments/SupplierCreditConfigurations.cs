using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Treasury.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IngenIA365ERP.Persistence.Configurations.Treasury.Payments;

/// <summary><c>TES_SupplierCredits</c> (feature 039): una fila por nota crédito del proveedor. Comercial se nombra por <c>PublicId</c>, sin FK (R-05). (nuevo)</summary>
public class SupplierCreditConfiguration : IEntityTypeConfiguration<SupplierCredit>
{
    public const string Tabla = "TES_SupplierCredits";

    public void Configure(EntityTypeBuilder<SupplierCredit> builder)
    {
        builder.ComoEntidadDeTesoreria(Tabla);
        builder.HasOne<Person>().WithMany().HasForeignKey(e => e.SupplierPersonId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(e => e.NoteNumber).HasMaxLength(40).IsRequired();
        builder.Property(e => e.SupplierNoteNumber).HasMaxLength(40).IsRequired();
        builder.Property(e => e.InvoiceNumber).HasMaxLength(40).IsRequired();
        builder.Property(e => e.CrossDocumentNumber).HasMaxLength(SupplierCredit.LargoDelCruce).IsRequired();
        builder.Property(e => e.NoteAmount).Monto();
        builder.Property(e => e.AbsorbedAmount).Monto();
        builder.Property(e => e.OriginalAmount).Monto();
        builder.Property(e => e.UsedAmount).Monto();
        builder.Property(e => e.Status).HasConversion<int>();
        builder.HasIndex(e => e.NotePublicId).IsUnique().HasDatabaseName($"UK_{Tabla}_NotePublicId");
        builder.HasIndex(e => new { e.SupplierPersonId, e.Status }).HasDatabaseName($"IX_{Tabla}_SupplierPersonId_Status");
    }
}

/// <summary><c>TES_SupplierCreditApplications</c> (feature 039): los usos del saldo a favor. (nuevo)</summary>
public class SupplierCreditApplicationConfiguration : IEntityTypeConfiguration<SupplierCreditApplication>
{
    public const string Tabla = "TES_SupplierCreditApplications";

    public void Configure(EntityTypeBuilder<SupplierCreditApplication> builder)
    {
        builder.ComoEntidadDeTesoreria(Tabla);
        builder.HasOne(e => e.Credit).WithMany(c => c.Applications).HasForeignKey(e => e.SupplierCreditId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PaymentOrder>().WithMany().HasForeignKey(e => e.PaymentOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(e => e.TargetCrossDocument).HasMaxLength(SupplierCredit.LargoDelCruce).IsRequired();
        builder.Property(e => e.TargetNumber).HasMaxLength(60).IsRequired();
        builder.Property(e => e.Amount).Monto();
        builder.Property(e => e.AppliedByName).HasMaxLength(150).IsRequired();
        builder.Property(e => e.ReversedByName).HasMaxLength(150);
        builder.Property(e => e.ReversalReason).HasMaxLength(500);
        builder.Ignore(e => e.Vigente);
        builder.HasIndex(e => e.SupplierCreditId).HasDatabaseName($"IX_{Tabla}_SupplierCreditId");
        builder.HasIndex(e => e.PaymentOrderId).HasDatabaseName($"IX_{Tabla}_PaymentOrderId");
    }
}
