using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MealTrace.Infrastructure.Persistence.Repositories;

internal sealed class CookingRepository(MealTraceDbContext db) : ICookingRepository
{
    public Task<CookingPreparation?> LatestAsync(Guid day, Guid room, CancellationToken ct) =>
        db.CookingPreparations.AsNoTracking().Where(x => x.MealDayId == day && x.ClassId == room)
            .OrderByDescending(x => x.Revision).FirstOrDefaultAsync(ct);

    public Task<bool> IsLockedAsync(Guid day, Guid room, CancellationToken ct) =>
        db.KitchenPreparationLocks.AnyAsync(x => x.MealDayId == day && (x.ClassId == null || x.ClassId == room), ct);

    public Task<Dictionary<Guid, string>> RecipeNamesAsync(Guid[] ids, CancellationToken ct) =>
        db.RecipeVersions.Where(v => ids.Contains(v.Id)).Select(v => new { v.Id, v.Recipe.Name })
            .ToDictionaryAsync(v => v.Id, v => v.Name, ct);

    public async Task<Dictionary<Guid, string>> SourceLabelsAsync(Guid[] ids, CancellationToken ct)
    {
        var sources = await (from v in db.IngredientSourceEntryVersions
                             join supplier in db.SupplierRevisions on v.SupplierRevisionId equals supplier.Id
                             where ids.Contains(v.Id)
                             select new { v.Id, supplier.Name, v.ReferenceDate, v.DeliveryRef, v.LotRef }).ToListAsync(ct);
        return sources.ToDictionary(x => x.Id, x => string.Join(" · ",
            new[] { x.Name, x.ReferenceDate.ToString("dd/MM/yyyy"), x.DeliveryRef, x.LotRef }
                .Where(value => !string.IsNullOrWhiteSpace(value))));
    }

    public async Task<List<CookingIngredient>> TemplateAsync(Guid recipeVersionId, CancellationToken ct)
    {
        var lines = await db.RecipeIngredients.Where(x => x.RecipeVersionId == recipeVersionId)
            .OrderBy(x => x.IngredientVersion.Ingredient.Name)
            .Select(x => new { x.IngredientVersion.IngredientId, x.IngredientVersion.Ingredient.Name,
                x.IngredientVersionId, x.Quantity, x.Unit, x.WeightBasis, x.GramsPerPortion, x.RecipeVersion.ServingBasis })
            .ToListAsync(ct);
        return lines.Select(x => new CookingIngredient(x.IngredientId, x.Name, x.IngredientVersionId,
            x.Quantity.HasValue ? x.Quantity.Value / (x.ServingBasis ?? 1) : x.GramsPerPortion,
            x.Quantity.HasValue ? x.Unit ?? "g" : "g", x.WeightBasis ?? "gross")).ToList();
    }

    public void Add(CookingPreparation preparation) => db.CookingPreparations.Add(preparation);
}
