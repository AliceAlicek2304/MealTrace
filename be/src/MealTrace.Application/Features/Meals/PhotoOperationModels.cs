using MealTrace.Application.Dtos.Meals;

namespace MealTrace.Application.Features.Meals;

public sealed record PhotoUploadResult(PhotoUploadResponse Response, bool IsReplay);

public sealed record PhotoContentResult(byte[] Bytes, string ContentType, string FileName);

public sealed record ParentApprovedPhotoRecord(
    Guid PhotoId,
    DateOnly MealDate,
    string MealType,
    DateTimeOffset CapturedAt,
    short CapturedAtOffsetMinutes);
