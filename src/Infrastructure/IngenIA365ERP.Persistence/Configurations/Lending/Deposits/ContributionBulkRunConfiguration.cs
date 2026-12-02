using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Lending.Configuration;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IngenIA365ERP.Persistence.Configurations.Lending.Deposits;

// 2026-12-01 (pedido del dueño): las corridas masivas de aportes y sus líneas (migración CorridasMasivasDeAportes, aditiva).

/// <summary>
/// <c>LND_ContributionBulkRuns</c>: número único; línea, oficina y usuarios con FK <c>Restrict</c>; el índice por estado y mes deja encontrar rápido las
/// programadas que el paso de captaciones aplica.
/// </summary>
public class ContributionBulkRunConfiguration : IEntityTypeConfiguration<ContributionBulkRun>
{
    public const string Tabla = "LND_ContributionBulkRuns";

    public void Configure(EntityTypeBuilder<ContributionBulkRun> builder)
    {
        builder.ComoEntidadDeCartera(Tabla);

        builder.Property(e => e.Number).HasMaxLength(20).IsRequired();
        builder.Property(e => e.Kind).HasConversion<int>().IsRequired();
        builder.Property(e => e.Status).HasConversion<int>().IsRequired();
        builder.Property(e => e.Source).HasConversion<int>().IsRequired();
        builder.Property(e => e.FiltersJson).IsRequired();
        builder.Property(e => e.Action).HasConversion<int?>();
        builder.Property(e => e.Amount).Monto();
        // El porcentaje va en puntos (5 = 5 %), hasta 100: cabe en el alias de las fracciones (9, 6).
        builder.Property(e => e.Percent).Fraccion();
        builder.Property(e => e.RepaymentChannel).HasConversion<int?>();
        builder.Property(e => e.Reason).HasMaxLength(ContributionBulkRun.LargoDelMotivo);
        builder.Property(e => e.PreviewSha256).HasMaxLength(EntidadDeCartera.Huella);
        builder.Property(e => e.DiscardReason).HasMaxLength(ContributionBulkRun.LargoDelMotivo);
        builder.Property(e => e.UndoReason).HasMaxLength(ContributionBulkRun.LargoDelMotivo);

        builder.HasOne<CreditLine>().WithMany().HasForeignKey(e => e.CreditLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(e => e.OfficeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.PreparedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.ConfirmedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.DiscardedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UndoneByUserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.Number).IsUnique().HasDatabaseName("UK_LND_ContributionBulkRuns_Number");
        builder.HasIndex(e => new { e.Status, e.EffectiveFrom }).HasDatabaseName("IX_LND_ContributionBulkRuns_Status_EffectiveFrom");
        builder.HasIndex(e => new { e.Kind, e.CreditLineId }).HasDatabaseName("IX_LND_ContributionBulkRuns_Kind_Line");
        builder.HasIndex(e => e.CreditLineId).HasDatabaseName("IX_LND_ContributionBulkRuns_CreditLineId");
        builder.HasIndex(e => e.OfficeId).HasDatabaseName("IX_LND_ContributionBulkRuns_OfficeId");
        builder.HasIndex(e => e.PreparedByUserId).HasDatabaseName("IX_LND_ContributionBulkRuns_PreparedByUserId");
        builder.HasIndex(e => e.ConfirmedByUserId).HasDatabaseName("IX_LND_ContributionBulkRuns_ConfirmedByUserId");
        builder.HasIndex(e => e.DiscardedByUserId).HasDatabaseName("IX_LND_ContributionBulkRuns_DiscardedByUserId");
        builder.HasIndex(e => e.UndoneByUserId).HasDatabaseName("IX_LND_ContributionBulkRuns_UndoneByUserId");
    }
}

/// <summary><c>LND_ContributionBulkRunLines</c>: una por cuenta (o asociado) y corrida, con el antes y el después.</summary>
public class ContributionBulkRunLineConfiguration : IEntityTypeConfiguration<ContributionBulkRunLine>
{
    public const string Tabla = "LND_ContributionBulkRunLines";

    public void Configure(EntityTypeBuilder<ContributionBulkRunLine> builder)
    {
        builder.ComoEntidadDeCartera(Tabla);

        builder.Property(e => e.Status).HasConversion<int>().IsRequired();
        builder.Property(e => e.AccountNumber).HasMaxLength(MemberAccount.LargoDelNumero);
        builder.Property(e => e.BeforeAmount).Monto();
        builder.Property(e => e.BeforeChannel).HasConversion<int?>();
        builder.Property(e => e.EffectiveBefore).Monto();
        builder.Property(e => e.AfterAmount).Monto();
        builder.Property(e => e.AfterChannel).HasConversion<int?>();
        builder.Property(e => e.EffectiveAfter).Monto();
        builder.Property(e => e.RequestedNumber).HasMaxLength(20);
        builder.Property(e => e.Reason).HasMaxLength(ContributionBulkRunLine.LargoDelMotivo);
        builder.Property(e => e.ReasonDetail).HasMaxLength(ContributionBulkRunLine.LargoDelDetalle);
        builder.Property(e => e.LastPeriodAtApply).HasMaxLength(12);

        builder.HasOne<ContributionBulkRun>().WithMany().HasForeignKey(e => e.RunId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Person>().WithMany().HasForeignKey(e => e.PersonId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MemberAccount>().WithMany().HasForeignKey(e => e.MemberAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(e => e.BranchId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.RunId, e.Status }).HasDatabaseName("IX_LND_ContributionBulkRunLines_Run_Status");
        builder.HasIndex(e => e.PersonId).HasDatabaseName("IX_LND_ContributionBulkRunLines_PersonId");
        builder.HasIndex(e => e.MemberAccountId).HasDatabaseName("IX_LND_ContributionBulkRunLines_MemberAccountId");
        builder.HasIndex(e => e.BranchId).HasDatabaseName("IX_LND_ContributionBulkRunLines_BranchId");
    }
}
