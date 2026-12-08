using MealTrace.Application.Dtos.Meals;
using MealTrace.Application.Features.Meals;

namespace MealTrace.Application.Abstractions.Meals;

public interface IEvidenceService
{
    Task<PhotoUploadResult> UploadServingPhotoAsync(Guid servingId, PhotoUploadMetadata metadata, byte[] fileBytes, CancellationToken ct = default);
    Task<PhotoDetailResponse?> GetKitchenPhotoAsync(Guid photoId, CancellationToken ct = default);
    Task<PhotoContentResult> GetKitchenPhotoContentAsync(Guid photoId, CancellationToken ct = default);
    Task<PendingPhotoPage> ListPendingPhotosAsync(int? page, int? pageSize, CancellationToken ct = default);
    Task<PhotoContentResult> GetAdminPhotoContentAsync(Guid photoId, CancellationToken ct = default);
    Task<PhotoReviewResponse> ReviewPhotoAsync(Guid photoId, ReviewPhotoRequest request, CancellationToken ct = default);
    Task<ParentPhotoListResponse> ListParentStudentPhotosAsync(Guid studentId, DateOnly? from, DateOnly? to, CancellationToken ct = default);
    Task<PhotoContentResult> GetParentPhotoContentAsync(Guid studentId, Guid photoId, CancellationToken ct = default);
}
