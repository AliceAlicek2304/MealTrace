using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MealTrace.Infrastructure.Persistence.Configurations;

internal sealed class ServingVersionConfiguration : IEntityTypeConfiguration<ServingVersion>
{
    public void Configure(EntityTypeBuilder<ServingVersion> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.ServingId, x.Version }).IsUnique();
        builder.HasIndex(x => x.ClientRequestId).IsUnique().HasFilter("\"ClientRequestId\" IS NOT NULL");
        builder.Property(x => x.SnapshotToken).HasMaxLength(128);
        builder.Property(x => x.ResponsibleStaffId).HasMaxLength(64);
        builder.Property(x => x.CorrectionReason).HasMaxLength(500);
        builder.Property(x => x.VarianceReason).HasMaxLength(500);
        builder.Property(x => x.RequestPayloadHash).HasMaxLength(64);
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "CK_ServingVersions_CookedPortions_Positive",
                "\"CookedPortions\" IS NULL OR \"CookedPortions\" > 0");
            table.HasCheckConstraint(
                "CK_ServingVersions_MealServedPortions_NonNegative",
                "\"MealServedPortions\" IS NULL OR \"MealServedPortions\" >= 0");
        });
        builder.HasOne<MenuVersion>().WithMany().HasForeignKey(x => x.MenuVersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PortionSettlement>().WithMany().HasForeignKey(x => x.SettlementId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServingVersion>().WithMany().HasForeignKey(x => x.PriorVersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServingVersion>().WithMany()
            .HasPrincipalKey(x => new { x.ServingId, x.Id })
            .HasForeignKey(x => new { x.ServingId, x.PriorVersionId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.PriorVersionId).IsUnique().HasFilter("\"PriorVersionId\" IS NOT NULL");
        builder.HasMany(x => x.Dishes).WithOne(x => x.ServingVersion).HasForeignKey(x => x.ServingVersionId).OnDelete(DeleteBehavior.Restrict);
    }
}
