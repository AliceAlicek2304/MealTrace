using MealTrace.Application.Dtos.Portions;
using MealTrace.Application.Dtos.Workflow;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace MealTrace.Application.Dtos.Kitchen;

public record KitchenSettlementSummary(
    Guid MealDayId,
    DateOnly Date,
    string SessionType,
    DateTimeOffset CutoffAt,
    DateTimeOffset SettledAt,
    int OriginalPortions,
    int AppliedPortions,
    int Diff,
    bool IsAcknowledged,
    DateTimeOffset? LastAcknowledgedAt,
    string? LastAcknowledgedBy,
    string? LastAcknowledgedByName,
    List<KitchenClassSummary> Classes,
    string SnapshotToken
)
{
    public int PendingAmendmentCount { get; init; }
    public bool IsPreparationLocked { get; init; }
    public DateTimeOffset? PreparationLockedAt { get; init; }
}

public record KitchenClassSummary(
    Guid ClassId,
    string ClassName,
    int OriginalCount,
    int AppliedCount,
    int Diff,
    int KitchenAdjustment,
    int Version
)
{
    public bool IsPreparationLocked { get; init; }
    public bool HasServing { get; init; }
    public bool HasChangedSinceOriginal { get; init; }
}

public record KitchenSettlementDiffResponse(
    Guid MealDayId,
    DateOnly Date,
    string SessionType,
    DateTimeOffset CutoffAt,
    DateTimeOffset SettledAt,
    int OriginalTotal,
    int AppliedTotal,
    int TotalDiff,
    int TotalKitchenAdjustment,
    List<KitchenClassDiff> ClassDiffs,
    string SnapshotToken,
    bool IsAcknowledged
)
{
    public PublishedMealMenu? PublishedMenu { get; init; }
    public int PendingAmendmentCount { get; init; }
    public bool IsPreparationLocked { get; init; }
    public DateTimeOffset? PreparationLockedAt { get; init; }
}

public record KitchenClassDiff(
    Guid ClassId,
    string ClassName,
    int OriginalCount,
    int AppliedCount,
    int Diff,
    int KitchenAdjustment,
    int CurrentVersion,
    List<SettlementStudentSummary> AddedStudents,
    List<SettlementStudentSummary> RemovedStudents,
    bool HasCompleteRoster
)
{
    public bool IsPreparationLocked { get; init; }
    public bool HasServing { get; init; }
    public bool HasChangedSinceOriginal { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record AcknowledgeSettlementRequest(string? Note, [property: Required, StringLength(64, MinimumLength = 64)] string? SnapshotToken = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record LockPreparationRequest(
    [property: Required, StringLength(64, MinimumLength = 64)] string? SnapshotToken = null,
    Guid? ClassId = null,
    bool ConfirmClosePendingAmendments = false,
    [property: StringLength(500)] string? Note = null)
{
    public Guid[]? ExpectedPendingAmendmentIds { get; init; }
}

public record KitchenPreparationLockResponse(
    Guid Id,
    Guid MealDayId,
    Guid? ClassId,
    string SnapshotToken,
    DateTimeOffset LockedAt,
    string LockedBy,
    string? LockedByName,
    int ExpiredAmendmentCount,
    string? Note);

public record KitchenPreparationLockWriteResult(
    KitchenPreparationLockResponse Response,
    bool IsIdempotentReplay);

public record SettlementAcknowledgementResponse(
    Guid Id,
    Guid MealDayId,
    DateTimeOffset AcknowledgedAt,
    string AcknowledgedBy,
    string? AcknowledgedByName,
    int PortionsCount,
    string? Note,
    string? SnapshotToken
);

public record KitchenSettlementPage(List<KitchenSettlementSummary> Items, int Total, int Page, int PageSize);
