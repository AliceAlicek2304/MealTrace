using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using Xunit;

namespace MealTrace.Api.Tests;

/// <summary>
/// Focused regression suite verifying Cloud D hand-calculated actual-use vectors (F01-F23)
/// and Cloud E frozen replay determinism (R18) against PR #19 (51212c4) production calculators.
/// </summary>
public sealed class CloudDNutritionFixtureTests
{
    private static readonly Guid ClassId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid MealDayId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid IngredientA = Guid.Parse("10000000-0000-0000-0000-000000000011");
    private static readonly Guid IngredientB = Guid.Parse("10000000-0000-0000-0000-000000000012");
    private static readonly Guid VersionA1 = Guid.Parse("10000000-0000-0000-0000-000000000021");
    private static readonly Guid VersionB1 = Guid.Parse("10000000-0000-0000-0000-000000000022");

    private static IngredientVersion MakeVersion(
        Guid id, Guid ingredientId, decimal kcal, decimal protein, decimal? fat, decimal? carb,
        decimal edibleFraction = 1m, decimal? gramsPerMl = null) => new()
    {
        Id = id,
        IngredientId = ingredientId,
        Version = 1,
        EnergyKcalPer100G = kcal,
        ProteinGPer100G = protein,
        FatGPer100G = fat,
        CarbGPer100G = carb,
        EdibleFraction = edibleFraction,
        GramsPerMl = gramsPerMl,
        Source = "Synthetic Cloud D Fixture"
    };

    private static IngredientUse MakeUse(
        Guid ingredientId, Guid? versionId, decimal quantity, string unit, string basis) => new()
    {
        Id = Guid.NewGuid(),
        IngredientId = ingredientId,
        NutrientVersionId = versionId,
        Quantity = quantity,
        Unit = unit,
        WeightBasis = basis
    };

    [Theory]
    // F01-F12: A = (100, 6, 1.6, 8) per 100 g edible
    [InlineData("F01", "1000", "g", "edible", "1", null, "1000", "1000", "60", "16", "80")]
    [InlineData("F02", "250", "g", "edible", "1", null, "250", "250", "15", "4", "20")]
    [InlineData("F03", "1.25", "kg", "edible", "1", null, "1250", "1250", "75", "20", "100")]
    [InlineData("F04", "0.075", "kg", "edible", "1", null, "75", "75", "4.5", "1.2", "6")]
    [InlineData("F05", "500", "g", "gross", "0.8", null, "400", "400", "24", "6.4", "32")]
    [InlineData("F06", "1", "kg", "gross", "0.6", null, "600", "600", "36", "9.6", "48")]
    [InlineData("F07", "2", "kg", "edible", "0.6", null, "2000", "2000", "120", "32", "160")]
    [InlineData("F08", "500", "ml", "edible", "1", "0.9", "450", "450", "27", "7.2", "36")]
    [InlineData("F09", "2", "l", "edible", "1", "0.9", "1800", "1800", "108", "28.8", "144")]
    [InlineData("F10", "500", "ml", "gross", "0.75", "1.2", "450", "450", "27", "7.2", "36")]
    [InlineData("F11", "1.5", "l", "gross", "0.5", "0.8", "600", "600", "36", "9.6", "48")]
    [InlineData("F12", "333.333", "g", "edible", "1", null, "333.333", "333.333", "19.99998", "5.333328", "26.66664")]
    public void CloudD_F01ThroughF12_ExactUnroundedContributionsMatchHandCalculations(
        string fixtureId, string qty, string unit, string basis, string edibleFraction, string? density,
        string expectedEdibleG, string expectedKcal, string expectedProtein, string expectedFat, string expectedCarb)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var v = MakeVersion(
            VersionA1, IngredientA, 100m, 6m, 1.6m, 8m,
            decimal.Parse(edibleFraction, inv),
            density is null ? null : decimal.Parse(density, inv));
        var use = MakeUse(IngredientA, VersionA1, decimal.Parse(qty, inv), unit, basis);

        var result = ActualUseNutritionCalculator.Calculate(use, new Dictionary<Guid, IngredientVersion> { [v.Id] = v });

        Assert.Equal("COMPLETE", result.Status);
        Assert.Empty(result.Issues);
        Assert.Equal(decimal.Parse(expectedEdibleG, inv), result.EdibleGrams);
        Assert.Equal(decimal.Parse(expectedKcal, inv), result.Kcal);
        Assert.Equal(decimal.Parse(expectedProtein, inv), result.ProteinG);
        Assert.Equal(decimal.Parse(expectedFat, inv), result.FatG);
        Assert.Equal(decimal.Parse(expectedCarb, inv), result.CarbG);
        Assert.False(string.IsNullOrEmpty(fixtureId));
    }

    [Fact]
    public void CloudD_F12ThroughF18_MonthlyAggregationRoundingDeltaAndAllocationsMatch()
    {
        var a1 = MakeVersion(VersionA1, IngredientA, 100m, 6m, 1.6m, 8m);
        var b1 = MakeVersion(VersionB1, IngredientB, 200m, 10m, 5m, 20m);
        var b1AsA = MakeVersion(VersionB1, IngredientA, 200m, 10m, 5m, 20m);

        // F12 monthly rounding (monthly-sum-away-from-zero-v1): 333.333 -> 333; 19.99998 -> 20.0; 5.333328 -> 5.3; 26.66664 -> 26.7
        var f12 = BuildMonthlyPayload([MakeUse(IngredientA, VersionA1, 333.333m, "g", "edible")], [a1]);
        Assert.Equal(333m, f12.Totals.Kcal.RoundedTotalIfKnown);
        Assert.Equal(20.0m, f12.Totals.ProteinG.RoundedTotalIfKnown);
        Assert.Equal(5.3m, f12.Totals.FatG.RoundedTotalIfKnown);
        Assert.Equal(26.7m, f12.Totals.CarbG.RoundedTotalIfKnown);

        // F13: 100g + 200g + 300g A1 -> (600, 36, 9.6, 48)
        var f13 = BuildMonthlyPayload([
            MakeUse(IngredientA, VersionA1, 100m, "g", "edible"),
            MakeUse(IngredientA, VersionA1, 200m, "g", "edible"),
            MakeUse(IngredientA, VersionA1, 300m, "g", "edible")
        ], [a1]);
        Assert.Equal((600m, 36m, 9.6m, 48m), (f13.Totals.Kcal.KnownSum, f13.Totals.ProteinG.KnownSum, f13.Totals.FatG.KnownSum, f13.Totals.CarbG.KnownSum));

        // F14: 600g A1 + 400g B1 -> (1400, 76, 29.6, 128)
        var f14 = BuildMonthlyPayload([
            MakeUse(IngredientA, VersionA1, 600m, "g", "edible"),
            MakeUse(IngredientB, VersionB1, 400m, "g", "edible")
        ], [a1, b1]);
        Assert.Equal((1400m, 76m, 29.6m, 128m), (f14.Totals.Kcal.KnownSum, f14.Totals.ProteinG.KnownSum, f14.Totals.FatG.KnownSum, f14.Totals.CarbG.KnownSum));

        // F16: frozen A1 (1000,60,16,80) vs recomputed B1 (2000,100,50,200) -> delta (+1000,+40,+34,+120)
        var f16Approved = BuildMonthlyPayload([MakeUse(IngredientA, VersionA1, 1000m, "g", "edible")], [a1]);
        var f16Recomputed = BuildMonthlyPayload([MakeUse(IngredientA, VersionB1, 1000m, "g", "edible")], [b1AsA]);
        var cmp = MonthlyReportComparer.Compare(f16Approved, f16Recomputed);
        Assert.Equal(1000m, cmp.NutrientDeltas.Single(x => x.Nutrient == "kcal").Delta);
        Assert.Equal(40m, cmp.NutrientDeltas.Single(x => x.Nutrient == "proteinG").Delta);
        Assert.Equal(34m, cmp.NutrientDeltas.Single(x => x.Nutrient == "fatG").Delta);
        Assert.Equal(120m, cmp.NutrientDeltas.Single(x => x.Nutrient == "carbG").Delta);

        // F17 & F18: split allocations (600+400) and gap (600 + 400 gap) never double-count nutrition
        var f17Use = MakeUse(IngredientA, VersionA1, 1000m, "g", "edible");
        var srcA = Guid.NewGuid();
        var srcB = Guid.NewGuid();
        f17Use.Allocations.Add(new SourceAllocation { Id = Guid.NewGuid(), IngredientUseId = f17Use.Id, SourceEntryVersionId = srcA, Quantity = 600m, Unit = "g" });
        f17Use.Allocations.Add(new SourceAllocation { Id = Guid.NewGuid(), IngredientUseId = f17Use.Id, SourceEntryVersionId = srcB, Quantity = 400m, Unit = "g" });
        var f17 = BuildMonthlyPayload([f17Use], [a1], new Dictionary<Guid, DraftSource>
        {
            [srcA] = new(srcA, Guid.NewGuid(), 1, IngredientA, Guid.NewGuid(), "Supplier A", "SUP-A", new DateOnly(2026, 11, 1), null, null),
            [srcB] = new(srcB, Guid.NewGuid(), 1, IngredientA, Guid.NewGuid(), "Supplier B", "SUP-B", new DateOnly(2026, 11, 1), null, null)
        });
        Assert.Equal("COMPLETE", f17.CompletenessStatus);
        Assert.Equal(1000m, f17.Totals.Kcal.KnownSum);

        var f18Use = MakeUse(IngredientA, VersionA1, 1000m, "g", "edible");
        f18Use.MissingQuantity = 400m;
        f18Use.MissingReason = "Missing second receipt";
        f18Use.Allocations.Add(new SourceAllocation { Id = Guid.NewGuid(), IngredientUseId = f18Use.Id, SourceEntryVersionId = srcA, Quantity = 600m, Unit = "g" });
        var f18 = BuildMonthlyPayload([f18Use], [a1], new Dictionary<Guid, DraftSource>
        {
            [srcA] = new(srcA, Guid.NewGuid(), 1, IngredientA, Guid.NewGuid(), "Supplier A", "SUP-A", new DateOnly(2026, 11, 1), null, null)
        });
        Assert.Equal("INCOMPLETE", f18.CompletenessStatus);
        Assert.Equal(1000m, f18.Totals.Kcal.KnownSum);
    }

    [Fact]
    public void CloudD_F19ThroughF23_MissingMacrosVersionOrDensityStayNullNeverZero()
    {
        var nf = MakeVersion(VersionA1, IngredientA, 100m, 6m, null, 8m);
        var nc = MakeVersion(VersionA1, IngredientA, 100m, 6m, 1.6m, null);
        var nfc = MakeVersion(VersionA1, IngredientA, 100m, 6m, null, null);

        var f19 = BuildMonthlyPayload([MakeUse(IngredientA, VersionA1, 250m, "g", "edible")], [nf]);
        Assert.Equal("INCOMPLETE", f19.CompletenessStatus);
        Assert.Equal(250m, f19.Totals.Kcal.UnroundedTotalIfKnown);
        Assert.Null(f19.Totals.FatG.UnroundedTotalIfKnown);
        Assert.Null(f19.Totals.FatG.RoundedTotalIfKnown);
        Assert.Equal(20m, f19.Totals.CarbG.UnroundedTotalIfKnown);

        var f20 = BuildMonthlyPayload([MakeUse(IngredientA, VersionA1, 250m, "g", "edible")], [nc]);
        Assert.Null(f20.Totals.CarbG.UnroundedTotalIfKnown);
        Assert.Equal(4m, f20.Totals.FatG.UnroundedTotalIfKnown);

        var f21 = BuildMonthlyPayload([MakeUse(IngredientA, VersionA1, 250m, "g", "edible")], [nfc]);
        Assert.Null(f21.Totals.FatG.UnroundedTotalIfKnown);
        Assert.Null(f21.Totals.CarbG.UnroundedTotalIfKnown);

        // F22: missing effective nutrient version -> all null, never (0,0,0,0)
        var f22 = ActualUseNutritionCalculator.Calculate(
            MakeUse(IngredientA, VersionA1, 1000m, "g", "edible"), new Dictionary<Guid, IngredientVersion>());
        Assert.Equal("INCOMPLETE", f22.Status);
        Assert.Contains("MISSING_NUTRIENT_VERSION", f22.Issues);
        Assert.Null(f22.Kcal);
        Assert.Null(f22.ProteinG);

        // F23: 500 ml with gramsPerMl=null -> all null, never 500 g
        var f23 = ActualUseNutritionCalculator.Calculate(
            MakeUse(IngredientA, VersionA1, 500m, "ml", "edible"),
            new Dictionary<Guid, IngredientVersion> { [VersionA1] = MakeVersion(VersionA1, IngredientA, 100m, 6m, 1.6m, 8m, 1m, null) });
        Assert.Equal("INCOMPLETE", f23.Status);
        Assert.Contains("MISSING_DENSITY", f23.Issues);
        Assert.Null(f23.EdibleGrams);
        Assert.Null(f23.Kcal);
    }

    [Fact]
    public void FrozenPayloadReplayAndCanonicalHashAreDeterministic()
    {
        var a1 = MakeVersion(VersionA1, IngredientA, 100m, 6m, 1.6m, 8m);
        var useId = Guid.Parse("10000000-0000-0000-0000-000000000099");
        var use = MakeUse(IngredientA, VersionA1, 1000m, "g", "edible");
        use.Id = useId;

        var first = BuildMonthlyPayload([use], [a1]);
        var second = BuildMonthlyPayload([use], [a1]);
        Assert.Equal(MonthlyReportCalculator.Hash(MonthlyReportCalculator.CanonicalJson(first)),
            MonthlyReportCalculator.Hash(MonthlyReportCalculator.CanonicalJson(second)));
    }

    private static MonthlyReportPayload BuildMonthlyPayload(
        IngredientUse[] uses,
        IngredientVersion[] versions,
        IReadOnlyDictionary<Guid, DraftSource>? sources = null)
    {
        var scope = new ReportDraftRequest(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), [ClassId], ["LUNCH"]);
        var settlement = new PortionSettlement { Id = Guid.Parse("20000000-0000-0000-0000-000000000001"), MealDayId = MealDayId, ClassId = ClassId, Version = 1, Count = 20, SettledBy = "system", SettledAt = DateTimeOffset.UnixEpoch };
        var dish = new ServedDish { Id = Guid.Parse("20000000-0000-0000-0000-000000000002"), PlannedRecipeVersionId = Guid.Parse("20000000-0000-0000-0000-000000000003"), ActualRecipeVersionId = Guid.Parse("20000000-0000-0000-0000-000000000003"), ServedPortions = 20 };
        foreach (var u in uses) dish.IngredientUses.Add(u);
        var serving = new Serving { Id = Guid.Parse("20000000-0000-0000-0000-000000000004"), MealDayId = MealDayId, ClassId = ClassId };
        serving.Versions.Add(new ServingVersion
        {
            Id = Guid.Parse("20000000-0000-0000-0000-000000000005"),
            ServingId = serving.Id, Version = 1, SettlementId = settlement.Id,
            MenuVersionId = Guid.Parse("20000000-0000-0000-0000-000000000006"),
            SnapshotToken = "tok", ResponsibleStaffId = "staff", RecordedAt = DateTimeOffset.UnixEpoch,
            Dishes = { dish }
        });
        var data = new DraftReadData(
            [new SchoolClass { Id = ClassId, Name = "Class A", SchoolYear = "2026-2027" }],
            [new MealDay { Id = MealDayId, Date = new DateOnly(2026, 11, 1), MealType = "LUNCH", SchoolYear = "2026-2027" }],
            [settlement], [serving],
            sources ?? new Dictionary<Guid, DraftSource>(),
            versions.ToDictionary(x => x.Id));
        return MonthlyReportCalculator.Calculate(scope, data);
    }
}
