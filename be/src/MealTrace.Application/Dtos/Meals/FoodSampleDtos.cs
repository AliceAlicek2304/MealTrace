namespace MealTrace.Application.Dtos.Meals;

public record SampleDish(Guid ServedDishId, Guid ServingVersionId, Guid ServingId, int Version, string DishName, string ClassName, DateOnly Date, string MealType);
public record SampleFilter(string? Code, DateOnly? Date, string? MealType, string? Dish, string? Classroom, bool? Disposed, Guid? ServingVersionId, int Page = 1);
public record SampleRow(Guid Id, string Code, Guid ServedDishId, Guid ServingVersionId, Guid ServingId, int Version, string DishName, string ClassName,
    DateOnly Date, string MealType, DateTimeOffset TakenAt, string TakenBy, decimal Quantity, string Unit, string Location,
    string? Note, DateTimeOffset? DisposedAt, string? DisposedBy, string? DisposalReason, DateTimeOffset ReceivedAt);
public record SamplePage(List<SampleRow> Items, int Total);
public record SamplePicture(Guid Id, DateTimeOffset CapturedAt, DateTimeOffset ReceivedAt);
public record SampleSource(string Ingredient, decimal Quantity, string Unit, string? Supplier, string? DeliveryRef, string? LotRef, string? GapReason);
public record SampleDetail(SampleRow Sample, List<SamplePicture> Photos, List<SampleSource> Sources);
public record SampleImage(string ObjectKey, string ServedHash, string ContentType);
public record SampleUpload(Guid ClientPhotoId, DateTimeOffset CapturedAt, Guid ClientSampleId = default, string? Code = null,
    Guid ServedDishId = default, Guid ServingVersionId = default, DateTimeOffset TakenAt = default, decimal Quantity = 0,
    string? Unit = null, string? Location = null, string? Note = null, string? ContentType = null, string? Sha256 = null);
public record SampleDisposal(string Reason);

public record SampleUploadResult(Guid Id, Guid PhotoId);
public record SampleDisposalResult(Guid Id);
