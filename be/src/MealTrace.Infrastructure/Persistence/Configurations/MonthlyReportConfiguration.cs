using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MealTrace.Infrastructure.Persistence.Configurations;

internal sealed class MonthlyReportConfiguration : IEntityTypeConfiguration<MonthlyReport>
{
    public void Configure(EntityTypeBuilder<MonthlyReport> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.ScopeJson).HasColumnType("text");
        b.Property(x => x.ScopeHash).HasMaxLength(64);
        b.Property(x => x.CreatedByUserId).HasMaxLength(128);
        b.Property(x => x.State).HasMaxLength(16);
        b.HasIndex(x => x.ClientRequestId).IsUnique();
        b.HasIndex(x => x.ScopeHash)
            .HasDatabaseName("IX_MonthlyReports_ScopeHash_Approved")
            .IsUnique()
            .HasFilter("\"State\" = 'APPROVED'");
        b.ToTable(t => t.HasCheckConstraint("CK_MonthlyReports_CurrentVersion", "\"CurrentVersion\" >= 1"));
        b.ToTable(t => t.HasCheckConstraint("CK_MonthlyReports_State", "\"State\" IN ('DRAFT', 'APPROVED')"));
    }
}

internal sealed class MonthlyReportApprovalConfiguration : IEntityTypeConfiguration<MonthlyReportApproval>
{
    public void Configure(EntityTypeBuilder<MonthlyReportApproval> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<MonthlyReport>().WithOne().HasForeignKey<MonthlyReportApproval>(x => x.MonthlyReportId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MonthlyReportDraftVersion>().WithOne().HasForeignKey<MonthlyReportApproval>(x => x.DraftVersionId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.MonthlyReportId).IsUnique();
        b.HasIndex(x => x.DraftVersionId).IsUnique();
        b.Property(x => x.InputsHash).HasMaxLength(64);
        b.Property(x => x.AlgorithmVersion).HasMaxLength(64);
        b.Property(x => x.RoundingVersion).HasMaxLength(64);
        b.Property(x => x.CanonicalPayloadJson).HasColumnType("text");
        b.Property(x => x.ApprovedHash).HasMaxLength(64);
        b.Property(x => x.Reason).HasMaxLength(2000);
        b.Property(x => x.ApprovedByUserId).HasMaxLength(128);
        b.ToTable(t => t.HasCheckConstraint("CK_MonthlyReportApprovals_DraftVersion", "\"DraftVersion\" >= 1"));
    }
}

internal sealed class MonthlyReportDraftVersionConfiguration : IEntityTypeConfiguration<MonthlyReportDraftVersion>
{
    public void Configure(EntityTypeBuilder<MonthlyReportDraftVersion> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne(x => x.MonthlyReport).WithMany(x => x.Versions)
            .HasForeignKey(x => x.MonthlyReportId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MonthlyReportDraftVersion>().WithMany().HasForeignKey(x => x.PriorVersionId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.MonthlyReportId, x.Version }).IsUnique();
        b.Property(x => x.CanonicalPayloadJson).HasColumnType("text");
        b.Property(x => x.PayloadHash).HasMaxLength(64);
        b.Property(x => x.InputsHash).HasMaxLength(64);
        b.Property(x => x.CreatedByUserId).HasMaxLength(128);
        b.Property(x => x.NutritionStatus).HasMaxLength(24);
        b.Property(x => x.CompletenessStatus).HasMaxLength(24);
        b.ToTable(t => t.HasCheckConstraint("CK_MonthlyReportDraftVersions_Version", "\"Version\" >= 1"));
    }
}

internal sealed class MonthlyReportDraftEventConfiguration : IEntityTypeConfiguration<MonthlyReportDraftEvent>
{
    public void Configure(EntityTypeBuilder<MonthlyReportDraftEvent> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne(x => x.MonthlyReport).WithMany(x => x.Events)
            .HasForeignKey(x => x.MonthlyReportId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.MonthlyReportId, x.Version, x.Kind }).IsUnique();
        b.Property(x => x.Kind).HasMaxLength(24);
        b.Property(x => x.Reason).HasMaxLength(2000);
        b.Property(x => x.ActorUserId).HasMaxLength(128);
    }
}

internal sealed class MonthlyReportRecomputationConfiguration : IEntityTypeConfiguration<MonthlyReportRecomputation>
{
    public void Configure(EntityTypeBuilder<MonthlyReportRecomputation> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<MonthlyReport>().WithMany().HasForeignKey(x => x.MonthlyReportId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MonthlyReportApproval>().WithMany().HasForeignKey(x => x.ApprovalId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.MonthlyReportId);
        b.Property(x => x.ApprovedHash).HasMaxLength(64);
        b.Property(x => x.Reason).HasMaxLength(2000);
        b.Property(x => x.ActorUserId).HasMaxLength(128);
        b.Property(x => x.CanonicalPayloadJson).HasColumnType("text");
        b.Property(x => x.PayloadHash).HasMaxLength(64);
    }
}

internal sealed class MonthlyReportInspectorScopeConfiguration : IEntityTypeConfiguration<MonthlyReportInspectorScope>
{
    public void Configure(EntityTypeBuilder<MonthlyReportInspectorScope> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<InspectorGrant>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<MonthlyReport>().WithMany().HasForeignKey(x => x.MonthlyReportId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SchoolClass>().WithMany().HasForeignKey(x => x.ClassId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.UserId, x.MonthlyReportId, x.ClassId })
            .HasDatabaseName("IX_MonthlyReportInspectorScopes_Active_User_Report_Class")
            .IsUnique()
            .HasFilter("\"RevokedAt\" IS NULL");
    }
}
