namespace MealTrace.Application.Dtos.Workflow;

public sealed record AffectedAbsenceSessionDto(
    Guid MealDayId,
    DateOnly Date,
    string MealType,
    DateTimeOffset CutoffAt,
    string Impact);
