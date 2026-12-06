using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MealTrace.Infrastructure.Persistence.Configurations;

internal sealed class ServingPhotoReviewConfiguration : IEntityTypeConfiguration<ServingPhotoReview>
{
    public void Configure(EntityTypeBuilder<ServingPhotoReview> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.ServingPhotoId, x.ReviewVersion }).IsUnique();
        builder.Property(x => x.Decision).HasMaxLength(32);
        builder.Property(x => x.Reason).HasMaxLength(500);
    }
}
