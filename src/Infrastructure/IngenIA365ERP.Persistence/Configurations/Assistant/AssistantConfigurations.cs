using IngenIA365ERP.Domain.Entities.Assistant;
using IngenIA365ERP.Domain.Entities.Security;
using IngenIA365ERP.Persistence.Configurations.Transport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IngenIA365ERP.Persistence.Configurations.Assistant;

// Feature 041 (plan §4): las conversaciones del asistente en la base de la cooperativa.

public class AssistantConversationConfiguration : IEntityTypeConfiguration<AssistantConversation>
{
    public void Configure(EntityTypeBuilder<AssistantConversation> builder)
    {
        builder.ComoEntidadDeTransporte("COR_AssistantConversations");
        builder.Property(e => e.Title).HasMaxLength(AssistantConversation.LargoDelTitulo);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.UserId, e.LastMessageAt }).HasDatabaseName("IX_COR_AssistantConversations_User_Last");
    }
}

public class AssistantMessageConfiguration : IEntityTypeConfiguration<AssistantMessage>
{
    public void Configure(EntityTypeBuilder<AssistantMessage> builder)
    {
        builder.ComoEntidadDeTransporte("COR_AssistantMessages");
        builder.Property(e => e.Role).HasConversion<short>();
        builder.Property(e => e.StopReason).HasConversion<short>();
        builder.Property(e => e.ScreenRoute).HasMaxLength(300);
        builder.Property(e => e.Model).HasMaxLength(60);
        builder.Property(e => e.CostUsd).HasPrecision(18, 8);
        builder.HasOne(e => e.Conversation).WithMany(c => c.Messages).HasForeignKey(e => e.ConversationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AssistantMessage>().WithMany().HasForeignKey(e => e.ReplyToMessageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.ConversationId, e.Sequence }).IsUnique().HasDatabaseName("UK_COR_AssistantMessages_Conversation_Sequence");
        // Una sola respuesta por pregunta: la repetición con la misma clave reproduce la guardada.
        builder.HasIndex(e => e.ReplyToMessageId).IsUnique().HasFilter("[ReplyToMessageId] IS NOT NULL")
            .HasDatabaseName("UK_COR_AssistantMessages_ReplyTo");
        // El gasto del mes y las preguntas del día se suman de aquí.
        builder.HasIndex(e => e.CreatedAt).HasDatabaseName("IX_COR_AssistantMessages_CreatedAt");
    }
}

public class AssistantFeedbackConfiguration : IEntityTypeConfiguration<AssistantFeedback>
{
    public void Configure(EntityTypeBuilder<AssistantFeedback> builder)
    {
        builder.ComoEntidadDeTransporte("COR_AssistantFeedback");
        builder.Property(e => e.Rating).HasConversion<short>();
        builder.Property(e => e.Comment).HasMaxLength(1000);
        builder.HasOne(e => e.Message).WithMany().HasForeignKey(e => e.MessageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => e.MessageId).IsUnique().HasFilter("[IsDeleted] = 0").HasDatabaseName("UK_COR_AssistantFeedback_Message");
    }
}
