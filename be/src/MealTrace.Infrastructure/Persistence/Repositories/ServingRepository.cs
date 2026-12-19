using System.Security.Cryptography;
using System.Text;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Models.Persistence;
using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MealTrace.Infrastructure.Persistence.Repositories;

internal sealed class ServingRepository(MealTraceDbContext db) : IServingRepository
{
    public async Task<ServingVersion?> FindVersionByClientRequestIdAsync(Guid clientRequestId, CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            return await db.ServingVersions.AsNoTracking()
                .Include(v => v.Dishes)
                    .ThenInclude(d => d.IngredientUses)
                        .ThenInclude(u => u.Allocations)
                .FirstOrDefaultAsync(v => v.ClientRequestId == clientRequestId, ct);
        });
    }

    public async Task<Serving?> FindServingWithVersionAsync(Guid servingId, CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            return await db.Servings.AsNoTracking()
                .Include(s => s.Versions)
                    .ThenInclude(v => v.Dishes)
                        .ThenInclude(d => d.IngredientUses)
                            .ThenInclude(u => u.Allocations)
                .FirstOrDefaultAsync(s => s.Id == servingId, ct);
        });
    }

    public async Task<IReadOnlyDictionary<Guid, string>> FindIngredientNamesAsync(Guid[] ingredientIds, CancellationToken ct = default)
    {
        if (ingredientIds.Length == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await PersistenceErrors.ExecuteAsync(async () =>
            await db.Ingredients.AsNoTracking()
                .Where(ingredient => ingredientIds.Contains(ingredient.Id))
                .ToDictionaryAsync(ingredient => ingredient.Id, ingredient => ingredient.Name, ct));
    }

    public async Task<Serving?> FindServingByClassAndMealDayAsync(Guid mealDayId, Guid classId, CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            return await db.Servings.AsNoTracking()
                .Include(s => s.Versions.OrderByDescending(v => v.Version))
                .FirstOrDefaultAsync(s => s.MealDayId == mealDayId && s.ClassId == classId, ct);
        });
    }

    public async Task<bool> MealDayIsActiveAndMatchesClassAsync(Guid mealDayId, Guid classId, CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var day = await db.MealDays.AsNoTracking()
                .Select(m => new { m.Id, m.IsCancelled, m.SchoolYear })
                .FirstOrDefaultAsync(m => m.Id == mealDayId, ct);
            if (day is null || day.IsCancelled)
            {
                return false;
            }

            var room = await db.Classes.AsNoTracking()
                .Select(c => new { c.Id, c.SchoolYear })
                .FirstOrDefaultAsync(c => c.Id == classId, ct);
            if (room is null)
            {
                return false;
            }

            return day.SchoolYear is null || day.SchoolYear == room.SchoolYear;
        });
    }

    public async Task<bool> IsLatestSettlementForClassAsync(Guid settlementId, Guid mealDayId, Guid classId, CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var settlements = await db.PortionSettlements.AsNoTracking()
                .Where(s => s.MealDayId == mealDayId && (s.ClassId == classId || s.ClassId == null))
                .Select(s => new { s.Id, s.ClassId, s.Version })
                .ToListAsync(ct);

            var latest = settlements
                .Where(s => s.ClassId == classId)
                .OrderByDescending(s => s.Version)
                .FirstOrDefault()
                ?? settlements
                    .Where(s => s.ClassId == null)
                    .OrderByDescending(s => s.Version)
                    .FirstOrDefault();

            return latest is not null && latest.Id == settlementId;
        });
    }

    public async Task<ServingSettlementValidationStatus> ValidateSettlementAsync(Guid settlementId, Guid mealDayId, Guid classId, string snapshotToken, CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var settlements = await db.PortionSettlements.AsNoTracking()
                .Where(s => s.MealDayId == mealDayId)
                .Select(s => new { s.Id, s.ClassId, s.Version })
                .ToListAsync(ct);

            var settlement = settlements.FirstOrDefault(s => s.Id == settlementId && (s.ClassId == null || s.ClassId == classId));
            if (settlement is null)
            {
                return ServingSettlementValidationStatus.Invalid;
            }

            var versions = settlements
                .Where(s => s.ClassId.HasValue)
                .GroupBy(s => s.ClassId!.Value)
                .OrderBy(g => g.Key)
                .Select(g => g.OrderByDescending(s => s.Version).First().Id.ToString("N"));
            var expectedToken = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{mealDayId:N}:{string.Join(":", versions)}")));

            var latestForClass = settlements
                .Where(s => s.ClassId == classId)
                .OrderByDescending(s => s.Version)
                .FirstOrDefault();
            if (latestForClass is not null && settlement.Id != latestForClass.Id)
            {
                return ServingSettlementValidationStatus.Stale;
            }

            if (!string.Equals(snapshotToken, expectedToken, StringComparison.OrdinalIgnoreCase))
            {
                var wasAcknowledged = await db.SettlementAcknowledgements.AsNoTracking()
                    .AnyAsync(a => a.MealDayId == mealDayId && a.SnapshotToken == snapshotToken, ct);
                return wasAcknowledged
                    ? ServingSettlementValidationStatus.Stale
                    : ServingSettlementValidationStatus.Invalid;
            }

            var isCurrentAcknowledged = await db.SettlementAcknowledgements.AsNoTracking()
                .AnyAsync(a => a.MealDayId == mealDayId && a.SnapshotToken == expectedToken, ct);
            return isCurrentAcknowledged
                ? ServingSettlementValidationStatus.Valid
                : ServingSettlementValidationStatus.Unacknowledged;
        });
    }

    public async Task<bool> RecipesExistAsync(Guid[] recipeVersionIds, CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var distinctIds = recipeVersionIds.Distinct().ToArray();
            if (distinctIds.Length == 0)
            {
                return true;
            }

            if (distinctIds.Any(id => id == Guid.Empty))
            {
                return false;
            }

            var count = await db.RecipeVersions.AsNoTracking()
                .CountAsync(rv => distinctIds.Contains(rv.Id), ct);
            return count == distinctIds.Length;
        });
    }

    public async Task<bool> IngredientsExistAsync(Guid[] ingredientIds, (Guid IngredientId, Guid NutrientVersionId)[] nutrientPairs, CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var distinctIngredients = ingredientIds.Distinct().ToArray();
            if (distinctIngredients.Any(id => id == Guid.Empty))
            {
                return false;
            }

            if (distinctIngredients.Length > 0)
            {
                var count = await db.Ingredients.AsNoTracking()
                    .CountAsync(i => distinctIngredients.Contains(i.Id), ct);
                if (count != distinctIngredients.Length)
                {
                    return false;
                }
            }

            var distinctPairs = nutrientPairs.Distinct().ToArray();
            if (distinctPairs.Length == 0)
            {
                return true;
            }

            if (distinctPairs.Any(p => p.IngredientId == Guid.Empty || p.NutrientVersionId == Guid.Empty))
            {
                return false;
            }

            var versionIds = distinctPairs.Select(p => p.NutrientVersionId).Distinct().ToArray();
            var owners = await db.IngredientVersions.AsNoTracking()
                .Where(v => versionIds.Contains(v.Id))
                .Select(v => new { v.Id, v.IngredientId })
                .ToDictionaryAsync(v => v.Id, v => v.IngredientId, ct);

            return distinctPairs.All(p => owners.TryGetValue(p.NutrientVersionId, out var ownerId) && ownerId == p.IngredientId);
        });
    }

    public async Task<ServingMenuValidationStatus> ValidateMenuVersionAsync(Guid menuVersionId, Guid mealDayId, Guid[] plannedRecipeVersionIds, CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var menu = await (
                from mv in db.MenuVersions.AsNoTracking()
                join m in db.Menus.AsNoTracking() on mv.MenuId equals m.Id
                where mv.Id == menuVersionId
                select new { m.MealDayId }
            ).SingleOrDefaultAsync(ct);

            if (menu is null)
            {
                return ServingMenuValidationStatus.MenuVersionNotFound;
            }

            if (menu.MealDayId != mealDayId)
            {
                return ServingMenuValidationStatus.MealDayMismatch;
            }

            var latestState = await db.MenuTransitions.AsNoTracking()
                .Where(t => t.MenuVersionId == menuVersionId)
                .OrderByDescending(t => t.Sequence)
                .Select(t => t.State)
                .FirstOrDefaultAsync(ct);

            if (!string.Equals(latestState, "published", StringComparison.Ordinal))
            {
                return ServingMenuValidationStatus.NotPublished;
            }

            var distinctPlanned = plannedRecipeVersionIds.Distinct().ToArray();
            if (distinctPlanned.Length > 0)
            {
                var menuRecipeIds = await db.MenuItems.AsNoTracking()
                    .Where(mi => mi.MenuVersionId == menuVersionId)
                    .Select(mi => mi.RecipeVersionId)
                    .ToListAsync(ct);
                var menuRecipeSet = menuRecipeIds.ToHashSet();
                if (distinctPlanned.Any(id => !menuRecipeSet.Contains(id)))
                {
                    return ServingMenuValidationStatus.PlannedDishMismatch;
                }
            }

            return ServingMenuValidationStatus.Valid;
        });
    }

    public async Task<ServingSourceValidationStatus> ValidateSourceAllocationsAsync(
        Guid mealDayId,
        (Guid IngredientId, Guid SourceEntryVersionId, string Unit)[] allocations,
        CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var distinctAllocations = allocations.Distinct().ToArray();
            if (distinctAllocations.Length == 0)
            {
                return ServingSourceValidationStatus.Valid;
            }

            if (distinctAllocations.Any(a => a.SourceEntryVersionId == Guid.Empty))
            {
                return ServingSourceValidationStatus.SourceEntryVersionNotFound;
            }

            var mealDayDate = await db.MealDays.AsNoTracking()
                .Where(m => m.Id == mealDayId)
                .Select(m => (DateOnly?)m.Date)
                .FirstOrDefaultAsync(ct);

            var versionIds = distinctAllocations.Select(a => a.SourceEntryVersionId).Distinct().ToArray();
            var sources = await (
                from v in db.IngredientSourceEntryVersions.AsNoTracking()
                join e in db.IngredientSourceEntries.AsNoTracking() on v.SourceEntryId equals e.Id
                join i in db.Ingredients.AsNoTracking() on e.IngredientId equals i.Id
                where versionIds.Contains(v.Id)
                select new
                {
                    v.Id,
                    e.IngredientId,
                    v.ReferenceDate,
                    SourceUnit = v.Unit,
                    IngredientUnit = i.Unit
                }
            ).ToDictionaryAsync(x => x.Id, ct);

            foreach (var allocation in distinctAllocations)
            {
                if (!sources.TryGetValue(allocation.SourceEntryVersionId, out var source))
                {
                    return ServingSourceValidationStatus.SourceEntryVersionNotFound;
                }

                if (source.IngredientId != allocation.IngredientId)
                {
                    return ServingSourceValidationStatus.IngredientMismatch;
                }

                if (mealDayDate.HasValue && source.ReferenceDate > mealDayDate.Value)
                {
                    return ServingSourceValidationStatus.FutureReferenceDate;
                }

                var sourceGroup = NormalizeUnitGroup(source.SourceUnit);
                var allocGroup = NormalizeUnitGroup(allocation.Unit);
                var ingredientGroup = NormalizeUnitGroup(source.IngredientUnit);
                if (string.IsNullOrEmpty(sourceGroup)
                    || string.IsNullOrEmpty(allocGroup)
                    || string.IsNullOrEmpty(ingredientGroup)
                    || !string.Equals(sourceGroup, allocGroup, StringComparison.Ordinal)
                    || !string.Equals(sourceGroup, ingredientGroup, StringComparison.Ordinal))
                {
                    return ServingSourceValidationStatus.UnitMismatch;
                }
            }

            return ServingSourceValidationStatus.Valid;
        });
    }

    private static string NormalizeUnitGroup(string? unit)
    {
        var normalized = (unit ?? string.Empty).Trim().ToLowerInvariant();
        return normalized switch
        {
            "kg" or "g" => "g",
            "l" or "ml" => "ml",
            _ => normalized
        };
    }

    public Task<MealDay?> LockMealDayAsync(Guid mealDayId, CancellationToken ct = default) =>
        db.LockMealDayAsync(mealDayId, ct);

    public Task<int?> FindSettlementCountAsync(Guid settlementId, CancellationToken ct = default) =>
        PersistenceErrors.ExecuteAsync(() => db.PortionSettlements.AsNoTracking()
            .Where(s => s.Id == settlementId)
            .Select(s => (int?)s.Count)
            .FirstOrDefaultAsync(ct));

    public Task<List<PortionAmendment>> ListPendingAmendmentsForUpdateAsync(Guid mealDayId, Guid classId, CancellationToken ct = default) =>
        PersistenceErrors.ExecuteAsync(() => db.PortionAmendments
            .Where(a => a.Resolution == null
                && a.BaseSettlement.MealDayId == mealDayId
                && a.BaseSettlement.ClassId == classId)
            .OrderBy(a => a.RequestedAt)
            .ThenBy(a => a.Id)
            .ToListAsync(ct));

    public async Task<string> GetActorNameAsync(Guid userId, CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var user = await db.Users
                .Where(u => u.Id == userId)
                .Select(u => new { u.FullName, u.Email, u.UserName })
                .FirstOrDefaultAsync(ct);

            return user?.FullName ?? user?.UserName ?? user?.Email ?? "Nhân viên bếp";
        });
    }

    public void AddAmendmentResolutions(IEnumerable<PortionAmendmentResolution> resolutions) =>
        db.PortionAmendmentResolutions.AddRange(resolutions);

    public void AddServing(Serving serving) => db.Servings.Add(serving);

    public void AddServingVersion(ServingVersion version) => db.ServingVersions.Add(version);
}
