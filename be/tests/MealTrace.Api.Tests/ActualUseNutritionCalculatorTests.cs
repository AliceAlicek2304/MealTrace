using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using Xunit;

namespace MealTrace.Api.Tests;

public sealed class ActualUseNutritionCalculatorTests
{
    private static readonly Guid Ingredient = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid OldId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid NewId = Guid.Parse("00000000-0000-0000-0000-000000000003");

    private static IngredientVersion Version(Guid id = default) => new()
    {
        Id = id == default ? OldId : id, IngredientId = Ingredient,
        EnergyKcalPer100G = 125m, ProteinGPer100G = 7.5m,
        FatGPer100G = 2m, CarbGPer100G = 10m,
        EdibleFraction = 0.8m, GramsPerMl = 0.92m
    };

    private static IngredientUse Use(decimal quantity = 1000m, string unit = "g", string basis = "gross") => new()
    {
        Id = Guid.NewGuid(), IngredientId = Ingredient, NutrientVersionId = OldId,
        Quantity = quantity, Unit = unit, WeightBasis = basis
    };

    private static ActualUseNutritionResult Run(IngredientUse use, params IngredientVersion[] versions) =>
        ActualUseNutritionCalculator.Calculate(use, versions.ToDictionary(x => x.Id));

    [Theory]
    [InlineData(100, "g", "gross", 80, 40, 1, 0, 9, null, 100, 80, 32, 0.8, 0, 7.2)]
    [InlineData(100, "g", "edible", 80, 40, 1, 0, 9, null, 100, 100, 40, 1, 0, 9)]
    [InlineData(100, "g", "gross", 62.5, 165, 31, 3.6, 0, null, 100, 62.5, 103.125, 19.375, 2.25, 0)]
    [InlineData(200, "ml", "gross", 100, 61, 3.2, 3.3, 4.8, "1.03", 206, 206, 125.66, 6.592, 6.798, 9.888)]
    public void IndependentActualUseFixturesKeepUnroundedContributions(
        decimal quantity, string unit, string basis, decimal ediblePercent,
        decimal kcal100, decimal protein100, decimal fat100, decimal carb100, string? density,
        decimal expectedInputGrams, decimal expectedEdibleGrams,
        decimal expectedKcal, decimal expectedProtein, decimal expectedFat, decimal expectedCarb)
    {
        // These are actual quantities, with no recipe serving-basis divisor. The literals
        // come from BE1's independent carrot, chicken and milk hand calculations.
        var version = Version();
        version.EdibleFraction = ediblePercent / 100m;
        version.EnergyKcalPer100G = kcal100;
        version.ProteinGPer100G = protein100;
        version.FatGPer100G = fat100;
        version.CarbGPer100G = carb100;
        version.GramsPerMl = density is null ? null : decimal.Parse(density, System.Globalization.CultureInfo.InvariantCulture);

        var result = Run(Use(quantity, unit, basis), version);

        Assert.Equal("COMPLETE", result.Status);
        Assert.Empty(result.Issues);
        Assert.Equal(expectedInputGrams, result.GrossGrams);
        Assert.Equal(expectedEdibleGrams, result.EdibleGrams);
        Assert.Equal(expectedKcal, result.Kcal);
        Assert.Equal(expectedProtein, result.ProteinG);
        Assert.Equal(expectedFat, result.FatG);
        Assert.Equal(expectedCarb, result.CarbG);
    }

    [Fact]
    public void MissingValuesAndNullPinStayIncompleteWithoutInventingContributions()
    {
        var partial = Version();
        partial.EnergyKcalPer100G = 61m;
        partial.ProteinGPer100G = 3.2m;
        partial.FatGPer100G = null;
        partial.CarbGPer100G = null;
        partial.EdibleFraction = 1m;
        partial.GramsPerMl = null;

        var grams = Run(Use(200m), partial);
        Assert.Equal("INCOMPLETE", grams.Status);
        Assert.Equal(122m, grams.Kcal); // 200 g * 61 / 100
        Assert.Equal(6.4m, grams.ProteinG); // 200 g * 3.2 / 100
        Assert.Null(grams.FatG);
        Assert.Null(grams.CarbG);
        Assert.Contains("UNKNOWN_FAT", grams.Issues);
        Assert.Contains("UNKNOWN_CARBOHYDRATE", grams.Issues);

        var volume = Run(Use(200m, "ml"), partial);
        Assert.Equal("INCOMPLETE", volume.Status);
        Assert.Contains("MISSING_DENSITY", volume.Issues);
        Assert.Null(volume.GrossGrams);
        Assert.Null(volume.EdibleGrams);
        Assert.Null(volume.Kcal);
        Assert.Null(volume.ProteinG);
        Assert.Null(volume.FatG);
        Assert.Null(volume.CarbG);

        var unpinnedUse = Use(200m);
        unpinnedUse.NutrientVersionId = null;
        unpinnedUse.MissingQuantity = 25m;
        var unpinned = Run(unpinnedUse, partial);
        Assert.Equal("INCOMPLETE", unpinned.Status);
        Assert.Contains("MISSING_NUTRIENT_VERSION", unpinned.Issues);
        Assert.True(unpinned.HasPhysicalSourceGap);
        Assert.Null(unpinned.Kcal);
        Assert.Null(unpinned.ProteinG);
        Assert.Null(unpinned.FatG);
        Assert.Null(unpinned.CarbG);

        var sourcedUse = Use(200m);
        sourcedUse.MissingQuantity = 25m;
        var sourced = Run(sourcedUse, partial);
        Assert.True(sourced.HasPhysicalSourceGap);
        Assert.Equal("INCOMPLETE", sourced.Status);
        Assert.Equal(122m, sourced.Kcal); // source gap does not subtract from nutrition quantity
    }

    [Fact]
    public void EggCorrectionKeepsHistoricalActualUsePinnedToV1()
    {
        // BE1's 1000 g / 20 portions is a 50 g actual use here, with no divisor.
        var old = Version();
        old.EdibleFraction = 1m;
        old.EnergyKcalPer100G = 100m;
        old.ProteinGPer100G = 10m;
        old.FatGPer100G = 5m;
        old.CarbGPer100G = 2m;
        var use = Use(50m);
        var before = Run(use, old);

        var corrected = Version(NewId);
        corrected.EdibleFraction = 1m;
        corrected.EnergyKcalPer100G = 110m;
        corrected.ProteinGPer100G = 10m;
        corrected.FatGPer100G = 5m;
        corrected.CarbGPer100G = 2m;
        var after = Run(use, old, corrected);

        Assert.Equal(OldId, after.NutrientVersionId);
        Assert.Equal(50m, before.Kcal);
        Assert.Equal(50m, after.Kcal);
        Assert.Equal(5m, after.ProteinG);
        Assert.Equal(2.5m, after.FatG);
        Assert.Equal(1m, after.CarbG);
        var newlyPinnedUse = Use(50m);
        newlyPinnedUse.NutrientVersionId = NewId;
        Assert.Equal(55m, Run(newlyPinnedUse, old, corrected).Kcal);
    }

    [Fact]
    public void FractionalUsesExposePrematurePerUseRounding()
    {
        var version = Version();
        version.EdibleFraction = 1m;
        version.EnergyKcalPer100G = 50m;
        version.ProteinGPer100G = 5m;
        version.FatGPer100G = 5m;
        version.CarbGPer100G = 5m;
        var first = Run(Use(1m), version);
        var second = Run(Use(1m), version);

        Assert.Equal(0.5m, first.Kcal);
        Assert.Equal(0.05m, first.ProteinG);
        Assert.Equal(0.05m, first.FatG);
        Assert.Equal(0.05m, first.CarbG);
        Assert.Equal(0.5m, second.Kcal);
        Assert.Equal(0.05m, second.ProteinG);
        Assert.Equal(0.05m, second.FatG);
        Assert.Equal(0.05m, second.CarbG);
        // Two unrounded uses total 1 kcal and 0.1 g each macro. Rounding
        // each use first (AwayFromZero) would instead total 2 and 0.2 g.
        Assert.Equal(1m, first.Kcal + second.Kcal);
        Assert.Equal(0.1m, first.ProteinG + second.ProteinG);
        Assert.Equal(0.1m, first.FatG + second.FatG);
        Assert.Equal(0.1m, first.CarbG + second.CarbG);
        Assert.Equal(2m, Math.Round(first.Kcal!.Value, 0, MidpointRounding.AwayFromZero)
            + Math.Round(second.Kcal!.Value, 0, MidpointRounding.AwayFromZero));
        Assert.Equal(0.2m, Math.Round(first.ProteinG!.Value, 1, MidpointRounding.AwayFromZero)
            + Math.Round(second.ProteinG!.Value, 1, MidpointRounding.AwayFromZero));
    }

    [Fact]
    public void ActualGramsAndIndependentFourNutrients()
    {
        // 1000 g gross * 0.8 = 800 g edible; per 100 g: 125, 7.5, 2, 10.
        var r = Run(Use(), Version());
        Assert.Equal("COMPLETE", r.Status);
        Assert.Equal(1000m, r.GrossGrams);
        Assert.Equal(800m, r.EdibleGrams);
        Assert.Equal(1000m, r.Kcal);
        Assert.Equal(60m, r.ProteinG);
        Assert.Equal(16m, r.FatG);
        Assert.Equal(80m, r.CarbG);
    }

    [Fact]
    public void KilogramsAndGramsHaveEqualContributions()
    {
        var a = Run(Use(1m, "kg"), Version());
        var b = Run(Use(1000m, "g"), Version());
        Assert.Equal(b.EdibleGrams, a.EdibleGrams);
        Assert.Equal(b.Kcal, a.Kcal);
    }

    [Theory]
    [InlineData(" G ", 1000)]
    [InlineData(" KG ", 1)]
    [InlineData(" ML ", 1000)]
    [InlineData(" L ", 1)]
    public void UnitNormalizationPreservesHistoricalInput(string unit, decimal quantity)
    {
        var use = Use(quantity, unit);
        var result = Run(use, Version());
        Assert.Equal("COMPLETE", result.Status);
        Assert.Equal(unit, result.Unit);
        Assert.Equal(quantity, result.Quantity);
        Assert.Equal(unit, use.Unit);
        Assert.Equal(quantity, use.Quantity);
        Assert.Equal(unit.Trim().Equals("G", StringComparison.OrdinalIgnoreCase) ||
            unit.Trim().Equals("KG", StringComparison.OrdinalIgnoreCase) ? 1000m : 920m,
            result.GrossGrams);
    }

    [Theory]
    [InlineData("ml", "1000")]
    [InlineData("l", "1")]
    public void VolumeUsesPinnedDensity(string unit, string quantity)
    {
        // 1000 ml * 0.92 g/ml = 920 g gross; * 0.8 = 736 g edible.
        var r = Run(Use(decimal.Parse(quantity), unit), Version());
        Assert.Equal(920m, r.GrossGrams);
        Assert.Equal(736m, r.EdibleGrams);
        Assert.Equal(920m, r.Kcal);
        Assert.Equal(55.2m, r.ProteinG);
        Assert.Equal(14.72m, r.FatG);
        Assert.Equal(73.6m, r.CarbG);
    }

    [Fact]
    public void MissingDensityIsUnknownNotZero()
    {
        var v = Version(); v.GramsPerMl = null;
        var r = Run(Use(100m, "ml"), v);
        Assert.Equal("INCOMPLETE", r.Status);
        Assert.Contains("MISSING_DENSITY", r.Issues);
        Assert.Null(r.Kcal);
    }

    [Fact]
    public void EdibleBasisDoesNotApplyFractionAgain()
    {
        var r = Run(Use(800m, "g", "edible"), Version());
        Assert.Equal(800m, r.EdibleGrams);
        Assert.Equal(1000m, r.Kcal);
    }

    [Fact]
    public void ZeroEdibleFractionIsValidForAlreadyEdibleUse()
    {
        var version = Version();
        version.EdibleFraction = 0m;
        var edible = Run(Use(100m, "g", "edible"), version);
        Assert.Equal("COMPLETE", edible.Status);
        Assert.Equal(100m, edible.EdibleGrams);
        Assert.Equal(125m, edible.Kcal);
        Assert.Contains("INVALID_EDIBLE_FRACTION", Run(Use(100m, "g", "gross"), version).Issues);
    }

    [Fact]
    public void MissingPinnedVersionIsIncomplete()
    {
        var r = Run(Use(), Version(NewId));
        Assert.Equal("INCOMPLETE", r.Status);
        Assert.Null(r.Kcal);
        Assert.Contains("MISSING_NUTRIENT_VERSION", r.Issues);
    }

    [Fact]
    public void NullableMacrosRemainUnknown()
    {
        var v = Version(); v.FatGPer100G = null; v.CarbGPer100G = null;
        var r = Run(Use(), v);
        Assert.Equal("INCOMPLETE", r.Status);
        Assert.Equal(1000m, r.Kcal);
        Assert.Null(r.FatG);
        Assert.Null(r.CarbG);
        Assert.Contains("UNKNOWN_FAT", r.Issues);
        Assert.Contains("UNKNOWN_CARBOHYDRATE", r.Issues);
    }

    [Fact]
    public void InvalidBasisUnitOrIngredientIsUnsupported()
    {
        Assert.Equal("UNSUPPORTED", Run(Use(100m, "oz"), Version()).Status);
        Assert.Equal("UNSUPPORTED", Run(Use(100m, "g", "unspecified"), Version()).Status);
        var wrong = Version(); wrong.IngredientId = Guid.NewGuid();
        Assert.Equal("UNSUPPORTED", Run(Use(), wrong).Status);
    }

    [Fact]
    public void HistoricalPinIgnoresNewCorrection()
    {
        var newer = Version(NewId); newer.EnergyKcalPer100G = 135m;
        var old = Version();
        var first = Run(Use(), old, newer);
        var after = Run(Use(), old, newer);
        Assert.Equal(OldId, first.NutrientVersionId);
        Assert.Equal(1000m, first.Kcal);
        Assert.Equal(first.Kcal, after.Kcal);
        Assert.Equal(first.NutrientVersionId, after.NutrientVersionId);
        Assert.Equal(135m, newer.EnergyKcalPer100G);
    }

    [Fact]
    public void SourceGapDoesNotAlterNutrientResult()
    {
        var use = Use(); use.MissingQuantity = 400m; use.MissingReason = "Receipt unavailable";
        var r = Run(use, Version());
        Assert.True(r.HasPhysicalSourceGap);
        Assert.Equal("COMPLETE", r.Status);
        Assert.Equal(1000m, r.Kcal);
    }

    [Fact]
    public void MultipleDishesHaveIndependentUsesWithoutMealDenominatorOrPlannedQuantity()
    {
        var planned = new RecipeIngredient { GramsPerPortion = 99999m };
        var dish1 = new ServedDish { PlannedRecipeVersionId = Guid.NewGuid(), ActualRecipeVersionId = Guid.NewGuid(), ServedPortions = 20 };
        var dish2 = new ServedDish { PlannedRecipeVersionId = Guid.NewGuid(), ActualRecipeVersionId = Guid.NewGuid(), ServedPortions = 20 };
        dish1.IngredientUses.Add(Use(100m));
        dish2.IngredientUses.Add(Use(200m));
        var results = new[] { dish1, dish2 }.SelectMany(d => d.IngredientUses).Select(u => Run(u, Version())).ToArray();
        Assert.Equal(100m, results[0].GrossGrams);
        Assert.Equal(200m, results[1].GrossGrams);
        Assert.Equal(100m, results[0].Kcal);
        Assert.Equal(200m, results[1].Kcal);
        Assert.Equal(99999m, planned.GramsPerPortion); // planned data is not passed to the calculator
    }
}
