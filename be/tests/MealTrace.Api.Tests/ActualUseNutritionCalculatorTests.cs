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
