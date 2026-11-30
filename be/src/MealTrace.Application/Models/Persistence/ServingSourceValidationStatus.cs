namespace MealTrace.Application.Models.Persistence;

public enum ServingSourceValidationStatus
{
    Valid = 0,
    SourceEntryVersionNotFound = 1,
    IngredientMismatch = 2,
    FutureReferenceDate = 3,
    UnitMismatch = 4
}
