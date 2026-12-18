namespace MealTrace.Domain.Entities;

public sealed class KitchenPreparationLock
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MealDayId { get; set; }
    public MealDay MealDay { get; set; } = null!;
    public Guid? ClassId { get; set; }
    public SchoolClass? Class { get; set; }
    public Guid? SettlementId { get; set; }
    public PortionSettlement? Settlement { get; set; }
    public required string SnapshotToken { get; set; }
    public DateTimeOffset LockedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid LockedByUserId { get; set; }
    public string? LockedByName { get; set; }
    public string? Note { get; set; }
}
