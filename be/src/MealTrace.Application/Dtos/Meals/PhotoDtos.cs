namespace MealTrace.Application.Dtos.Meals;

public sealed record PhotoUploadMetadata(
    Guid ClientPhotoId,
    Guid ServingVersionId,
    DateTimeOffset CapturedAt,
    string Sha256,
    string ContentType);

public sealed record PhotoUploadResponse(
    Guid Id,
    Guid ClientPhotoId,
    Guid ServingVersionId,
    string SyncState,
    string ReviewState,
    DateTimeOffset CapturedAt,
    DateTimeOffset ReceivedAt,
    bool ClockSkewFlagged);

public sealed record PhotoDetailResponse(
    Guid Id,
    Guid ServingId,
    Guid ClientPhotoId,
    Guid ServingVersionId,
    DateTimeOffset CapturedAt,
    DateTimeOffset ReceivedAt,
    string SyncState,
    string ReviewState,
    int ReviewVersion,
    string? ReviewReason,
    DateTimeOffset? ReviewedAt,
    Guid? ReviewedByUserId,
    string OriginalSha256,
    string ServedSha256,
    bool ExifStripped,
    bool ClockSkewFlagged,
    string? ContentUrl = null);

public sealed record ReviewPhotoRequest(
    string Decision,
    int ExpectedVersion,
    string? Reason);

public sealed record PhotoReviewResponse(
    Guid Id,
    Guid ClientPhotoId,
    Guid ServingVersionId,
    string SyncState,
    string ReviewState,
    int ReviewVersion,
    string? ReviewReason,
    DateTimeOffset ReviewedAt,
    Guid ReviewedByUserId);

public sealed record ParentPhotoItem(
    Guid Id,
    DateOnly MealDate,
    string MealType,
    DateTimeOffset CapturedAt,
    string ContentUrl);

public sealed record ParentPhotoListResponse(
    List<ParentPhotoItem> Items);

public sealed record PendingPhotoItem(Guid Id, DateOnly MealDate, string MealType, string ClassName, DateTimeOffset ReceivedAt);

public sealed record PendingPhotoPage(IReadOnlyList<PendingPhotoItem> Items, int Total, int Page, int PageSize);
