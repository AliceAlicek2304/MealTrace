using MealTrace.Application.Abstractions;
using MealTrace.Application.Abstractions.Meals;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Dtos.Meals;
using MealTrace.Application.Exceptions;
using MealTrace.Application.Features.Kitchen;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;

namespace MealTrace.Application.Features.Meals;

public sealed class EvidenceService(
    IEvidenceRepository repository,
    IPhotoStorage storage,
    IUnitOfWork unitOfWork,
    ICurrentActor actor,
    TimeProvider clock) : IEvidenceService
{
    public async Task<PhotoUploadResult> UploadServingPhotoAsync(
        Guid servingId,
        PhotoUploadMetadata metadata,
        byte[] fileBytes,
        CancellationToken ct = default)
    {
        if (!actor.IsInRole(RoleNames.KitchenStaff) || actor.IsInRole(RoleNames.Admin) || actor.UserId is not { } actorId)
        {
            throw new KitchenException(403, "FORBIDDEN", "Chỉ nhân viên bếp được phép tải ảnh minh chứng suất ăn.");
        }

        if (fileBytes is null || fileBytes.Length == 0)
        {
            throw new KitchenException(400, "INVALID_IMAGE_CONTENT", "Nội dung ảnh không được để trống.");
        }

        if (fileBytes.Length > PhotoMediaSanitizer.MaxPhotoBytes)
        {
            throw new KitchenException(413, "FILE_TOO_LARGE", "Dung lượng ảnh vượt quá giới hạn 10 MiB.");
        }

        if (metadata is null)
        {
            throw new KitchenException(400, "INVALID_METADATA", "Thiếu thông tin metadata của ảnh.");
        }

        if (metadata.ClientPhotoId == Guid.Empty)
        {
            throw new KitchenException(400, "INVALID_CLIENT_PHOTO_ID", "ClientPhotoId không hợp lệ.");
        }

        if (metadata.ServingVersionId == Guid.Empty)
        {
            throw new KitchenException(400, "INVALID_SERVING_VERSION", "ServingVersionId không hợp lệ.");
        }

        if (metadata.CapturedAt == default)
        {
            throw new KitchenException(400, "INVALID_CAPTURED_AT", "CapturedAt không hợp lệ.");
        }

        var normalizedMetaSha256 = NormalizeSha256(metadata.Sha256);
        if (normalizedMetaSha256 is null)
        {
            throw new KitchenException(400, "INVALID_SHA256", "SHA-256 phải là chuỗi 64 ký tự hex.");
        }

        var sanitized = PhotoMediaSanitizer.SanitizeAndValidate(fileBytes, metadata.ContentType);
        if (!string.Equals(sanitized.OriginalSha256, normalizedMetaSha256, StringComparison.Ordinal))
        {
            throw new KitchenException(400, "CHECKSUM_MISMATCH", "Mã băm SHA-256 của ảnh không khớp metadata.");
        }

        if (!await repository.ServingExistsAsync(servingId, ct))
        {
            throw KitchenException.NotFound("SERVING_NOT_FOUND", "Không tìm thấy bản ghi suất ăn.");
        }

        if (!await repository.ServingVersionBelongsToServingAsync(servingId, metadata.ServingVersionId, ct))
        {
            throw new KitchenException(400, "INVALID_SERVING_VERSION", "ServingVersionId không thuộc bản ghi suất ăn này.");
        }

        var existing = await repository.FindPhotoByServingAndClientIdAsync(servingId, metadata.ClientPhotoId, tracking: true, ct);
        if (existing is not null)
        {
            return await HandleExistingUploadAsync(existing, sanitized, metadata.ServingVersionId, actorId, ct);
        }

        var photoId = Guid.NewGuid();
        var capturedAtUtc = metadata.CapturedAt.ToUniversalTime();
        var receivedAtUtc = clock.GetUtcNow().ToUniversalTime();
        var offsetMinutes = checked((short)metadata.CapturedAt.Offset.TotalMinutes);
        var clockSkewFlagged = capturedAtUtc > receivedAtUtc.AddMinutes(5) || capturedAtUtc < receivedAtUtc.AddDays(-7);

        var photo = new ServingPhoto
        {
            Id = photoId,
            ServingId = servingId,
            ServingVersionId = metadata.ServingVersionId,
            ClientPhotoId = metadata.ClientPhotoId,
            UploadedByUserId = actorId,
            OriginalSha256 = sanitized.OriginalSha256,
            ServedSha256 = sanitized.ServedSha256,
            ContentType = sanitized.ContentType,
            OriginalSizeBytes = sanitized.OriginalSizeBytes,
            ServedSizeBytes = sanitized.ServedSizeBytes,
            ExifStripped = sanitized.ExifStripped,
            ObjectKey = $"{servingId:N}/{photoId:N}.{sanitized.Extension}",
            StorageState = "STAGING",
            SyncState = "STAGING",
            CapturedAt = capturedAtUtc,
            CapturedAtOffsetMinutes = offsetMinutes,
            ReceivedAt = receivedAtUtc,
            ClockSkewFlagged = clockSkewFlagged,
            ReviewState = "PENDING_REVIEW",
            ReviewVersion = 1
        };

        repository.AddPhoto(photo);
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (PersistenceConflictException)
        {
            repository.DetachPhoto(photo);
            return await ResolveConcurrentUploadAsync(servingId, metadata, sanitized, actorId, ct);
        }

        await storage.WriteAtomicVerifiedAsync(photo.ObjectKey, sanitized.ServedBytes, photo.ServedSha256, ct);
        photo.StorageState = "FINALIZED";
        photo.SyncState = "SYNCED";
        await unitOfWork.SaveChangesAsync(ct);

        return new PhotoUploadResult(ToUploadResponse(photo), IsReplay: false);
    }

    public async Task<PhotoDetailResponse?> GetKitchenPhotoAsync(Guid photoId, CancellationToken ct = default)
    {
        if (!actor.IsInRole(RoleNames.KitchenStaff) && !actor.IsInRole(RoleNames.Admin))
        {
            throw new KitchenException(403, "FORBIDDEN", "Bạn không có quyền xem thông tin ảnh minh chứng.");
        }

        var photo = await repository.FindPhotoByIdAsync(photoId, tracking: false, ct);
        if (photo is null || !string.Equals(photo.StorageState, "FINALIZED", StringComparison.Ordinal))
        {
            return null;
        }

        return new PhotoDetailResponse(
            photo.Id,
            photo.ServingId,
            photo.ClientPhotoId,
            photo.ServingVersionId,
            ReconstructCapturedAt(photo.CapturedAt, photo.CapturedAtOffsetMinutes),
            photo.ReceivedAt,
            photo.SyncState,
            photo.ReviewState,
            photo.ReviewVersion,
            photo.ReviewReason,
            photo.ReviewedAt,
            photo.ReviewedByUserId,
            photo.OriginalSha256,
            photo.ServedSha256,
            photo.ExifStripped,
            photo.ClockSkewFlagged,
            actor.IsInRole(RoleNames.Admin) ? $"/api/admin/photos/{photo.Id}/content" : null);
    }

    public Task<PendingPhotoPage> ListPendingPhotosAsync(int? page, int? pageSize, CancellationToken ct = default)
    {
        EnsureAdmin();
        return repository.ListPendingPhotosAsync(Math.Clamp(page ?? 1, 1, 100_000), Math.Clamp(pageSize ?? 20, 1, 50), ct);
    }

    public async Task<PhotoContentResult> GetAdminPhotoContentAsync(Guid photoId, CancellationToken ct = default)
    {
        EnsureAdmin();
        var photo = await repository.FindPhotoByIdAsync(photoId, tracking: false, ct);
        if (photo is null || photo.StorageState != "FINALIZED")
        {
            throw KitchenException.NotFound("PHOTO_NOT_FOUND", "Không tìm thấy ảnh minh chứng.");
        }
        return await ReadPhotoContentAsync(photo, ct);
    }

    public async Task<PhotoContentResult> GetKitchenPhotoContentAsync(Guid photoId, CancellationToken ct = default)
    {
        if (!actor.IsInRole(RoleNames.KitchenStaff) && !actor.IsInRole(RoleNames.Admin))
        {
            throw new KitchenException(403, "FORBIDDEN", "Bạn không có quyền xem ảnh minh chứng.");
        }

        var photo = await repository.FindPhotoByIdAsync(photoId, tracking: false, ct);
        if (photo is null || !string.Equals(photo.StorageState, "FINALIZED", StringComparison.Ordinal))
        {
            throw KitchenException.NotFound("PHOTO_NOT_FOUND", "Không tìm thấy ảnh minh chứng.");
        }

        return await ReadPhotoContentAsync(photo, ct);
    }

    private void EnsureAdmin()
    {
        if (!actor.IsInRole(RoleNames.Admin) || actor.UserId is null)
        {
            throw new KitchenException(403, "FORBIDDEN", "Chỉ quản trị viên có quyền kiểm duyệt ảnh minh chứng.");
        }
    }

    public async Task<PhotoReviewResponse> ReviewPhotoAsync(Guid photoId, ReviewPhotoRequest request, CancellationToken ct = default)
    {
        if (!actor.IsInRole(RoleNames.Admin) || actor.UserId is not { } actorId)
        {
            throw new KitchenException(403, "FORBIDDEN", "Chỉ quản trị viên mới có quyền kiểm duyệt ảnh minh chứng.");
        }

        if (request is null)
        {
            throw new KitchenException(400, "INVALID_REVIEW_DECISION", "Thiếu nội dung kiểm duyệt ảnh.");
        }

        var decision = (request.Decision ?? string.Empty).Trim().ToLowerInvariant();
        if (decision is not ("approve" or "reject"))
        {
            throw new KitchenException(400, "INVALID_REVIEW_DECISION", "Quyết định kiểm duyệt phải là 'approve' hoặc 'reject'.");
        }

        var trimmedReason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        if (decision == "reject" && (trimmedReason is null || trimmedReason.Length > 500))
        {
            throw new KitchenException(400, "REVIEW_REASON_REQUIRED", "Bắt buộc nhập lý do hợp lệ (tối đa 500 ký tự) khi từ chối ảnh.");
        }

        if (trimmedReason is { Length: > 500 })
        {
            throw new KitchenException(400, "REVIEW_REASON_REQUIRED", "Lý do kiểm duyệt tối đa 500 ký tự.");
        }

        var photo = await repository.FindPhotoByIdAsync(photoId, tracking: true, ct);
        if (photo is null || !string.Equals(photo.StorageState, "FINALIZED", StringComparison.Ordinal))
        {
            throw KitchenException.NotFound("PHOTO_NOT_FOUND", "Không tìm thấy ảnh minh chứng.");
        }

        if (string.Equals(photo.ReviewState, "APPROVED", StringComparison.Ordinal))
        {
            throw new KitchenException(409, "PHOTO_ALREADY_APPROVED", "Ảnh đã được phê duyệt trước đó và không thể ghi đè.");
        }

        if (request.ExpectedVersion != photo.ReviewVersion)
        {
            throw new KitchenException(409, "REVIEW_VERSION_CONFLICT", "Phiên bản kiểm duyệt ảnh đã thay đổi. Vui lòng tải lại.");
        }

        if (string.Equals(photo.ReviewState, "REJECTED", StringComparison.Ordinal))
        {
            throw new KitchenException(409, "PHOTO_ALREADY_REJECTED", "Ảnh đã bị từ chối; hãy tải lên ảnh thay thế mới.");
        }

        var newReviewState = decision == "approve" ? "APPROVED" : "REJECTED";
        var reviewedAt = clock.GetUtcNow().ToUniversalTime();

        photo.ReviewVersion += 1;
        photo.ReviewState = newReviewState;
        photo.ReviewReason = trimmedReason;
        photo.ReviewedAt = reviewedAt;
        photo.ReviewedByUserId = actorId;

        repository.AddPhotoReview(new ServingPhotoReview
        {
            ServingPhotoId = photo.Id,
            ReviewVersion = photo.ReviewVersion,
            Decision = newReviewState,
            Reason = trimmedReason,
            ReviewedByUserId = actorId,
            ReviewedAt = reviewedAt
        });

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (PersistenceConflictException)
        {
            throw new KitchenException(409, "REVIEW_VERSION_CONFLICT", "Phiên bản kiểm duyệt ảnh đã thay đổi. Vui lòng tải lại.");
        }

        return new PhotoReviewResponse(
            photo.Id,
            photo.ClientPhotoId,
            photo.ServingVersionId,
            photo.SyncState,
            photo.ReviewState,
            photo.ReviewVersion,
            photo.ReviewReason,
            reviewedAt,
            actorId);
    }

    public async Task<ParentPhotoListResponse> ListParentStudentPhotosAsync(
        Guid studentId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default)
    {
        if (!actor.IsInRole(RoleNames.Parent) || actor.UserId is not { } actorId)
        {
            throw new KitchenException(403, "FORBIDDEN", "Chỉ phụ huynh được phép xem ảnh của trẻ.");
        }

        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            throw new KitchenException(400, "INVALID_DATE_RANGE", "Ngày bắt đầu phải nhỏ hơn hoặc bằng ngày kết thúc.");
        }

        if (!await repository.IsParentLinkedToStudentAsync(actorId, studentId, ct))
        {
            throw new KitchenException(403, "PARENT_STUDENT_FORBIDDEN", "Bạn không có quyền truy cập ảnh của trẻ này.");
        }

        var records = await repository.ListApprovedPhotosForStudentAsync(studentId, from, to, ct);
        var items = records.Select(item => new ParentPhotoItem(
            item.PhotoId,
            item.MealDate,
            item.MealType,
            ReconstructCapturedAt(item.CapturedAt, item.CapturedAtOffsetMinutes),
            $"/api/parent/students/{studentId}/photos/{item.PhotoId}/content")).ToList();

        return new ParentPhotoListResponse(items);
    }

    public async Task<PhotoContentResult> GetParentPhotoContentAsync(Guid studentId, Guid photoId, CancellationToken ct = default)
    {
        if (!actor.IsInRole(RoleNames.Parent) || actor.UserId is not { } actorId)
        {
            throw new KitchenException(403, "FORBIDDEN", "Chỉ phụ huynh được phép tải ảnh của trẻ.");
        }

        if (!await repository.IsParentLinkedToStudentAsync(actorId, studentId, ct))
        {
            throw new KitchenException(403, "PARENT_STUDENT_FORBIDDEN", "Bạn không có quyền truy cập ảnh của trẻ này.");
        }

        var photo = await repository.FindPhotoWithServingContextAsync(photoId, ct);
        if (photo is null || !string.Equals(photo.StorageState, "FINALIZED", StringComparison.Ordinal))
        {
            throw KitchenException.NotFound("PHOTO_NOT_FOUND", "Không tìm thấy ảnh minh chứng.");
        }

        if (!string.Equals(photo.ReviewState, "APPROVED", StringComparison.Ordinal)
            || !await repository.IsStudentEnrolledInClassOnDateAsync(studentId, photo.Serving.ClassId, photo.Serving.MealDay.Date, ct))
        {
            throw new KitchenException(403, "PHOTO_ACCESS_FORBIDDEN", "Bạn không có quyền truy cập ảnh minh chứng này.");
        }

        return await ReadPhotoContentAsync(photo, ct);
    }

    private async Task<PhotoContentResult> ReadPhotoContentAsync(ServingPhoto photo, CancellationToken ct)
    {
        var bytes = await storage.ReadBytesAsync(photo.ObjectKey, ct);
        if (bytes is null || bytes.Length == 0)
        {
            throw new KitchenException(500, "PHOTO_STORAGE_MISSING", "Không tìm thấy dữ liệu ảnh.");
        }

        var ext = string.Equals(photo.ContentType, "image/png", StringComparison.Ordinal) ? "png" : "jpg";
        return new PhotoContentResult(bytes, photo.ContentType, $"photo-{photo.Id:N}.{ext}");
    }

    private async Task<PhotoUploadResult> HandleExistingUploadAsync(
        ServingPhoto existing,
        SanitizedPhotoMedia sanitized,
        Guid servingVersionId,
        Guid actorId,
        CancellationToken ct)
    {
        EnsureIdempotencyMatch(existing, sanitized.OriginalSha256, servingVersionId, actorId);

        if (string.Equals(existing.StorageState, "FINALIZED", StringComparison.Ordinal)
            && await storage.ExistsAsync(existing.ObjectKey, ct))
        {
            return new PhotoUploadResult(ToUploadResponse(existing), IsReplay: true);
        }

        await storage.WriteAtomicVerifiedAsync(existing.ObjectKey, sanitized.ServedBytes, existing.ServedSha256, ct);
        if (!string.Equals(existing.StorageState, "FINALIZED", StringComparison.Ordinal)
            || !string.Equals(existing.SyncState, "SYNCED", StringComparison.Ordinal))
        {
            existing.StorageState = "FINALIZED";
            existing.SyncState = "SYNCED";
            await unitOfWork.SaveChangesAsync(ct);
        }

        return new PhotoUploadResult(ToUploadResponse(existing), IsReplay: true);
    }

    private async Task<PhotoUploadResult> ResolveConcurrentUploadAsync(
        Guid servingId,
        PhotoUploadMetadata metadata,
        SanitizedPhotoMedia sanitized,
        Guid actorId,
        CancellationToken ct)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var winner = await repository.FindPhotoByServingAndClientIdAsync(servingId, metadata.ClientPhotoId, tracking: false, ct);
            if (winner is not null)
            {
                EnsureIdempotencyMatch(winner, sanitized.OriginalSha256, metadata.ServingVersionId, actorId);
                if (string.Equals(winner.StorageState, "FINALIZED", StringComparison.Ordinal)
                    && await storage.ExistsAsync(winner.ObjectKey, ct))
                {
                    return new PhotoUploadResult(ToUploadResponse(winner), IsReplay: true);
                }
            }

            await Task.Delay(50, ct);
        }

        var trackedWinner = await repository.FindPhotoByServingAndClientIdAsync(servingId, metadata.ClientPhotoId, tracking: true, ct);
        if (trackedWinner is null)
        {
            throw new KitchenException(409, "PHOTO_IDEMPOTENCY_CONFLICT", "Xung đột đồng thời khi tải ảnh. Vui lòng thử lại.");
        }

        return await HandleExistingUploadAsync(trackedWinner, sanitized, metadata.ServingVersionId, actorId, ct);
    }

    private static void EnsureIdempotencyMatch(
        ServingPhoto existing,
        string originalSha256,
        Guid servingVersionId,
        Guid actorId)
    {
        if (!string.Equals(existing.OriginalSha256, originalSha256, StringComparison.OrdinalIgnoreCase)
            || existing.ServingVersionId != servingVersionId
            || existing.UploadedByUserId != actorId)
        {
            throw new KitchenException(409, "PHOTO_IDEMPOTENCY_CONFLICT", "ClientPhotoId đã tồn tại nhưng nội dung hoặc thông tin suất ăn không khớp.");
        }
    }

    private static PhotoUploadResponse ToUploadResponse(ServingPhoto photo) =>
        new(
            photo.Id,
            photo.ClientPhotoId,
            photo.ServingVersionId,
            photo.SyncState,
            photo.ReviewState,
            ReconstructCapturedAt(photo.CapturedAt, photo.CapturedAtOffsetMinutes),
            photo.ReceivedAt,
            photo.ClockSkewFlagged);

    private static DateTimeOffset ReconstructCapturedAt(DateTimeOffset capturedAtUtc, short offsetMinutes) =>
        capturedAtUtc.ToOffset(TimeSpan.FromMinutes(offsetMinutes));

    private static string? NormalizeSha256(string? sha256)
    {
        if (string.IsNullOrWhiteSpace(sha256))
        {
            return null;
        }

        var normalized = sha256.Trim().ToLowerInvariant();
        if (normalized.Length != 64)
        {
            return null;
        }

        foreach (var c in normalized)
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return null;
            }
        }

        return normalized;
    }
}
