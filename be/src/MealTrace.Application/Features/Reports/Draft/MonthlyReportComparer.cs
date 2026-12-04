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
            Add(changes, key.MealDayId, "MEAL", before?.MealDayId.ToString(), after?.MealDayId.ToString(), null);
            Add(changes, key.MealDayId, "SERVING_VERSION", before?.Serving?.Id.ToString(),
                after?.Serving?.Id.ToString(), after?.Serving?.CorrectionReason);
            Add(changes, key.MealDayId, "SETTLEMENT", before?.LatestSettlement?.Id.ToString(),
                after?.LatestSettlement?.Id.ToString(), after?.LatestSettlement?.Reason);
            var beforeUses = before?.Serving?.Dishes.SelectMany(x => x.IngredientUses)
                .ToDictionary(x => x.Id) ?? new Dictionary<Guid, DraftUseLine>();
            var afterUses = after?.Serving?.Dishes.SelectMany(x => x.IngredientUses)
                .ToDictionary(x => x.Id) ?? new Dictionary<Guid, DraftUseLine>();
            foreach (var inputId in beforeUses.Keys.Union(afterUses.Keys).Order())
            {
                beforeUses.TryGetValue(inputId, out var oldUse);
                afterUses.TryGetValue(inputId, out var newUse);
                Add(changes, inputId, "INPUT_ID", oldUse?.Id.ToString(), newUse?.Id.ToString(), null);
                Add(changes, inputId, "NUTRIENT_VERSION", oldUse?.NutrientVersionId?.ToString(),
                    newUse?.NutrientVersionId?.ToString(), null);
                var oldSources = oldUse?.Allocations.ToDictionary(x => x.Id)
                    ?? new Dictionary<Guid, DraftAllocationLine>();
                var newSources = newUse?.Allocations.ToDictionary(x => x.Id)
                    ?? new Dictionary<Guid, DraftAllocationLine>();
                foreach (var allocationId in oldSources.Keys.Union(newSources.Keys).Order())
                {
                    oldSources.TryGetValue(allocationId, out var oldSource);
                    newSources.TryGetValue(allocationId, out var newSource);
                    Add(changes, inputId, "SOURCE_VERSION", oldSource?.SourceEntryVersionId.ToString(),
                        newSource?.SourceEntryVersionId.ToString(), newSource?.Source?.SourceReason);
                    Add(changes, inputId, "SUPPLIER_REVISION", oldSource?.Source?.SupplierRevisionId.ToString(),
                        newSource?.Source?.SupplierRevisionId.ToString(), newSource?.Source?.SupplierReason);
                    Add(changes, inputId, "SUPPLIER_NAME", oldSource?.Source?.SupplierName,
                        newSource?.Source?.SupplierName, newSource?.Source?.SupplierReason);
                }
            }
        }
        return new(nutrients, changes);
    }

    private static MonthlyReportNutrientDelta Delta(string nutrient, NutrientSum before, NutrientSum after) =>
        new(nutrient, before.KnownSum, after.KnownSum, after.KnownSum - before.KnownSum);

    private static void Add(List<MonthlyReportInputDifference> changes, Guid id, string kind,
        string? before, string? after, string? reason)
    {
        if (before != after) changes.Add(new(id, kind, before, after, reason));
    }
}
