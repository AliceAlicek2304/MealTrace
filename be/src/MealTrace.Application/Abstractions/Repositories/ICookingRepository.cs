using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Domain.Entities;

namespace MealTrace.Application.Abstractions.Repositories;

public interface ICookingRepository
{
    Task<CookingPreparation?> LatestAsync(Guid day, Guid room, CancellationToken ct);
    Task<bool> IsLockedAsync(Guid day, Guid room, CancellationToken ct);
    Task<Dictionary<Guid, string>> RecipeNamesAsync(Guid[] ids, CancellationToken ct);
    Task<Dictionary<Guid, string>> SourceLabelsAsync(Guid[] ids, CancellationToken ct);
    Task<List<CookingIngredient>> TemplateAsync(Guid recipeVersionId, CancellationToken ct);
    void Add(CookingPreparation preparation);
}
