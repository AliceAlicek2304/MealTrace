using System.Text.Json.Serialization;
using MealTrace.Domain.Entities;

namespace MealTrace.Application.Features.Reports.Draft;

public sealed record ReportDraftRequest(DateOnly PeriodStart, DateOnly PeriodEnd, Guid[] ClassIds, string[] MealTypes);
public sealed record DraftIssue(string Code, string Detail, Guid? EntityId = null);
public sealed record DraftSource(Guid SourceEntryVersionId, Guid SourceEntryId, int Version, Guid IngredientId,
    Guid SupplierRevisionId, string SupplierName, string? SupplierReference, DateOnly ReferenceDate,
    string? DeliveryRef, string? LotRef, decimal? SourceQuantity = null, string? SourceUnit = null,
    string? SourceReason = null, Guid? SourcePriorVersionId = null, DateTimeOffset? SourceRecordedAt = null,
    Guid? SupplierId = null, int? SupplierVersion = null, string? SupplierContact = null,
    string? SupplierReason = null, Guid? SupplierPriorVersionId = null,
    DateTimeOffset? SupplierRecordedAt = null);
public sealed record DraftNutrientVersion(Guid Id, int Version, Guid IngredientId,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, DateTimeOffset RecordedAt,
    Guid? SupersedesId, string? Source, string? SourceRef);
public sealed record DraftReadData(IReadOnlyList<SchoolClass> Classes, IReadOnlyList<MealDay> Days,
    IReadOnlyList<PortionSettlement> Settlements, IReadOnlyList<Serving> Servings,
    IReadOnlyDictionary<Guid, DraftSource> Sources,
    IReadOnlyDictionary<Guid, IngredientVersion>? PinnedVersions = null,
    IReadOnlyDictionary<Guid, string>? IngredientNames = null);
public sealed record DraftAllocationLine(Guid Id, Guid SourceEntryVersionId, decimal Quantity, string Unit,
    DraftSource? Source);
public sealed record DraftUseLine(Guid Id, Guid IngredientId, Guid? NutrientVersionId, decimal Quantity,
    string Unit, string WeightBasis, IReadOnlyList<DraftAllocationLine> Allocations,
    decimal? MissingQuantity, string? MissingReason, string SourceStatus, string NutritionStatus,
    IReadOnlyList<DraftIssue> Issues)
{
    public ActualUseNutritionResult? Nutrition { get; init; }
    public DraftNutrientVersion? NutrientVersion { get; init; }
    public string? IngredientName { get; init; }
}
public sealed record DraftDishLine(Guid Id, Guid PlannedRecipeVersionId, Guid ActualRecipeVersionId,
    int ServedPortions, string? SubstitutionReason, IReadOnlyList<DraftUseLine> IngredientUses,
    IReadOnlyList<DraftIssue> Issues)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DishCookedPortions { get; init; }
}
public sealed record DraftSettlementLine(Guid Id, int Version, int Count, int KitchenAdjustment,
    string SettledBy, DateTimeOffset SettledAt)
{
    public Guid? ClassId { get; init; }
    public DateTimeOffset CutoffAt { get; init; }
    public Guid? SupersedesId { get; init; }
    public string? Reason { get; init; }
}
public sealed record DraftServingLine(Guid Id, Guid ServingId, int Version, Guid MenuVersionId,
    Guid SettlementId, string SnapshotToken, string ResponsibleStaffId, DateTimeOffset RecordedAt,
    IReadOnlyList<DraftDishLine> Dishes)
{
    public Guid? PriorVersionId { get; init; }
    public string? CorrectionReason { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? CookedPortions { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MealServedPortions { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? VarianceReason { get; init; }
}
public sealed record DraftMealLine(Guid MealDayId, DateOnly Date, string MealType, Guid ClassId,
    DraftSettlementLine? PinnedSettlement, DraftSettlementLine? LatestSettlement,
    DraftServingLine? Serving, int? MealLevelServedPortions, string MealLevelServedPortionsStatus,
    IReadOnlyList<DraftIssue> Issues);
public sealed record ReportDraftPreview(string State, string NutritionStatus, ReportDraftRequest Scope,
    IReadOnlyList<DraftMealLine> Meals, IReadOnlyList<DraftIssue> Issues);
