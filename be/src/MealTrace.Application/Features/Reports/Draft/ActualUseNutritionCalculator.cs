using MealTrace.Domain.Entities;

namespace MealTrace.Application.Features.Reports.Draft;

/// <summary>Unrounded nutrition for one actual ingredient use. No report aggregation or rounding is implied.</summary>
public static class ActualUseNutritionCalculator
{
    public static ActualUseNutritionResult Calculate(
        IngredientUse use, IReadOnlyDictionary<Guid, IngredientVersion> pinnedVersions)
    {
        ArgumentNullException.ThrowIfNull(use);
        ArgumentNullException.ThrowIfNull(pinnedVersions);
        var sourceGap = use.MissingQuantity is > 0;
        if (use.NutrientVersionId is not { } id || !pinnedVersions.TryGetValue(id, out var version))
            return Unknown(use, "INCOMPLETE", "MISSING_NUTRIENT_VERSION", sourceGap);
        if (version.IngredientId != use.IngredientId)
            return Unknown(use, "UNSUPPORTED", "NUTRIENT_INGREDIENT_MISMATCH", sourceGap);

        if (use.Quantity <= 0)
            return Unknown(use, "UNSUPPORTED", "INVALID_QUANTITY", sourceGap);
        if (use.WeightBasis is not ("gross" or "edible"))
            return Unknown(use, "UNSUPPORTED", "INVALID_WEIGHT_BASIS", sourceGap);
        if (version.EdibleFraction is < 0 or > 1 ||
            (use.WeightBasis == "gross" && version.EdibleFraction == 0))
            return Unknown(use, "UNSUPPORTED", "INVALID_EDIBLE_FRACTION", sourceGap);

        decimal grams;
        decimal? densityApplied = null;
        var unit = (use.Unit ?? string.Empty).Trim().ToLowerInvariant();
        switch (unit)
        {
            case "g": grams = use.Quantity; break;
            case "kg": grams = use.Quantity * 1000m; break;
            case "ml":
            case "l":
                if (version.GramsPerMl is not > 0)
                    return Unknown(use, "INCOMPLETE", "MISSING_DENSITY", sourceGap);
                densityApplied = version.GramsPerMl;
                grams = (unit == "l" ? use.Quantity * 1000m : use.Quantity) * densityApplied.Value;
                break;
            default:
                return Unknown(use, "UNSUPPORTED", "UNSUPPORTED_UNIT", sourceGap);
        }

        var edibleGrams = use.WeightBasis == "gross" ? grams * version.EdibleFraction : grams;
        var status = version.FatGPer100G is null || version.CarbGPer100G is null ? "INCOMPLETE" : "COMPLETE";
        var issues = new List<string>();
        if (version.FatGPer100G is null) issues.Add("UNKNOWN_FAT");
        if (version.CarbGPer100G is null) issues.Add("UNKNOWN_CARBOHYDRATE");
        return new ActualUseNutritionResult(
            use.Id, use.IngredientId, id, use.Quantity, use.Unit ?? string.Empty, use.WeightBasis,
            version.EnergyKcalPer100G, version.ProteinGPer100G, version.FatGPer100G,
            version.CarbGPer100G, version.EdibleFraction, version.GramsPerMl,
            grams, densityApplied, edibleGrams,
            edibleGrams * version.EnergyKcalPer100G / 100m,
            edibleGrams * version.ProteinGPer100G / 100m,
            version.FatGPer100G is { } fat ? edibleGrams * fat / 100m : null,
            version.CarbGPer100G is { } carb ? edibleGrams * carb / 100m : null,
            status, issues, sourceGap);
    }

    private static ActualUseNutritionResult Unknown(IngredientUse use, string status, string issue, bool sourceGap) =>
        new(use.Id, use.IngredientId, use.NutrientVersionId, use.Quantity, use.Unit, use.WeightBasis,
            null, null, null, null, null, null, null, null, null,
            null, null, null, null, status, [issue], sourceGap);
}

/// <summary>Frozen input values and unrounded contributions for a single actual use.</summary>
public sealed record ActualUseNutritionResult(
    Guid IngredientUseId, Guid IngredientId, Guid? NutrientVersionId,
    decimal Quantity, string Unit, string WeightBasis,
    decimal? KcalPer100G, decimal? ProteinPer100G, decimal? FatPer100G, decimal? CarbPer100G,
    decimal? EdibleFraction, decimal? GramsPerMl,
    decimal? GrossGrams, decimal? DensityApplied, decimal? EdibleGrams,
    decimal? Kcal, decimal? ProteinG, decimal? FatG, decimal? CarbG,
    string Status, IReadOnlyList<string> Issues, bool HasPhysicalSourceGap);
