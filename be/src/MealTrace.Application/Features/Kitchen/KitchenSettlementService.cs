using System.Data;
using System.Security.Cryptography;
using System.Text;
using MealTrace.Application.Abstractions;
using MealTrace.Application.Abstractions.Kitchen;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Application.Dtos.Portions;
using MealTrace.Application.Exceptions;
using MealTrace.Application.Models.Persistence;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
using MealTrace.Domain.Time;

namespace MealTrace.Application.Features.Kitchen;

public sealed class KitchenSettlementService(IKitchenSettlementRepository repository, ICurrentActor actor, TimeProvider clock, IUnitOfWork unitOfWork) : IKitchenSettlementService
{
    private static IEnumerable<IGrouping<Guid, PortionSettlement>> Groups(MealDay day) => day.Settlements
        .Where(s => s.ClassId.HasValue).GroupBy(s => s.ClassId!.Value);

    private static string Token(MealDay day)
    {
        var versions = Groups(day).OrderBy(g => g.Key).Select(g => g.OrderByDescending(s => s.Version).First().Id.ToString("N"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{day.Id:N}:{string.Join(":", versions)}")));
    }

    private static bool Acknowledged(MealDay day, string token) => day.Acknowledgements.Any(a => a.SnapshotToken == token);
    private static bool Complete(PortionSettlement snapshot) => snapshot.Count - snapshot.KitchenAdjustment == snapshot.Students.Count;
    private static SettlementStudentSummary Student(SettlementStudent child) => new() { StudentId = child.StudentId, StudentName = child.StudentName };

    private static bool IsValidSnapshotToken(string? snapshotToken) =>
        snapshotToken is { Length: 64 } && snapshotToken.All(Uri.IsHexDigit);

    private static (bool IsSessionLocked, DateTimeOffset? LockedAt) ResolveSessionLock(
        List<KitchenPreparationLockRow> dayLocks, int lockedClassCount, int totalClassCount)
    {
        var wholeDayLock = dayLocks.FirstOrDefault(l => l.ClassId is null);
        if (wholeDayLock is not null)
            return (true, wholeDayLock.LockedAt);
        if (totalClassCount > 0 && lockedClassCount == totalClassCount)
            return (true, dayLocks.Max(l => l.LockedAt));
        return (false, null);
    }

    private static KitchenSettlementSummary Summary(MealDay day, KitchenMealDayVisibility visibility)
    {
        var dayLocks = visibility.PreparationLocks.Where(l => l.MealDayId == day.Id).ToList();
        var wholeDayLocked = dayLocks.Any(l => l.ClassId is null);
        var classes = Groups(day).Select(g =>
        {
            var original = g.OrderBy(s => s.Version).First();
            var latest = g.OrderByDescending(s => s.Version).First();
            var complete = Complete(original) && Complete(latest);
            var rosterChanged = complete && !original.Students.Select(s => s.StudentId).ToHashSet()
                .SetEquals(latest.Students.Select(s => s.StudentId));
            var isClassLocked = wholeDayLocked || dayLocks.Any(l => l.ClassId == g.Key);
            var hasServing = visibility.ServingKeys.Contains(new KitchenServingClassKey(day.Id, g.Key));
            return new KitchenClassSummary(g.Key, latest.ClassName ?? original.ClassName ?? "Lớp học", original.Count,
                latest.Count, latest.Count - original.Count, latest.KitchenAdjustment, latest.Version)
            {
                IsPreparationLocked = isClassLocked,
                HasServing = hasServing,
                HasChangedSinceOriginal = original.Count != latest.Count || rosterChanged
            };
        }).OrderBy(c => c.ClassName).ToList();
        var ack = day.Acknowledgements.OrderByDescending(a => a.AcknowledgedAt).ThenBy(a => a.Id).FirstOrDefault();
        var token = Token(day);
        var (sessionLocked, lockedAt) = ResolveSessionLock(dayLocks, classes.Count(c => c.IsPreparationLocked), classes.Count);
        return new(day.Id, day.Date, day.MealType, day.CutoffAt, day.SettledAt!.Value,
            classes.Sum(c => c.OriginalCount), classes.Sum(c => c.AppliedCount), classes.Sum(c => c.Diff),
            Acknowledged(day, token), ack?.AcknowledgedAt, ack?.AcknowledgedBy, ack?.AcknowledgedByName, classes, token)
        {
            PendingAmendmentCount = visibility.PendingAmendmentCounts.GetValueOrDefault(day.Id),
            IsPreparationLocked = sessionLocked,
            PreparationLockedAt = lockedAt
        };
    }

    // Bounded compatibility endpoint. Interactive clients use the paginated search endpoint.
    public async Task<List<KitchenSettlementSummary>> ListSettlementsAsync(DateOnly? date, CancellationToken ct)
    {
        var days = await repository.ListSettledMealDaysAsync(date, 0, 100, ct);
        var visibility = await repository.GetMealDayVisibilityAsync(days.Select(d => d.Id).ToArray(), ct);
        return days.Select(d => Summary(d, visibility)).ToList();
    }

    public async Task<KitchenSettlementPage> SearchSettlementsAsync(DateOnly? date, int? page, int? pageSize, CancellationToken ct)
    {
        var number = Math.Clamp(page ?? 1, 1, 100000);
        var size = Math.Clamp(pageSize ?? 20, 1, 100);
        var total = await repository.CountSettledMealDaysAsync(date, ct);
        var days = await repository.ListSettledMealDaysAsync(date, (number - 1) * size, size, ct);
        var visibility = await repository.GetMealDayVisibilityAsync(days.Select(d => d.Id).ToArray(), ct);
        return new(days.Select(d => Summary(d, visibility)).ToList(), total, number, size);
    }

    private async Task<MealDay> ReadSettled(Guid id, CancellationToken ct)
    {
        var day = await repository.FindSettledMealDayWithDetailsAsync(id, ct)
            ?? throw KitchenException.NotFound("MEAL_DAY_NOT_FOUND", "Không tìm thấy phiên ăn.");
        if (day.IsCancelled) throw new KitchenException(409, "CANCELLED", "Phiên ăn đã bị hủy.");
        if (day.SettledAt is null || !Groups(day).Any())
            throw new KitchenException(409, "NOT_SETTLED", "Phiên ăn chưa có bản chốt theo lớp để đối chiếu.");
        return day;
    }

    private static KitchenClassDiff ClassDiff(IGrouping<Guid, PortionSettlement> group, Guid mealDayId, List<KitchenPreparationLockRow> dayLocks, HashSet<KitchenServingClassKey> servingKeys)
    {
        var original = group.OrderBy(s => s.Version).First();
        var latest = group.OrderByDescending(s => s.Version).First();
        var complete = Complete(original) && Complete(latest);
        var originalIds = original.Students.Select(s => s.StudentId).ToHashSet();
        var latestIds = latest.Students.Select(s => s.StudentId).ToHashSet();
        var added = complete ? latest.Students.Where(s => !originalIds.Contains(s.StudentId)).Select(Student).ToList() : [];
        var removed = complete ? original.Students.Where(s => !latestIds.Contains(s.StudentId)).Select(Student).ToList() : [];
        var isClassLocked = dayLocks.Any(l => l.ClassId is null || l.ClassId == group.Key);
        var hasServing = servingKeys.Contains(new KitchenServingClassKey(mealDayId, group.Key));
        return new(group.Key, latest.ClassName ?? original.ClassName ?? "Lớp học", original.Count, latest.Count,
            latest.Count - original.Count, latest.KitchenAdjustment, latest.Version,
            added, removed, complete)
        {
            IsPreparationLocked = isClassLocked,
            HasServing = hasServing,
            HasChangedSinceOriginal = original.Count != latest.Count || added.Count > 0 || removed.Count > 0
        };
    }

    public async Task<KitchenSettlementDiffResponse> GetSettlementDiffAsync(Guid mealDayId, CancellationToken ct)
    {
        var day = await ReadSettled(mealDayId, ct);
        var visibility = await repository.GetMealDayVisibilityAsync([mealDayId], ct);
        var dayLocks = visibility.PreparationLocks.Where(l => l.MealDayId == mealDayId).ToList();
        var classes = Groups(day).Select(g => ClassDiff(g, mealDayId, dayLocks, visibility.ServingKeys)).OrderBy(c => c.ClassName).ToList();
        var token = Token(day);
        var (sessionLocked, lockedAt) = ResolveSessionLock(dayLocks, classes.Count(c => c.IsPreparationLocked), classes.Count);
        return new(day.Id, day.Date, day.MealType, day.CutoffAt, day.SettledAt!.Value,
            classes.Sum(c => c.OriginalCount), classes.Sum(c => c.AppliedCount), classes.Sum(c => c.Diff),
            classes.Sum(c => c.KitchenAdjustment), classes, token, Acknowledged(day, token))
        {
            PublishedMenu = await repository.ReadPublishedMenuAsync(day.Id, ct),
            PendingAmendmentCount = visibility.PendingAmendmentCounts.GetValueOrDefault(mealDayId),
            IsPreparationLocked = sessionLocked,
            PreparationLockedAt = lockedAt
        };
    }

    public async Task<SettlementAcknowledgementResponse> AcknowledgeSettlementAsync(Guid mealDayId, AcknowledgeSettlementRequest request, CancellationToken ct)
    {
        if (!actor.IsInRole(RoleNames.KitchenStaff) || actor.IsInRole(RoleNames.Admin))
            throw new KitchenException(403, "FORBIDDEN", "Chỉ nhân viên bếp được xác nhận tiếp nhận suất ăn.");
        if (request.Note?.Trim().Length > 500 || !IsValidSnapshotToken(request.SnapshotToken))
            throw new KitchenException(400, "INVALID_INPUT", "Cần đối chiếu bản suất hiện tại; ghi chú tối đa 500 ký tự.");
        await using var transaction = await unitOfWork.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (await repository.LockMealDayAsync(mealDayId, ct) is null)
            throw KitchenException.NotFound("MEAL_DAY_NOT_FOUND", "Không tìm thấy phiên ăn.");
        var day = await ReadSettled(mealDayId, ct);
        var token = Token(day);
        if (request.SnapshotToken != token)
            throw new KitchenException(409, "STALE_SETTLEMENT", "Bản suất đã thay đổi. Vui lòng tải lại và đối chiếu trước khi xác nhận.");
        // Repeat taps are idempotent for the same actor and immutable snapshot.
        var actorId = actor.UserId ?? throw new InvalidOperationException("An authenticated actor is required.");
        var ack = day.Acknowledgements.FirstOrDefault(a => a.SnapshotToken == token && a.AcknowledgedBy == actorId.ToString());
        if (ack is null)
        {
            var now = clock.GetUtcNow();
            if (day.Date != SchoolTime.Today(now))
                throw new KitchenException(409, "ACK_DATE_MISMATCH", "Bếp chỉ được tiếp nhận vào đúng ngày ăn theo giờ Việt Nam.");
            ack = new SettlementAcknowledgement {
                MealDayId = mealDayId, AcknowledgedAt = now, AcknowledgedBy = actorId.ToString(),
                AcknowledgedByName = await repository.GetActorNameAsync(actorId, ct), SnapshotToken = token,
                PortionsCount = Groups(day).Sum(g => g.OrderByDescending(s => s.Version).First().Count),
                Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim()
            };
            repository.AddAcknowledgement(ack);
            await unitOfWork.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync();
        return Response(ack);
    }

    private static SettlementAcknowledgementResponse Response(SettlementAcknowledgement ack) => new(ack.Id, ack.MealDayId,
        ack.AcknowledgedAt, ack.AcknowledgedBy, ack.AcknowledgedByName, ack.PortionsCount, ack.Note, ack.SnapshotToken);

    public async Task<List<SettlementAcknowledgementResponse>> ListAcknowledgementsAsync(Guid mealDayId, CancellationToken ct)
    {
        if (await repository.FindSettledMealDayWithDetailsAsync(mealDayId, ct) is null)
            throw KitchenException.NotFound("MEAL_DAY_NOT_FOUND", "Không tìm thấy phiên ăn.");
        return (await repository.ListAcknowledgementsAsync(mealDayId, ct)).Select(Response).ToList();
    }

    public async Task<KitchenPreparationLockWriteResult> LockPreparationAsync(Guid mealDayId, LockPreparationRequest request, CancellationToken ct)
    {
        if (!actor.IsInRole(RoleNames.KitchenStaff) || actor.IsInRole(RoleNames.Admin))
            throw new KitchenException(403, "FORBIDDEN", "Chỉ nhân viên bếp được bắt đầu chế biến và chốt xuất nấu.");

        var validation = new ValidationErrors();
        if (!IsValidSnapshotToken(request.SnapshotToken))
            validation.Add("snapshotToken", "Cần SnapshotToken 64 ký tự hex từ bản suất hiện tại.");
        var trimmedNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        if (trimmedNote?.Length > 500)
            validation.Add("note", "Ghi chú tối đa 500 ký tự.");
        if (request.ClassId is Guid cid && cid == Guid.Empty)
            validation.Add("classId", "ClassId không hợp lệ.");
        validation.ThrowIfAny();

        await using var transaction = await unitOfWork.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (await repository.LockMealDayAsync(mealDayId, ct) is null)
            throw KitchenException.NotFound("MEAL_DAY_NOT_FOUND", "Không tìm thấy phiên ăn.");

        var day = await ReadSettled(mealDayId, ct);
        var groups = Groups(day).ToList();
        if (request.ClassId is Guid targetClassId && groups.All(g => g.Key != targetClassId))
            throw KitchenException.NotFound("CLASS_NOT_FOUND", "Không tìm thấy lớp học trong bản chốt suất của phiên ăn này.");

        var currentToken = Token(day);
        if (!string.Equals(request.SnapshotToken, currentToken, StringComparison.Ordinal))
            throw new KitchenException(409, "STALE_SETTLEMENT", "Bản suất đã thay đổi. Vui lòng tải lại và đối chiếu trước khi bắt đầu chế biến.");

        if (!Acknowledged(day, currentToken))
            throw new KitchenException(409, "KITCHEN_ACK_REQUIRED", "Bếp phải xác nhận tiếp nhận bản suất hiện hành trước khi bắt đầu chế biến.");

        var existingLocks = await repository.ListPreparationLocksAsync(mealDayId, ct);
        if (request.ClassId is Guid lockedClassId)
        {
            var existing = existingLocks.FirstOrDefault(l => l.ClassId == lockedClassId)
                ?? existingLocks.FirstOrDefault(l => l.ClassId is null);
            if (existing is not null)
                return new KitchenPreparationLockWriteResult(MapLock(existing, 0), IsIdempotentReplay: true);
        }
        else
        {
            var existingWholeDay = existingLocks.FirstOrDefault(l => l.ClassId is null);
            if (existingWholeDay is not null)
                return new KitchenPreparationLockWriteResult(MapLock(existingWholeDay, 0), IsIdempotentReplay: true);
        }

        var pending = await repository.ListPendingAmendmentsForUpdateAsync(mealDayId, request.ClassId, ct);
        if (pending.Count > 0 && !request.ConfirmClosePendingAmendments)
            throw new KitchenException(409, "PENDING_AMENDMENTS_EXIST",
                $"Còn {pending.Count} phiếu đề xuất điều chỉnh đang chờ Admin duyệt.",
                new Dictionary<string, object?> { ["pendingCount"] = pending.Count });

        var actorId = actor.UserId ?? throw new InvalidOperationException("An authenticated actor is required.");
        var actorName = await repository.GetActorNameAsync(actorId, ct);
        var now = clock.GetUtcNow();

        if (pending.Count > 0)
        {
            var resolutions = pending.Select(amendment => new PortionAmendmentResolution
            {
                AmendmentId = amendment.Id,
                Approved = false,
                Outcome = PortionAmendmentResolution.Outcomes.Expired,
                AppliedSettlementId = null,
                Reason = "Hệ thống tự đóng: Bếp đã chốt xuất nấu trên bản suất hiện hành.",
                ReviewedBy = actorId,
                ReviewedByName = actorName,
                ReviewedAt = now
            }).ToList();
            repository.AddAmendmentResolutions(resolutions);
        }

        Guid? settlementId = request.ClassId is Guid requestedClassId
            ? groups.First(g => g.Key == requestedClassId).OrderByDescending(s => s.Version).First().Id
            : null;
        var prepLock = new KitchenPreparationLock
        {
            MealDayId = mealDayId,
            ClassId = request.ClassId,
            SettlementId = settlementId,
            SnapshotToken = currentToken,
            LockedAt = now,
            LockedByUserId = actorId,
            LockedByName = actorName,
            Note = trimmedNote
        };
        repository.AddPreparationLock(prepLock);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (PersistenceConflictException)
        {
            throw new KitchenException(409, "PREPARATION_LOCK_CONFLICT", "Trạng thái chốt chế biến vừa thay đổi bởi yêu cầu khác. Vui lòng tải lại.");
        }

        return new KitchenPreparationLockWriteResult(MapLock(prepLock, pending.Count), IsIdempotentReplay: false);
    }

    private static KitchenPreparationLockResponse MapLock(KitchenPreparationLock entity, int expiredAmendmentCount) => new(
        entity.Id,
        entity.MealDayId,
        entity.ClassId,
        entity.SnapshotToken,
        entity.LockedAt,
        entity.LockedByUserId.ToString(),
        entity.LockedByName,
        expiredAmendmentCount,
        entity.Note);
}
