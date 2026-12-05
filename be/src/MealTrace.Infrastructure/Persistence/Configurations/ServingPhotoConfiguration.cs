using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MealTrace.Infrastructure.Persistence.Configurations;

internal sealed class ServingPhotoConfiguration : IEntityTypeConfiguration<ServingPhoto>
{
    public void Configure(EntityTypeBuilder<ServingPhoto> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.ServingId, x.ClientPhotoId }).IsUnique();
        builder.HasIndex(x => x.ObjectKey).IsUnique();
        builder.HasIndex(x => new { x.ReviewState, x.StorageState });

        builder.Property(x => x.OriginalSha256).HasMaxLength(64);
        builder.Property(x => x.ServedSha256).HasMaxLength(64);
        builder.Property(x => x.ContentType).HasMaxLength(64);
        builder.Property(x => x.ObjectKey).HasMaxLength(256);
        builder.Property(x => x.StorageState).HasMaxLength(32);
        builder.Property(x => x.SyncState).HasMaxLength(32);
        builder.Property(x => x.ReviewState).HasMaxLength(32);
        builder.Property(x => x.ReviewReason).HasMaxLength(500);
        builder.Property(x => x.ReviewVersion).IsConcurrencyToken();

        builder.HasOne(x => x.Serving)
            .WithMany()
            .HasForeignKey(x => x.ServingId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ServingVersion)
            .WithMany()
            .HasForeignKey(x => x.ServingVersionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Reviews)
            .WithOne(x => x.ServingPhoto)
            .HasForeignKey(x => x.ServingPhotoId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
