using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MealTrace.Infrastructure.Persistence.Configurations;

internal sealed class SourceAllocationConfiguration : IEntityTypeConfiguration<SourceAllocation>
{
    public void Configure(EntityTypeBuilder<SourceAllocation> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Unit).HasMaxLength(20);
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.HasIndex(x => x.IngredientUseId);
        builder.HasIndex(x => new { x.IngredientUseId, x.SourceEntryVersionId }).IsUnique();
        builder.HasOne<IngredientSourceEntryVersion>().WithMany().HasForeignKey(x => x.SourceEntryVersionId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(table => table.HasCheckConstraint("CK_SourceAllocations_Quantity_Positive", "\"Quantity\" > 0"));
    }
}
