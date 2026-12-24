namespace MealTrace.Application.Dtos.Kitchen;

public record PreparedDishInput(
    Guid PlannedRecipeVersionId, Guid ActualRecipeVersionId, string? SubstitutionReason,
    List<IngredientUseInput> Ingredients, int? DishCookedPortions = null)
{
    public ServedDishInput ToServing(int servedPortions) =>
        new(PlannedRecipeVersionId, ActualRecipeVersionId, servedPortions, SubstitutionReason, Ingredients, DishCookedPortions);
}

public record SavePreparationRequest(
    Guid MealDayId, Guid ClassId, Guid MenuVersionId, Guid SettlementId, string SnapshotToken,
    int ExpectedRevision, List<PreparedDishInput> Dishes);

public record PreparationDetail(
    int Revision, Guid MenuVersionId, Guid SettlementId, DateTimeOffset RecordedAt, string StaffName,
    List<PreparedDishInput> Dishes, IReadOnlyDictionary<Guid, string> IngredientNames,
    IReadOnlyDictionary<Guid, string> RecipeNames, IReadOnlyDictionary<Guid, string> SourceLabels);

public record CookingIngredient(Guid IngredientId, string IngredientName, Guid NutrientVersionId,
    decimal QuantityPerPortion, string Unit, string WeightBasis);

public record SavePreparationResult(int Revision);
