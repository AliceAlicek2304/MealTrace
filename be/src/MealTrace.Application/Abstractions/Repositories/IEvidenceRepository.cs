using MealTrace.Application.Features.Meals;
using MealTrace.Application.Dtos.Meals;
using MealTrace.Domain.Entities;

namespace MealTrace.Application.Abstractions.Repositories;

public interface IEvidenceRepository
{
    Task<bool> ServingExistsAsync(Guid servingId, CancellationToken ct = default);
    Task<bool> ServingVersionBelongsToServingAsync(Guid servingId, Guid servingVersionId, CancellationToken ct = default);
    Task<ServingPhoto?> FindPhotoByServingAndClientIdAsync(Guid servingId, Guid clientPhotoId, bool tracking = false, CancellationToken ct = default);
    Task<ServingPhoto?> FindPhotoByIdAsync(Guid photoId, bool tracking = false, CancellationToken ct = default);
    Task<ServingPhoto?> FindPhotoWithServingContextAsync(Guid photoId, CancellationToken ct = default);
    Task<PendingPhotoPage> ListPendingPhotosAsync(int page, int pageSize, CancellationToken ct = default);
    Task<bool> IsParentLinkedToStudentAsync(Guid parentUserId, Guid studentId, CancellationToken ct = default);
    Task<bool> IsStudentEnrolledInClassOnDateAsync(Guid studentId, Guid classId, DateOnly date, CancellationToken ct = default);
    Task<List<ParentApprovedPhotoRecord>> ListApprovedPhotosForStudentAsync(Guid studentId, DateOnly? from, DateOnly? to, CancellationToken ct = default);
    void AddPhoto(ServingPhoto photo);
    void AddPhotoReview(ServingPhotoReview review);
    void DetachPhoto(ServingPhoto photo);
}
