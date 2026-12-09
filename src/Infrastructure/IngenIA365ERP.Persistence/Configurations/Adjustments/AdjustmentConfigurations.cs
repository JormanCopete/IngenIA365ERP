using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Receipts.Configuration;
using IngenIA365ERP.Domain.Entities.Security;
using IngenIA365ERP.Persistence.Configurations.Lending;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IngenIA365ERP.Persistence.Configurations.Adjustments;

// 2026-12-04 (feature 035, pedido del dueño): las notas de ajuste de cartera, sus líneas y sus motivos (migración NotasDeAjusteDeCartera, aditiva). Las tablas
// llevan el prefijo AJU_: la nota vive fuera de los módulos (como el egreso directo) y nombra cuentas contables, que Cartera no conoce.

/// <summary><c>AJU_AdjustmentNotes</c>: número único; oficina, motivo y usuarios con FK <c>Restrict</c>.</summary>
public class AdjustmentNoteConfiguration : IEntityTypeConfiguration<AdjustmentNote>
{
    public const string Tabla = "AJU_AdjustmentNotes";

    public void Configure(EntityTypeBuilder<AdjustmentNote> builder)
    {
        builder.ComoEntidadDeCartera(Tabla);

        builder.Property(e => e.Number).HasMaxLength(20).IsRequired();
        builder.Property(e => e.Status).HasConversion<int>().IsRequired();
        builder.Property(e => e.ValueDate).IsRequired();
        builder.Property(e => e.Description).HasMaxLength(500).IsRequired();
        builder.Property(e => e.ContentSha256).HasMaxLength(EntidadDeCartera.Huella);
        // 2026-12-05 (revisión de la 035): quienes armaron, cambiaron o revisaron el borrador; las notas anteriores quedan con la lista vacía.
        builder.Property(e => e.ParticipantUserIdsJson).HasMaxLength(1000).IsRequired().HasDefaultValue("[]");
        builder.Property(e => e.TotalAmount).Monto().IsRequired();
        builder.Property(e => e.RejectionReason).HasMaxLength(500);
        builder.Property(e => e.ApprovedByName).HasMaxLength(200);
        builder.Property(e => e.ApprovalMethod).HasMaxLength(30);
        builder.Property(e => e.VoucherNumber).HasMaxLength(40);
        builder.Property(e => e.VoidReason).HasMaxLength(500);

        builder.HasOne<Branch>().WithMany().HasForeignKey(e => e.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AdjustmentReason>().WithMany().HasForeignKey(e => e.ReasonId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.PreparedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.ApprovedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.VoidedByUserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.Number).IsUnique().HasDatabaseName("UK_AJU_AdjustmentNotes_Number");
        builder.HasIndex(e => new { e.Status, e.ValueDate }).HasDatabaseName("IX_AJU_AdjustmentNotes_Status_ValueDate");
        builder.HasIndex(e => e.BranchId).HasDatabaseName("IX_AJU_AdjustmentNotes_BranchId");
        builder.HasIndex(e => e.ReasonId).HasDatabaseName("IX_AJU_AdjustmentNotes_ReasonId");
        builder.HasIndex(e => e.PreparedByUserId).HasDatabaseName("IX_AJU_AdjustmentNotes_PreparedByUserId");
        builder.HasIndex(e => e.RequestedByUserId).HasDatabaseName("IX_AJU_AdjustmentNotes_RequestedByUserId");
        builder.HasIndex(e => e.ApprovedByUserId).HasDatabaseName("IX_AJU_AdjustmentNotes_ApprovedByUserId");
        builder.HasIndex(e => e.VoidedByUserId).HasDatabaseName("IX_AJU_AdjustmentNotes_VoidedByUserId");
    }
}

/// <summary><c>AJU_AdjustmentNoteLines</c>: una por fila de la grilla; persona, concepto, cuenta, tercero, centro y sucursal con FK <c>Restrict</c>.</summary>
public class AdjustmentNoteLineConfiguration : IEntityTypeConfiguration<AdjustmentNoteLine>
{
    public const string Tabla = "AJU_AdjustmentNoteLines";

    public void Configure(EntityTypeBuilder<AdjustmentNoteLine> builder)
    {
        builder.ComoEntidadDeCartera(Tabla);

        builder.Property(e => e.Ordinal).IsRequired();
        builder.Property(e => e.Kind).HasConversion<int>().IsRequired();
        builder.Property(e => e.Operation).HasConversion<int>().IsRequired();
        builder.Property(e => e.ProductNumber).HasMaxLength(40);
        builder.Property(e => e.Amount).Monto().IsRequired();
        builder.Property(e => e.CrossDocument).HasMaxLength(40);
        builder.Property(e => e.CrossDocumentType).HasMaxLength(10);
        builder.Property(e => e.Detail).HasMaxLength(200);
        builder.Property(e => e.ReceiptNumber).HasMaxLength(40);

        builder.HasOne<AdjustmentNote>().WithMany().HasForeignKey(e => e.NoteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Person>().WithMany().HasForeignKey(e => e.PersonId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MiscConcept>().WithMany().HasForeignKey(e => e.MiscConceptId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ChartOfAccount>().WithMany().HasForeignKey(e => e.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Person>().WithMany().HasForeignKey(e => e.ThirdPartyPersonId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CostCenter>().WithMany().HasForeignKey(e => e.CostCenterId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(e => e.AccountBranchId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.NoteId, e.Ordinal }).HasDatabaseName("IX_AJU_AdjustmentNoteLines_Note_Ordinal");
        builder.HasIndex(e => e.PersonId).HasDatabaseName("IX_AJU_AdjustmentNoteLines_PersonId");
        builder.HasIndex(e => e.ProductPublicId).HasDatabaseName("IX_AJU_AdjustmentNoteLines_ProductPublicId");
        builder.HasIndex(e => e.MiscConceptId).HasDatabaseName("IX_AJU_AdjustmentNoteLines_MiscConceptId");
        builder.HasIndex(e => e.AccountId).HasDatabaseName("IX_AJU_AdjustmentNoteLines_AccountId");
        builder.HasIndex(e => e.ThirdPartyPersonId).HasDatabaseName("IX_AJU_AdjustmentNoteLines_ThirdPartyPersonId");
        builder.HasIndex(e => e.CostCenterId).HasDatabaseName("IX_AJU_AdjustmentNoteLines_CostCenterId");
        builder.HasIndex(e => e.AccountBranchId).HasDatabaseName("IX_AJU_AdjustmentNoteLines_AccountBranchId");
    }
}

/// <summary><c>AJU_AdjustmentReasons</c>: código único entre los vivos (regla de catálogos); la cuenta propuesta con FK <c>Restrict</c>.</summary>
public class AdjustmentReasonConfiguration : IEntityTypeConfiguration<AdjustmentReason>
{
    public const string Tabla = "AJU_AdjustmentReasons";

    public void Configure(EntityTypeBuilder<AdjustmentReason> builder)
    {
        builder.ComoEntidadDeCartera(Tabla);

        builder.Property(e => e.Code).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Name).HasMaxLength(120).IsRequired();
        builder.Property(e => e.Description).HasMaxLength(500);
        builder.Property(e => e.RequiresSupport).IsRequired();
        builder.Property(e => e.IsActive).IsRequired();

        builder.HasOne<ChartOfAccount>().WithMany().HasForeignKey(e => e.ProposedAccountId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.Code).IsUnique().HasDatabaseName("UK_AJU_AdjustmentReasons_Code").HasFilter("[IsDeleted] = 0");
        builder.HasIndex(e => e.ProposedAccountId).HasDatabaseName("IX_AJU_AdjustmentReasons_ProposedAccountId");
    }
}
