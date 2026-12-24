using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MealTrace.Infrastructure.Persistence.Configurations;

internal sealed class ServedDishConfiguration : IEntityTypeConfiguration<ServedDish>
{
    public void Configure(EntityTypeBuilder<ServedDish> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.SubstitutionReason).HasMaxLength(500);
        builder.HasOne<RecipeVersion>().WithMany().HasForeignKey(x => x.PlannedRecipeVersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RecipeVersion>().WithMany().HasForeignKey(x => x.ActualRecipeVersionId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_ServedDishes_ServedPortions_NonNegative", "\"ServedPortions\" >= 0");
            table.HasCheckConstraint("CK_ServedDishes_DishCookedPortions_Positive", "\"DishCookedPortions\" IS NULL OR \"DishCookedPortions\" > 0");
        });
        builder.HasMany(x => x.IngredientUses).WithOne(x => x.ServedDish).HasForeignKey(x => x.ServedDishId).OnDelete(DeleteBehavior.Restrict);
    }
}
