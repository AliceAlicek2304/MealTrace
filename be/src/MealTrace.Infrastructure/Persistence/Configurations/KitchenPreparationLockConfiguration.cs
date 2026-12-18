using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MealTrace.Infrastructure.Persistence.Configurations;

internal sealed class KitchenPreparationLockConfiguration : IEntityTypeConfiguration<KitchenPreparationLock>
{
    public void Configure(EntityTypeBuilder<KitchenPreparationLock> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.SnapshotToken).HasMaxLength(64);
        builder.Property(x => x.LockedByName).HasMaxLength(256);
        builder.Property(x => x.Note).HasMaxLength(500);
        builder.HasOne(x => x.MealDay).WithMany().HasForeignKey(x => x.MealDayId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Class).WithMany().HasForeignKey(x => x.ClassId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Settlement).WithMany().HasForeignKey(x => x.SettlementId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.MealDayId, x.ClassId }).IsUnique().HasFilter("\"ClassId\" IS NOT NULL");
        builder.HasIndex(x => x.MealDayId).IsUnique().HasFilter("\"ClassId\" IS NULL");
    }
}
