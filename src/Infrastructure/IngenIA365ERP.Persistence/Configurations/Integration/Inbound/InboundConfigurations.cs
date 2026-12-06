using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Persistence.Configurations.Transport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IngenIA365ERP.Persistence.Configurations.Integration.Inbound;

// Feature 033 (plan §3.1): integraciones de entrada en la base de la cooperativa.

public class InboundClientConfiguration : IEntityTypeConfiguration<InboundClient>
{
    public void Configure(EntityTypeBuilder<InboundClient> builder)
    {
        builder.ComoEntidadDeTransporte("COR_InboundClients");
        builder.Property(e => e.ClientId).HasMaxLength(40).IsRequired();
        builder.Property(e => e.Name).HasMaxLength(120).IsRequired();
        builder.Property(e => e.Kind).HasConversion<short>();
        builder.Property(e => e.NoticePolicy).HasConversion<short>();
        builder.Property(e => e.WebhookUrl).HasMaxLength(400);
        builder.Property(e => e.WebhookEvents).HasConversion<int>();
        builder.Property(e => e.AllowedKinds).HasConversion<int>().HasDefaultValue(InboundKinds.Invoicing);
        builder.HasOne<IngenIA365ERP.Domain.Entities.Security.User>().WithMany().HasForeignKey(e => e.ResponsibleUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => e.ClientId).IsUnique().HasFilter("[IsDeleted] = 0").HasDatabaseName("UK_COR_InboundClients_ClientId");
    }
}

public class InboundServiceMappingConfiguration : IEntityTypeConfiguration<InboundServiceMapping>
{
    public void Configure(EntityTypeBuilder<InboundServiceMapping> builder)
    {
        builder.ComoEntidadDeTransporte("COR_InboundServiceMappings");
        builder.Property(e => e.ExternalCode).HasMaxLength(40).IsRequired();
        builder.Property(e => e.Kind).HasConversion<short>().HasDefaultValue(InboundTransactionKind.ServicePayment);
        builder.HasOne(e => e.InboundClient).WithMany(c => c.ServiceMappings).HasForeignKey(e => e.InboundClientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<IngenIA365ERP.Domain.Entities.Transport.TransportService>().WithMany().HasForeignKey(e => e.TransportServiceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<IngenIA365ERP.Domain.Entities.Receipts.Configuration.MiscConcept>().WithMany().HasForeignKey(e => e.MiscConceptId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.InboundClientId, e.Kind, e.ExternalCode }).IsUnique().HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UK_COR_InboundServiceMappings_Client_Kind_Code");
    }
}

public class InboundTransactionConfiguration : IEntityTypeConfiguration<InboundTransaction>
{
    public void Configure(EntityTypeBuilder<InboundTransaction> builder)
    {
        builder.ComoEntidadDeTransporte("COR_InboundTransactions");
        builder.Property(e => e.ExternalTransactionId).HasMaxLength(64).IsRequired();
        builder.Property(e => e.Kind).HasConversion<short>();
        builder.Property(e => e.Status).HasConversion<short>();
        builder.Property(e => e.StatusReasonCode).HasMaxLength(80);
        builder.Property(e => e.StatusReason).HasMaxLength(500);
        builder.Property(e => e.PayloadJson).IsRequired();
        builder.Property(e => e.PayloadSha256).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(e => e.SalesDocumentNumber).HasMaxLength(40);
        builder.Property(e => e.ReceiptNumber).HasMaxLength(40);
        builder.Property(e => e.NoticeStatus).HasConversion<short>();
        builder.Property(e => e.NoticeReason).HasMaxLength(300);
        builder.HasOne(e => e.InboundClient).WithMany().HasForeignKey(e => e.InboundClientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.InboundClientId, e.ExternalTransactionId }).IsUnique().HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UK_COR_InboundTransactions_Client_External");
        builder.HasIndex(e => new { e.Status, e.NextAttemptAt }).HasDatabaseName("IX_COR_InboundTransactions_Status_Next");
        builder.HasIndex(e => e.ReceivedAt).HasDatabaseName("IX_COR_InboundTransactions_ReceivedAt");
    }
}

public class InboundTransactionEventConfiguration : IEntityTypeConfiguration<InboundTransactionEvent>
{
    public void Configure(EntityTypeBuilder<InboundTransactionEvent> builder)
    {
        builder.ToTable("COR_InboundTransactionEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).UseIdentityColumn();
        builder.HasIndex(e => e.PublicId).IsUnique().HasDatabaseName("UK_COR_InboundTransactionEvents_PublicId");
        builder.Property(e => e.Type).HasConversion<short>();
        builder.Property(e => e.FromStatus).HasConversion<short?>();
        builder.Property(e => e.ToStatus).HasConversion<short?>();
        builder.Property(e => e.Outcome).HasMaxLength(40);
        builder.Property(e => e.ErrorCode).HasMaxLength(80);
        builder.Property(e => e.Actor).HasMaxLength(150);
        builder.Property(e => e.CreatedBy).HasMaxLength(100);
        builder.Property(e => e.UpdatedBy).HasMaxLength(100);
        builder.Property(e => e.DeletedBy).HasMaxLength(100);
        builder.Property(e => e.IsDeleted).HasDefaultValue(false);
        builder.Property(e => e.RowVersion).IsRowVersion();
        builder.HasOne(e => e.Transaction).WithMany(t => t.Events).HasForeignKey(e => e.TransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.TransactionId, e.Id }).HasDatabaseName("IX_COR_InboundTransactionEvents_Transaction");
        builder.HasQueryFilter(e => !e.IsDeleted);
    }
}

public class InboundWebhookDeliveryConfiguration : IEntityTypeConfiguration<InboundWebhookDelivery>
{
    public void Configure(EntityTypeBuilder<InboundWebhookDelivery> builder)
    {
        builder.ComoEntidadDeTransporte("COR_InboundWebhookDeliveries");
        builder.Property(e => e.EventType).HasMaxLength(40).IsRequired();
        builder.Property(e => e.Status).HasConversion<short>();
        builder.HasOne(e => e.Transaction).WithMany().HasForeignKey(e => e.TransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.Status, e.NextAttemptAt }).HasDatabaseName("IX_COR_InboundWebhookDeliveries_Status_Next");
    }
}
