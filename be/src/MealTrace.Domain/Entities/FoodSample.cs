namespace MealTrace.Domain.Entities;

// One physical container. Keep its original dish and label even after serving corrections.
public sealed class FoodSample
{
    public Guid Id { get; init; }
    public required string Code { get; init; }
    public Guid ServedDishId { get; init; }
    public ServedDish Dish { get; init; } = null!;
    public required string DishName { get; init; }
    public required string ClassName { get; init; }
    public Guid TakenById { get; init; }
    public required string TakenBy { get; init; }
    public DateTimeOffset TakenAt { get; init; }
    public DateTimeOffset ReceivedAt { get; init; }
    public decimal Quantity { get; init; }
    public required string Unit { get; init; }
    public required string Location { get; init; }
    public string? Note { get; init; }
    public DateTimeOffset? DisposedAt { get; set; }
    public Guid? DisposedById { get; set; }
    public string? DisposedBy { get; set; }
    public string? DisposalReason { get; set; }
    public int Revision { get; set; } = 1;
    public List<FoodSamplePhoto> Photos { get; } = [];
}

// A separate table keeps private samples out of the parent photo review pipeline.
public sealed class FoodSamplePhoto
{
    public Guid Id { get; init; }
    public Guid FoodSampleId { get; init; }
    public Guid UploadedById { get; init; }
    public DateTimeOffset CapturedAt { get; init; }
    public DateTimeOffset ReceivedAt { get; init; }
    public required string OriginalHash { get; init; }
    public required string ContentType { get; init; }
    public required string ObjectKey { get; init; }
    public required string ServedHash { get; init; }
}
