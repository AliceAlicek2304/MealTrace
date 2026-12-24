namespace MealTrace.Domain.Entities;

public sealed class ServedDish
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ServingVersionId { get; set; }
    public ServingVersion ServingVersion { get; set; } = null!;
    public Guid PlannedRecipeVersionId { get; set; }
    public Guid ActualRecipeVersionId { get; set; }
    public int ServedPortions { get; set; }
    public int? DishCookedPortions { get; set; }
    public string? SubstitutionReason { get; set; }
    public List<IngredientUse> IngredientUses { get; set; } = [];
}
