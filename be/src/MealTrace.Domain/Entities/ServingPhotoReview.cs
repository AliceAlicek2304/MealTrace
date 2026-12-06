namespace MealTrace.Domain.Entities;

public sealed class ServingPhotoReview
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ServingPhotoId { get; set; }
    public ServingPhoto ServingPhoto { get; set; } = null!;
    public int ReviewVersion { get; set; }
    public required string Decision { get; set; }
    public string? Reason { get; set; }
    public Guid ReviewedByUserId { get; set; }
    public DateTimeOffset ReviewedAt { get; set; }
}
