using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Features.Meals;
using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MealTrace.Infrastructure.Persistence.Repositories;

internal sealed class EvidenceRepository(MealTraceDbContext db) : IEvidenceRepository
{
    public Task<bool> ServingExistsAsync(Guid servingId, CancellationToken ct = default) =>
        PersistenceErrors.ExecuteAsync(() =>
            db.Servings.AsNoTracking().AnyAsync(s => s.Id == servingId, ct));

    public Task<bool> ServingVersionBelongsToServingAsync(Guid servingId, Guid servingVersionId, CancellationToken ct = default) =>
        PersistenceErrors.ExecuteAsync(() =>
            db.ServingVersions.AsNoTracking().AnyAsync(v => v.Id == servingVersionId && v.ServingId == servingId, ct));

    public Task<ServingPhoto?> FindPhotoByServingAndClientIdAsync(Guid servingId, Guid clientPhotoId, bool tracking = false, CancellationToken ct = default) =>
        PersistenceErrors.ExecuteAsync(() =>
            (tracking ? db.ServingPhotos : db.ServingPhotos.AsNoTracking())
                .FirstOrDefaultAsync(p => p.ServingId == servingId && p.ClientPhotoId == clientPhotoId, ct));

    public Task<ServingPhoto?> FindPhotoByIdAsync(Guid photoId, bool tracking = false, CancellationToken ct = default) =>
        PersistenceErrors.ExecuteAsync(() =>
            (tracking ? db.ServingPhotos : db.ServingPhotos.AsNoTracking())
                .FirstOrDefaultAsync(p => p.Id == photoId, ct));

    public Task<ServingPhoto?> FindPhotoWithServingContextAsync(Guid photoId, CancellationToken ct = default) =>
        PersistenceErrors.ExecuteAsync(() =>
            db.ServingPhotos.AsNoTracking()
                .Include(p => p.Serving)
                .ThenInclude(s => s.MealDay)
                .FirstOrDefaultAsync(p => p.Id == photoId, ct));

    public Task<bool> IsParentLinkedToStudentAsync(Guid parentUserId, Guid studentId, CancellationToken ct = default) =>
        PersistenceErrors.ExecuteAsync(() =>
            db.ParentStudents.AsNoTracking().AnyAsync(ps => ps.UserId == parentUserId && ps.StudentId == studentId, ct));

    public Task<bool> IsStudentEnrolledInClassOnDateAsync(Guid studentId, Guid classId, DateOnly date, CancellationToken ct = default) =>
        PersistenceErrors.ExecuteAsync(() =>
            EnrollmentQueries.OnDate(db, date).AnyAsync(e => e.StudentId == studentId && e.ClassId == classId, ct));

    public Task<List<ParentApprovedPhotoRecord>> ListApprovedPhotosForStudentAsync(Guid studentId, DateOnly? from, DateOnly? to, CancellationToken ct = default) =>
        PersistenceErrors.ExecuteAsync(async () =>
        {
            var query = db.ServingPhotos.AsNoTracking()
                .Where(p => p.StorageState == "FINALIZED"
                    && p.ReviewState == "APPROVED"
                    && db.Enrollments.Any(e =>
                        e.StudentId == studentId
                        && e.ClassId == p.Serving.ClassId
                        && e.StartDate <= p.Serving.MealDay.Date
                        && (e.EndDate == null || e.EndDate > p.Serving.MealDay.Date)));

            if (from.HasValue)
            {
                query = query.Where(p => p.Serving.MealDay.Date >= from.Value);
            }

            if (to.HasValue)
            {
                query = query.Where(p => p.Serving.MealDay.Date <= to.Value);
            }

            return await query
                .OrderByDescending(p => p.Serving.MealDay.Date)
                .ThenByDescending(p => p.CapturedAt)
                .ThenBy(p => p.Id)
                .Select(p => new ParentApprovedPhotoRecord(
                    p.Id,
                    p.Serving.MealDay.Date,
                    p.Serving.MealDay.MealType,
                    p.CapturedAt,
                    p.CapturedAtOffsetMinutes))
                .ToListAsync(ct);
        });

    public void AddPhoto(ServingPhoto photo) => db.ServingPhotos.Add(photo);

    public void AddPhotoReview(ServingPhotoReview review) => db.ServingPhotoReviews.Add(review);

    public void DetachPhoto(ServingPhoto photo) => db.Entry(photo).State = EntityState.Detached;
}
