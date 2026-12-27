using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MealTrace.Api.Workers;
using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
using MealTrace.Domain.Time;
using MealTrace.Infrastructure.Identity;
using MealTrace.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static MealTrace.Api.Tests.AuthenticationTests;
using static MealTrace.Api.Tests.KitchenSettlementTests;
using static MealTrace.Api.Tests.MealExceptionTests;

namespace MealTrace.Api.Tests;

public sealed class ServingIntegrationTests
{
    private static DateOnly FutureSchoolDay => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime).AddDays(10);
    private static DateTimeOffset At(DateOnly day, int hour, int minute) =>
        new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, minute)), TimeSpan.FromHours(7)).ToUniversalTime();

    private sealed record ServingHarness(
        AuthTestFactory Factory,
        HttpClient Client,
        Scenario Seed,
        string KitchenEmail,
        Guid SettlementId,
        Guid ForeignSettlementId,
        string SnapshotToken,
        Guid IngredientId,
        Guid IngredientVersionId,
        Guid RecipeVersionId,
        Guid AltRecipeVersionId,
        Guid PublishedMenuVersionId,
        Guid DraftMenuVersionId,
        Guid OtherMealDayMenuVersionId,
        Guid Source1VersionId,
        Guid Source2VersionId,
        Guid Source3VersionId,
        Guid OtherIngredientSourceVersionId) : IDisposable
    {
        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }

    private static async Task<ServingHarness> CreateSettledHarnessAsync(bool postgres)
    {
        var clock = new TestClock();
        var factory = new AuthTestFactory(postgres: postgres, clock: clock);
        var client = factory.CreateClient();
        var seed = await SeedScenario(factory, clock);

        Guid ingredientId;
        Guid ingredientVersionId;
        Guid recipeVersionId;
        Guid altRecipeVersionId;
        Guid publishedMenuVersionId;
        Guid draftMenuVersionId;
        Guid otherMealDayMenuVersionId;
        Guid source1VersionId;
        Guid source2VersionId;
        Guid source3VersionId;
        Guid otherIngredientSourceVersionId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var now = clock.GetUtcNow().ToUniversalTime();
            var ingredient = new Ingredient { Name = "Thịt nạc thăn", Unit = "g" };
            var ingVersion = new IngredientVersion
            {
                Ingredient = ingredient,
                Version = 1,
                EnergyKcalPer100G = 143m,
                ProteinGPer100G = 21m,
                FatGPer100G = 6m,
                CarbGPer100G = 0m,
                PricePerKg = 140000m,
                EdibleFraction = 1m,
                EffectiveFrom = now.AddDays(-1),
                RecordedAt = now,
                Source = "VDD 2007"
            };
            var otherIngredient = new Ingredient { Name = "Gạo tẻ", Unit = "g" };
            var recipe = new Recipe { Name = "Thịt kho tàu" };
            var recipeVer = new RecipeVersion
            {
                Recipe = recipe,
                Version = 1,
                RecordedAt = now,
                ServingBasis = 1,
                RoundingKcalDecimals = 0,
                RoundingMacroDecimals = 1
            };
            var altRecipe = new Recipe { Name = "Thịt rim mặn ngọt" };
            var altRecipeVer = new RecipeVersion
            {
                Recipe = altRecipe,
                Version = 1,
                RecordedAt = now,
                ServingBasis = 1,
                RoundingKcalDecimals = 0,
                RoundingMacroDecimals = 1
            };

            var supplier = new Supplier { CreatedAt = now };
            var supplierRev = new SupplierRevision
            {
                SupplierId = supplier.Id,
                Version = 1,
                Name = "Công ty Thực phẩm An Toàn",
                Contact = "0909123456",
                RecordedAt = now
            };

            var refDate = await db.MealDays.Where(x => x.Id == seed.DayId).Select(x => x.Date).SingleAsync();
            var sourceEntry1 = new IngredientSourceEntry { IngredientId = ingredient.Id, CreatedAt = now };
            var sourceVer1 = new IngredientSourceEntryVersion
            {
                SourceEntryId = sourceEntry1.Id,
                Version = 1,
                SupplierRevisionId = supplierRev.Id,
                ReferenceDate = refDate,
                Quantity = 50000m,
                Unit = "g",
                DeliveryRef = "PNK-001",
                RecordedAt = now
            };
            var sourceEntry2 = new IngredientSourceEntry { IngredientId = ingredient.Id, CreatedAt = now };
            var sourceVer2 = new IngredientSourceEntryVersion
            {
                SourceEntryId = sourceEntry2.Id,
                Version = 1,
                SupplierRevisionId = supplierRev.Id,
                ReferenceDate = refDate,
                Quantity = 50000m,
                Unit = "g",
                DeliveryRef = "PNK-002",
                RecordedAt = now
            };
            var sourceEntry3 = new IngredientSourceEntry { IngredientId = ingredient.Id, CreatedAt = now };
            var sourceVer3 = new IngredientSourceEntryVersion
            {
                SourceEntryId = sourceEntry3.Id,
                Version = 1,
                SupplierRevisionId = supplierRev.Id,
                ReferenceDate = refDate,
                Quantity = 50000m,
                Unit = "g",
                DeliveryRef = "PNK-003",
                RecordedAt = now
            };
            var otherSourceEntry = new IngredientSourceEntry { IngredientId = otherIngredient.Id, CreatedAt = now };
            var otherSourceVer = new IngredientSourceEntryVersion
            {
                SourceEntryId = otherSourceEntry.Id,
                Version = 1,
                SupplierRevisionId = supplierRev.Id,
                ReferenceDate = refDate,
                Quantity = 50000m,
                Unit = "g",
                DeliveryRef = "PNK-GAO-001",
                RecordedAt = now
            };

            var menu = new Menu { MealDayId = seed.DayId, CreatedAt = now };
            var publishedMenuVer = new MenuVersion { MenuId = menu.Id, Version = 1, RecordedAt = now };
            var draftMenuVer = new MenuVersion { MenuId = menu.Id, Version = 2, PriorVersionId = publishedMenuVer.Id, RecordedAt = now };

            var otherDate = refDate.AddDays(1);
            var otherMealDay = new MealDay
            {
                Date = otherDate,
                SchoolYear = "2026-2027",
                MealType = "Lunch",
                CutoffAt = SchoolTime.Cutoff(otherDate, "Lunch")
            };
            var otherMenu = new Menu { MealDayId = otherMealDay.Id, CreatedAt = now };
            var otherMenuVer = new MenuVersion { MenuId = otherMenu.Id, Version = 1, RecordedAt = now };

            db.Ingredients.AddRange(ingredient, otherIngredient);
            db.IngredientVersions.Add(ingVersion);
            db.Recipes.AddRange(recipe, altRecipe);
            db.RecipeVersions.AddRange(recipeVer, altRecipeVer);
            db.Suppliers.Add(supplier);
            db.SupplierRevisions.Add(supplierRev);
            db.IngredientSourceEntries.AddRange(sourceEntry1, sourceEntry2, sourceEntry3, otherSourceEntry);
            db.IngredientSourceEntryVersions.AddRange(sourceVer1, sourceVer2, sourceVer3, otherSourceVer);
            db.MealDays.Add(otherMealDay);
            db.Menus.AddRange(menu, otherMenu);
            db.MenuVersions.AddRange(publishedMenuVer, draftMenuVer, otherMenuVer);
            db.MenuItems.AddRange(
                new MenuItem { MenuVersionId = publishedMenuVer.Id, RecipeVersionId = recipeVer.Id, PlannedPortions = 30, SortOrder = 1 },
                new MenuItem { MenuVersionId = draftMenuVer.Id, RecipeVersionId = recipeVer.Id, PlannedPortions = 30, SortOrder = 1 },
                new MenuItem { MenuVersionId = otherMenuVer.Id, RecipeVersionId = recipeVer.Id, PlannedPortions = 30, SortOrder = 1 });
            db.MenuTransitions.AddRange(
                new MenuTransition { MenuVersionId = publishedMenuVer.Id, Sequence = 1, State = "draft", At = now },
                new MenuTransition { MenuVersionId = publishedMenuVer.Id, Sequence = 2, State = "submitted", At = now },
                new MenuTransition { MenuVersionId = publishedMenuVer.Id, Sequence = 3, State = "approved", At = now },
                new MenuTransition { MenuVersionId = publishedMenuVer.Id, Sequence = 4, State = "published", At = now },
                new MenuTransition { MenuVersionId = draftMenuVer.Id, Sequence = 1, State = "draft", At = now },
                new MenuTransition { MenuVersionId = otherMenuVer.Id, Sequence = 1, State = "draft", At = now },
                new MenuTransition { MenuVersionId = otherMenuVer.Id, Sequence = 2, State = "published", At = now });
            await db.SaveChangesAsync();

            ingredientId = ingredient.Id;
            ingredientVersionId = ingVersion.Id;
            recipeVersionId = recipeVer.Id;
            altRecipeVersionId = altRecipeVer.Id;
            publishedMenuVersionId = publishedMenuVer.Id;
            draftMenuVersionId = draftMenuVer.Id;
            otherMealDayMenuVersionId = otherMenuVer.Id;
            source1VersionId = sourceVer1.Id;
            source2VersionId = sourceVer2.Id;
            source3VersionId = sourceVer3.Id;
            otherIngredientSourceVersionId = otherSourceVer.Id;
        }

        await Authorize(client, seed.AdminEmail, seed.Password);
        clock.Set(seed.Cutoff);
        (await client.PostAsync($"/api/meal-days/{seed.DayId}/settle", null)).EnsureSuccessStatusCode();

        var kitchen = await CreateKitchenUser(factory, seed);
        await Authorize(client, kitchen.Email!, seed.Password);

        var diff = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{seed.DayId}/diff");
        var snapshotToken = diff.GetProperty("snapshotToken").GetString()!;

        var ack = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/acknowledge", new
        {
            snapshotToken,
            note = "Bếp xác nhận đủ suất để nấu"
        });
        Assert.Equal(HttpStatusCode.Created, ack.StatusCode);

        Guid settlementId;
        Guid foreignSettlementId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            settlementId = await db.PortionSettlements
                .Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ClassId)
                .OrderByDescending(s => s.Version)
                .Select(s => s.Id)
                .FirstAsync();
            foreignSettlementId = await db.PortionSettlements
                .Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ForeignClassId)
                .OrderByDescending(s => s.Version)
                .Select(s => s.Id)
                .FirstAsync();
        }

        return new ServingHarness(
            factory,
            client,
            seed,
            kitchen.Email!,
            settlementId,
            foreignSettlementId,
            snapshotToken,
            ingredientId,
            ingredientVersionId,
            recipeVersionId,
            altRecipeVersionId,
            publishedMenuVersionId,
            draftMenuVersionId,
            otherMealDayMenuVersionId,
            source1VersionId,
            source2VersionId,
            source3VersionId,
            otherIngredientSourceVersionId);
    }

    private static CreateServingRequest BuildSplitServingRequest(
        ServingHarness h,
        Guid clientRequestId,
        Guid source1,
        Guid source2,
        Guid? classId = null,
        Guid? settlementId = null,
        string? snapshotToken = null,
        Guid? recipeVersionId = null,
        int servedPortions = 1,
        Guid? menuVersionId = null,
        int? cookedPortions = null,
        int? mealServedPortions = null,
        string? varianceReason = null,
        bool confirmClosePendingAmendments = false) =>
        new(
            ClientRequestId: clientRequestId,
            MealDayId: h.Seed.DayId,
            ClassId: classId ?? h.Seed.ClassId,
            MenuVersionId: menuVersionId ?? h.PublishedMenuVersionId,
            SettlementId: settlementId ?? h.SettlementId,
            SnapshotToken: snapshotToken ?? h.SnapshotToken,
            Dishes:
            [
                new ServedDishInput(
                    PlannedRecipeVersionId: recipeVersionId ?? h.RecipeVersionId,
                    ActualRecipeVersionId: recipeVersionId ?? h.RecipeVersionId,
                    ServedPortions: servedPortions,
                    SubstitutionReason: null,
                    Ingredients:
                    [
                        new IngredientUseInput(
                            IngredientId: h.IngredientId,
                            NutrientVersionId: h.IngredientVersionId,
                            Quantity: 1000m,
                            Unit: "g",
                            WeightBasis: "gross",
                            Allocations:
                            [
                                new SourceAllocationInput(source1, 600m, "g"),
                                new SourceAllocationInput(source2, 400m, "g")
                            ],
                            SourceGap: null)
                    ])
            ],
            CookedPortions: cookedPortions ?? servedPortions,
            MealServedPortions: mealServedPortions ?? servedPortions,
            VarianceReason: varianceReason,
            ConfirmClosePendingAmendments: confirmClosePendingAmendments);

    private static async Task RunWithReadDbAsync(ServingHarness h, bool postgres, Func<MealTraceDbContext, Task> assertAsync)
    {
        using var scope = h.Factory.Services.CreateScope();
        var scopedDb = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        if (!postgres)
        {
            await assertAsync(scopedDb);
            return;
        }

        var connectionString = scopedDb.Database.GetConnectionString()
            ?? throw new InvalidOperationException("Missing PostgreSQL connection string.");
        var options = new DbContextOptionsBuilder<MealTraceDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        await using var freshDb = new MealTraceDbContext(options);
        await assertAsync(freshDb);
    }

    [Fact]
    public Task Preparation_PinsSplitSourcesUntilServing_Sqlite() => CheckPreparationAsync(false);

    [PostgresFact]
    public Task Preparation_PinsSplitSourcesUntilServing_Postgres() => CheckPreparationAsync(true);

    private static async Task CheckPreparationAsync(bool postgres)
    {
        using var h = await CreateSettledHarnessAsync(postgres);
        const string path = "/api/kitchen/servings/preparation";
        var serving = BuildSplitServingRequest(h, Guid.NewGuid(), h.Source1VersionId, h.Source2VersionId);
        var dish = serving.Dishes.Single();
        var save = new SavePreparationRequest(serving.MealDayId, serving.ClassId, serving.MenuVersionId,
            serving.SettlementId, serving.SnapshotToken, 0,
            [new(dish.PlannedRecipeVersionId, dish.ActualRecipeVersionId, null, dish.Ingredients)]);
        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            db.RecipeIngredients.Add(new RecipeIngredient
            {
                RecipeVersionId = h.RecipeVersionId, IngredientVersionId = h.IngredientVersionId,
                Quantity = 50m, GramsPerPortion = 50m, Unit = "g", WeightBasis = "gross"
            });
            await db.SaveChangesAsync();
        }
        var template = await h.Client.GetFromJsonAsync<List<CookingIngredient>>(
            $"{path}/ingredients?recipeVersionId={h.RecipeVersionId}");
        var ingredient = Assert.Single(template!);
        Assert.Equal(h.IngredientId, ingredient.IngredientId);
        Assert.Equal(50m, ingredient.QuantityPerPortion);
        var lookup = $"{path}?mealDayId={serving.MealDayId}&classId={serving.ClassId}";
        Assert.Equal(HttpStatusCode.NotFound, (await h.Client.GetAsync(lookup)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync(path, save)).StatusCode);
        var locked = await h.Client.PostAsJsonAsync($"/api/kitchen/settlements/{serving.MealDayId}/preparation-lock",
            new LockPreparationRequest(serving.SnapshotToken, serving.ClassId));
        locked.EnsureSuccessStatusCode();
        var invalid = save with { Dishes = [save.Dishes[0] with { Ingredients = [
            dish.Ingredients[0] with { Allocations = [new(h.OtherIngredientSourceVersionId, 1000m, "g")] }] }] };
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PostAsJsonAsync(path, invalid)).StatusCode);
        var missing = dish.Ingredients[0] with { Allocations = [], SourceGap = new(1000m, "g", "") };
        var gap = save with { Dishes = [save.Dishes[0] with { Ingredients = [missing] }] };
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PostAsJsonAsync(path, gap)).StatusCode);
        var withReason = missing with { SourceGap = new(1000m, "g", "Chờ phiếu nhập") };
        (await h.Client.PostAsJsonAsync(path, save with
        {
            Dishes = [save.Dishes[0] with { Ingredients = [withReason] }]
        })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync(path, save)).StatusCode);
        (await h.Client.PostAsJsonAsync(path, save with { ExpectedRevision = 1 })).EnsureSuccessStatusCode();
        var detail = (await h.Client.GetFromJsonAsync<PreparationDetail>(lookup))!;
        Assert.Equal(2, detail.Revision);
        Assert.Equal(2, detail.SourceLabels.Count);
        Assert.Contains("PNK-001", detail.SourceLabels[h.Source1VersionId]);
        Assert.Contains("Công ty Thực phẩm An Toàn", detail.SourceLabels[h.Source1VersionId]);
        Assert.NotEmpty(detail.IngredientNames[h.IngredientId]);
        Assert.NotEmpty(detail.RecipeNames[h.RecipeVersionId]);
        await RunWithReadDbAsync(h, postgres, async db =>
        {
            Assert.False(await db.Servings.AnyAsync(s => s.MealDayId == serving.MealDayId));
            Assert.Equal(2, await db.CookingPreparations.CountAsync(s => s.MealDayId == serving.MealDayId));
        });
        const string url = "/api/kitchen/servings";
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync(url, serving)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync(url, serving with { PreparationRevision = 1 })).StatusCode);
        var final = serving with { PreparationRevision = 2, Dishes = [dish with { Ingredients = [] }] };
        var created = await h.Client.PostAsJsonAsync(url, final);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<ServingResponse>())!.Id;
        var record = (await h.Client.GetFromJsonAsync<ServingDetailResponse>($"{url}/{id}"))!;
        var lines = record.Dishes.Single().Ingredients.Single().Allocations;
        Assert.Equal(600m, lines.Single(x => x.SourceEntryVersionId == h.Source1VersionId).Quantity);
        Assert.Equal(400m, lines.Single(x => x.SourceEntryVersionId == h.Source2VersionId).Quantity);
        Assert.Equal(HttpStatusCode.OK, (await h.Client.PostAsJsonAsync(url, final)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync(path, save with { ExpectedRevision = 2 })).StatusCode);
        await Authorize(h.Client, h.Seed.AdminEmail, h.Seed.Password);
        Assert.Equal(HttpStatusCode.OK, (await h.Client.GetAsync(lookup)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync(path, save)).StatusCode);
        await Authorize(h.Client, h.Seed.TeacherEmail, h.Seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync(lookup)).StatusCode);
    }

    // ---- Scenario 1: Split allocations 600g + 400g survive scope/context restart ----

    [Fact]
    public Task SplitAllocations_600And400_PersistAcrossScopeAndNewClient_Sqlite() =>
        RunSplitAllocationsAsync(postgres: false);

    [PostgresFact]
    public Task SplitAllocations_600And400_PersistAcrossScopeAndNewClient_Postgres() =>
        RunSplitAllocationsAsync(postgres: true);

    private static async Task RunSplitAllocationsAsync(bool postgres)
    {
        using var h = await CreateSettledHarnessAsync(postgres);
        var source1 = h.Source1VersionId;
        var source2 = h.Source2VersionId;
        var request = BuildSplitServingRequest(h, Guid.NewGuid(), source1, source2);

        var postRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings", request);
        Assert.Equal(HttpStatusCode.Created, postRes.StatusCode);
        var created = await postRes.Content.ReadFromJsonAsync<ServingResponse>();
        Assert.NotNull(created);
        Assert.Equal(1, created.Version);

        await RunWithReadDbAsync(h, postgres, async db =>
        {
            var serving = await db.Servings.AsNoTracking()
                .Include(s => s.Versions)
                    .ThenInclude(v => v.Dishes)
                        .ThenInclude(d => d.IngredientUses)
                            .ThenInclude(u => u.Allocations)
                .SingleAsync(s => s.Id == created.Id);

            var version = Assert.Single(serving.Versions);
            var dish = Assert.Single(version.Dishes);
            var ing = Assert.Single(dish.IngredientUses);
            Assert.Equal(1000m, ing.Quantity);
            Assert.Equal(2, ing.Allocations.Count);
            Assert.Contains(ing.Allocations, a => a.SourceEntryVersionId == source1 && a.Quantity == 600m);
            Assert.Contains(ing.Allocations, a => a.SourceEntryVersionId == source2 && a.Quantity == 400m);
        });

        using var freshClient = h.Factory.CreateClient();
        await Authorize(freshClient, h.KitchenEmail, h.Seed.Password);
        var detail = await freshClient.GetFromJsonAsync<ServingDetailResponse>($"/api/kitchen/servings/{created.Id}");
        Assert.NotNull(detail);
        Assert.Equal(created.Id, detail.Id);
        Assert.Equal(1, detail.Version);
        var ingDetail = Assert.Single(Assert.Single(detail.Dishes).Ingredients);
        Assert.Equal(1000m, ingDetail.Quantity);
        Assert.Equal(2, ingDetail.Allocations.Count);
        Assert.Contains(ingDetail.Allocations, a => a.SourceEntryVersionId == source1 && a.Quantity == 600m);
        Assert.Contains(ingDetail.Allocations, a => a.SourceEntryVersionId == source2 && a.Quantity == 400m);
    }

    // ---- Scenario 2: Correction creates v2 while leaving v1 completely immutable ----

    [Fact]
    public Task CorrectionVersion2_PreservesVersion1Immutably_Sqlite() =>
        RunCorrectionPreservesV1Async(postgres: false);

    [PostgresFact]
    public Task CorrectionVersion2_PreservesVersion1Immutably_Postgres() =>
        RunCorrectionPreservesV1Async(postgres: true);

    private static async Task RunCorrectionPreservesV1Async(bool postgres)
    {
        using var h = await CreateSettledHarnessAsync(postgres);
        var source1 = h.Source1VersionId;
        var source2 = h.Source2VersionId;
        var source3 = h.Source3VersionId;

        var v1Res = await h.Client.PostAsJsonAsync("/api/kitchen/servings",
            BuildSplitServingRequest(h, Guid.NewGuid(), source1, source2));
        Assert.Equal(HttpStatusCode.Created, v1Res.StatusCode);
        var v1 = (await v1Res.Content.ReadFromJsonAsync<ServingResponse>())!;
        Assert.Null(v1.PriorVersionId);

        var v2Request = new CreateServingVersionRequest(
            ExpectedVersion: 1,
            Reason: "Điều chỉnh món thực tế do thiếu nguyên liệu kho",
            Dishes:
            [
                new ServedDishInput(
                    PlannedRecipeVersionId: h.RecipeVersionId,
                    ActualRecipeVersionId: h.AltRecipeVersionId,
                    ServedPortions: 1,
                    SubstitutionReason: "Đổi sang thịt rim mặn ngọt",
                    Ingredients:
                    [
                        new IngredientUseInput(
                            IngredientId: h.IngredientId,
                            NutrientVersionId: h.IngredientVersionId,
                            Quantity: 850m,
                            Unit: "g",
                            WeightBasis: "gross",
                            Allocations: [new SourceAllocationInput(source3, 850m, "g")],
                            SourceGap: null)
                    ])
            ],
            CookedPortions: 1,
            MealServedPortions: 1);

        var v2Res = await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{v1.Id}/versions", v2Request);
        Assert.Equal(HttpStatusCode.Created, v2Res.StatusCode);
        var v2 = (await v2Res.Content.ReadFromJsonAsync<ServingResponse>())!;
        Assert.Equal(2, v2.Version);
        Assert.Equal(v1.VersionId, v2.PriorVersionId);

        var latest = await h.Client.GetFromJsonAsync<ServingDetailResponse>($"/api/kitchen/servings/{v1.Id}");
        Assert.NotNull(latest);
        Assert.Equal(2, latest.Version);
        Assert.Equal(h.AltRecipeVersionId, Assert.Single(latest.Dishes).ActualRecipeVersionId);

        var history = await h.Client.GetFromJsonAsync<List<ServingHistoryItem>>($"/api/kitchen/servings/{v1.Id}/history");
        Assert.NotNull(history);
        Assert.Equal(2, history.Count);
        Assert.Equal(1, history[0].Version);
        Assert.Null(history[0].Reason);
        Assert.Null(history[0].PriorVersionId);
        Assert.Equal(2, history[1].Version);
        Assert.Equal("Điều chỉnh món thực tế do thiếu nguyên liệu kho", history[1].Reason);
        Assert.Equal(v1.VersionId, history[1].PriorVersionId);

        await RunWithReadDbAsync(h, postgres, async db =>
        {
            var versions = await db.ServingVersions.AsNoTracking()
                .Include(v => v.Dishes)
                    .ThenInclude(d => d.IngredientUses)
                        .ThenInclude(u => u.Allocations)
                .Where(v => v.ServingId == v1.Id)
                .OrderBy(v => v.Version)
                .ToListAsync();

            Assert.Equal(2, versions.Count);
            var persistedV1 = versions[0];
            Assert.Equal(1, persistedV1.Version);
            Assert.Null(persistedV1.PriorVersionId);
            Assert.Equal(persistedV1.Id, versions[1].PriorVersionId);
            var v1Dish = Assert.Single(persistedV1.Dishes);
            Assert.Equal(h.RecipeVersionId, v1Dish.ActualRecipeVersionId);
            var v1Ing = Assert.Single(v1Dish.IngredientUses);
            Assert.Equal(1000m, v1Ing.Quantity);
            Assert.Equal(2, v1Ing.Allocations.Count);
            Assert.Contains(v1Ing.Allocations, a => a.SourceEntryVersionId == source1 && a.Quantity == 600m);
            Assert.Contains(v1Ing.Allocations, a => a.SourceEntryVersionId == source2 && a.Quantity == 400m);
        });
    }

    // ---- Scenario 3: Idempotency retry, Validation & Concurrency ----

    [Fact]
    public Task ValidationIdempotencyAndStaleVersion_BehaveAsSpecified_Sqlite() =>
        RunValidationIdempotencyAndConcurrencyAsync(postgres: false);

    [PostgresFact]
    public Task ValidationIdempotencyAndConcurrentWrites_BehaveAsSpecified_Postgres() =>
        RunValidationIdempotencyAndConcurrencyAsync(postgres: true);

    private static async Task RunValidationIdempotencyAndConcurrencyAsync(bool postgres)
    {
        using var h = await CreateSettledHarnessAsync(postgres);
        var clientReqId = Guid.NewGuid();
        var source1 = h.Source1VersionId;
        var source2 = h.Source2VersionId;

        static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expectedStatus, string expectedCode)
        {
            Assert.Equal(expectedStatus, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(expectedCode, body.GetProperty("code").GetString());
        }

        await AssertProblemAsync(
            await h.Client.PostAsJsonAsync("/api/kitchen/servings",
                BuildSplitServingRequest(h, Guid.NewGuid(), source1, source2, menuVersionId: Guid.NewGuid())),
            HttpStatusCode.BadRequest,
            "MENU_VERSION_NOT_FOUND");

        await AssertProblemAsync(
            await h.Client.PostAsJsonAsync("/api/kitchen/servings",
                BuildSplitServingRequest(h, Guid.NewGuid(), source1, source2, menuVersionId: h.DraftMenuVersionId)),
            HttpStatusCode.Conflict,
            "MENU_NOT_PUBLISHED");

        await AssertProblemAsync(
            await h.Client.PostAsJsonAsync("/api/kitchen/servings",
                BuildSplitServingRequest(h, Guid.NewGuid(), source1, source2, menuVersionId: h.OtherMealDayMenuVersionId)),
            HttpStatusCode.BadRequest,
            "MENU_MEALDAY_MISMATCH");

        await AssertProblemAsync(
            await h.Client.PostAsJsonAsync("/api/kitchen/servings",
                BuildSplitServingRequest(h, Guid.NewGuid(), source1, source2, recipeVersionId: h.AltRecipeVersionId)),
            HttpStatusCode.BadRequest,
            "PLANNED_DISH_MISMATCH");

        await AssertProblemAsync(
            await h.Client.PostAsJsonAsync("/api/kitchen/servings",
                BuildSplitServingRequest(h, Guid.NewGuid(), Guid.NewGuid(), source2)),
            HttpStatusCode.BadRequest,
            "SOURCE_ENTRY_VERSION_NOT_FOUND");

        await AssertProblemAsync(
            await h.Client.PostAsJsonAsync("/api/kitchen/servings",
                BuildSplitServingRequest(h, Guid.NewGuid(), h.OtherIngredientSourceVersionId, source2)),
            HttpStatusCode.BadRequest,
            "SOURCE_INGREDIENT_MISMATCH");

        var badTokenRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings",
            BuildSplitServingRequest(h, Guid.NewGuid(), source1, source2, snapshotToken: new string('f', 64)));
        Assert.Equal(HttpStatusCode.BadRequest, badTokenRes.StatusCode);

        var badRecipeRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings",
            BuildSplitServingRequest(h, Guid.NewGuid(), source1, source2, recipeVersionId: Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.BadRequest, badRecipeRes.StatusCode);

        var emptyMenuReq = BuildSplitServingRequest(h, Guid.NewGuid(), source1, source2) with { MenuVersionId = Guid.Empty };
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PostAsJsonAsync("/api/kitchen/servings", emptyMenuReq)).StatusCode);

        var dupSourceReq = BuildSplitServingRequest(h, Guid.NewGuid(), source1, source1);
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PostAsJsonAsync("/api/kitchen/servings", dupSourceReq)).StatusCode);

        var badNutrientReq = BuildSplitServingRequest(h, Guid.NewGuid(), source1, source2);
        badNutrientReq = badNutrientReq with
        {
            Dishes =
            [
                badNutrientReq.Dishes[0] with
                {
                    Ingredients = [badNutrientReq.Dishes[0].Ingredients[0] with { NutrientVersionId = Guid.NewGuid() }]
                }
            ]
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PostAsJsonAsync("/api/kitchen/servings", badNutrientReq)).StatusCode);

        var validReq = BuildSplitServingRequest(h, clientReqId, source1, source2);
        var firstRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings", validReq);
        Assert.Equal(HttpStatusCode.Created, firstRes.StatusCode);
        var first = (await firstRes.Content.ReadFromJsonAsync<ServingResponse>())!;

        var retrySameRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings", validReq);
        Assert.Equal(HttpStatusCode.OK, retrySameRes.StatusCode);
        var retrySame = (await retrySameRes.Content.ReadFromJsonAsync<ServingResponse>())!;
        Assert.Equal(first.Id, retrySame.Id);
        Assert.Equal(first.VersionId, retrySame.VersionId);

        await RunWithReadDbAsync(h, postgres, async db =>
        {
            Assert.Equal(1, await db.Servings.CountAsync(s => s.MealDayId == h.Seed.DayId && s.ClassId == h.Seed.ClassId));
            Assert.Equal(1, await db.ServingVersions.CountAsync(v => v.ServingId == first.Id));
        });

        var mismatchReq = BuildSplitServingRequest(h, clientReqId, source1, source2, servedPortions: 5);
        var mismatchRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings", mismatchReq);
        Assert.Equal(HttpStatusCode.Conflict, mismatchRes.StatusCode);

        var otherClientReqSameSession = BuildSplitServingRequest(h, Guid.NewGuid(), source1, source2);
        var duplicateSessionRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings", otherClientReqSameSession);
        Assert.Equal(HttpStatusCode.Conflict, duplicateSessionRes.StatusCode);

        var staleVersionReq = new CreateServingVersionRequest(
            ExpectedVersion: 99,
            Reason: "Stale update",
            Dishes: validReq.Dishes,
            CookedPortions: 1,
            MealServedPortions: 1);
        var staleRes = await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{first.Id}/versions", staleVersionReq);
        Assert.Equal(HttpStatusCode.Conflict, staleRes.StatusCode);

        if (!postgres)
        {
            return;
        }

        // Concurrent POST /versions with same expectedVersion=1 -> exactly 1 Created, 1 Conflict
        var v2Payload = new CreateServingVersionRequest(
            ExpectedVersion: 1,
            Reason: "Concurrent correction",
            Dishes: validReq.Dishes,
            CookedPortions: 1,
            MealServedPortions: 1);
        using var client2 = h.Factory.CreateClient();
        await Authorize(client2, h.KitchenEmail, h.Seed.Password);
        var versionRace = await Task.WhenAll(
            h.Client.PostAsJsonAsync($"/api/kitchen/servings/{first.Id}/versions", v2Payload),
            client2.PostAsJsonAsync($"/api/kitchen/servings/{first.Id}/versions", v2Payload));
        Assert.Single(versionRace, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(versionRace, r => r.StatusCode == HttpStatusCode.Conflict);

        // Concurrent POST /servings with same ClientRequestId + same payload -> 0 server errors, 0 duplicate rows
        var foreignClientReqId = Guid.NewGuid();
        var foreignReq = BuildSplitServingRequest(
            h,
            foreignClientReqId,
            h.Source1VersionId,
            h.Source2VersionId,
            classId: h.Seed.ForeignClassId,
            settlementId: h.ForeignSettlementId);
        var servingRace = await Task.WhenAll(
            h.Client.PostAsJsonAsync("/api/kitchen/servings", foreignReq),
            client2.PostAsJsonAsync("/api/kitchen/servings", foreignReq));
        Assert.Single(servingRace, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(servingRace, r => r.StatusCode == HttpStatusCode.OK);
        var r1 = (await servingRace[0].Content.ReadFromJsonAsync<ServingResponse>())!;
        var r2 = (await servingRace[1].Content.ReadFromJsonAsync<ServingResponse>())!;
        Assert.Equal(r1.Id, r2.Id);
        Assert.Equal(r1.VersionId, r2.VersionId);

        await RunWithReadDbAsync(h, postgres: true, async db =>
        {
            Assert.Equal(1, await db.Servings.CountAsync(s => s.MealDayId == h.Seed.DayId && s.ClassId == h.Seed.ForeignClassId));
            Assert.Equal(1, await db.ServingVersions.CountAsync(v => v.ClientRequestId == foreignClientReqId));
        });
    }

    // ---- Scenario 3b: Strict RBAC & Stale Settlement Protection ----

    [Fact]
    public async Task ServingEndpoints_EnforceStrictRbac()
    {
        using var h = await CreateSettledHarnessAsync(postgres: false);
        var createReq = BuildSplitServingRequest(h, Guid.NewGuid(), h.Source1VersionId, h.Source2VersionId);
        var createdRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings", createReq);
        Assert.Equal(HttpStatusCode.Created, createdRes.StatusCode);
        var created = (await createdRes.Content.ReadFromJsonAsync<ServingResponse>())!;

        var versionReq = new CreateServingVersionRequest(1, "Cập nhật", createReq.Dishes, CookedPortions: 1, MealServedPortions: 1);
        var foreignReq = BuildSplitServingRequest(
            h,
            Guid.NewGuid(),
            h.Source1VersionId,
            h.Source2VersionId,
            classId: h.Seed.ForeignClassId,
            settlementId: h.ForeignSettlementId);

        // 1. Anonymous -> 401
        h.Client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.PostAsJsonAsync("/api/kitchen/servings", foreignReq)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.GetAsync($"/api/kitchen/servings/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{created.Id}/versions", versionReq)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.GetAsync($"/api/kitchen/servings/{created.Id}/history")).StatusCode);

        // 2. Teacher -> 403
        await Authorize(h.Client, h.Seed.TeacherEmail, h.Seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync("/api/kitchen/servings", foreignReq)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/kitchen/servings/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{created.Id}/versions", versionReq)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/kitchen/servings/{created.Id}/history")).StatusCode);

        // 3. Parent -> 403
        await Authorize(h.Client, "parent@test.local", h.Seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync("/api/kitchen/servings", foreignReq)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/kitchen/servings/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{created.Id}/versions", versionReq)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/kitchen/servings/{created.Id}/history")).StatusCode);

        // 4. Admin -> 403 on writes, 200 on reads
        await Authorize(h.Client, h.Seed.AdminEmail, h.Seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync("/api/kitchen/servings", foreignReq)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{created.Id}/versions", versionReq)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await h.Client.GetAsync($"/api/kitchen/servings/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await h.Client.GetAsync($"/api/kitchen/servings/{created.Id}/history")).StatusCode);

        // 5. Dual-role KitchenStaff + Admin -> 403 on writes, 200 on reads
        using (var scope = h.Factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var kitchenUser = await users.FindByEmailAsync(h.KitchenEmail);
            Assert.NotNull(kitchenUser);
            Assert.True((await users.AddToRoleAsync(kitchenUser, RoleNames.Admin)).Succeeded);
        }

        await Authorize(h.Client, h.KitchenEmail, h.Seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync("/api/kitchen/servings", foreignReq)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{created.Id}/versions", versionReq)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await h.Client.GetAsync($"/api/kitchen/servings/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await h.Client.GetAsync($"/api/kitchen/servings/{created.Id}/history")).StatusCode);
    }

    [Fact]
    public Task StaleSettlementOrSnapshotToken_Returns409AndFreshSucceeds_Sqlite() =>
        RunStaleSettlementCheckAsync(postgres: false);

    [PostgresFact]
    public Task StaleSettlementOrSnapshotToken_Returns409AndFreshSucceeds_Postgres() =>
        RunStaleSettlementCheckAsync(postgres: true);

    private static async Task RunStaleSettlementCheckAsync(bool postgres)
    {
        using var h = await CreateSettledHarnessAsync(postgres);

        await Authorize(h.Client, h.Seed.TeacherEmail, h.Seed.Password);
        var submitRes = await h.Client.PostAsJsonAsync($"/api/meal-days/{h.Seed.DayId}/amendments", new
        {
            classId = h.Seed.ClassId,
            studentId = h.Seed.AbsentId,
            baseSettlementId = h.SettlementId,
            willEat = true,
            reason = "Trẻ đi học lại bổ sung suất"
        });
        var amendmentId = await EventId(submitRes);

        await Authorize(h.Client, h.Seed.AdminEmail, h.Seed.Password);
        var reviewRes = await h.Client.PostAsJsonAsync($"/api/meal-days/{h.Seed.DayId}/amendments/{amendmentId}/review", new
        {
            approve = true,
            reason = "Duyệt bổ sung suất ăn"
        });
        reviewRes.EnsureSuccessStatusCode();

        Guid settlementV2Id;
        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            settlementV2Id = await db.PortionSettlements
                .Where(s => s.MealDayId == h.Seed.DayId && s.ClassId == h.Seed.ClassId)
                .OrderByDescending(s => s.Version)
                .Select(s => s.Id)
                .FirstAsync();
        }
        Assert.NotEqual(h.SettlementId, settlementV2Id);

        await Authorize(h.Client, h.KitchenEmail, h.Seed.Password);

        // Old settlement_v1 + old token_v1 -> 409 Conflict
        var staleBothRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings",
            BuildSplitServingRequest(h, Guid.NewGuid(), h.Source1VersionId, h.Source2VersionId,
                settlementId: h.SettlementId, snapshotToken: h.SnapshotToken));
        Assert.Equal(HttpStatusCode.Conflict, staleBothRes.StatusCode);

        // New settlement_v2 + old acknowledged token_v1 -> 409 Conflict
        var staleTokenRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings",
            BuildSplitServingRequest(h, Guid.NewGuid(), h.Source1VersionId, h.Source2VersionId,
                settlementId: settlementV2Id, snapshotToken: h.SnapshotToken, servedPortions: 2));
        Assert.Equal(HttpStatusCode.Conflict, staleTokenRes.StatusCode);

        var diffV2 = await h.Client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{h.Seed.DayId}/diff");
        var tokenV2 = diffV2.GetProperty("snapshotToken").GetString()!;
        Assert.NotEqual(h.SnapshotToken, tokenV2);

        // Fresh token_v2 before acknowledge -> 409 Conflict (KITCHEN_ACK_REQUIRED)
        var unackedRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings",
            BuildSplitServingRequest(h, Guid.NewGuid(), h.Source1VersionId, h.Source2VersionId,
                settlementId: settlementV2Id, snapshotToken: tokenV2, servedPortions: 2));
        Assert.Equal(HttpStatusCode.Conflict, unackedRes.StatusCode);
        var unackedBody = await unackedRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("KITCHEN_ACK_REQUIRED", unackedBody.GetProperty("code").GetString());

        // Kitchen acknowledges token_v2
        var ackV2Res = await h.Client.PostAsJsonAsync($"/api/kitchen/settlements/{h.Seed.DayId}/acknowledge", new
        {
            snapshotToken = tokenV2,
            note = "Bếp xác nhận bản chốt v2"
        });
        Assert.Equal(HttpStatusCode.Created, ackV2Res.StatusCode);

        // Old settlement_v1 + fresh token_v2 -> 409 Conflict
        var staleSettlementRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings",
            BuildSplitServingRequest(h, Guid.NewGuid(), h.Source1VersionId, h.Source2VersionId,
                settlementId: h.SettlementId, snapshotToken: tokenV2));
        Assert.Equal(HttpStatusCode.Conflict, staleSettlementRes.StatusCode);

        // Fresh settlement_v2 + fresh acknowledged token_v2 -> 201 Created
        var freshRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings",
            BuildSplitServingRequest(h, Guid.NewGuid(), h.Source1VersionId, h.Source2VersionId,
                settlementId: settlementV2Id, snapshotToken: tokenV2, servedPortions: 2));
        Assert.Equal(HttpStatusCode.Created, freshRes.StatusCode);
    }

    // ---- Scenario 4: Transfer and absence at 07:15 after Lunch cutoff 07:00 keep student in ClassA ----

    [Fact]
    public Task TransferAt0715AfterLunchCutoff0700_KeepsStudentInClassA_Sqlite() =>
        RunTransferAfterLunchCutoffAsync(postgres: false);

    [PostgresFact]
    public Task TransferAt0715AfterLunchCutoff0700_KeepsStudentInClassA_Postgres() =>
        RunTransferAfterLunchCutoffAsync(postgres: true);

    private static async Task RunTransferAfterLunchCutoffAsync(bool postgres)
    {
        var date = FutureSchoolDay;
        var clock = new TestClock();
        clock.Set(At(date, 6, 0));

        using var factory = new AuthTestFactory(postgres: postgres, clock: clock);
        using var client = factory.CreateClient();
        var seed = await factory.SeedUsersAsync();

        Guid classAId = seed.ClassId;
        Guid classBId;
        Guid studentId;
        Guid dayId;
        const string parentEmail = "parent_late_cutoff@test.local";

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var classB = new SchoolClass { Name = "Lớp Chuyển Đến B", SchoolYear = "2026-2027" };
            db.Classes.Add(classB);

            var student = new Student
            {
                FullName = "Bé Nguyễn Minh Khang",
                ClassId = classAId,
                Enrollments =
                [
                    new Enrollment
                    {
                        ClassId = classAId,
                        StartDate = date.AddDays(-2),
                        RecordedAt = At(date.AddDays(-2), 8, 0)
                    }
                ]
            };
            db.Students.Add(student);

            var lunchDay = new MealDay
            {
                Date = date,
                SchoolYear = "2026-2027",
                MealType = "Lunch",
                CutoffAt = SchoolTime.Cutoff(date, "Lunch")
            };
            db.MealDays.Add(lunchDay);

            var parent = new ApplicationUser
            {
                FullName = "Phụ huynh Nguyễn Minh Khang",
                UserName = parentEmail,
                Email = parentEmail,
                EmailConfirmed = true
            };
            Assert.True((await users.CreateAsync(parent, seed.Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(parent, RoleNames.Parent)).Succeeded);
            db.ParentStudents.Add(new ParentStudent { UserId = parent.Id, StudentId = student.Id });
            await db.SaveChangesAsync();

            classBId = classB.Id;
            studentId = student.Id;
            dayId = lunchDay.Id;
        }

        clock.Set(At(date, 7, 15));

        await Authorize(client, seed.AdminEmail, seed.Password);
        var transferRes = await client.PostAsJsonAsync($"/api/admin/students/{studentId}/enrollments", new
        {
            classId = classBId,
            effectiveDate = date,
            reason = "Chuyển lớp lúc 07:15 sau giờ chốt bữa trưa",
            revision = 0
        });
        Assert.Equal(HttpStatusCode.NoContent, transferRes.StatusCode);

        await Authorize(client, parentEmail, seed.Password);
        var absenceRes = await client.PostAsJsonAsync("/api/parent/absences", new
        {
            studentId,
            fromDate = date,
            toDate = date,
            reason = "Báo vắng lúc 07:15 sau giờ chốt bữa trưa"
        });
        Assert.Equal(HttpStatusCode.Created, absenceRes.StatusCode);

        clock.Set(At(date, 8, 0));
        var worker = new MealSettlementWorker(
            factory.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<MealSettlementWorker>.Instance,
            clock);
        var settledCount = await worker.ProcessPendingSettlementsAsync(CancellationToken.None);
        Assert.Equal(1, settledCount);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var settlements = await db.PortionSettlements
                .AsNoTracking()
                .Include(s => s.Students)
                .Where(s => s.MealDayId == dayId)
                .ToListAsync();

            var settlement = Assert.Single(settlements);
            Assert.Equal(classAId, settlement.ClassId);
            Assert.Equal(1, settlement.Count);
            Assert.Equal("system", settlement.SettledBy);
            Assert.Equal(studentId, Assert.Single(settlement.Students).StudentId);
            Assert.DoesNotContain(settlements, s => s.ClassId == classBId);
        }

        await Authorize(client, seed.AdminEmail, seed.Password);
        var portions = await client.GetFromJsonAsync<JsonElement>($"/api/meal-days/{dayId}/portions");
        var room = Assert.Single(portions.GetProperty("classes").EnumerateArray());
        Assert.Equal(classAId, room.GetProperty("classId").GetGuid());
        Assert.Equal(1, room.GetProperty("count").GetInt32());
        Assert.Equal(studentId, Assert.Single(room.GetProperty("studentIds").EnumerateArray()).GetGuid());
    }

    // ---- Scenario 5: Source ReferenceDate & Unit group validation (v1 & v2) ----

    [Fact]
    public Task SourceReferenceDateAndUnitValidation_EnforcedOnV1AndV2_Sqlite() =>
        RunSourceReferenceDateAndUnitValidationAsync(postgres: false);

    [PostgresFact]
    public Task SourceReferenceDateAndUnitValidation_EnforcedOnV1AndV2_Postgres() =>
        RunSourceReferenceDateAndUnitValidationAsync(postgres: true);

    private static async Task RunSourceReferenceDateAndUnitValidationAsync(bool postgres)
    {
        using var h = await CreateSettledHarnessAsync(postgres);

        Guid futureSourceVersionId;
        Guid mlSourceVersionId;
        Guid gSourceVersionId;
        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var mealDay = await db.MealDays.AsNoTracking().SingleAsync(m => m.Id == h.Seed.DayId);
            var supplierRevId = await db.SupplierRevisions.AsNoTracking().Select(s => s.Id).FirstAsync();
            var now = DateTimeOffset.UtcNow;

            var futureEntry = new IngredientSourceEntry { IngredientId = h.IngredientId, CreatedAt = now };
            var futureVer = new IngredientSourceEntryVersion
            {
                SourceEntryId = futureEntry.Id,
                Version = 1,
                SupplierRevisionId = supplierRevId,
                ReferenceDate = mealDay.Date.AddDays(1),
                Quantity = 50000m,
                Unit = "g",
                DeliveryRef = "PNK-FUTURE-001",
                RecordedAt = now
            };

            var mlEntry = new IngredientSourceEntry { IngredientId = h.IngredientId, CreatedAt = now };
            var mlVer = new IngredientSourceEntryVersion
            {
                SourceEntryId = mlEntry.Id,
                Version = 1,
                SupplierRevisionId = supplierRevId,
                ReferenceDate = mealDay.Date,
                Quantity = 50000m,
                Unit = "ml",
                DeliveryRef = "PNK-ML-001",
                RecordedAt = now
            };

            var gEntry = new IngredientSourceEntry { IngredientId = h.IngredientId, CreatedAt = now };
            var gVer = new IngredientSourceEntryVersion
            {
                SourceEntryId = gEntry.Id,
                Version = 1,
                SupplierRevisionId = supplierRevId,
                ReferenceDate = mealDay.Date,
                Quantity = 50000m,
                Unit = "g",
                DeliveryRef = "PNK-G-001",
                RecordedAt = now
            };

            db.IngredientSourceEntries.AddRange(futureEntry, mlEntry, gEntry);
            db.IngredientSourceEntryVersions.AddRange(futureVer, mlVer, gVer);
            await db.SaveChangesAsync();

            futureSourceVersionId = futureVer.Id;
            mlSourceVersionId = mlVer.Id;
            gSourceVersionId = gVer.Id;
        }

        static async Task AssertBadRequestCodeAsync(HttpResponseMessage response, string expectedCode)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(expectedCode, body.GetProperty("code").GetString());
        }

        // v1 negative: future ReferenceDate -> 400 SOURCE_REFERENCE_DATE_IN_FUTURE
        await AssertBadRequestCodeAsync(
            await h.Client.PostAsJsonAsync("/api/kitchen/servings",
                BuildSplitServingRequest(h, Guid.NewGuid(), futureSourceVersionId, h.Source2VersionId)),
            "SOURCE_REFERENCE_DATE_IN_FUTURE");

        // v1 negative: ml source with g allocation against g ingredient -> 400 SOURCE_UNIT_MISMATCH
        await AssertBadRequestCodeAsync(
            await h.Client.PostAsJsonAsync("/api/kitchen/servings",
                BuildSplitServingRequest(h, Guid.NewGuid(), mlSourceVersionId, h.Source2VersionId)),
            "SOURCE_UNIT_MISMATCH");

        // v1 negative: l allocation against g ingredientUse -> 400 UNIT_MISMATCH
        var lAllocReq = BuildSplitServingRequest(h, Guid.NewGuid(), mlSourceVersionId, h.Source2VersionId);
        lAllocReq = lAllocReq with
        {
            Dishes =
            [
                lAllocReq.Dishes[0] with
                {
                    Ingredients =
                    [
                        lAllocReq.Dishes[0].Ingredients[0] with
                        {
                            Allocations =
                            [
                                new SourceAllocationInput(mlSourceVersionId, 0.6m, "l"),
                                new SourceAllocationInput(h.Source2VersionId, 400m, "g")
                            ]
                        }
                    ]
                }
            ]
        };
        await AssertBadRequestCodeAsync(
            await h.Client.PostAsJsonAsync("/api/kitchen/servings", lAllocReq),
            "UNIT_MISMATCH");

        // v1 positive: same-group kg allocation + g allocation against g source and g ingredient succeeds -> 201 Created
        var v1KgReq = BuildSplitServingRequest(h, Guid.NewGuid(), gSourceVersionId, h.Source2VersionId);
        v1KgReq = v1KgReq with
        {
            Dishes =
            [
                v1KgReq.Dishes[0] with
                {
                    Ingredients =
                    [
                        v1KgReq.Dishes[0].Ingredients[0] with
                        {
                            Allocations =
                            [
                                new SourceAllocationInput(gSourceVersionId, 0.6m, "kg"),
                                new SourceAllocationInput(h.Source2VersionId, 400m, "g")
                            ]
                        }
                    ]
                }
            ]
        };
        var v1KgRes = await h.Client.PostAsJsonAsync("/api/kitchen/servings", v1KgReq);
        Assert.Equal(HttpStatusCode.Created, v1KgRes.StatusCode);
        var v1 = (await v1KgRes.Content.ReadFromJsonAsync<ServingResponse>())!;

        // v2 negative: future ReferenceDate -> 400 SOURCE_REFERENCE_DATE_IN_FUTURE
        var v2FutureReq = new CreateServingVersionRequest(
            ExpectedVersion: 1,
            Reason: "Test future source on v2",
            Dishes:
            [
                new ServedDishInput(
                    PlannedRecipeVersionId: h.RecipeVersionId,
                    ActualRecipeVersionId: h.AltRecipeVersionId,
                    ServedPortions: 1,
                    SubstitutionReason: "Đổi món",
                    Ingredients:
                    [
                        new IngredientUseInput(
                            IngredientId: h.IngredientId,
                            NutrientVersionId: h.IngredientVersionId,
                            Quantity: 850m,
                            Unit: "g",
                            WeightBasis: "gross",
                            Allocations: [new SourceAllocationInput(futureSourceVersionId, 850m, "g")],
                            SourceGap: null)
                    ])
            ],
            CookedPortions: 1,
            MealServedPortions: 1);
        await AssertBadRequestCodeAsync(
            await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{v1.Id}/versions", v2FutureReq),
            "SOURCE_REFERENCE_DATE_IN_FUTURE");

        // v2 negative: ml source with ml allocation + ml ingredientUse against g ingredient -> 400 SOURCE_UNIT_MISMATCH
        var v2MlReq = new CreateServingVersionRequest(
            ExpectedVersion: 1,
            Reason: "Test unit mismatch on v2",
            Dishes:
            [
                new ServedDishInput(
                    PlannedRecipeVersionId: h.RecipeVersionId,
                    ActualRecipeVersionId: h.AltRecipeVersionId,
                    ServedPortions: 1,
                    SubstitutionReason: "Đổi món",
                    Ingredients:
                    [
                        new IngredientUseInput(
                            IngredientId: h.IngredientId,
                            NutrientVersionId: h.IngredientVersionId,
                            Quantity: 850m,
                            Unit: "ml",
                            WeightBasis: "gross",
                            Allocations: [new SourceAllocationInput(mlSourceVersionId, 850m, "ml")],
                            SourceGap: null)
                    ])
            ],
            CookedPortions: 1,
            MealServedPortions: 1);
        await AssertBadRequestCodeAsync(
            await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{v1.Id}/versions", v2MlReq),
            "SOURCE_UNIT_MISMATCH");

        // v2 positive: same-group kg allocation + g allocation against g source and g ingredient succeeds -> 201 Created
        var v2KgReq = new CreateServingVersionRequest(
            ExpectedVersion: 1,
            Reason: "Test kg and g allocations against g source on v2",
            Dishes:
            [
                new ServedDishInput(
                    PlannedRecipeVersionId: h.RecipeVersionId,
                    ActualRecipeVersionId: h.AltRecipeVersionId,
                    ServedPortions: 1,
                    SubstitutionReason: "Đổi món",
                    Ingredients:
                    [
                        new IngredientUseInput(
                            IngredientId: h.IngredientId,
                            NutrientVersionId: h.IngredientVersionId,
                            Quantity: 1000m,
                            Unit: "g",
                            WeightBasis: "gross",
                            Allocations:
                            [
                                new SourceAllocationInput(gSourceVersionId, 0.6m, "kg"),
                                new SourceAllocationInput(h.Source2VersionId, 400m, "g")
                            ],
                            SourceGap: null)
                    ])
            ],
            CookedPortions: 1,
            MealServedPortions: 1);
        var v2KgRes = await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{v1.Id}/versions", v2KgReq);
        Assert.Equal(HttpStatusCode.Created, v2KgRes.StatusCode);
    }

    // ---- Scenario 6: Stale settlement/token v2 correction still validates dishes/sources and preserves v1 settlement/token ----

    [Fact]
    public Task StaleSettlementCorrectionV2_StillValidatesAndPreservesV1Settlement_Sqlite() =>
        RunStaleSettlementCorrectionV2Async(postgres: false);

    [PostgresFact]
    public Task StaleSettlementCorrectionV2_StillValidatesAndPreservesV1Settlement_Postgres() =>
        RunStaleSettlementCorrectionV2Async(postgres: true);

    private static async Task RunStaleSettlementCorrectionV2Async(bool postgres)
    {
        using var h = await CreateSettledHarnessAsync(postgres);

        var v1Res = await h.Client.PostAsJsonAsync("/api/kitchen/servings",
            BuildSplitServingRequest(h, Guid.NewGuid(), h.Source1VersionId, h.Source2VersionId));
        Assert.Equal(HttpStatusCode.Created, v1Res.StatusCode);
        var v1 = (await v1Res.Content.ReadFromJsonAsync<ServingResponse>())!;

        Guid futureSourceVersionId;
        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var mealDay = await db.MealDays.AsNoTracking().SingleAsync(m => m.Id == h.Seed.DayId);
            var supplierRevId = await db.SupplierRevisions.AsNoTracking().Select(s => s.Id).FirstAsync();
            var now = DateTimeOffset.UtcNow;

            var futureEntry = new IngredientSourceEntry { IngredientId = h.IngredientId, CreatedAt = now };
            var futureVer = new IngredientSourceEntryVersion
            {
                SourceEntryId = futureEntry.Id,
                Version = 1,
                SupplierRevisionId = supplierRevId,
                ReferenceDate = mealDay.Date.AddDays(1),
                Quantity = 50000m,
                Unit = "g",
                DeliveryRef = "PNK-FUTURE-STALE",
                RecordedAt = now
            };
            db.IngredientSourceEntries.Add(futureEntry);
            db.IngredientSourceEntryVersions.Add(futureVer);
            await db.SaveChangesAsync();
            futureSourceVersionId = futureVer.Id;
        }

        // Option 8A: Once Class A has Serving v1, amending Class A is blocked with 409 SERVING_ALREADY_RECORDED.
        await Authorize(h.Client, h.Seed.TeacherEmail, h.Seed.Password);
        var blockedSubmitRes = await h.Client.PostAsJsonAsync($"/api/meal-days/{h.Seed.DayId}/amendments", new
        {
            classId = h.Seed.ClassId,
            studentId = h.Seed.AbsentId,
            baseSettlementId = h.SettlementId,
            willEat = true,
            reason = "Bổ sung suất sau khi bếp đã ghi nhận v1"
        });
        Assert.Equal(HttpStatusCode.Conflict, blockedSubmitRes.StatusCode);
        var blockedSubmitBody = await blockedSubmitRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SERVING_ALREADY_RECORDED", blockedSubmitBody.GetProperty("code").GetString());

        // Advance MealDay's SnapshotToken T1 -> T2 via an unsettled-serving Class B amendment + Admin approval.
        await Authorize(h.Client, h.Seed.AdminEmail, h.Seed.Password);
        var classBSubmitRes = await h.Client.PostAsJsonAsync($"/api/meal-days/{h.Seed.DayId}/amendments", new
        {
            classId = h.Seed.ForeignClassId,
            baseSettlementId = h.ForeignSettlementId,
            willEat = true,
            quantity = 1,
            reason = "Tăng suất lớp B khi lớp A đã ghi Serving v1"
        });
        var amendmentId = await EventId(classBSubmitRes);

        var reviewRes = await h.Client.PostAsJsonAsync($"/api/meal-days/{h.Seed.DayId}/amendments/{amendmentId}/review", new
        {
            approve = true,
            reason = "Duyệt bổ sung suất ăn lớp B"
        });
        reviewRes.EnsureSuccessStatusCode();

        await Authorize(h.Client, h.KitchenEmail, h.Seed.Password);
        var diffV2 = await h.Client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{h.Seed.DayId}/diff");
        var tokenV2 = diffV2.GetProperty("snapshotToken").GetString()!;
        Assert.NotEqual(h.SnapshotToken, tokenV2);

        // Even though MealDay's SnapshotToken is now T2, Class A's v2 correction STILL validates new dishes/sources
        var invalidSourceV2Req = new CreateServingVersionRequest(
            ExpectedVersion: 1,
            Reason: "Thử sửa v2 với phiếu nguồn tương lai",
            Dishes:
            [
                new ServedDishInput(
                    PlannedRecipeVersionId: h.RecipeVersionId,
                    ActualRecipeVersionId: h.AltRecipeVersionId,
                    ServedPortions: 1,
                    SubstitutionReason: "Đổi món",
                    Ingredients:
                    [
                        new IngredientUseInput(
                            IngredientId: h.IngredientId,
                            NutrientVersionId: h.IngredientVersionId,
                            Quantity: 850m,
                            Unit: "g",
                            WeightBasis: "gross",
                            Allocations: [new SourceAllocationInput(futureSourceVersionId, 850m, "g")],
                            SourceGap: null)
                    ])
            ],
            CookedPortions: 1,
            MealServedPortions: 1);
        var invalidSourceRes = await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{v1.Id}/versions", invalidSourceV2Req);
        Assert.Equal(HttpStatusCode.BadRequest, invalidSourceRes.StatusCode);

        var invalidDishV2Req = new CreateServingVersionRequest(
            ExpectedVersion: 1,
            Reason: "Thử sửa v2 với món dự kiến sai thực đơn",
            Dishes:
            [
                new ServedDishInput(
                    PlannedRecipeVersionId: h.AltRecipeVersionId,
                    ActualRecipeVersionId: h.AltRecipeVersionId,
                    ServedPortions: 1,
                    SubstitutionReason: null,
                    Ingredients: [])
            ],
            CookedPortions: 1,
            MealServedPortions: 1);
        var invalidDishRes = await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{v1.Id}/versions", invalidDishV2Req);
        Assert.Equal(HttpStatusCode.BadRequest, invalidDishRes.StatusCode);

        // Option 4B: Valid Class A v2 correction succeeds and preserves Class A's pinned (settlementA_v1, T1)
        var validV2Req = new CreateServingVersionRequest(
            ExpectedVersion: 1,
            Reason: "Điều chỉnh khẩu phần sau khi MealDay token đã lên v2",
            Dishes:
            [
                new ServedDishInput(
                    PlannedRecipeVersionId: h.RecipeVersionId,
                    ActualRecipeVersionId: h.AltRecipeVersionId,
                    ServedPortions: 1,
                    SubstitutionReason: "Đổi sang thịt rim mặn ngọt",
                    Ingredients:
                    [
                        new IngredientUseInput(
                            IngredientId: h.IngredientId,
                            NutrientVersionId: h.IngredientVersionId,
                            Quantity: 850m,
                            Unit: "g",
                            WeightBasis: "gross",
                            Allocations: [new SourceAllocationInput(h.Source3VersionId, 850m, "g")],
                            SourceGap: null)
                    ])
            ],
            CookedPortions: 1,
            MealServedPortions: 1);
        var v2Res = await h.Client.PostAsJsonAsync($"/api/kitchen/servings/{v1.Id}/versions", validV2Req);
        Assert.Equal(HttpStatusCode.Created, v2Res.StatusCode);
        var v2 = (await v2Res.Content.ReadFromJsonAsync<ServingResponse>())!;
        Assert.Equal(2, v2.Version);
        Assert.Equal(v1.VersionId, v2.PriorVersionId);

        await RunWithReadDbAsync(h, postgres, async db =>
        {
            var versions = await db.ServingVersions.AsNoTracking()
                .Include(v => v.Dishes)
                    .ThenInclude(d => d.IngredientUses)
                        .ThenInclude(u => u.Allocations)
                .Where(v => v.ServingId == v1.Id)
                .OrderBy(v => v.Version)
                .ToListAsync();

            Assert.Equal(2, versions.Count);

            var persistedV1 = versions[0];
            Assert.Equal(1, persistedV1.Version);
            Assert.Equal(h.SettlementId, persistedV1.SettlementId);
            Assert.Equal(h.SnapshotToken, persistedV1.SnapshotToken);
            var v1Dish = Assert.Single(persistedV1.Dishes);
            Assert.Equal(h.RecipeVersionId, v1Dish.ActualRecipeVersionId);
            var v1Ing = Assert.Single(v1Dish.IngredientUses);
            Assert.Equal(1000m, v1Ing.Quantity);
            Assert.Equal(2, v1Ing.Allocations.Count);
            Assert.Contains(v1Ing.Allocations, a => a.SourceEntryVersionId == h.Source1VersionId && a.Quantity == 600m);
            Assert.Contains(v1Ing.Allocations, a => a.SourceEntryVersionId == h.Source2VersionId && a.Quantity == 400m);

            var persistedV2 = versions[1];
            Assert.Equal(2, persistedV2.Version);
            Assert.Equal(persistedV1.Id, persistedV2.PriorVersionId);
            Assert.Equal(h.SettlementId, persistedV2.SettlementId);
            Assert.Equal(h.SnapshotToken, persistedV2.SnapshotToken);
            var v2Dish = Assert.Single(persistedV2.Dishes);
            Assert.Equal(h.AltRecipeVersionId, v2Dish.ActualRecipeVersionId);
            var v2Ing = Assert.Single(v2Dish.IngredientUses);
            Assert.Equal(850m, v2Ing.Quantity);
            var v2Alloc = Assert.Single(v2Ing.Allocations);
            Assert.Equal(h.Source3VersionId, v2Alloc.SourceEntryVersionId);
            Assert.Equal(850m, v2Alloc.Quantity);
        });
    }

    // ---- Scenario 7: Option 4B - preserve pinned class settlement on Serving v2/v3 across multi-class token bumps ----

    [Fact]
    public Task Option4B_PreservePinnedClassSettlementOnV2AndV3_WhenOtherClassAdvancesToken_Sqlite() =>
        RunOption4BPreservePinnedClassSettlementAsync(postgres: false);

    [PostgresFact]
    public Task Option4B_PreservePinnedClassSettlementOnV2AndV3_WhenOtherClassAdvancesToken_Postgres() =>
        RunOption4BPreservePinnedClassSettlementAsync(postgres: true);

    private static async Task RunOption4BPreservePinnedClassSettlementAsync(bool postgres)
    {
        using var h = await CreateSettledHarnessAsync(postgres);

        var v1Res = await h.Client.PostAsJsonAsync("/api/kitchen/servings",
            BuildSplitServingRequest(h, Guid.NewGuid(), h.Source1VersionId, h.Source2VersionId));
        Assert.Equal(HttpStatusCode.Created, v1Res.StatusCode);
        var v1 = (await v1Res.Content.ReadFromJsonAsync<ServingResponse>())!;

        // Class B gets an approved amendment, advancing MealDay SnapshotToken T1 -> T2 without Kitchen acknowledging T2.
        await Authorize(h.Client, h.Seed.AdminEmail, h.Seed.Password);
        var classBSubmitRes = await h.Client.PostAsJsonAsync($"/api/meal-days/{h.Seed.DayId}/amendments", new
        {
            classId = h.Seed.ForeignClassId,
            baseSettlementId = h.ForeignSettlementId,
            willEat = true,
            quantity = 1,
            reason = "Bổ sung suất lớp B làm đổi snapshot token toàn ngày"
        });
        var amendmentId = await EventId(classBSubmitRes);
        (await h.Client.PostAsJsonAsync($"/api/meal-days/{h.Seed.DayId}/amendments/{amendmentId}/review", new
        {
            approve = true,
            reason = "Duyệt bổ sung lớp B"
        })).EnsureSuccessStatusCode();

        await Authorize(h.Client, h.KitchenEmail, h.Seed.Password);
        var diffV2 = await h.Client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{h.Seed.DayId}/diff");
        var tokenV2 = diffV2.GetProperty("snapshotToken").GetString()!;
        Assert.NotEqual(h.SnapshotToken, tokenV2);

        CreateServingVersionRequest BuildVersionReq(int expectedVersion, string reason, Guid settlementId, string snapshotToken) =>
            new(
                ExpectedVersion: expectedVersion,
                Reason: reason,
                Dishes:
                [
                    new ServedDishInput(
                        PlannedRecipeVersionId: h.RecipeVersionId,
                        ActualRecipeVersionId: h.AltRecipeVersionId,
                        ServedPortions: 1,
                        SubstitutionReason: "Đổi món phù hợp khẩu phần",
                        Ingredients:
                        [
                            new IngredientUseInput(
                                IngredientId: h.IngredientId,
                                NutrientVersionId: h.IngredientVersionId,
                                Quantity: 850m,
                                Unit: "g",
                                WeightBasis: "gross",
                                Allocations: [new SourceAllocationInput(h.Source3VersionId, 850m, "g")],
                                SourceGap: null)
                        ])
                ],
                SettlementId: settlementId,
                SnapshotToken: snapshotToken,
                CookedPortions: 1,
                MealServedPortions: 1);

        // v2: passing mobile-cached (settlementA_v1, T1) succeeds with 201 and preserves (settlementA_v1, T1).
        var v2Res = await h.Client.PostAsJsonAsync(
            $"/api/kitchen/servings/{v1.Id}/versions",
            BuildVersionReq(1, "Sửa v2 với token T1 đã cache", h.SettlementId, h.SnapshotToken));
        Assert.Equal(HttpStatusCode.Created, v2Res.StatusCode);
        var v2 = (await v2Res.Content.ReadFromJsonAsync<ServingResponse>())!;
        Assert.Equal(2, v2.Version);

        // v3: passing reloaded unacked (settlementA_v1, T2) succeeds with 201 and STILL preserves (settlementA_v1, T1).
        var v3Res = await h.Client.PostAsJsonAsync(
            $"/api/kitchen/servings/{v1.Id}/versions",
            BuildVersionReq(2, "Sửa v3 với token T2 chưa ack", h.SettlementId, tokenV2));
        Assert.Equal(HttpStatusCode.Created, v3Res.StatusCode);
        var v3 = (await v3Res.Content.ReadFromJsonAsync<ServingResponse>())!;
        Assert.Equal(3, v3.Version);

        await RunWithReadDbAsync(h, postgres, async db =>
        {
            var versions = await db.ServingVersions.AsNoTracking()
                .Where(v => v.ServingId == v1.Id)
                .OrderBy(v => v.Version)
                .ToListAsync();
            Assert.Equal(3, versions.Count);
            Assert.All(versions, v =>
            {
                Assert.Equal(h.SettlementId, v.SettlementId);
                Assert.Equal(h.SnapshotToken, v.SnapshotToken);
            });
        });

        // Negative checks: once Class A's own settlement is superseded (settlementA_v2 inserted in DB),
        // editing with (settlementA_v1, T1) -> 409 STALE_SETTLEMENT; editing with (settlementA_v2, unackedNewToken) -> 409 KITCHEN_ACK_REQUIRED.
        Guid settlementAV2Id;
        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var original = await db.PortionSettlements.AsNoTracking().SingleAsync(s => s.Id == h.SettlementId);
            var settlementAV2 = new PortionSettlement
            {
                MealDayId = original.MealDayId,
                ClassId = original.ClassId,
                ClassName = original.ClassName,
                Version = original.Version + 1,
                SupersedesId = original.Id,
                Count = original.Count,
                KitchenAdjustment = original.KitchenAdjustment,
                CutoffAt = original.CutoffAt,
                SettledAt = DateTimeOffset.UtcNow,
                SettledBy = original.SettledBy,
                Reason = "Cập nhật chốt lớp A để kiểm thử negative case"
            };
            db.PortionSettlements.Add(settlementAV2);
            await db.SaveChangesAsync();
            settlementAV2Id = settlementAV2.Id;
        }

        var diffAfterClassASuperseded = await h.Client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{h.Seed.DayId}/diff");
        var unackedNewToken = diffAfterClassASuperseded.GetProperty("snapshotToken").GetString()!;
        Assert.NotEqual(tokenV2, unackedNewToken);

        var staleRes = await h.Client.PostAsJsonAsync(
            $"/api/kitchen/servings/{v1.Id}/versions",
            BuildVersionReq(3, "Thử sửa khi chốt lớp A đã lên v2", h.SettlementId, h.SnapshotToken));
        Assert.Equal(HttpStatusCode.Conflict, staleRes.StatusCode);
        Assert.Equal("STALE_SETTLEMENT", (await staleRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var ackRequiredRes = await h.Client.PostAsJsonAsync(
            $"/api/kitchen/servings/{v1.Id}/versions",
            BuildVersionReq(3, "Thử sửa với settlementA_v2 nhưng chưa ack token mới", settlementAV2Id, unackedNewToken));
        Assert.Equal(HttpStatusCode.Conflict, ackRequiredRes.StatusCode);
        Assert.Equal("KITCHEN_ACK_REQUIRED", (await ackRequiredRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }
}
