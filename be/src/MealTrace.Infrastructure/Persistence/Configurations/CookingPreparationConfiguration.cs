using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MealTrace.Infrastructure.Persistence.Configurations;

internal sealed class CookingPreparationConfiguration : IEntityTypeConfiguration<CookingPreparation>
{
    public void Configure(EntityTypeBuilder<CookingPreparation> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.MealDayId, x.ClassId, x.Revision }).IsUnique();
        builder.HasOne<MealDay>().WithMany().HasForeignKey(x => x.MealDayId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SchoolClass>().WithMany().HasForeignKey(x => x.ClassId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MenuVersion>().WithMany().HasForeignKey(x => x.MenuVersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PortionSettlement>().WithMany().HasForeignKey(x => x.SettlementId).OnDelete(DeleteBehavior.Restrict);
    }
}
