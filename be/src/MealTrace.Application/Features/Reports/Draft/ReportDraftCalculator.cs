using MealTrace.Domain.Entities;
namespace MealTrace.Application.Features.Reports.Draft;

/// <summary>Projects only actual persisted serving and receipt evidence; nutrition remains uncalculated.</summary>
public static class ReportDraftCalculator
{
    public static ReportDraftPreview Calculate(ReportDraftRequest scope, DraftReadData data)
    {
        var settlements = data.Settlements.GroupBy(x => (x.MealDayId, x.ClassId))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Version)
                .ThenByDescending(x => x.SettledAt).ThenByDescending(x => x.Id).First());
        var settlementIds = data.Settlements.ToDictionary(x => x.Id);
        var servings = data.Servings.ToDictionary(x => (x.MealDayId, x.ClassId));
        var classYears = data.Classes.ToDictionary(x => x.Id, x => x.SchoolYear);
        var lines = new List<DraftMealLine>();
        var allIssues = new List<DraftIssue>();
        foreach (var day in data.Days.OrderBy(x => x.Date).ThenBy(x => x.MealType, StringComparer.Ordinal).ThenBy(x => x.Id))
        foreach (var classId in scope.ClassIds)
        {
            if (day.SchoolYear is not null && classYears[classId] != day.SchoolYear) continue;
            var issues = new List<DraftIssue>();
            settlements.TryGetValue((day.Id, (Guid?)classId), out var latest);
            if (latest is null) settlements.TryGetValue((day.Id, (Guid?)null), out latest);
            servings.TryGetValue((day.Id, classId), out var serving);
            var version = serving?.Versions.OrderByDescending(x => x.Version).FirstOrDefault();
            if (latest is null) issues.Add(new("MISSING_SETTLEMENT", "No class settlement exists.", day.Id));
            if (version is null) issues.Add(new("MISSING_SERVING", "No actual serving version exists.", day.Id));
            PortionSettlement? pinned = null;
            if (version is not null)
            {
                if (!settlementIds.TryGetValue(version.SettlementId, out pinned) ||
                    pinned.MealDayId != day.Id || (pinned.ClassId is not null && pinned.ClassId != classId))
                {
                    issues.Add(new("MISSING_PINNED_SETTLEMENT", "The serving's referenced settlement is missing or outside its class/day.", version.SettlementId));
                    pinned = null;
                }
                if (pinned is not null && latest is not null && pinned.Id != latest.Id)
                    issues.Add(new("STALE_PINNED_SETTLEMENT", "Serving retains an earlier settlement; latest settlement is shown separately.", version.Id));
            }
            var dishes = version?.Dishes.OrderBy(x => x.Id).Select(d => BuildDish(d, data.Sources)).ToArray() ?? [];
            foreach (var dish in dishes) issues.AddRange(dish.Issues);
            var line = new DraftMealLine(day.Id, day.Date, day.MealType, classId,
                MapSettlement(pinned), MapSettlement(latest),
                version is null ? null : new(version.Id, version.ServingId, version.Version, version.MenuVersionId,
                    version.SettlementId, version.SnapshotToken, version.ResponsibleStaffId, version.RecordedAt, dishes),
                null, "UNAVAILABLE", issues);
            lines.Add(line);
            allIssues.AddRange(issues);
        }
        if (lines.Count == 0) allIssues.Add(new("NO_APPLICABLE_MEALS", "No selected meal days match the selected classes and school years."));
        return new("DRAFT", "UNCALCULATED", scope, lines, allIssues);
    }

    private static DraftSettlementLine? MapSettlement(MealTrace.Domain.Entities.PortionSettlement? s) =>
        s is null ? null : new(s.Id, s.Version, s.Count, s.KitchenAdjustment, s.SettledBy, s.SettledAt);

    private static DraftDishLine BuildDish(MealTrace.Domain.Entities.ServedDish dish, IReadOnlyDictionary<Guid, DraftSource> sources)
    {
        var issues = new List<DraftIssue>();
        if (dish.IngredientUses.Count == 0)
            issues.Add(new("MISSING_ACTUAL_USE", "No actual ingredient uses were recorded for this dish.", dish.Id));
        var uses = dish.IngredientUses.OrderBy(x => x.Id).Select(u => BuildUse(u, sources)).ToArray();
        foreach (var use in uses) issues.AddRange(use.Issues);
        return new(dish.Id, dish.PlannedRecipeVersionId, dish.ActualRecipeVersionId,
            dish.ServedPortions, dish.SubstitutionReason, uses, issues);
    }

    private static DraftUseLine BuildUse(MealTrace.Domain.Entities.IngredientUse use, IReadOnlyDictionary<Guid, DraftSource> sources)
    {
        var issues = new List<DraftIssue>();
        var family = Normalize(use.Quantity, use.Unit);
        if (family is null) issues.Add(new("UNSUPPORTED_UNIT", "Actual-use unit is unsupported.", use.Id));
        var allocations = use.Allocations.OrderBy(x => x.SourceEntryVersionId).ThenBy(x => x.Id).Select(a =>
        {
            sources.TryGetValue(a.SourceEntryVersionId, out var source);
            if (source is null) issues.Add(new("MISSING_SOURCE", "Physical source-entry version or supplier revision is missing.", a.SourceEntryVersionId));
            else if (source.IngredientId != use.IngredientId)
                issues.Add(new("SOURCE_INGREDIENT_MISMATCH", "Physical source belongs to a different ingredient.", a.SourceEntryVersionId));
            return new DraftAllocationLine(a.Id, a.SourceEntryVersionId, a.Quantity, a.Unit, source);
        }).ToArray();
        decimal allocated = 0;
        foreach (var a in allocations)
        {
            var normalized = Normalize(a.Quantity, a.Unit);
            if (normalized is null) issues.Add(new("UNSUPPORTED_UNIT", "Allocation unit is unsupported.", a.Id));
            else if (family is not null && normalized.Value.Family != family.Value.Family)
                issues.Add(new("UNIT_FAMILY_MISMATCH", "Mass and volume cannot be balanced together.", a.Id));
            else allocated += normalized.Value.Quantity;
        }
        var gap = use.MissingQuantity.GetValueOrDefault();
        if (gap > 0 && string.IsNullOrWhiteSpace(use.MissingReason))
            issues.Add(new("MISSING_GAP_REASON", "Explicit source gap has no reason.", use.Id));
        if (family is not null && !issues.Any(x => x.Code is "UNSUPPORTED_UNIT" or "UNIT_FAMILY_MISMATCH") &&
            Math.Abs(family.Value.Quantity - allocated - Normalize(gap, use.Unit)!.Value.Quantity) > 0.001m)
            issues.Add(new("SOURCE_BALANCE", "Allocations plus explicit missing quantity do not balance actual use.", use.Id));
        if (use.NutrientVersionId is null)
            issues.Add(new("MISSING_NUTRIENT_VERSION", "No nutrient version was pinned to this actual use.", use.Id));
        var status = issues.Any(x => x.Code is "UNSUPPORTED_UNIT" or "UNIT_FAMILY_MISMATCH") ? "UNSUPPORTED_UNIT" :
            issues.Any(x => x.Code is "MISSING_SOURCE" or "SOURCE_INGREDIENT_MISMATCH" or "SOURCE_BALANCE" or "MISSING_GAP_REASON") ? "INCOMPLETE" :
            gap > 0 ? "EXPLICIT_GAP" : "COMPLETE";
        return new(use.Id, use.IngredientId, use.NutrientVersionId, use.Quantity, use.Unit, use.WeightBasis,
            allocations, use.MissingQuantity, use.MissingReason, status, "UNCALCULATED", issues);
    }

    private static (decimal Quantity, string Family)? Normalize(decimal amount, string unit) =>
        (unit ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "g" => (amount, "mass"),
        "kg" => (amount * 1000m, "mass"),
        "ml" => (amount, "volume"),
        "l" => (amount * 1000m, "volume"),
        _ => null
    };
}
