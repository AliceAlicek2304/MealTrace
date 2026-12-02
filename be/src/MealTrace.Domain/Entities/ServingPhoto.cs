namespace MealTrace.Domain.Entities;

public sealed class ServingPhoto
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ServingId { get; set; }
    public Serving Serving { get; set; } = null!;
    public Guid ServingVersionId { get; set; }
    public ServingVersion ServingVersion { get; set; } = null!;
    public Guid ClientPhotoId { get; set; }
    public Guid UploadedByUserId { get; set; }
    public required string OriginalSha256 { get; set; }
    public required string ServedSha256 { get; set; }
    public required string ContentType { get; set; }
    public long OriginalSizeBytes { get; set; }
    public long ServedSizeBytes { get; set; }
    public bool ExifStripped { get; set; }
    public required string ObjectKey { get; set; }
    public required string StorageState { get; set; }
    public required string SyncState { get; set; }
    public DateTimeOffset CapturedAt { get; set; }
    public short CapturedAtOffsetMinutes { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public bool ClockSkewFlagged { get; set; }
    public required string ReviewState { get; set; }
    public int ReviewVersion { get; set; } = 1;
    public string? ReviewReason { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public List<ServingPhotoReview> Reviews { get; set; } = [];
}
