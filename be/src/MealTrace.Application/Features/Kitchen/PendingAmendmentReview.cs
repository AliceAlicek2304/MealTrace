using System.Data;
using MealTrace.Application.Abstractions;
using MealTrace.Domain.Entities;

namespace MealTrace.Application.Features.Kitchen;

internal static class PendingAmendmentReview
{
    // Only reacquire the lock, never replay a write. No pending rows, guards or
    // tracked changes from a rejected snapshot are used to build the command.
    internal static async Task<IDataTransaction> BeginAsync(IUnitOfWork unit, Guid dayId, Guid? classId,
        Func<Guid, CancellationToken, Task<MealDay?>> lockDay, Func<KitchenException> missing, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var transaction = await unit.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var keep = false;
            try
            {
                if (await lockDay(dayId, ct) is null) throw missing();
                if (await unit.KitchenSnapshotIsCurrentAsync(dayId, classId, ct))
                {
                    keep = true;
                    return transaction;
                }
            }
            finally
            {
                if (!keep) await transaction.DisposeAsync();
            }
        }
        throw new KitchenException(409, "KITCHEN_SNAPSHOT_CONFLICT",
            "Dữ liệu thay đổi liên tiếp. Hãy tải lại và đối chiếu trước khi xác nhận.");
    }

    // Both callers hold the MealDay lock and have read the pending rows for this scope.
    internal static void Validate(IReadOnlyCollection<PortionAmendment> pending, bool confirm, Guid[]? expected)
    {
        if (!confirm && pending.Count == 0) return;
        if (confirm && expected is { Length: > 0 } && expected.Length == pending.Count
            && !expected.Contains(Guid.Empty) && pending.Select(row => row.Id).ToHashSet().SetEquals(expected))
            return;

        throw new KitchenException(409,
            confirm ? "PENDING_AMENDMENTS_CHANGED" : "PENDING_AMENDMENTS_EXIST",
            confirm ? "Danh sách phiếu chờ đã thay đổi hoặc thiếu xác nhận. Hãy tải lại và xác nhận lại."
                    : $"Còn {pending.Count} phiếu đề xuất điều chỉnh đang chờ Admin duyệt.",
            new Dictionary<string, object?> { ["pendingCount"] = pending.Count });
    }
}
