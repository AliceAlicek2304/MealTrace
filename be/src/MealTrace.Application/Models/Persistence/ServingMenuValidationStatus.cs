namespace MealTrace.Application.Models.Persistence;

public enum ServingMenuValidationStatus
{
    Valid = 0,
    MenuVersionNotFound = 1,
    MealDayMismatch = 2,
    NotPublished = 3,
    PlannedDishMismatch = 4
}
