namespace MealTrace.Application.Models.Persistence;

public sealed record KitchenPreparationLockRow(Guid MealDayId, Guid? ClassId, DateTimeOffset LockedAt);

public sealed record KitchenServingClassKey(Guid MealDayId, Guid ClassId);

public sealed record KitchenMealDayVisibility(
    Dictionary<Guid, int> PendingAmendmentCounts,
    List<KitchenPreparationLockRow> PreparationLocks,
    HashSet<KitchenServingClassKey> ServingKeys);
