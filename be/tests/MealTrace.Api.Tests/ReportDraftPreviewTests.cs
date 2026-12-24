using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using MealTrace.Application.Abstractions.Repositories;
using static MealTrace.Api.Tests.AuthenticationTests;
using Microsoft.Extensions.DependencyInjection;

namespace MealTrace.Api.Tests;

public sealed class ReportDraftPreviewTests
{
    private static Guid Id(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:000000000000}");
    private static readonly DateOnly Day = new(2026, 11, 19);
    private static readonly DateTimeOffset Now = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);
    private static readonly ReportDraftRequest Scope = new(Day, Day.AddDays(1), [Id(1), Id(2)], ["Lunch"]);

    private static DraftReadData Data()
    {
        var day = new MealDay { Id = Id(10), Date = Day, MealType = "Lunch", SchoolYear = "2026" };
        var old = new PortionSettlement { Id = Id(20), MealDayId = day.Id, ClassId = Id(1), Version = 1,
            Count = 8, SettledBy = "old", SettledAt = Now };
        var latest = new PortionSettlement { Id = Id(21), MealDayId = day.Id, ClassId = Id(1), Version = 2,
            Count = 9, SettledBy = "new", SettledAt = Now };
        var s = new Serving { Id = Id(30), MealDayId = day.Id, ClassId = Id(1) };
        var v1 = new ServingVersion { Id = Id(31), ServingId = s.Id, Version = 1, SettlementId = old.Id,
            MenuVersionId = Id(40), SnapshotToken = "old-token", ResponsibleStaffId = "staff-text", RecordedAt = Now };
        var v2 = new ServingVersion { Id = Id(32), ServingId = s.Id, Version = 2, SettlementId = old.Id,
            MenuVersionId = Id(40), SnapshotToken = "old-token", ResponsibleStaffId = "staff-text", RecordedAt = Now };
        var use = new IngredientUse { Id = Id(50), IngredientId = Id(51), Quantity = 1, Unit = "kg",
            WeightBasis = "gross", MissingQuantity = 0.2m, MissingReason = "No receipt" };
        use.Allocations = [
            new SourceAllocation { Id = Id(60), SourceEntryVersionId = Id(61), Quantity = 300, Unit = "g" },
            new SourceAllocation { Id = Id(62), SourceEntryVersionId = Id(63), Quantity = 0.5m, Unit = "kg" }
        ];
        v2.Dishes = [
            new ServedDish { Id = Id(70), PlannedRecipeVersionId = Id(71), ActualRecipeVersionId = Id(72),
                ServedPortions = 8, IngredientUses = [use] },
            new ServedDish { Id = Id(73), PlannedRecipeVersionId = Id(74), ActualRecipeVersionId = Id(74),
                ServedPortions = 7, IngredientUses = [] }
        ];
        s.Versions = [v2, v1];
        var sources = new Dictionary<Guid, DraftSource> {
            [Id(61)] = new(Id(61), Id(80), 1, Id(51), Id(90), "Farm A", "supplier-a", Day, "delivery-a", "lot-a"),
            [Id(63)] = new(Id(63), Id(81), 1, Id(51), Id(91), "Farm B", "supplier-b", Day, "delivery-b", "lot-b")
        };
        return new(
            [new SchoolClass { Id = Id(1), Name = "A", SchoolYear = "2026" },
             new SchoolClass { Id = Id(2), Name = "B", SchoolYear = "2026" }],
            [day, new MealDay { Id = Id(11), Date = Day.AddDays(1), MealType = "Lunch", SchoolYear = "2026" }],
            [latest, old], [s], sources);
    }

    private sealed class FixedDraftReader : IReportDraftReadRepository
    {
        public Task<DraftReadData> ReadAsync(ReportDraftRequest request, CancellationToken ct) =>
            Task.FromResult(Data());

        public Task<DraftReadData> ReadTemporalAsync(ReportDraftRequest request, DateTimeOffset validAt,
            DateTimeOffset knownAt, CancellationToken ct) => Task.FromResult(Data());
    }

    [Fact]
    public async Task DraftScopeAllowsThirtyOneInclusiveDaysAndSixtyCharacterMealType()
    {
        var service = new ReportDraftService(new FixedDraftReader());
        var valid = Scope with { PeriodEnd = Scope.PeriodStart.AddDays(30), MealTypes = [new string('L', 60)] };
        await service.PreviewAsync(valid, CancellationToken.None);
        await Assert.ThrowsAsync<ArgumentException>(() => service.PreviewAsync(
            valid with { PeriodEnd = valid.PeriodEnd.AddDays(1) }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PreviewAsync(
            valid with { MealTypes = [new string('L', 61)] }, CancellationToken.None));
    }

    [Fact]
    public void PreservesPinnedSettlementAndPerDishCounts()
    {
        var result = ReportDraftCalculator.Calculate(Scope, Data());
        Assert.Equal("DRAFT", result.State);
        Assert.Equal("UNCALCULATED", result.NutritionStatus);
        Assert.Equal(4, result.Meals.Count);
        var meal = result.Meals.Single(x => x.MealDayId == Id(10) && x.ClassId == Id(1));
        Assert.Equal(Id(32), meal.Serving!.Id);
        Assert.Equal(Id(20), meal.PinnedSettlement!.Id);
        Assert.Equal(Id(21), meal.LatestSettlement!.Id);
        Assert.Equal("old-token", meal.Serving.SnapshotToken);
        Assert.Equal(Id(40), meal.Serving.MenuVersionId);
        Assert.Equal("staff-text", meal.Serving.ResponsibleStaffId);
        Assert.Null(meal.MealLevelServedPortions);
        Assert.Equal("UNAVAILABLE", meal.MealLevelServedPortionsStatus);
        Assert.Equal(new[] { 8, 7 }, meal.Serving.Dishes.Select(x => x.ServedPortions).ToArray());
        Assert.Contains(meal.Issues, x => x.Code == "STALE_PINNED_SETTLEMENT");
        Assert.Contains(meal.Issues, x => x.Code == "MISSING_ACTUAL_USE");
        Assert.Contains(result.Meals, x => x.ClassId == Id(2) && x.Issues.Any(i => i.Code == "MISSING_SERVING"));
    }

    [Fact]
    public void PreservesActualRecipeAndSplitPhysicalSources()
    {
        var dish = ReportDraftCalculator.Calculate(Scope, Data()).Meals[0].Serving!.Dishes[0];
        Assert.Equal(Id(71), dish.PlannedRecipeVersionId);
        Assert.Equal(Id(72), dish.ActualRecipeVersionId);
        var use = dish.IngredientUses.Single();
        Assert.Equal("EXPLICIT_GAP", use.SourceStatus);
        Assert.Equal("UNCALCULATED", use.NutritionStatus);
        Assert.Contains(use.Issues, x => x.Code == "MISSING_NUTRIENT_VERSION");
        Assert.Equal(new[] { "delivery-a", "delivery-b" }, use.Allocations.Select(x => x.Source!.DeliveryRef).ToArray());
    }

    [Fact]
    public void ReportsMissingSourceAndUnitFamilyMismatch()
    {
        var data = Data();
        var use = data.Servings[0].Versions[0].Dishes[0].IngredientUses[0];
        use.Allocations[0].Unit = "ml";
        var mismatch = ReportDraftCalculator.Calculate(Scope, data).Meals[0].Serving!.Dishes[0].IngredientUses[0];
        Assert.Equal("UNSUPPORTED_UNIT", mismatch.SourceStatus);
        Assert.Contains(mismatch.Issues, x => x.Code == "UNIT_FAMILY_MISMATCH");
        use.Allocations[0].Unit = "g";
        var missing = ReportDraftCalculator.Calculate(Scope, data with { Sources = new Dictionary<Guid, DraftSource>() })
            .Meals[0].Serving!.Dishes[0].IngredientUses[0];
        Assert.Equal("INCOMPLETE", missing.SourceStatus);
        Assert.Contains(missing.Issues, x => x.Code == "MISSING_SOURCE");
    }

    [Fact]
    public void NormalizesStoredActualAndAllocationUnitsWithoutChangingThem()
    {
        var data = Data();
        var use = data.Servings[0].Versions[0].Dishes[0].IngredientUses[0];
        use.Unit = " KG ";
        use.Allocations[0].Unit = " G ";
        use.Allocations[1].Unit = " KG ";
        var result = ReportDraftCalculator.Calculate(Scope, data).Meals[0].Serving!.Dishes[0].IngredientUses[0];
        Assert.Equal("EXPLICIT_GAP", result.SourceStatus);
        Assert.DoesNotContain(result.Issues, x => x.Code is "UNSUPPORTED_UNIT" or "SOURCE_BALANCE");
        Assert.Equal(" KG ", result.Unit);
        Assert.Equal(new[] { " G ", " KG " }, result.Allocations.Select(x => x.Unit));
        Assert.Equal(1m, use.Quantity);
    }

    [Fact]
    public void SchoolWideSettlementFallbackUsesDeterministicLatestVersion()
    {
        var data = Data();
        var old = data.Settlements[1];
        old.ClassId = null;
        var newer = new PortionSettlement { Id = Id(22), MealDayId = old.MealDayId,
            ClassId = null, Version = old.Version, Count = 10, SettledBy = "newer",
            SettledAt = Now.AddMinutes(1) };
        var tied = new PortionSettlement { Id = Id(23), MealDayId = old.MealDayId,
            ClassId = null, Version = newer.Version, Count = 11, SettledBy = "tied",
            SettledAt = newer.SettledAt };
        var result = ReportDraftCalculator.Calculate(Scope, data with { Settlements = [old, newer, tied] });
        var meal = result.Meals.Single(x => x.MealDayId == Id(10) && x.ClassId == Id(1));
        Assert.Equal(old.Id, meal.PinnedSettlement!.Id);
        Assert.Equal(tied.Id, meal.LatestSettlement!.Id);
        Assert.DoesNotContain(meal.Issues, x => x.Code == "MISSING_SETTLEMENT");
        Assert.Contains(meal.Issues, x => x.Code == "STALE_PINNED_SETTLEMENT");
    }

    [Fact]
    public void OutputIsDeterministic()
    {
        var data = Data();
        var first = JsonSerializer.Serialize(ReportDraftCalculator.Calculate(Scope, data));
        var reordered = data with { Days = data.Days.Reverse().ToArray(), Settlements = data.Settlements.Reverse().ToArray() };
        Assert.Equal(first, JsonSerializer.Serialize(ReportDraftCalculator.Calculate(Scope, reordered)));
    }

    [Fact]
    public void EmptyServingAndMissingMealsNeverLookComplete()
    {
        var data = Data();
        data.Servings[0].Versions[0].Dishes.Clear();
        var payload = MonthlyReportCalculator.Calculate(Scope, data);
        Assert.Equal("INCOMPLETE", payload.CompletenessStatus);
        Assert.Equal("INCOMPLETE", payload.Projection.NutritionStatus);
        Assert.Contains(payload.Issues, x => x.Code == "MISSING_SERVED_DISH");
        Assert.Null(payload.Totals.SettledPortions);
        Assert.Equal(3, payload.Totals.MissingSettlementMeals);
        Assert.Null(payload.Totals.ServedDishPortions);
        Assert.Null(payload.Totals.Kcal.UnroundedTotalIfKnown);
    }

    [Fact]
    public async Task EndpointRequiresAdminAndEnforcesClassSelection()
    {
        using var factory = new AuthTestFactory();
        using var client = factory.CreateClient();
        var users = await factory.SeedUsersAsync();
        var payload = new ReportDraftRequest(Day, Day, [users.ClassId], ["Lunch"]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/report-drafts/preview", payload)).StatusCode);
        var teacher = await LoginAsync(client, users.TeacherEmail, users.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacher);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/report-drafts/preview", payload)).StatusCode);
        var admin = await LoginAsync(client, users.AdminEmail, users.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        var ok = await client.PostAsJsonAsync("/api/report-drafts/preview", payload);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/report-drafts/preview",
            payload with { ClassIds = [Guid.NewGuid()] })).StatusCode);
    }
    [Fact]
    public async Task SnapshotAdapterReadsScopedDayAndReportsMissingServing()
    {
        using var factory = new AuthTestFactory();
        using var client = factory.CreateClient();
        var users = await factory.SeedUsersAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTrace.Infrastructure.Persistence.MealTraceDbContext>();
            var day = new MealDay { Id = Id(900), Date = Day, MealType = "Lunch", SchoolYear = "2026-2027" };
            db.MealDays.Add(day);
            db.PortionSettlements.Add(new PortionSettlement { Id = Id(901), MealDayId = day.Id,
                ClassId = users.ClassId, Version = 1, Count = 3, SettledBy = "admin", SettledAt = Now });
            await db.SaveChangesAsync();
        }
        var admin = await LoginAsync(client, users.AdminEmail, users.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        var response = await client.PostAsJsonAsync("/api/report-drafts/preview",
            new ReportDraftRequest(Day, Day, [users.ClassId], ["Lunch"]));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var meal = Assert.Single(json.GetProperty("meals").EnumerateArray());
        Assert.Equal(Id(901), meal.GetProperty("latestSettlement").GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, meal.GetProperty("serving").ValueKind);
        Assert.Contains(meal.GetProperty("issues").EnumerateArray(),
            x => x.GetProperty("code").GetString() == "MISSING_SERVING");
    }

    internal static object ToPreMigrationProjectionSnapshot(ReportDraftPreview projection) => new
    {
        projection.State,
        projection.NutritionStatus,
        projection.Scope,
        Meals = projection.Meals.Select(m => new
        {
            m.MealDayId,
            m.Date,
            m.MealType,
            m.ClassId,
            m.PinnedSettlement,
            m.LatestSettlement,
            Serving = m.Serving is null ? null : new
            {
                m.Serving.Id,
                m.Serving.ServingId,
                m.Serving.Version,
                m.Serving.MenuVersionId,
                m.Serving.SettlementId,
                m.Serving.SnapshotToken,
                m.Serving.ResponsibleStaffId,
                m.Serving.RecordedAt,
                Dishes = m.Serving.Dishes.Select(d => new
                {
                    d.Id,
                    d.PlannedRecipeVersionId,
                    d.ActualRecipeVersionId,
                    d.ServedPortions,
                    d.SubstitutionReason,
                    d.IngredientUses,
                    d.Issues
                }).ToArray(),
                m.Serving.PriorVersionId,
                m.Serving.CorrectionReason
            },
            m.MealLevelServedPortions,
            m.MealLevelServedPortionsStatus,
            m.Issues
        }).ToArray(),
        projection.Issues
    };

    [Fact]
    public void LegacyServingVersion_CanonicalJson_OmitsNullPortionFieldsAndMatchesPreMigrationHash()
    {
        var payload = MonthlyReportCalculator.Calculate(Scope, Data());
        var projectionJson = MonthlyReportCalculator.CanonicalJson(payload.Projection);

        Assert.DoesNotContain("\"CookedPortions\"", projectionJson);
        Assert.DoesNotContain("\"MealServedPortions\"", projectionJson);
        Assert.DoesNotContain("\"VarianceReason\"", projectionJson);
        Assert.DoesNotContain("\"DishCookedPortions\"", projectionJson);

        Assert.Contains("\"PriorVersionId\":null", projectionJson);
        Assert.Contains("\"CorrectionReason\":null", projectionJson);
        Assert.Contains("\"MealLevelServedPortions\":null", projectionJson);
        Assert.Contains("\"MealLevelServedPortionsStatus\":\"UNAVAILABLE\"", projectionJson);

        var expectedPreMigrationJson = JsonSerializer.Serialize(ToPreMigrationProjectionSnapshot(payload.Projection));
        Assert.Equal(expectedPreMigrationJson, projectionJson);
        Assert.Equal(MonthlyReportCalculator.Hash(expectedPreMigrationJson), MonthlyReportCalculator.Hash(projectionJson));
    }

    [Fact]
    public void PostMigrationServingVersion_CanonicalJson_IncludesNonNullPortionFieldsAndRecordedStatus()
    {
        var data = Data();
        var latestVersion = data.Servings[0].Versions[0];
        latestVersion.CookedPortions = 20;
        latestVersion.MealServedPortions = 19;
        latestVersion.VarianceReason = "1 trẻ nghỉ";
        latestVersion.Dishes[0].DishCookedPortions = 20;

        var payload = MonthlyReportCalculator.Calculate(Scope, data);
        var meal = payload.Projection.Meals.Single(x => x.MealDayId == Id(10) && x.ClassId == Id(1));
        Assert.Equal(19, meal.MealLevelServedPortions);
        Assert.Equal("RECORDED", meal.MealLevelServedPortionsStatus);

        var projectionJson = MonthlyReportCalculator.CanonicalJson(payload.Projection);
        Assert.Contains("\"CookedPortions\":20", projectionJson);
        Assert.Contains("\"MealServedPortions\":19", projectionJson);
        Assert.Contains("\"VarianceReason\":\"1 tr\\u1EBB ngh\\u1EC9\"", projectionJson);
        Assert.Contains("\"DishCookedPortions\":20", projectionJson);
        Assert.Contains("\"MealLevelServedPortions\":19", projectionJson);
        Assert.Contains("\"MealLevelServedPortionsStatus\":\"RECORDED\"", projectionJson);
    }
}
