namespace MealTrace.Domain.Entities;

/// <summary>An immutable revision of the kitchen's actual ingredient choices before serving.</summary>
public sealed class CookingPreparation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MealDayId { get; set; }
    public Guid ClassId { get; set; }
    public Guid MenuVersionId { get; set; }
    public Guid SettlementId { get; set; }
    public int Revision { get; set; }
    public required string DishesJson { get; set; }
    public Guid RecordedByUserId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
