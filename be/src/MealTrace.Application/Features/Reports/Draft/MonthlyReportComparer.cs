using System.Globalization;

namespace MealTrace.Application.Features.Reports.Draft;

public static class MonthlyReportComparer
{
    public static MonthlyReportComparison Compare(MonthlyReportPayload approved, MonthlyReportPayload recomputed)
    {
        var nutrients = new[]
        {
            Delta("kcal", approved.Totals.Kcal, recomputed.Totals.Kcal),
            Delta("proteinG", approved.Totals.ProteinG, recomputed.Totals.ProteinG),
            Delta("fatG", approved.Totals.FatG, recomputed.Totals.FatG),
            Delta("carbG", approved.Totals.CarbG, recomputed.Totals.CarbG)
        };
        var changes = new List<MonthlyReportInputDifference>();
        var beforeMeals = approved.Projection.Meals.ToDictionary(x => (x.MealDayId, x.ClassId));
        var afterMeals = recomputed.Projection.Meals.ToDictionary(x => (x.MealDayId, x.ClassId));
        foreach (var key in beforeMeals.Keys.Union(afterMeals.Keys).OrderBy(x => x.MealDayId).ThenBy(x => x.ClassId))
        {
            beforeMeals.TryGetValue(key, out var before);
            afterMeals.TryGetValue(key, out var after);
            var servingReason = after?.Serving?.CorrectionReason;
            Add(changes, key.MealDayId, key.ClassId, "MEAL",
                before is null ? null : $"{before.MealDayId:D}:{before.ClassId:D}",
                after is null ? null : $"{after.MealDayId:D}:{after.ClassId:D}", null);
            Add(changes, key.MealDayId, key.ClassId, "SERVING_VERSION", before?.Serving?.Id.ToString(),
                after?.Serving?.Id.ToString(), servingReason);
            Add(changes, key.MealDayId, key.ClassId, "PINNED_SETTLEMENT", before?.PinnedSettlement?.Id.ToString(),
                after?.PinnedSettlement?.Id.ToString(), after?.PinnedSettlement?.Reason ?? servingReason);
            Add(changes, key.MealDayId, key.ClassId, "SETTLEMENT", before?.LatestSettlement?.Id.ToString(),
                after?.LatestSettlement?.Id.ToString(), after?.LatestSettlement?.Reason);

            var beforeDishes = KeyDishes(before?.Serving?.Dishes);
            var afterDishes = KeyDishes(after?.Serving?.Dishes);
            foreach (var dishKey in beforeDishes.Keys.Union(afterDishes.Keys)
                .OrderBy(x => x.PlannedRecipeVersionId).ThenBy(x => x.Ordinal))
            {
                beforeDishes.TryGetValue(dishKey, out var oldDish);
                afterDishes.TryGetValue(dishKey, out var newDish);
                var dishReason = newDish?.SubstitutionReason ?? servingReason;
                if (oldDish is null || newDish is null)
                {
                    Add(changes, dishKey.PlannedRecipeVersionId, key.ClassId, "SERVED_DISH",
                        oldDish is null ? null : $"{oldDish.ActualRecipeVersionId:D}:{oldDish.ServedPortions}",
                        newDish is null ? null : $"{newDish.ActualRecipeVersionId:D}:{newDish.ServedPortions}",
                        dishReason);
                }
                else
                {
                    Add(changes, dishKey.PlannedRecipeVersionId, key.ClassId, "ACTUAL_RECIPE_VERSION",
                        oldDish.ActualRecipeVersionId.ToString(), newDish.ActualRecipeVersionId.ToString(),
                        dishReason);
                    Add(changes, dishKey.PlannedRecipeVersionId, key.ClassId, "SERVED_PORTIONS",
                        oldDish.ServedPortions.ToString(CultureInfo.InvariantCulture),
                        newDish.ServedPortions.ToString(CultureInfo.InvariantCulture), servingReason);
                    Add(changes, dishKey.PlannedRecipeVersionId, key.ClassId, "SUBSTITUTION_REASON",
                        NormalizeText(oldDish.SubstitutionReason), NormalizeText(newDish.SubstitutionReason),
                        dishReason);
                }

                var beforeUses = KeyUses(oldDish?.IngredientUses);
                var afterUses = KeyUses(newDish?.IngredientUses);
                foreach (var useKey in beforeUses.Keys.Union(afterUses.Keys)
                    .OrderBy(x => x.IngredientId).ThenBy(x => x.Ordinal))
                {
                    beforeUses.TryGetValue(useKey, out var oldUse);
                    afterUses.TryGetValue(useKey, out var newUse);
                    if (oldUse is null || newUse is null)
                    {
                        Add(changes, useKey.IngredientId, key.ClassId, "INGREDIENT_USE",
                            oldUse is null ? null : FormatNormalizedQuantity(oldUse.Quantity, oldUse.Unit),
                            newUse is null ? null : FormatNormalizedQuantity(newUse.Quantity, newUse.Unit),
                            servingReason);
                    }
                    Add(changes, useKey.IngredientId, key.ClassId, "NUTRIENT_VERSION",
                        oldUse?.NutrientVersionId?.ToString(), newUse?.NutrientVersionId?.ToString(), null);
                    if (oldUse is not null && newUse is not null)
                    {
                        Add(changes, useKey.IngredientId, key.ClassId, "INGREDIENT_QUANTITY",
                            FormatNormalizedQuantity(oldUse.Quantity, oldUse.Unit),
                            FormatNormalizedQuantity(newUse.Quantity, newUse.Unit), servingReason);
                        Add(changes, useKey.IngredientId, key.ClassId, "INGREDIENT_UNIT",
                            NormalizeUnit(oldUse.Unit), NormalizeUnit(newUse.Unit), servingReason);
                        Add(changes, useKey.IngredientId, key.ClassId, "WEIGHT_BASIS",
                            NormalizeUnit(oldUse.WeightBasis), NormalizeUnit(newUse.WeightBasis), servingReason);
                        Add(changes, useKey.IngredientId, key.ClassId, "MISSING_QUANTITY",
                            FormatNormalizedQuantity(oldUse.MissingQuantity.GetValueOrDefault(), oldUse.Unit),
                            FormatNormalizedQuantity(newUse.MissingQuantity.GetValueOrDefault(), newUse.Unit),
                            newUse.MissingReason ?? servingReason);
                    }

                    var oldSources = KeyAllocations(oldUse?.Allocations);
                    var newSources = KeyAllocations(newUse?.Allocations);
                    foreach (var allocKey in oldSources.Keys.Union(newSources.Keys)
                        .OrderBy(x => x.SourceBusinessId).ThenBy(x => x.Ordinal))
                    {
                        oldSources.TryGetValue(allocKey, out var oldSource);
                        newSources.TryGetValue(allocKey, out var newSource);
                        Add(changes, allocKey.SourceBusinessId, key.ClassId, "SOURCE_VERSION",
                            oldSource?.SourceEntryVersionId.ToString(),
                            newSource?.SourceEntryVersionId.ToString(),
                            newSource?.Source?.SourceReason ?? servingReason);
                        if (oldSource is not null && newSource is not null)
                        {
                            Add(changes, allocKey.SourceBusinessId, key.ClassId, "SOURCE_QUANTITY",
                                FormatNormalizedQuantity(oldSource.Quantity, oldSource.Unit),
                                FormatNormalizedQuantity(newSource.Quantity, newSource.Unit),
                                newSource.Source?.SourceReason ?? servingReason);
                            Add(changes, allocKey.SourceBusinessId, key.ClassId, "SOURCE_UNIT",
                                NormalizeUnit(oldSource.Unit), NormalizeUnit(newSource.Unit),
                                newSource.Source?.SourceReason ?? servingReason);
                        }
                        Add(changes, allocKey.SourceBusinessId, key.ClassId, "SUPPLIER_REVISION",
                            oldSource?.Source?.SupplierRevisionId.ToString(),
                            newSource?.Source?.SupplierRevisionId.ToString(),
                            newSource?.Source?.SupplierReason);
                        Add(changes, allocKey.SourceBusinessId, key.ClassId, "SUPPLIER_NAME",
                            oldSource?.Source?.SupplierName,
                            newSource?.Source?.SupplierName,
                            newSource?.Source?.SupplierReason);
                    }
                }
            }
        }
        return new(nutrients, changes);
    }

    private static Dictionary<(Guid PlannedRecipeVersionId, int Ordinal), DraftDishLine> KeyDishes(
        IReadOnlyList<DraftDishLine>? dishes)
    {
        var result = new Dictionary<(Guid, int), DraftDishLine>();
        if (dishes is null) return result;
        foreach (var group in dishes.GroupBy(x => x.PlannedRecipeVersionId))
        {
            var ordered = group
                .OrderBy(x => x.ActualRecipeVersionId)
                .ThenBy(x => x.ServedPortions)
                .ThenBy(x => NormalizeText(x.SubstitutionReason) ?? "", StringComparer.Ordinal)
                .ThenBy(DishIngredientSignature, StringComparer.Ordinal)
                .ToArray();
            for (var i = 0; i < ordered.Length; i++)
                result[(group.Key, i)] = ordered[i];
        }
        return result;
    }

    private static Dictionary<(Guid IngredientId, int Ordinal), DraftUseLine> KeyUses(
        IReadOnlyList<DraftUseLine>? uses)
    {
        var result = new Dictionary<(Guid, int), DraftUseLine>();
        if (uses is null) return result;
        foreach (var group in uses.GroupBy(x => x.IngredientId))
        {
            var ordered = group
                .OrderBy(x => NormalizeUnit(x.WeightBasis), StringComparer.Ordinal)
                .ThenBy(x => FormatNormalizedQuantity(x.Quantity, x.Unit), StringComparer.Ordinal)
                .ThenBy(x => x.NutrientVersionId)
                .ThenBy(UseAllocationSignature, StringComparer.Ordinal)
                .ToArray();
            for (var i = 0; i < ordered.Length; i++)
                result[(group.Key, i)] = ordered[i];
        }
        return result;
    }

    private static Dictionary<(Guid SourceBusinessId, int Ordinal), DraftAllocationLine> KeyAllocations(
        IReadOnlyList<DraftAllocationLine>? allocations)
    {
        var result = new Dictionary<(Guid, int), DraftAllocationLine>();
        if (allocations is null) return result;
        foreach (var group in allocations.GroupBy(x => x.Source?.SourceEntryId ?? x.SourceEntryVersionId))
        {
            var ordered = group
                .OrderBy(x => FormatNormalizedQuantity(x.Quantity, x.Unit), StringComparer.Ordinal)
                .ThenBy(x => NormalizeUnit(x.Unit), StringComparer.Ordinal)
                .ThenBy(x => x.SourceEntryVersionId)
                .ToArray();
            for (var i = 0; i < ordered.Length; i++)
                result[(group.Key, i)] = ordered[i];
        }
        return result;
    }

    private static string DishIngredientSignature(DraftDishLine dish) =>
        string.Join("|", dish.IngredientUses
            .Select(u => $"{u.IngredientId:N}:{NormalizeUnit(u.WeightBasis)}:{FormatNormalizedQuantity(u.Quantity, u.Unit)}")
            .OrderBy(x => x, StringComparer.Ordinal));

    private static string UseAllocationSignature(DraftUseLine use) =>
        string.Join("|", use.Allocations
            .Select(a => $"{(a.Source?.SourceEntryId ?? a.SourceEntryVersionId):N}:{FormatNormalizedQuantity(a.Quantity, a.Unit)}")
            .OrderBy(x => x, StringComparer.Ordinal));

    private static string NormalizeUnit(string? value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant();

    private static string? NormalizeText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string FormatNormalizedQuantity(decimal quantity, string? unit)
    {
        var normalizedUnit = NormalizeUnit(unit);
        var (baseQty, baseUnit) = normalizedUnit switch
        {
            "kg" => (quantity * 1000m, "g"),
            "g" => (quantity, "g"),
            "l" => (quantity * 1000m, "ml"),
            "ml" => (quantity, "ml"),
            _ => (quantity, normalizedUnit)
        };
        var canonical = baseQty == 0m ? "0" : baseQty.ToString("0.##########", CultureInfo.InvariantCulture);
        return string.IsNullOrEmpty(baseUnit) ? canonical : $"{canonical} {baseUnit}";
    }

    private static MonthlyReportNutrientDelta Delta(string nutrient, NutrientSum before, NutrientSum after) =>
        new(nutrient, before.KnownSum, after.KnownSum, after.KnownSum - before.KnownSum);

    private static void Add(List<MonthlyReportInputDifference> changes, Guid id, Guid classId, string kind,
        string? before, string? after, string? reason)
    {
        if (before != after) changes.Add(new(id, kind, before, after, reason) { ClassId = classId });
    }
}
