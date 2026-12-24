using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Application.Dtos.Meals;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Api.Features;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
using MealTrace.Domain.Time;
using MealTrace.Infrastructure.Identity;
using MealTrace.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MealTrace.Api.Tests;

public sealed class ReportDraftMigratedPostgresTests
{
    private static readonly DateOnly Day = new(2026, 12, 1);
    private static readonly DateTimeOffset At = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static DateOnly ActiveGrantExpiresOn() => SchoolTime.Today(DateTimeOffset.UtcNow).AddDays(30);
    // Use -2 days so ExpiresOn is strictly before both SchoolTime.Today (UTC+7) and DateTime.UtcNow (UTC) across 00:00-06:59 UTC+7.
    private static DateOnly ExpiredGrantExpiresOn() => SchoolTime.Today(DateTimeOffset.UtcNow).AddDays(-2);
    private sealed class Barrier : DbCommandInterceptor
    {
        private TaskCompletionSource<bool> _seen = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource<bool> _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _armed;
        private volatile bool _reportLock;
        public void Arm() => _armed = true;
        public void ArmReportLock() { _reportLock = true; _armed = true; }
        public Task Seen => _seen.Task;
        public void Release() => _release.TrySetResult(true);
        public override async ValueTask<System.Data.Common.DbDataReader> ReaderExecutedAsync(
            System.Data.Common.DbCommand command, CommandExecutedEventData eventData,
            System.Data.Common.DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (_armed && (command.CommandText.Contains("FROM \"Classes\"", StringComparison.Ordinal) ||
                (_reportLock && command.CommandText.Contains("FROM \"MonthlyReports\"", StringComparison.Ordinal) &&
                    command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal))) &&
                command.Transaction?.IsolationLevel is IsolationLevel.RepeatableRead or IsolationLevel.ReadCommitted)
            {
                _armed = false;
                _reportLock = false;
                _seen.TrySetResult(true);
                await _release.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }
            return result;
        }
    }

    private sealed class MigratedFactory : WebApplicationFactory<Program>
    {
        private readonly string _connection;
        private readonly string _jwt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        private readonly Barrier _barrier;
        private readonly string _photoStorageRoot = Path.Combine(Path.GetTempPath(), "mealtrace-migrated-photos", Guid.NewGuid().ToString("N"));
        public string PhotoStorageRoot => _photoStorageRoot;
        private readonly Dictionary<string, string?> _priorEnvironment = new();
        public MigratedFactory(Barrier barrier)
        {
            _barrier = barrier;
            _connection = Environment.GetEnvironmentVariable("MEALTRACE_TEST_CONNECTION")
                ?? throw new InvalidOperationException("Private test connection missing");
            var expectedDatabase = Environment.GetEnvironmentVariable("MEALTRACE_TEST_DATABASE");
            var expectedUser = Environment.GetEnvironmentVariable("MEALTRACE_TEST_USER");
            if (string.IsNullOrWhiteSpace(expectedDatabase) || string.IsNullOrWhiteSpace(expectedUser))
                throw new InvalidOperationException("Private test identity is missing.");
            var cs = new Npgsql.NpgsqlConnectionStringBuilder(_connection);
            if (cs.Host != "127.0.0.1" || cs.Port is <= 0 or 5432 ||
                cs.Database != expectedDatabase || cs.Username != expectedUser ||
                string.IsNullOrWhiteSpace(cs.Password) || !string.IsNullOrWhiteSpace(cs.SearchPath) ||
                cs.Pooling || cs.SslMode != Npgsql.SslMode.Disable)
                throw new InvalidOperationException("Migrated public test requires the isolated private connection.");
            // Program reads these keys before ConfigureWebHost callbacks run.
            foreach (var pair in new Dictionary<string, string>
            {
                ["ConnectionStrings__MealTrace"] = _connection,
                ["Jwt__Key"] = _jwt,
                ["Jwt__Issuer"] = "MealTrace.Api.Tests",
                ["Jwt__Audience"] = "MealTrace.Api.Tests",
                ["PhotoStorage__RootPath"] = _photoStorageRoot
            })
            {
                _priorEnvironment[pair.Key] = Environment.GetEnvironmentVariable(pair.Key);
                Environment.SetEnvironmentVariable(pair.Key, pair.Value);
            }
        }
        protected override void Dispose(bool disposing)
        {
            try { base.Dispose(disposing); }
            finally
            {
                if (disposing)
                {
                    foreach (var pair in _priorEnvironment)
                        Environment.SetEnvironmentVariable(pair.Key, pair.Value);
                    if (Directory.Exists(_photoStorageRoot))
                        Directory.Delete(_photoStorageRoot, recursive: true);
                }
            }
        }
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string,string?>
            {
                ["ConnectionStrings:MealTrace"] = _connection, ["Jwt:Key"] = _jwt,
                ["Jwt:Issuer"] = "MealTrace.Api.Tests", ["Jwt:Audience"] = "MealTrace.Api.Tests",
                ["PhotoStorage:RootPath"] = _photoStorageRoot
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<MealTraceDbContext>>();
                services.AddDbContext<MealTraceDbContext>(o => o.UseNpgsql(_connection).AddInterceptors(_barrier));
            });
        }
    }

    private sealed record Seed(string Email, string TeacherEmail, string KitchenEmail, string ParentEmail, string Password,
        Guid ClassA, Guid ClassB, Guid DayId, Guid SettlementV1, Guid ServingV1, Guid ServingId,
        Guid MenuVersionId, Guid PlannedRecipeId, Guid ActualRecipeId, Guid IngredientId, Guid SourceEntryId,
        Guid SourceV1, Guid Source2, Guid SupplierId, Guid SupplierV1, Guid NutrientVersionId);

    private static async Task AssertUnifiedMigrationsAsync(MealTraceDbContext db)
    {
        var known = db.Database.GetMigrations().OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Contains("20261130192444_ServingGraphIntegrityConstraints", known);
        Assert.Contains("20261202122951_ServingPhotoEvidence", known);
        Assert.Contains("20261204122942_MonthlyReportRecomputedInspectorScope", known);
        Assert.Contains("20261205152119_MonthlyReportConcurrencyAndTriggerHardening", known);
        Assert.True(known.Length >= 31);
        var applied = (await db.Database.GetAppliedMigrationsAsync())
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(known, applied);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    private static async Task<Seed> SeedAsync(MigratedFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", db.Database.ProviderName);
        await AssertUnifiedMigrationsAsync(db);
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in RoleNames.All)
            if (!await roles.RoleExistsAsync(role)) Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(role))).Succeeded);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var suffix = Guid.NewGuid().ToString("N");
        var password = "Test!9" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
        async Task<string> User(string role)
        {
            var email = role.ToLowerInvariant() + suffix + "@test.local";
            var u = new ApplicationUser { FullName = role, UserName = email, Email = email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(u, password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(u, role)).Succeeded);
            return email;
        }
        var admin = await User(RoleNames.Admin);
        var teacher = await User(RoleNames.Teacher);
        var kitchen = await User(RoleNames.KitchenStaff);
        var parent = await User(RoleNames.Parent);
        var classA = new SchoolClass { Name = "A" + suffix, SchoolYear = "2026-2027" };
        var classB = new SchoolClass { Name = "B" + suffix, SchoolYear = "2026-2027" };
        var day = new MealDay { Date = Day, MealType = "Lunch-" + suffix, SchoolYear = "2026-2027" };
        var menu = new Menu { MealDayId = day.Id };
        var mv = new MenuVersion { MenuId = menu.Id, Version = 1 };
        var planned = new Recipe { Name = "Planned" + suffix };
        var actual = new Recipe { Name = "Actual" + suffix };
        var plannedV = new RecipeVersion { Recipe = planned, Version = 1 };
        var actualV = new RecipeVersion { Recipe = actual, Version = 1 };
        var ingredient = new Ingredient { Name = "Ingredient" + suffix, Unit = "g" };
        var volumeIngredient = new Ingredient { Name = "Volume" + suffix, Unit = "ml" };
        var supplier = new Supplier();
        db.AddRange(classA, classB, day, menu, mv, planned, actual, plannedV, actualV, ingredient, volumeIngredient, supplier);
        await db.SaveChangesAsync();
        var nutrient = new IngredientVersion { IngredientId = ingredient.Id, Version = 1,
            EnergyKcalPer100G = 100, ProteinGPer100G = 10, FatGPer100G = 5,
            CarbGPer100G = 2, EdibleFraction = 1 };
        db.IngredientVersions.Add(nutrient);
        await db.SaveChangesAsync();
        var st1 = new PortionSettlement { MealDayId = day.Id, ClassId = classA.Id, Version = 1,
            Count = 8, SettledBy = "admin", SettledAt = At };
        var stB = new PortionSettlement { MealDayId = day.Id, ClassId = classB.Id, Version = 1,
            Count = 5, SettledBy = "admin", SettledAt = At };
        var sr1 = new SupplierRevision { SupplierId = supplier.Id, Version = 1, Name = "Frozen Farm", Reference = "old-ref" };
        var sr2 = new SupplierRevision { SupplierId = Guid.NewGuid(), Version = 1, Name = "Other Farm" };
        var supplier2 = new Supplier { Id = sr2.SupplierId };
        var source1 = new IngredientSourceEntry { IngredientId = ingredient.Id };
        var source2 = new IngredientSourceEntry { IngredientId = ingredient.Id };
        db.AddRange(st1, stB, sr1, supplier2, sr2, source1, source2);
        await db.SaveChangesAsync();
        var sev1 = new IngredientSourceEntryVersion { SourceEntryId = source1.Id, Version = 1,
            SupplierRevisionId = sr1.Id, ReferenceDate = Day, Quantity = 600, Unit = "g",
            DeliveryRef = "D1", LotRef = "L1" };
        var sev2 = new IngredientSourceEntryVersion { SourceEntryId = source2.Id, Version = 1,
            SupplierRevisionId = sr2.Id, ReferenceDate = Day, Quantity = 400, Unit = "g",
            DeliveryRef = "D2", LotRef = "L2" };
        db.AddRange(sev1, sev2);
        await db.SaveChangesAsync();
        var serving = new Serving { MealDayId = day.Id, ClassId = classA.Id };
        var v1 = new ServingVersion { ServingId = serving.Id, Version = 1, MenuVersionId = mv.Id,
            SettlementId = st1.Id, SnapshotToken = new string('A', 64), ResponsibleStaffId = "staff-text" };
        var dish1 = new ServedDish { ServingVersionId = v1.Id, PlannedRecipeVersionId = plannedV.Id,
            ActualRecipeVersionId = actualV.Id, SubstitutionReason = "Substitution", ServedPortions = 8 };
        var dish2 = new ServedDish { ServingVersionId = v1.Id, PlannedRecipeVersionId = plannedV.Id,
            ActualRecipeVersionId = plannedV.Id, ServedPortions = 7 };
        var use = new IngredientUse { ServedDishId = dish1.Id, IngredientId = ingredient.Id,
            NutrientVersionId = nutrient.Id, Quantity = 1000, Unit = "g", WeightBasis = "gross" };
        var volume = new IngredientUse { ServedDishId = dish2.Id, IngredientId = volumeIngredient.Id,
            Quantity = 100, Unit = "ml", WeightBasis = "gross", MissingQuantity = 100, MissingReason = "No volume receipt" };
        var a1 = new SourceAllocation { IngredientUseId = use.Id, SourceEntryVersionId = sev1.Id, Quantity = 600, Unit = "g" };
        var a2 = new SourceAllocation { IngredientUseId = use.Id, SourceEntryVersionId = sev2.Id, Quantity = 400, Unit = "g" };
        db.AddRange(serving, v1, dish1, dish2, use, volume, a1, a2);
        await db.SaveChangesAsync();
        return new(admin, teacher, kitchen, parent, password, classA.Id, classB.Id, day.Id, st1.Id,
            v1.Id, serving.Id, mv.Id, plannedV.Id, actualV.Id, ingredient.Id, source1.Id, sev1.Id, sev2.Id, supplier.Id, sr1.Id, nutrient.Id);
    }

    private static async Task Authorize(HttpClient client, string email, string password)
    {
        client.DefaultRequestHeaders.Authorization = null;
        var response = await client.PostAsJsonAsync("/api/auth/login", new { identifier = email, password });
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", json.GetProperty("accessToken").GetString());
    }

    [Fact]
    public void PrivateHostConfigurationIsPreparedBeforeStartupAndFailsClosed()
    {
        var keys = new[] { "MEALTRACE_TEST_CONNECTION", "MEALTRACE_TEST_DATABASE",
            "MEALTRACE_TEST_USER", "ConnectionStrings__MealTrace", "Jwt__Key", "Jwt__Issuer", "Jwt__Audience" };
        var prior = keys.ToDictionary(x => x, Environment.GetEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable("MEALTRACE_TEST_CONNECTION", null);
            Assert.Throws<InvalidOperationException>(() => new MigratedFactory(new Barrier()));
            var database = "mealtrace_test_" + Guid.NewGuid().ToString("N");
            var user = "test_" + Guid.NewGuid().ToString("N");
            var candidate = new Npgsql.NpgsqlConnectionStringBuilder
            {
                Host = "127.0.0.1", Port = Random.Shared.Next(20000, 60000),
                Database = database, Username = user,
                Password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)),
                Pooling = false, SslMode = Npgsql.SslMode.Disable
            }.ConnectionString;
            Environment.SetEnvironmentVariable("MEALTRACE_TEST_DATABASE", database);
            Environment.SetEnvironmentVariable("MEALTRACE_TEST_USER", user);
            Environment.SetEnvironmentVariable("MEALTRACE_TEST_CONNECTION", candidate.Replace("127.0.0.1", "example.invalid"));
            Assert.Throws<InvalidOperationException>(() => new MigratedFactory(new Barrier()));
            Environment.SetEnvironmentVariable("MEALTRACE_TEST_CONNECTION", candidate);
            var previousAppConnection = Environment.GetEnvironmentVariable("ConnectionStrings__MealTrace");
            using (var factory = new MigratedFactory(new Barrier()))
            {
                Assert.Equal(candidate, Environment.GetEnvironmentVariable("ConnectionStrings__MealTrace"));
                Assert.NotNull(Environment.GetEnvironmentVariable("Jwt__Key"));
                // No CreateClient: this test never starts the host or opens a connection.
            }
            Assert.Equal(previousAppConnection, Environment.GetEnvironmentVariable("ConnectionStrings__MealTrace"));
        }
        finally
        {
            foreach (var pair in prior)
                Environment.SetEnvironmentVariable(pair.Key, pair.Value);
        }
    }
    [PostgresFact]
    public async Task MigratedPublicPreview_AuthorizationLineageSourcesAndSnapshot()
    {
        var barrier = new Barrier();
        using var factory = new MigratedFactory(barrier);
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        var mealType = await GetMealType(factory, seed.DayId);
        var request = new ReportDraftRequest(Day, Day, [seed.ClassA], [mealType]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/report-drafts/preview", request)).StatusCode);
        foreach (var email in new[] { seed.TeacherEmail, seed.KitchenEmail, seed.ParentEmail })
        {
            await Authorize(client, email, seed.Password);
            var forbidden = await client.PostAsJsonAsync("/api/report-drafts/preview", request);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            Assert.DoesNotContain("serving", await forbidden.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        }
        await Authorize(client, seed.Email, seed.Password);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/report-drafts/preview",
            request with { ClassIds = [Guid.NewGuid()] })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/report-drafts/preview",
            request with { ClassIds = [seed.ClassA, Guid.NewGuid()] })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/report-drafts/preview",
            request with { ClassIds = [seed.ClassA, seed.ClassA] })).StatusCode);
        var baseline = await client.PostAsJsonAsync("/api/report-drafts/preview", request);
        Assert.Equal(HttpStatusCode.OK, baseline.StatusCode);
        var first = await baseline.Content.ReadFromJsonAsync<JsonElement>();
        var meal = Assert.Single(first.GetProperty("meals").EnumerateArray());
        Assert.Equal(seed.ClassA, meal.GetProperty("classId").GetGuid());
        Assert.Equal(seed.SettlementV1, meal.GetProperty("pinnedSettlement").GetProperty("id").GetGuid());
        Assert.Equal(seed.ServingV1, meal.GetProperty("serving").GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, meal.GetProperty("mealLevelServedPortions").ValueKind);
        var dishes = meal.GetProperty("serving").GetProperty("dishes").EnumerateArray().ToArray();
        Assert.Equal(new[] { 7, 8 }, dishes.Select(x => x.GetProperty("servedPortions").GetInt32()).Order().ToArray());
        var substitutedDish = dishes.Single(x => x.GetProperty("actualRecipeVersionId").GetGuid() == seed.ActualRecipeId);
        Assert.Equal(seed.PlannedRecipeId, substitutedDish.GetProperty("plannedRecipeVersionId").GetGuid());
        var use = substitutedDish.GetProperty("ingredientUses")[0];
        Assert.Equal("g", use.GetProperty("unit").GetString());
        Assert.Equal("COMPLETE", use.GetProperty("sourceStatus").GetString());
        Assert.Equal("UNCALCULATED", use.GetProperty("nutritionStatus").GetString());
        var allocations = use.GetProperty("allocations").EnumerateArray().ToArray();
        Assert.Equal(2, allocations.Length);
        Assert.Equal(new[] { seed.SourceV1, seed.Source2 }.Order(),
            allocations.Select(x => x.GetProperty("sourceEntryVersionId").GetGuid()).Order());
        Assert.Contains(allocations, x => x.GetProperty("source").GetProperty("supplierRevisionId").GetGuid() == seed.SupplierV1 &&
            x.GetProperty("source").GetProperty("supplierName").GetString() == "Frozen Farm");
        var volumeUse = dishes.Single(x => x.GetProperty("id").GetGuid() != substitutedDish.GetProperty("id").GetGuid())
            .GetProperty("ingredientUses")[0];
        Assert.Equal("ml", volumeUse.GetProperty("unit").GetString());
        Assert.Equal("EXPLICIT_GAP", volumeUse.GetProperty("sourceStatus").GetString());
        var multi = await client.PostAsJsonAsync("/api/report-drafts/preview", request with { ClassIds = [seed.ClassA, seed.ClassB] });
        Assert.Equal(2, (await multi.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("meals").GetArrayLength());

        // ReaderExecutedAsync pauses after the first SELECT in the preview's REPEATABLE READ transaction.
        barrier.Arm();
        var inFlight = client.PostAsJsonAsync("/api/report-drafts/preview", request);
        await barrier.Seen.WaitAsync(TimeSpan.FromSeconds(30));
        try
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            await using var tx = await db.Database.BeginTransactionAsync();
            var st2 = new PortionSettlement { MealDayId = seed.DayId, ClassId = seed.ClassA,
                Version = 2, Count = 9, SettledBy = "correction", SettledAt = At.AddMinutes(1),
                SupersedesId = seed.SettlementV1 };
            var v2 = new ServingVersion { ServingId = seed.ServingId, Version = 2, PriorVersionId = seed.ServingV1,
                MenuVersionId = seed.MenuVersionId, SettlementId = seed.SettlementV1,
                SnapshotToken = new string('A', 64), ResponsibleStaffId = "staff-text", CorrectionReason = "Correction" };
            var sr2 = new SupplierRevision { SupplierId = seed.SupplierId, Version = 2,
                Name = "Corrected Farm", Reference = "new-ref", PriorVersionId = seed.SupplierV1 };
            db.Add(sr2);
            await db.SaveChangesAsync();
            var sourceV2 = new IngredientSourceEntryVersion { SourceEntryId = seed.SourceEntryId, Version = 2,
                PriorVersionId = seed.SourceV1, SupplierRevisionId = sr2.Id, ReferenceDate = Day,
                Quantity = 600, Unit = "g", DeliveryRef = "D1-corrected", LotRef = "L1" };
            db.Add(sourceV2);
            await db.SaveChangesAsync();
            var dish = new ServedDish { ServingVersionId = v2.Id, PlannedRecipeVersionId = seed.PlannedRecipeId,
                ActualRecipeVersionId = seed.ActualRecipeId, SubstitutionReason = "Corrected", ServedPortions = 9 };
            var use2 = new IngredientUse { ServedDishId = dish.Id, IngredientId = seed.IngredientId,
                Quantity = 1000, Unit = "g", WeightBasis = "gross" };
            var a1 = new SourceAllocation { IngredientUseId = use2.Id, SourceEntryVersionId = sourceV2.Id,
                Quantity = 600, Unit = "g" };
            var a2 = new SourceAllocation { IngredientUseId = use2.Id, SourceEntryVersionId = seed.Source2,
                Quantity = 400, Unit = "g" };
            db.AddRange(st2, v2, dish, use2, a1, a2);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        finally { barrier.Release(); }
        var oldRead = await inFlight.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.OK, oldRead.StatusCode);
        var oldMeal = Assert.Single((await oldRead.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("meals").EnumerateArray());
        Assert.Equal(seed.ServingV1, oldMeal.GetProperty("serving").GetProperty("id").GetGuid());
        Assert.Equal(seed.SettlementV1, oldMeal.GetProperty("latestSettlement").GetProperty("id").GetGuid());
        var oldAllocations = oldMeal.GetProperty("serving").GetProperty("dishes").EnumerateArray()
            .SelectMany(x => x.GetProperty("ingredientUses").EnumerateArray())
            .SelectMany(x => x.GetProperty("allocations").EnumerateArray()).ToArray();
        Assert.Contains(oldAllocations, x => x.GetProperty("sourceEntryVersionId").GetGuid() == seed.SourceV1 &&
            x.GetProperty("source").GetProperty("supplierRevisionId").GetGuid() == seed.SupplierV1 &&
            x.GetProperty("source").GetProperty("supplierName").GetString() == "Frozen Farm");
        var newRead = await client.PostAsJsonAsync("/api/report-drafts/preview", request);
        Assert.Equal(HttpStatusCode.OK, newRead.StatusCode);
        var newMeal = Assert.Single((await newRead.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("meals").EnumerateArray());
        Assert.Equal(2, newMeal.GetProperty("serving").GetProperty("version").GetInt32());
        Assert.Equal(seed.SettlementV1, newMeal.GetProperty("pinnedSettlement").GetProperty("id").GetGuid());
        Assert.Equal(new string('A', 64), newMeal.GetProperty("serving").GetProperty("snapshotToken").GetString());
        Assert.Equal(2, newMeal.GetProperty("latestSettlement").GetProperty("version").GetInt32());
        Assert.Contains(newMeal.GetProperty("serving").GetProperty("dishes")[0].GetProperty("ingredientUses")[0].GetProperty("allocations").EnumerateArray(), x => x.GetProperty("source").GetProperty("supplierName").GetString() == "Corrected Farm");
        Assert.Contains(newMeal.GetProperty("issues").EnumerateArray(), x => x.GetProperty("code").GetString() == "STALE_PINNED_SETTLEMENT");
    }

    [PostgresFact]
    public async Task MigratedPublicServing_HttpV1V2AndPreview()
    {
        using var factory = new MigratedFactory(new Barrier());
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        Guid settlementB;
        string token;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var settlements = await db.PortionSettlements.AsNoTracking()
                .Where(x => x.MealDayId == seed.DayId).ToListAsync();
            settlementB = Assert.Single(settlements, x => x.ClassId == seed.ClassB).Id;
            var ids = settlements.Where(x => x.ClassId.HasValue)
                .GroupBy(x => x.ClassId!.Value).OrderBy(x => x.Key)
                .Select(x => x.OrderByDescending(s => s.Version).First().Id.ToString("N"));
            token = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                $"{seed.DayId:N}:{string.Join(":", ids)}")));
            db.MenuItems.Add(new MenuItem
            {
                MenuVersionId = seed.MenuVersionId, RecipeVersionId = seed.PlannedRecipeId
            });
            db.MenuTransitions.Add(new MenuTransition
            {
                MenuVersionId = seed.MenuVersionId, Sequence = 1, State = "published"
            });
            db.SettlementAcknowledgements.Add(new SettlementAcknowledgement
            {
                MealDayId = seed.DayId, SnapshotToken = token, AcknowledgedBy = "private-test-kitchen",
                PortionsCount = settlements.Sum(x => x.Count)
            });
            await db.SaveChangesAsync();
        }

        await Authorize(client, seed.KitchenEmail, seed.Password);
        var ingredients = new List<IngredientUseInput>
        {
            new(seed.IngredientId, null, 1000m, "g", "gross",
                [new(seed.SourceV1, 600m, "g"), new(seed.Source2, 400m, "g")], null)
        };
        var v1Dishes = new List<ServedDishInput>
        {
            new(seed.PlannedRecipeId, seed.PlannedRecipeId, 5, null, ingredients)
        };
        var v1Response = await client.PostAsJsonAsync("/api/kitchen/servings",
            new CreateServingRequest(Guid.NewGuid(), seed.DayId, seed.ClassB, seed.MenuVersionId,
                settlementB, token, v1Dishes, CookedPortions: 5, MealServedPortions: 5));
        Assert.Equal(HttpStatusCode.Created, v1Response.StatusCode);
        var v1 = (await v1Response.Content.ReadFromJsonAsync<ServingResponse>())!;
        Assert.Equal(1, v1.Version);

        var v2Dishes = new List<ServedDishInput>
        {
            new(seed.PlannedRecipeId, seed.ActualRecipeId, 5, "Substitution", ingredients)
        };
        var v2Response = await client.PostAsJsonAsync($"/api/kitchen/servings/{v1.Id}/versions",
            new CreateServingVersionRequest(1, "Corrected dish", v2Dishes, CookedPortions: 5, MealServedPortions: 5));
        Assert.Equal(HttpStatusCode.Created, v2Response.StatusCode);
        var v2 = (await v2Response.Content.ReadFromJsonAsync<ServingResponse>())!;
        Assert.Equal(2, v2.Version);
        Assert.Equal(v1.VersionId, v2.PriorVersionId);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", db.Database.ProviderName);
            await AssertUnifiedMigrationsAsync(db);
            var versions = await db.ServingVersions.AsNoTracking()
                .Where(x => x.ServingId == v1.Id).OrderBy(x => x.Version).ToListAsync();
            Assert.Equal(2, versions.Count);
            Assert.All(versions, x =>
            {
                Assert.Equal(settlementB, x.SettlementId);
                Assert.Equal(token, x.SnapshotToken);
            });
        }

        await Authorize(client, seed.Email, seed.Password);
        var mealType = await GetMealType(factory, seed.DayId);
        var preview = await client.PostAsJsonAsync("/api/report-drafts/preview",
            new ReportDraftRequest(Day, Day, [seed.ClassB], [mealType]));
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var body = await preview.Content.ReadFromJsonAsync<JsonElement>();
        var meal = Assert.Single(body.GetProperty("meals").EnumerateArray());
        Assert.Equal(seed.ClassB, meal.GetProperty("classId").GetGuid());
        Assert.Equal(settlementB, meal.GetProperty("pinnedSettlement").GetProperty("id").GetGuid());
        Assert.Equal(2, meal.GetProperty("serving").GetProperty("version").GetInt32());
        var dish = Assert.Single(meal.GetProperty("serving").GetProperty("dishes").EnumerateArray());
        Assert.Equal(seed.PlannedRecipeId, dish.GetProperty("plannedRecipeVersionId").GetGuid());
        Assert.Equal(seed.ActualRecipeId, dish.GetProperty("actualRecipeVersionId").GetGuid());
        var use = Assert.Single(dish.GetProperty("ingredientUses").EnumerateArray());
        Assert.Equal(2, use.GetProperty("allocations").GetArrayLength());
        Assert.Equal("UNCALCULATED", use.GetProperty("nutritionStatus").GetString());
    }
    [PostgresFact]
    public async Task MigratedPublicPhoto_UploadReplayReviewAndPrivateContent()
    {
        using var factory = new MigratedFactory(new Barrier());
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        var bytes = PhotoEvidenceTests.BuildTestJpeg(includeApp1Exif: true);
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var clientPhotoId = Guid.NewGuid();
        var capturedAt = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7));

        using (var anonymous = await PhotoEvidenceTests.UploadPhotoAsync(client, seed.ServingId,
            seed.ServingV1, clientPhotoId, capturedAt, sha, "image/jpeg", bytes))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        await Authorize(client, seed.KitchenEmail, seed.Password);
        using (var wrongVersion = await PhotoEvidenceTests.UploadPhotoAsync(client, seed.ServingId,
            Guid.NewGuid(), Guid.NewGuid(), capturedAt, sha, "image/jpeg", bytes))
            Assert.Equal(HttpStatusCode.BadRequest, wrongVersion.StatusCode);

        using var upload = await PhotoEvidenceTests.UploadPhotoAsync(client, seed.ServingId,
            seed.ServingV1, clientPhotoId, capturedAt, sha, "image/jpeg", bytes);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var created = (await upload.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
        Assert.Equal(clientPhotoId, created.ClientPhotoId);
        Assert.Equal(seed.ServingV1, created.ServingVersionId);
        Assert.Equal("SYNCED", created.SyncState);
        Assert.Equal("PENDING_REVIEW", created.ReviewState);

        using (var retry = await PhotoEvidenceTests.UploadPhotoAsync(client, seed.ServingId,
            seed.ServingV1, clientPhotoId, capturedAt, sha, "image/jpeg", bytes))
        {
            Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
            Assert.Equal(created.Id, (await retry.Content.ReadFromJsonAsync<PhotoUploadResponse>())!.Id);
        }
        var detail = await client.GetFromJsonAsync<PhotoDetailResponse>($"/api/kitchen/photos/{created.Id}");
        Assert.NotNull(detail);
        Assert.True(detail.ExifStripped);
        Assert.Equal(seed.ServingId, detail.ServingId);
        Assert.Single(Directory.GetFiles(factory.PhotoStorageRoot, "*", SearchOption.AllDirectories));

        await Authorize(client, seed.Email, seed.Password);
        using (var forbidden = await PhotoEvidenceTests.UploadPhotoAsync(client, seed.ServingId,
            seed.ServingV1, Guid.NewGuid(), capturedAt, sha, "image/jpeg", bytes))
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var pending = await client.GetFromJsonAsync<PendingPhotoPage>("/api/admin/photos");
        Assert.NotNull(pending);
        Assert.Contains(pending.Items, x => x.Id == created.Id);

        using var review = await client.PostAsJsonAsync($"/api/admin/photos/{created.Id}/review",
            new ReviewPhotoRequest("approve", 1, null));
        Assert.Equal(HttpStatusCode.OK, review.StatusCode);
        var reviewed = (await review.Content.ReadFromJsonAsync<PhotoReviewResponse>())!;
        Assert.Equal("APPROVED", reviewed.ReviewState);
        Assert.Equal(2, reviewed.ReviewVersion);
        using var content = await client.GetAsync($"/api/admin/photos/{created.Id}/content");
        Assert.Equal(HttpStatusCode.OK, content.StatusCode);
        Assert.Equal("image/jpeg", content.Content.Headers.ContentType?.MediaType);
        Assert.NotEmpty(await content.Content.ReadAsByteArrayAsync());

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        await AssertUnifiedMigrationsAsync(db);
        var persisted = await db.ServingPhotos.SingleAsync(x => x.Id == created.Id);
        Assert.Equal(seed.ServingV1, persisted.ServingVersionId);
        Assert.Equal("APPROVED", persisted.ReviewState);
        Assert.Equal(2, persisted.ReviewVersion);
        Assert.Single(await db.ServingPhotoReviews.Where(x => x.ServingPhotoId == created.Id).ToListAsync());
    }

    private static async Task<string> GetMealType(MigratedFactory factory, Guid dayId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        return (await db.MealDays.SingleAsync(x => x.Id == dayId)).MealType;
    }

    [PostgresFact]
    public async Task MonthlyDraft_FrozenAggregationLifecycleAndConflicts()
    {
        var barrier = new Barrier();
        using var factory = new MigratedFactory(barrier);
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        var request = new MonthlyReportCreateRequest(Day, Day, [seed.ClassA],
            [await GetMealType(factory, seed.DayId)], Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/admin/reports/drafts", request)).StatusCode);
        await Authorize(client, seed.TeacherEmail, seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/api/admin/reports/drafts", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync($"/api/admin/reports/{Guid.NewGuid()}")).StatusCode);
        await Authorize(client, seed.Email, seed.Password);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/admin/reports/drafts", request with { ClassIds = [] })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/admin/reports/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync($"/api/admin/reports/{Guid.NewGuid()}/revisions",
                new MonthlyReportRevisionRequest(1, new string('a', 64)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync($"/api/admin/reports/{Guid.NewGuid()}/reject",
                new MonthlyReportRejectRequest(1, new string('a', 64), "Missing"))).StatusCode);

        var createdResponse = await client.PostAsJsonAsync("/api/admin/reports/drafts", request);
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var first = (await createdResponse.Content.ReadFromJsonAsync<MonthlyReportView>())!;
        Assert.Equal(1, first.Version);
        Assert.Equal("DRAFT", first.State);
        Assert.Equal("INCOMPLETE", first.Payload.CompletenessStatus);
        Assert.Equal(8, first.Payload.Totals.SettledPortions);
        Assert.Equal(15, first.Payload.Totals.ServedDishPortions);
        Assert.Equal(1000m, first.Payload.Totals.Kcal.KnownSum);
        Assert.Equal(1, first.Payload.Totals.Kcal.UnknownUses);
        Assert.Null(first.Payload.Totals.Kcal.UnroundedTotalIfKnown);
        var meal = Assert.Single(first.Payload.Projection.Meals);
        Assert.Equal(seed.ServingV1, meal.Serving!.Id);
        var use = meal.Serving.Dishes.SelectMany(x => x.IngredientUses)
            .Single(x => x.IngredientId == seed.IngredientId);
        Assert.Equal(seed.NutrientVersionId, use.NutrientVersionId);
        Assert.Equal(seed.NutrientVersionId, use.NutrientVersion!.Id);
        Assert.Equal(1000m, use.Nutrition!.Kcal);
        Assert.Equal(100m, use.Nutrition.ProteinG);
        Assert.Equal(50m, use.Nutrition.FatG);
        Assert.Equal(20m, use.Nutrition.CarbG);
        Assert.Contains(use.Allocations, x => x.Source!.SupplierRevisionId == seed.SupplierV1);
        Assert.Contains(use.Allocations, x => x.Source!.SourceEntryVersionId == seed.SourceV1 &&
            x.Source.SourceQuantity == 600m && x.Source.SourceUnit == "g" &&
            x.Source.SupplierVersion == 1 && x.Source.SupplierName == "Frozen Farm");
        Assert.Contains(first.Payload.Issues, x => x.Code == "MISSING_NUTRIENT_VERSION");
        Assert.Equal(first.PayloadHash, MonthlyReportCalculator.Hash(MonthlyReportCalculator.CanonicalJson(first.Payload)));

        var retry = await client.PostAsJsonAsync("/api/admin/reports/drafts", request);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal(first.Id, (await retry.Content.ReadFromJsonAsync<MonthlyReportView>())!.Id);
        var parallelRequest = request with { ClientRequestId = Guid.NewGuid() };
        barrier.Arm();
        var slow = client.PostAsJsonAsync("/api/admin/reports/drafts", parallelRequest);
        await barrier.Seen.WaitAsync(TimeSpan.FromSeconds(30));
        try
        {
            var fast = await client.PostAsJsonAsync("/api/admin/reports/drafts", parallelRequest);
            Assert.Equal(HttpStatusCode.Created, fast.StatusCode);
            barrier.Release();
            var slowResponse = await slow.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(HttpStatusCode.Created, slowResponse.StatusCode);
            Assert.Equal((await fast.Content.ReadFromJsonAsync<MonthlyReportView>())!.Id,
                (await slowResponse.Content.ReadFromJsonAsync<MonthlyReportView>())!.Id);
        }
        finally { barrier.Release(); }
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/admin/reports/drafts",
            request with { ClassIds = [seed.ClassB] })).StatusCode);
        var staleResponse = await client.PostAsJsonAsync("/api/admin/reports/drafts",
            request with { ClientRequestId = Guid.NewGuid() });
        var stale = (await staleResponse.Content.ReadFromJsonAsync<MonthlyReportView>())!;

        var reject = await client.PostAsJsonAsync($"/api/admin/reports/{first.Id}/reject",
            new MonthlyReportRejectRequest(1, first.InputsHash, "Needs correction"));
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
        Assert.Equal("REJECTED", (await reject.Content.ReadFromJsonAsync<MonthlyReportView>())!.State);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/admin/reports/{first.Id}/reject",
            new MonthlyReportRejectRequest(1, first.InputsHash, "Duplicate"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/admin/reports/{first.Id}/reject",
            new MonthlyReportRejectRequest(1, first.InputsHash, " "))).StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var st2 = new PortionSettlement { MealDayId = seed.DayId, ClassId = seed.ClassA,
                Version = 2, Count = 9, SettledBy = "correction", SupersedesId = seed.SettlementV1 };
            var nutrientV2 = new IngredientVersion { IngredientId = seed.IngredientId,
                Version = 2, EnergyKcalPer100G = 110, ProteinGPer100G = 10,
                FatGPer100G = 5, CarbGPer100G = 2, EdibleFraction = 1,
                SupersedesId = seed.NutrientVersionId };
            var v2 = new ServingVersion { ServingId = seed.ServingId, Version = 2,
                PriorVersionId = seed.ServingV1, MenuVersionId = seed.MenuVersionId,
                SettlementId = seed.SettlementV1, SnapshotToken = new string('B', 64),
                ResponsibleStaffId = "staff-text", CorrectionReason = "Corrected use" };
            var dish = new ServedDish { ServingVersionId = v2.Id,
                PlannedRecipeVersionId = seed.PlannedRecipeId,
                ActualRecipeVersionId = seed.ActualRecipeId, ServedPortions = 9 };
            var correctedUse = new IngredientUse { ServedDishId = dish.Id, IngredientId = seed.IngredientId,
                NutrientVersionId = nutrientV2.Id, Quantity = 50, Unit = "g", WeightBasis = "gross",
                MissingQuantity = 5, MissingReason = "Receipt gap" };
            var allocation = new SourceAllocation { IngredientUseId = correctedUse.Id,
                SourceEntryVersionId = seed.SourceV1, Quantity = 45, Unit = "g" };
            db.AddRange(st2, nutrientV2, v2, dish, correctedUse, allocation);
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/admin/reports/{stale.Id}/reject",
            new MonthlyReportRejectRequest(1, stale.InputsHash, "Now stale"))).StatusCode);
        var revisedResponse = await client.PostAsJsonAsync($"/api/admin/reports/{first.Id}/revisions",
            new MonthlyReportRevisionRequest(1, first.InputsHash));
        Assert.Equal(HttpStatusCode.Created, revisedResponse.StatusCode);
        var revised = (await revisedResponse.Content.ReadFromJsonAsync<MonthlyReportView>())!;
        Assert.Equal(2, revised.Version);
        Assert.Equal("DRAFT", revised.State);
        Assert.Equal(9, revised.Payload.Totals.SettledPortions);
        Assert.Equal(9, revised.Payload.Totals.ServedDishPortions);
        Assert.Equal(55m, revised.Payload.Totals.Kcal.UnroundedTotalIfKnown);
        Assert.Equal(5m, revised.Payload.Projection.Meals[0].Serving!.Dishes[0].IngredientUses[0].MissingQuantity);
        Assert.Equal(seed.SettlementV1, revised.Payload.Projection.Meals[0].PinnedSettlement!.Id);
        Assert.Equal(stale.InputsHash, first.InputsHash);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/admin/reports/{first.Id}/revisions",
            new MonthlyReportRevisionRequest(1, first.InputsHash))).StatusCode);
        var read = (await client.GetFromJsonAsync<MonthlyReportView>($"/api/admin/reports/{first.Id}"))!;
        Assert.Equal(revised.PayloadHash, read.PayloadHash);
        var frozen = (await client.GetFromJsonAsync<MonthlyReportView>(
            $"/api/admin/reports/{first.Id}/versions/1"))!;
        Assert.Equal("REJECTED", frozen.State);
        Assert.Equal(first.PayloadHash, frozen.PayloadHash);
        Assert.Equal(1000m, frozen.Payload.Totals.Kcal.KnownSum);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            Assert.Equal(2, await db.MonthlyReportDraftVersions.CountAsync(x => x.MonthlyReportId == first.Id));
            Assert.Single(await db.MonthlyReportDraftEvents.Where(x => x.MonthlyReportId == first.Id).ToListAsync());
            var persistedV1 = await db.MonthlyReportDraftVersions.AsNoTracking()
                .SingleAsync(x => x.MonthlyReportId == first.Id && x.Version == 1);
            Assert.Equal(first.PayloadHash, persistedV1.PayloadHash);
            Assert.Contains("Frozen Farm", persistedV1.CanonicalPayloadJson);
            Assert.Contains(seed.ServingV1.ToString(), persistedV1.CanonicalPayloadJson);
            Assert.Empty(await db.MonthlyReportDraftEvents.Where(x => x.MonthlyReportId == stale.Id).ToListAsync());
        }
    }

    private static async Task AppendCompleteServing(MigratedFactory factory, Seed seed, Guid? pin,
        int version = 2)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        var prior = await db.ServingVersions.AsNoTracking()
            .Where(x => x.ServingId == seed.ServingId).OrderByDescending(x => x.Version)
            .Select(x => x.Id).FirstAsync();
        var serving = new ServingVersion { ServingId = seed.ServingId, Version = version,
            PriorVersionId = prior, MenuVersionId = seed.MenuVersionId,
            SettlementId = seed.SettlementV1, SnapshotToken = new string('C', 64),
            ResponsibleStaffId = "staff-text", CorrectionReason = "Complete evidence" };
        var dish = new ServedDish { ServingVersionId = serving.Id,
            PlannedRecipeVersionId = seed.PlannedRecipeId,
            ActualRecipeVersionId = seed.ActualRecipeId, ServedPortions = 8 };
        var use = new IngredientUse { ServedDishId = dish.Id, IngredientId = seed.IngredientId,
            NutrientVersionId = pin, Quantity = 12.5m, Unit = "g", WeightBasis = "gross" };
        db.AddRange(serving, dish, use,
            new SourceAllocation { IngredientUseId = use.Id, SourceEntryVersionId = seed.SourceV1,
                Quantity = 7.5m, Unit = "g" },
            new SourceAllocation { IngredientUseId = use.Id, SourceEntryVersionId = seed.Source2,
                Quantity = 5m, Unit = "g" });
        await db.SaveChangesAsync();
    }

    private static async Task PrepareServingCorrection(MigratedFactory factory, Seed seed)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        db.MenuItems.Add(new MenuItem { MenuVersionId = seed.MenuVersionId,
            RecipeVersionId = seed.PlannedRecipeId });
        db.MenuTransitions.Add(new MenuTransition { MenuVersionId = seed.MenuVersionId,
            Sequence = 1, State = "published" });
        await db.SaveChangesAsync();
    }

    private static async Task<HttpResponseMessage> CorrectServingThroughService(HttpClient kitchen, Seed seed)
    {
        var ingredients = new List<IngredientUseInput>
        {
            new(seed.IngredientId, seed.NutrientVersionId, 20m, "g", "gross",
                [new(seed.SourceV1, 12m, "g"), new(seed.Source2, 8m, "g")], null)
        };
        var dishes = new List<ServedDishInput>
        {
            new(seed.PlannedRecipeId, seed.ActualRecipeId, 8, "Correction", ingredients)
        };
        return await kitchen.PostAsJsonAsync($"/api/kitchen/servings/{seed.ServingId}/versions",
            new CreateServingVersionRequest(2, "Correction before approval validation", dishes, CookedPortions: 8, MealServedPortions: 8));
    }

    private static async Task WaitForServingInsertLock()
    {
        await using var connection = new Npgsql.NpgsqlConnection(
            Environment.GetEnvironmentVariable("MEALTRACE_TEST_CONNECTION"));
        await connection.OpenAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (true)
        {
            await using var command = new Npgsql.NpgsqlCommand("""
                SELECT EXISTS (
                    SELECT 1 FROM pg_stat_activity
                    WHERE pid <> pg_backend_pid() AND wait_event_type = 'Lock'
                      AND query LIKE '%INSERT INTO "ServingVersions"%')
                """, connection);
            if ((bool)(await command.ExecuteScalarAsync(timeout.Token))!) return;
            await Task.Delay(50, timeout.Token);
        }
    }

    private static async Task<MonthlyReportView> CreateMonthlyDraft(HttpClient client,
        MigratedFactory factory, Seed seed)
    {
        var response = await client.PostAsJsonAsync("/api/admin/reports/drafts",
            new MonthlyReportCreateRequest(Day, Day, [seed.ClassA],
                [await GetMealType(factory, seed.DayId)], Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MonthlyReportView>())!;
    }

    [PostgresFact]
    public async Task MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections()
    {
        using var factory = new MigratedFactory(new Barrier());
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        var request = new MonthlyReportApproveRequest(1, new string('a', 64), "Reviewed evidence");
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync($"/api/admin/reports/{Guid.NewGuid()}/approve", request)).StatusCode);
        await Authorize(client, seed.TeacherEmail, seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync($"/api/admin/reports/{Guid.NewGuid()}/approve", request)).StatusCode);
        await Authorize(client, seed.Email, seed.Password);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/admin/reports/{Guid.NewGuid()}/approve",
                request with { Reason = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync($"/api/admin/reports/{Guid.NewGuid()}/approve", request)).StatusCode);

        var incompleteSource = await CreateMonthlyDraft(client, factory, seed);
        var sourceResponse = await client.PostAsJsonAsync($"/api/admin/reports/{incompleteSource.Id}/approve",
            request with { InputsHash = incompleteSource.InputsHash });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sourceResponse.StatusCode);
        Assert.Contains("REPORT_SOURCE_INCOMPLETE", await sourceResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/admin/reports/{incompleteSource.Id}?view=as-approved")).StatusCode);

        await AppendCompleteServing(factory, seed, null);
        var noPin = await CreateMonthlyDraft(client, factory, seed);
        var noPinResponse = await client.PostAsJsonAsync($"/api/admin/reports/{noPin.Id}/approve",
            request with { InputsHash = noPin.InputsHash });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noPinResponse.StatusCode);
        Assert.Contains("REPORT_NUTRITION_INCOMPLETE", await noPinResponse.Content.ReadAsStringAsync());

        Guid missingMacroPin;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var nutrient = new IngredientVersion { IngredientId = seed.IngredientId, Version = 2,
                EnergyKcalPer100G = 100, ProteinGPer100G = 10, CarbGPer100G = 2,
                EdibleFraction = 1, SupersedesId = seed.NutrientVersionId };
            db.IngredientVersions.Add(nutrient);
            await db.SaveChangesAsync();
            missingMacroPin = nutrient.Id;
        }
        await AppendCompleteServing(factory, seed, missingMacroPin, 3);
        var missingMacro = await CreateMonthlyDraft(client, factory, seed);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await client.PostAsJsonAsync($"/api/admin/reports/{missingMacro.Id}/approve",
                request with { InputsHash = missingMacro.InputsHash })).StatusCode);

        await AppendCompleteServing(factory, seed, seed.NutrientVersionId, 4);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync($"/api/admin/reports/{missingMacro.Id}/approve",
                request with { InputsHash = missingMacro.InputsHash })).StatusCode);
        var draft = await CreateMonthlyDraft(client, factory, seed);
        Assert.Equal("COMPLETE", draft.Payload.CompletenessStatus);
        Assert.Equal(12.5m, draft.Payload.Totals.Kcal.UnroundedTotalIfKnown);
        Assert.Equal(13m, draft.Payload.Totals.Kcal.RoundedTotalIfKnown);
        Assert.Equal(1.25m, draft.Payload.Totals.ProteinG.UnroundedTotalIfKnown);
        Assert.Equal(1.3m, draft.Payload.Totals.ProteinG.RoundedTotalIfKnown);
        Assert.Equal(0.25m, draft.Payload.Totals.CarbG.UnroundedTotalIfKnown);
        Assert.Equal(0.3m, draft.Payload.Totals.CarbG.RoundedTotalIfKnown);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
                request with { InputsHash = new string('b', 64) })).StatusCode);
        var approvedResponse = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
            request with { InputsHash = draft.InputsHash });
        Assert.Equal(HttpStatusCode.OK, approvedResponse.StatusCode);
        var approved = (await approvedResponse.Content.ReadFromJsonAsync<MonthlyReportApprovedView>())!;
        Assert.Equal("APPROVED", approved.State);
        Assert.Equal(draft.InputsHash, approved.Document.InputsHash);
        Assert.Contains(approved.Document.Payload.Projection.Meals[0].Serving!.Dishes[0]
            .IngredientUses[0].Allocations, x => x.SourceEntryVersionId == seed.SourceV1);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
                request with { InputsHash = draft.InputsHash })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/revisions",
                new MonthlyReportRevisionRequest(1, draft.InputsHash))).StatusCode);
        var before = await client.GetStringAsync($"/api/admin/reports/{draft.Id}?view=as-approved");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var correctedSupplier = new SupplierRevision { SupplierId = seed.SupplierId, Version = 2,
                Name = "Corrected Farm", PriorVersionId = seed.SupplierV1 };
            db.Add(correctedSupplier);
            db.Add(new IngredientVersion { IngredientId = seed.IngredientId, Version = 3,
                EnergyKcalPer100G = 130, ProteinGPer100G = 12, FatGPer100G = 6,
                CarbGPer100G = 3, EdibleFraction = 1, SupersedesId = missingMacroPin });
            await db.SaveChangesAsync();
            db.Add(new IngredientSourceEntryVersion { SourceEntryId = seed.SourceEntryId,
                Version = 2, PriorVersionId = seed.SourceV1,
                SupplierRevisionId = correctedSupplier.Id, ReferenceDate = Day,
                Quantity = 600, Unit = "g", DeliveryRef = "corrected" });
            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"MonthlyReportApprovals\" SET \"Reason\" = 'tampered' WHERE \"MonthlyReportId\" = {draft.Id}"));
        }
        Assert.Equal(before, await client.GetStringAsync($"/api/admin/reports/{draft.Id}?view=as-approved"));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var row = await db.MonthlyReportApprovals.AsNoTracking().SingleAsync(x => x.MonthlyReportId == draft.Id);
            Assert.Equal(row.ApprovedHash, MonthlyReportCalculator.Hash(row.CanonicalPayloadJson));
        }
    }

    [PostgresFact]
    public async Task MonthlyApproval_SerializesConcurrentServingCorrection()
    {
        var barrier = new Barrier();
        using var factory = new MigratedFactory(barrier);
        using var client = factory.CreateClient();
        using var kitchen = factory.CreateClient();
        var seed = await SeedAsync(factory);
        await AppendCompleteServing(factory, seed, seed.NutrientVersionId);
        await PrepareServingCorrection(factory, seed);
        await Authorize(client, seed.Email, seed.Password);
        await Authorize(kitchen, seed.KitchenEmail, seed.Password);
        var draft = await CreateMonthlyDraft(client, factory, seed);
        barrier.Arm();
        var approvalTask = client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
            new MonthlyReportApproveRequest(1, draft.InputsHash, "Concurrent review"));
        await barrier.Seen.WaitAsync(TimeSpan.FromSeconds(30));
        try
        {
            var correctionTask = CorrectServingThroughService(kitchen, seed);
            await WaitForServingInsertLock();
            Assert.False(correctionTask.IsCompleted);
            barrier.Release();
            Assert.Equal(HttpStatusCode.OK, (await approvalTask.WaitAsync(TimeSpan.FromSeconds(30))).StatusCode);
            Assert.Equal(HttpStatusCode.Created,
                (await correctionTask.WaitAsync(TimeSpan.FromSeconds(30))).StatusCode);
            var frozen = (await client.GetFromJsonAsync<MonthlyReportApprovedView>(
                $"/api/admin/reports/{draft.Id}?view=as-approved"))!;
            Assert.Equal(2, frozen.Document.Payload.Projection.Meals[0].Serving!.Version);
        }
        finally { barrier.Release(); }
    }

    [PostgresFact]
    public async Task MonthlyExport_ApprovedArtifactsAndRejectedDraftAreSeparated()
    {
        using var factory = new MigratedFactory(new Barrier());
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        await Authorize(client, seed.Email, seed.Password);
        var rejected = await CreateMonthlyDraft(client, factory, seed);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/reports/{rejected.Id}/csv")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/reports/{rejected.Id}/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync($"/api/admin/reports/{rejected.Id}/reject",
                new MonthlyReportRejectRequest(1, rejected.InputsHash, "Missing source"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/reports/{rejected.Id}/csv")).StatusCode);

        await AppendCompleteServing(factory, seed, seed.NutrientVersionId);
        var draft = await CreateMonthlyDraft(client, factory, seed);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
                new MonthlyReportApproveRequest(1, new string('a', 64), "Stale"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
                new MonthlyReportApproveRequest(1, draft.InputsHash, "Reviewed"))).StatusCode);
        var csv = await client.GetByteArrayAsync($"/api/reports/{draft.Id}/csv");
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, csv[..3]);
        Assert.Contains("AS_APPROVED", Encoding.UTF8.GetString(csv));
        var pdf = await client.GetByteArrayAsync($"/api/reports/{draft.Id}/pdf");
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf[..5]));
        using var stream = new MemoryStream(pdf);
        using var parsed = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.True(parsed.PageCount >= 1);
        Assert.Equal(csv, await client.GetByteArrayAsync($"/api/reports/{draft.Id}/csv"));
    }

    [PostgresFact]
    public async Task MonthlyInspector_GrantScopeRevocationExpiryAndWrongRole()
    {
        using var factory = new MigratedFactory(new Barrier());
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        await AppendCompleteServing(factory, seed, seed.NutrientVersionId);
        await Authorize(client, seed.Email, seed.Password);
        var draft = await CreateMonthlyDraft(client, factory, seed);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
                new MonthlyReportApproveRequest(1, draft.InputsHash, "Reviewed"))).StatusCode);
        Guid inspectorId;
        var email = "inspector" + Guid.NewGuid().ToString("N") + "@test.local";
        using (var scope = factory.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var admin = await manager.FindByEmailAsync(seed.Email);
            var inspector = new ApplicationUser { FullName = "Inspector", UserName = email,
                Email = email, EmailConfirmed = true };
            Assert.True((await manager.CreateAsync(inspector, seed.Password)).Succeeded);
            inspectorId = inspector.Id;
            db.InspectorGrants.Add(new InspectorGrant { UserId = inspectorId,
                ExpiresOn = ActiveGrantExpiresOn(), GrantedById = admin!.Id });
            await db.SaveChangesAsync();
        }
        await Authorize(client, seed.TeacherEmail, seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync($"/api/reports/{draft.Id}/csv")).StatusCode);
        await Authorize(client, email, seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync($"/api/reports/{draft.Id}/csv")).StatusCode);
        await Authorize(client, seed.Email, seed.Password);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/inspector-scopes",
                new MonthlyReportReadEndpoints.InspectorScopeRequest(inspectorId, seed.ClassB, Day, Day))).StatusCode);
        var grant = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/inspector-scopes",
            new MonthlyReportReadEndpoints.InspectorScopeRequest(inspectorId, seed.ClassA, Day, Day));
        Assert.Equal(HttpStatusCode.Created, grant.StatusCode);
        var scopeId = (await grant.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await Authorize(client, email, seed.Password);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/reports/{draft.Id}/csv")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync($"/api/reports/{Guid.NewGuid()}/csv")).StatusCode);
        await Authorize(client, seed.Email, seed.Password);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.DeleteAsync($"/api/admin/reports/{draft.Id}/inspector-scopes/{scopeId}")).StatusCode);
        await Authorize(client, email, seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync($"/api/reports/{draft.Id}/csv")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            await db.InspectorGrants.Where(x => x.UserId == inspectorId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiresOn, ExpiredGrantExpiresOn()));
        }
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync($"/api/reports/{draft.Id}/csv")).StatusCode);
    }

    [PostgresFact]
    public async Task Approval_RejectsServingServiceVersionCommittedAfterReportLockBeforeDayLocks()
    {
        var barrier = new Barrier();
        using var factory = new MigratedFactory(barrier);
        using var admin = factory.CreateClient();
        using var kitchen = factory.CreateClient();
        var seed = await SeedAsync(factory);
        await AppendCompleteServing(factory, seed, seed.NutrientVersionId);
        await PrepareServingCorrection(factory, seed);
        await Authorize(admin, seed.Email, seed.Password);
        await Authorize(kitchen, seed.KitchenEmail, seed.Password);
        var draft = await CreateMonthlyDraft(admin, factory, seed);
        barrier.ArmReportLock();
        var approvalTask = admin.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
            new MonthlyReportApproveRequest(1, draft.InputsHash, "Interleaved serving correction"));
        await barrier.Seen.WaitAsync(TimeSpan.FromSeconds(30));
        try
        {
            var correction = await CorrectServingThroughService(kitchen, seed);
            Assert.Equal(HttpStatusCode.Created, correction.StatusCode);
            var v3 = (await correction.Content.ReadFromJsonAsync<ServingResponse>())!;
            Assert.Equal(3, v3.Version);
            barrier.Release();
            var approval = await approvalTask.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(HttpStatusCode.Conflict, approval.StatusCode);
            Assert.Contains("STALE_INPUTS", await approval.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.NotFound,
                (await admin.GetAsync($"/api/admin/reports/{draft.Id}?view=as-approved")).StatusCode);
        }
        finally { barrier.Release(); }
    }

    [PostgresFact]
    public async Task MonthlySlice3_RecomputeFrozenExportsAndInspectorScope()
    {
        using var factory = new MigratedFactory(new Barrier());
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        await AppendCompleteServing(factory, seed, seed.NutrientVersionId);
        await Authorize(client, seed.Email, seed.Password);
        var draft = await CreateMonthlyDraft(client, factory, seed);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/reports/{draft.Id}/csv")).StatusCode);
        var approval = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
            new MonthlyReportApproveRequest(1, draft.InputsHash, "Reviewed"));
        Assert.Equal(HttpStatusCode.OK, approval.StatusCode);
        var approved = (await approval.Content.ReadFromJsonAsync<MonthlyReportApprovedView>())!;
        var frozenBefore = await client.GetStringAsync($"/api/admin/reports/{draft.Id}?view=as-approved");
        var csvBefore = await client.GetByteArrayAsync($"/api/reports/{draft.Id}/csv");
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, csvBefore[..3]);
        Assert.Contains("AS_APPROVED", Encoding.UTF8.GetString(csvBefore));
        Assert.Contains(approved.ApprovedHash, Encoding.UTF8.GetString(csvBefore));
        Assert.Contains("\"kcalPer100G\"", Encoding.UTF8.GetString(csvBefore));
        Assert.Contains(approved.Document.AlgorithmVersion, Encoding.UTF8.GetString(csvBefore));
        Assert.Contains(approved.Document.RoundingVersion, Encoding.UTF8.GetString(csvBefore));
        var pdf = await client.GetByteArrayAsync($"/api/reports/{draft.Id}/pdf");
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf[..5]));
        using (var stream = new MemoryStream(pdf))
        using (var parsed = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
            Assert.True(parsed.PageCount >= 1);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            db.SupplierRevisions.Add(new SupplierRevision { SupplierId = seed.SupplierId,
                Version = 2, Name = "=SUM(1,1)", Reason = "Name correction",
                PriorVersionId = seed.SupplierV1 });
            await db.SaveChangesAsync();
        }
        var recomputeRequest = new MonthlyReportRecomputeRequest(1, approved.ApprovedHash,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "Historical comparison");
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/recomputations",
                recomputeRequest with { ApprovedHash = new string('a', 64) })).StatusCode);
        var response = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/recomputations",
            recomputeRequest);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var recomputed = (await response.Content.ReadFromJsonAsync<MonthlyReportRecomputedView>())!;
        Assert.Equal($"/api/reports/{draft.Id}?view=recomputed&artifactId={recomputed.Document.ArtifactId:D}",
            response.Headers.Location?.OriginalString);
        using (var located = await client.GetAsync(response.Headers.Location))
        {
            Assert.Equal(HttpStatusCode.OK, located.StatusCode);
            var locatedReport = (await located.Content.ReadFromJsonAsync<MonthlyReportReadEndpoints.ScopedMonthlyReportResponse>())!;
            Assert.Equal("RECOMPUTED", locatedReport.View);
            Assert.Equal(recomputed.Hash, locatedReport.SourceHash);
            Assert.NotNull(locatedReport.Comparison);
        }
        Assert.Equal("RECOMPUTED", recomputed.View);
        Assert.Equal("UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE", recomputed.Document.ReferenceStatus);
        Assert.All(recomputed.Document.Comparison.NutrientDeltas, x => Assert.Equal(0m, x.Delta));
        Assert.Contains(recomputed.Document.Comparison.InputDifferences,
            x => x.Kind == "SUPPLIER_NAME" && x.RecomputedValue == "=SUM(1,1)" &&
                x.Reason == "Name correction");
        Assert.Equal(frozenBefore, await client.GetStringAsync($"/api/admin/reports/{draft.Id}?view=as-approved"));
        Assert.Equal(csvBefore, await client.GetByteArrayAsync($"/api/reports/{draft.Id}/csv"));
        var recomputedCsv = Encoding.UTF8.GetString(await client.GetByteArrayAsync(
            $"/api/reports/{draft.Id}/csv?view=recomputed&artifactId={recomputed.Document.ArtifactId}"));
        Assert.Contains("RECOMPUTED", recomputedCsv);
        Assert.Contains("'=SUM(1,1)", recomputedCsv);
        Assert.Contains(approved.Document.RoundingVersion, recomputedCsv);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            db.IngredientVersions.Add(new IngredientVersion { IngredientId = seed.IngredientId,
                Version = 2, EnergyKcalPer100G = 200, ProteinGPer100G = 20,
                FatGPer100G = 10, CarbGPer100G = 4, EdibleFraction = 1,
                EffectiveFrom = At.AddDays(-1),
                SupersedesId = seed.NutrientVersionId });
            await db.SaveChangesAsync();
        }
        var changedResponse = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/recomputations",
            recomputeRequest with { ValidAt = DateTimeOffset.UtcNow,
                KnownAt = DateTimeOffset.UtcNow, Reason = "Updated nutrient evidence" });
        Assert.Equal(HttpStatusCode.Created, changedResponse.StatusCode);
        var changed = (await changedResponse.Content.ReadFromJsonAsync<MonthlyReportRecomputedView>())!;
        Assert.Contains(changed.Document.Comparison.NutrientDeltas,
            x => x.Nutrient == "kcal" && x.Delta > 0);
        Assert.Contains(changed.Document.Comparison.InputDifferences,
            x => x.Kind == "NUTRIENT_VERSION" && x.RecomputedValue != x.ApprovedValue);
        Assert.Equal(frozenBefore, await client.GetStringAsync($"/api/admin/reports/{draft.Id}?view=as-approved"));

        Guid inspectorId;
        string inspectorEmail;
        using (var scope = factory.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var admin = await manager.FindByEmailAsync(seed.Email);
            var email = "inspector" + Guid.NewGuid().ToString("N") + "@test.local";
            inspectorEmail = email;
            var inspector = new ApplicationUser { FullName = "Inspector", UserName = email,
                Email = email, EmailConfirmed = true };
            Assert.True((await manager.CreateAsync(inspector, seed.Password)).Succeeded);
            inspectorId = inspector.Id;
            db.InspectorGrants.Add(new InspectorGrant { UserId = inspectorId,
                ExpiresOn = ActiveGrantExpiresOn(), GrantedById = admin!.Id });
            await db.SaveChangesAsync();
            await Authorize(client, email, seed.Password);
        }
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync($"/api/reports/{draft.Id}")).StatusCode);
        await Authorize(client, seed.Email, seed.Password);
        var wrong = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/inspector-scopes",
            new MonthlyReportReadEndpoints.InspectorScopeRequest(inspectorId, seed.ClassB, Day, Day));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        var granted = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/inspector-scopes",
            new MonthlyReportReadEndpoints.InspectorScopeRequest(inspectorId, seed.ClassA, Day, Day));
        Assert.Equal(HttpStatusCode.Created, granted.StatusCode);
        var scopeId = (await granted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await Authorize(client, inspectorEmail, seed.Password);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/reports/{draft.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/reports/{draft.Id}/trace")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/reports/{draft.Id}/csv")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/reports/{draft.Id}/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync($"/api/reports/{Guid.NewGuid()}/csv")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/recomputations",
                recomputeRequest)).StatusCode);
        await Authorize(client, seed.Email, seed.Password);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.DeleteAsync($"/api/admin/reports/{draft.Id}/inspector-scopes/{scopeId}")).StatusCode);
        await Authorize(client, inspectorEmail, seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync($"/api/reports/{draft.Id}/pdf")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            await db.InspectorGrants.Where(x => x.UserId == inspectorId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiresOn, ExpiredGrantExpiresOn()));
        }
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync($"/api/reports/{draft.Id}/csv")).StatusCode);
    }

    [PostgresFact]
    public async Task MonthlyReviewBlockers_JwtActorIdentityTwoAdmins_LocationHeadersAndInspectorScopeRules()
    {
        using var factory = new MigratedFactory(new Barrier());
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        await AppendCompleteServing(factory, seed, seed.NutrientVersionId);

        Guid admin1Id;
        Guid admin2Id;
        string admin2Email = "admin2-" + Guid.NewGuid().ToString("N") + "@test.local";
        Guid inspectorId;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            admin1Id = (await users.FindByEmailAsync(seed.Email))!.Id;
            var admin2 = new ApplicationUser { FullName = "Admin Two", UserName = admin2Email, Email = admin2Email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(admin2, seed.Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(admin2, RoleNames.Admin)).Succeeded);
            admin2Id = admin2.Id;
            var inspectorEmail = "insp-" + Guid.NewGuid().ToString("N") + "@test.local";
            var inspector = new ApplicationUser { FullName = "Inspector", UserName = inspectorEmail, Email = inspectorEmail, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(inspector, seed.Password)).Succeeded);
            inspectorId = inspector.Id;
            db.InspectorGrants.Add(new InspectorGrant { UserId = inspectorId, ExpiresOn = ActiveGrantExpiresOn(), GrantedById = admin1Id });
            await db.SaveChangesAsync();
        }

        await Authorize(client, seed.Email, seed.Password);
        var draft = await CreateMonthlyDraft(client, factory, seed);

        // Unapproved draft cannot receive an inspector scope.
        var grantOnDraft = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/inspector-scopes",
            new MonthlyReportReadEndpoints.InspectorScopeRequest(inspectorId, seed.ClassA, Day, Day));
        Assert.Equal(HttpStatusCode.Conflict, grantOnDraft.StatusCode);
        Assert.Contains("REPORT_NOT_APPROVED", await grantOnDraft.Content.ReadAsStringAsync());

        // Admin 2 rejects, Admin 1 creates a new serving + revises, Admin 2 approves.
        await Authorize(client, admin2Email, seed.Password);
        var rejectRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/reject",
            new MonthlyReportRejectRequest(1, draft.InputsHash, "Reject by admin2"));
        Assert.Equal(HttpStatusCode.OK, rejectRes.StatusCode);

        await AppendCompleteServing(factory, seed, seed.NutrientVersionId, 3);
        await Authorize(client, seed.Email, seed.Password);
        var revRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/revisions",
            new MonthlyReportRevisionRequest(1, draft.InputsHash));
        Assert.Equal(HttpStatusCode.Created, revRes.StatusCode);
        var rev = (await revRes.Content.ReadFromJsonAsync<MonthlyReportView>())!;

        await Authorize(client, admin2Email, seed.Password);
        var approveRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
            new MonthlyReportApproveRequest(2, rev.InputsHash, "Approve by admin2"));
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);
        Assert.Contains("no-store", approveRes.Headers.CacheControl?.ToString() ?? "");
        Assert.Equal("nosniff", Assert.Single(approveRes.Headers.GetValues("X-Content-Type-Options")));
        var approved = (await approveRes.Content.ReadFromJsonAsync<MonthlyReportApprovedView>())!;
        Assert.Equal(admin2Id.ToString(), approved.Document.ApprovedByUserId);

        // Duplicate active inspector scope is rejected with 409.
        var firstGrant = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/inspector-scopes",
            new MonthlyReportReadEndpoints.InspectorScopeRequest(inspectorId, seed.ClassA, Day, Day));
        Assert.Equal(HttpStatusCode.Created, firstGrant.StatusCode);
        var dupGrant = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/inspector-scopes",
            new MonthlyReportReadEndpoints.InspectorScopeRequest(inspectorId, seed.ClassA, Day, Day));
        Assert.Equal(HttpStatusCode.Conflict, dupGrant.StatusCode);
        Assert.Contains("INSPECTOR_SCOPE_ALREADY_ACTIVE", await dupGrant.Content.ReadAsStringAsync());

        // Admin 1 recomputes; Location points to existing GET route and returns 200 with no-store/nosniff.
        await Authorize(client, seed.Email, seed.Password);
        var recomputeRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/recomputations",
            new MonthlyReportRecomputeRequest(2, approved.ApprovedHash,
                new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.FromHours(7)),
                DateTimeOffset.UtcNow, "Recompute by admin1"));
        Assert.Equal(HttpStatusCode.Created, recomputeRes.StatusCode);
        var recomputed = (await recomputeRes.Content.ReadFromJsonAsync<MonthlyReportRecomputedView>())!;
        Assert.Equal(admin1Id.ToString(), recomputed.Document.RecomputedByUserId);
        Assert.Equal(admin2Id.ToString(), recomputed.Document.ApprovedByUserId);
        Assert.Equal($"/api/reports/{draft.Id}?view=recomputed&artifactId={recomputed.Document.ArtifactId:D}",
            recomputeRes.Headers.Location?.ToString());

        foreach (var path in new[]
        {
            recomputeRes.Headers.Location!.ToString(),
            $"/api/reports/{draft.Id}/trace",
            $"/api/reports/{draft.Id}/csv?view=recomputed&artifactId={recomputed.Document.ArtifactId:D}",
            $"/api/reports/{draft.Id}/pdf?view=recomputed&artifactId={recomputed.Document.ArtifactId:D}"
        })
        {
            var res = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Contains("no-store", res.Headers.CacheControl?.ToString() ?? "");
            Assert.Equal("nosniff", Assert.Single(res.Headers.GetValues("X-Content-Type-Options")));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var reportRow = await db.MonthlyReports.AsNoTracking().SingleAsync(x => x.Id == draft.Id);
            var rejectEvent = await db.MonthlyReportDraftEvents.AsNoTracking().SingleAsync(x => x.MonthlyReportId == draft.Id);
            var approvalRow = await db.MonthlyReportApprovals.AsNoTracking().SingleAsync(x => x.MonthlyReportId == draft.Id);
            var recomputeRow = await db.MonthlyReportRecomputations.AsNoTracking().SingleAsync(x => x.Id == recomputed.Document.ArtifactId);
            Assert.Equal(admin1Id.ToString(), reportRow.CreatedByUserId);
            Assert.Equal(admin2Id.ToString(), rejectEvent.ActorUserId);
            Assert.Equal(admin2Id.ToString(), approvalRow.ApprovedByUserId);
            Assert.Equal(admin1Id.ToString(), recomputeRow.ActorUserId);
            Assert.DoesNotContain("\"ApprovedByUserId\":\"admin\"", approvalRow.CanonicalPayloadJson);
            Assert.Equal(approvalRow.ApprovedHash, MonthlyReportCalculator.Hash(approvalRow.CanonicalPayloadJson));
        }
    }

    [PostgresFact]
    public async Task MonthlyReviewBlockers_AmendmentRepinServingV2_UnblocksApprovalAndPreservesV1()
    {
        using var factory = new MigratedFactory(new Barrier());
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);

        Guid settlementB1;
        string token1;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var settlements = await db.PortionSettlements.AsNoTracking().Where(x => x.MealDayId == seed.DayId).ToListAsync();
            settlementB1 = Assert.Single(settlements, x => x.ClassId == seed.ClassB).Id;
            var ids = settlements.Where(x => x.ClassId.HasValue).GroupBy(x => x.ClassId!.Value)
                .OrderBy(x => x.Key).Select(x => x.OrderByDescending(s => s.Version).First().Id.ToString("N"));
            token1 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{seed.DayId:N}:{string.Join(":", ids)}")));
            db.MenuItems.Add(new MenuItem { MenuVersionId = seed.MenuVersionId, RecipeVersionId = seed.PlannedRecipeId });
            db.MenuTransitions.Add(new MenuTransition { MenuVersionId = seed.MenuVersionId, Sequence = 1, State = "published" });
            db.SettlementAcknowledgements.Add(new SettlementAcknowledgement
            {
                MealDayId = seed.DayId, SnapshotToken = token1, AcknowledgedBy = "kitchen",
                PortionsCount = settlements.Sum(x => x.Count)
            });
            await db.SaveChangesAsync();
        }

        await Authorize(client, seed.KitchenEmail, seed.Password);
        var ingredients = new List<IngredientUseInput>
        {
            new(seed.IngredientId, seed.NutrientVersionId, 1000m, "g", "gross",
                [new(seed.SourceV1, 600m, "g"), new(seed.Source2, 400m, "g")], null)
        };
        var dishes = new List<ServedDishInput> { new(seed.PlannedRecipeId, seed.PlannedRecipeId, 5, null, ingredients) };
        var v1Res = await client.PostAsJsonAsync("/api/kitchen/servings",
            new CreateServingRequest(Guid.NewGuid(), seed.DayId, seed.ClassB, seed.MenuVersionId, settlementB1, token1, dishes, CookedPortions: 5, MealServedPortions: 5));
        Assert.Equal(HttpStatusCode.Created, v1Res.StatusCode);
        var v1 = (await v1Res.Content.ReadFromJsonAsync<ServingResponse>())!;

        // Portion amendment creates Settlement V2 and Kitchen acknowledges token2.
        Guid settlementB2;
        string token2;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var stB2 = new PortionSettlement
            {
                MealDayId = seed.DayId, ClassId = seed.ClassB, Version = 2, Count = 6,
                SettledBy = "amendment", SettledAt = At.AddMinutes(5), SupersedesId = settlementB1, Reason = "Late student"
            };
            db.PortionSettlements.Add(stB2);
            await db.SaveChangesAsync();
            settlementB2 = stB2.Id;
            var settlements = await db.PortionSettlements.AsNoTracking().Where(x => x.MealDayId == seed.DayId).ToListAsync();
            var ids = settlements.Where(x => x.ClassId.HasValue).GroupBy(x => x.ClassId!.Value)
                .OrderBy(x => x.Key).Select(x => x.OrderByDescending(s => s.Version).First().Id.ToString("N"));
            token2 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{seed.DayId:N}:{string.Join(":", ids)}")));
            db.SettlementAcknowledgements.Add(new SettlementAcknowledgement
            {
                MealDayId = seed.DayId, SnapshotToken = token2, AcknowledgedBy = "kitchen",
                PortionsCount = settlements.GroupBy(x => x.ClassId).Sum(g => g.OrderByDescending(x => x.Version).First().Count)
            });
            await db.SaveChangesAsync();
        }

        // Draft detects stale pin and Approve fails explicitly with 422 REPORT_SETTLEMENT_STALE.
        await Authorize(client, seed.Email, seed.Password);
        var mealType = await GetMealType(factory, seed.DayId);
        var draftRes = await client.PostAsJsonAsync("/api/admin/reports/drafts",
            new MonthlyReportCreateRequest(Day, Day, [seed.ClassB], [mealType], Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, draftRes.StatusCode);
        var draft = (await draftRes.Content.ReadFromJsonAsync<MonthlyReportView>())!;
        Assert.Contains(draft.Payload.Issues, x => x.Code == "STALE_PINNED_SETTLEMENT");
        var staleApprove = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
            new MonthlyReportApproveRequest(1, draft.InputsHash, "Attempt before repin"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, staleApprove.StatusCode);
        Assert.Contains("REPORT_SETTLEMENT_STALE", await staleApprove.Content.ReadAsStringAsync());

        // Kitchen creates Serving V2 explicitly re-pinned to Settlement V2 + token2.
        await Authorize(client, seed.KitchenEmail, seed.Password);
        var v2Dishes = new List<ServedDishInput> { new(seed.PlannedRecipeId, seed.PlannedRecipeId, 6, null, ingredients) };
        var v2Res = await client.PostAsJsonAsync($"/api/kitchen/servings/{v1.Id}/versions",
            new CreateServingVersionRequest(1, "Acknowledge settlement v2", v2Dishes, settlementB2, token2, CookedPortions: 6, MealServedPortions: 6));
        Assert.Equal(HttpStatusCode.Created, v2Res.StatusCode);

        // Admin revises draft and approves cleanly; V1 remains immutable with settlementB1/token1.
        await Authorize(client, seed.Email, seed.Password);
        var revisedRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/revisions",
            new MonthlyReportRevisionRequest(1, draft.InputsHash));
        Assert.Equal(HttpStatusCode.Created, revisedRes.StatusCode);
        var revised = (await revisedRes.Content.ReadFromJsonAsync<MonthlyReportView>())!;
        Assert.Equal("COMPLETE", revised.Payload.CompletenessStatus);
        var approvedRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
            new MonthlyReportApproveRequest(2, revised.InputsHash, "Approved after repin"));
        Assert.Equal(HttpStatusCode.OK, approvedRes.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var versions = await db.ServingVersions.AsNoTracking().Where(x => x.ServingId == v1.Id).OrderBy(x => x.Version).ToListAsync();
            Assert.Equal(2, versions.Count);
            Assert.Equal(settlementB1, versions[0].SettlementId);
            Assert.Equal(token1, versions[0].SnapshotToken);
            Assert.Equal(settlementB2, versions[1].SettlementId);
            Assert.Equal(token2, versions[1].SnapshotToken);
        }
    }

    [PostgresFact]
    public async Task MonthlyReviewBlockers_ConcurrentDuplicateScopeApproval_UnscopedWritesAndDraftDeleteTrigger()
    {
        var barrier = new Barrier();
        using var factory = new MigratedFactory(barrier);
        using var client1 = factory.CreateClient();
        using var client2 = factory.CreateClient();
        var seed = await SeedAsync(factory);
        await AppendCompleteServing(factory, seed, seed.NutrientVersionId);
        await Authorize(client1, seed.Email, seed.Password);
        await Authorize(client2, seed.Email, seed.Password);

        // Two distinct drafts with the SAME ScopeHash.
        var draft1 = await CreateMonthlyDraft(client1, factory, seed);
        var draft2 = await CreateMonthlyDraft(client2, factory, seed);
        Assert.NotEqual(draft1.Id, draft2.Id);

        // Concurrent approval of both drafts: exactly one succeeds (200), the other returns 409 SCOPE_ALREADY_APPROVED.
        var t1 = client1.PostAsJsonAsync($"/api/admin/reports/{draft1.Id}/approve",
            new MonthlyReportApproveRequest(1, draft1.InputsHash, "Concurrent 1"));
        var t2 = client2.PostAsJsonAsync($"/api/admin/reports/{draft2.Id}/approve",
            new MonthlyReportApproveRequest(1, draft2.InputsHash, "Concurrent 2"));
        var results = await Task.WhenAll(t1, t2);
        var statuses = results.Select(r => r.StatusCode).OrderBy(x => x).ToArray();
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, statuses);
        var conflictResponse = results.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("SCOPE_ALREADY_APPROVED", await conflictResponse.Content.ReadAsStringAsync());

        // Verify DB has only 1 APPROVED report for this ScopeHash, and verify triggers (DELETE DRAFT works; draft history immutable).
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var approvedId = (await db.MonthlyReports.AsNoTracking().SingleAsync(x => x.State == "APPROVED" && (x.Id == draft1.Id || x.Id == draft2.Id))).Id;
            var scopeHash = (await db.MonthlyReports.AsNoTracking().SingleAsync(x => x.Id == approvedId)).ScopeHash;
            Assert.Equal(1, await db.MonthlyReports.AsNoTracking().CountAsync(x => x.ScopeHash == scopeHash && x.State == "APPROVED"));

            // Standalone DRAFT row in MonthlyReports can actually be deleted (BEFORE DELETE returns OLD).
            var standaloneDraft = new MonthlyReport { ScopeJson = "{}", ScopeHash = new string('f', 64), CreatedByUserId = "test" };
            db.MonthlyReports.Add(standaloneDraft);
            await db.SaveChangesAsync();
            var deletedRows = await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"MonthlyReports\" WHERE \"Id\" = {standaloneDraft.Id}");
            Assert.Equal(1, deletedRows);

            // APPROVED row and draft version rows remain protected by DB immutability triggers (23514).
            await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"MonthlyReports\" WHERE \"Id\" = {approvedId}"));
            await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"MonthlyReportDraftVersions\" SET \"NutritionStatus\" = 'TAMPERED' WHERE \"MonthlyReportId\" = {approvedId}"));
        }

        // Unscoped write (unrelated MealDay on another date) is NOT blocked while ApproveAsync is paused in-flight.
        var otherDay = new MealDay { Date = Day.AddDays(5), MealType = "Dinner-" + Guid.NewGuid().ToString("N"), SchoolYear = "2026-2027" };
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var stB = new PortionSettlement { MealDayId = otherDay.Id, ClassId = seed.ClassB, Version = 1, Count = 5, SettledBy = "admin", SettledAt = At };
            var sv = new Serving { MealDayId = otherDay.Id, ClassId = seed.ClassB };
            var sv1 = new ServingVersion { ServingId = sv.Id, Version = 1, MenuVersionId = seed.MenuVersionId, SettlementId = stB.Id, SnapshotToken = new string('D', 64), ResponsibleStaffId = "staff" };
            var dish = new ServedDish { ServingVersionId = sv1.Id, PlannedRecipeVersionId = seed.PlannedRecipeId, ActualRecipeVersionId = seed.PlannedRecipeId, ServedPortions = 5 };
            var use = new IngredientUse { ServedDishId = dish.Id, IngredientId = seed.IngredientId, NutrientVersionId = seed.NutrientVersionId, Quantity = 100, Unit = "g", WeightBasis = "gross" };
            var alloc = new SourceAllocation { IngredientUseId = use.Id, SourceEntryVersionId = seed.SourceV1, Quantity = 100, Unit = "g" };
            db.AddRange(otherDay, stB, sv, sv1, dish, use, alloc);
            await db.SaveChangesAsync();
        }
        var otherDraftRes = await client1.PostAsJsonAsync("/api/admin/reports/drafts",
            new MonthlyReportCreateRequest(otherDay.Date, otherDay.Date, [seed.ClassB], [otherDay.MealType], Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, otherDraftRes.StatusCode);
        var otherDraft = (await otherDraftRes.Content.ReadFromJsonAsync<MonthlyReportView>())!;

        barrier.Arm();
        var inFlightApprove = client1.PostAsJsonAsync($"/api/admin/reports/{otherDraft.Id}/approve",
            new MonthlyReportApproveRequest(1, otherDraft.InputsHash, "Scoped lock test"));
        await barrier.Seen.WaitAsync(TimeSpan.FromSeconds(30));
        try
        {
            // Unrelated write on seed.DayId / seed.ClassA MUST NOT block while otherDay is being approved!
            var unscopedWrite = Task.Run(() => AppendCompleteServing(factory, seed, seed.NutrientVersionId, 3));
            await unscopedWrite.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(unscopedWrite.IsCompletedSuccessfully);
        }
        finally { barrier.Release(); }
        Assert.Equal(HttpStatusCode.OK, (await inFlightApprove.WaitAsync(TimeSpan.FromSeconds(30))).StatusCode);
    }

    [PostgresFact]
    public async Task MonthlyReviewBlockers_MultiDateTemporalRecompute_UtcPlus7AndExports()
    {
        using var factory = new MigratedFactory(new Barrier());
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        var nov1 = new DateOnly(2026, 11, 1);
        var nov20 = new DateOnly(2026, 11, 20);
        var mealType = "TemporalLunch-" + Guid.NewGuid().ToString("N");
        Guid nutV1Id;
        Guid nutV2Id;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var ing = new Ingredient { Name = "TemporalIng-" + Guid.NewGuid().ToString("N"), Unit = "g" };
            var nutV1 = new IngredientVersion
            {
                IngredientId = ing.Id, Version = 1, EnergyKcalPer100G = 100, ProteinGPer100G = 10, FatGPer100G = 2, CarbGPer100G = 20, EdibleFraction = 1,
                EffectiveFrom = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime(),
                EffectiveTo = new DateTimeOffset(2026, 11, 15, 0, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime(),
                RecordedAt = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime()
            };
            var nutV2 = new IngredientVersion
            {
                IngredientId = ing.Id, Version = 2, EnergyKcalPer100G = 200, ProteinGPer100G = 20, FatGPer100G = 4, CarbGPer100G = 40, EdibleFraction = 1,
                EffectiveFrom = new DateTimeOffset(2026, 11, 15, 0, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime(),
                EffectiveTo = null,
                RecordedAt = new DateTimeOffset(2026, 11, 14, 0, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime()
            };
            nutV1Id = nutV1.Id;
            nutV2Id = nutV2.Id;
            var sup = new Supplier();
            var sr = new SupplierRevision { SupplierId = sup.Id, Version = 1, Name = "Temporal Farm", RecordedAt = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime() };
            var se1 = new IngredientSourceEntry { IngredientId = ing.Id };
            var se2 = new IngredientSourceEntry { IngredientId = ing.Id };
            var sev1 = new IngredientSourceEntryVersion { SourceEntryId = se1.Id, Version = 1, SupplierRevisionId = sr.Id, ReferenceDate = nov1, Quantity = 100, Unit = "g", LotRef = "LOT-NOV01", RecordedAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime() };
            var sev2 = new IngredientSourceEntryVersion { SourceEntryId = se2.Id, Version = 1, SupplierRevisionId = sr.Id, ReferenceDate = nov20, Quantity = 100, Unit = "g", LotRef = "LOT-NOV20", RecordedAt = new DateTimeOffset(2026, 11, 20, 0, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime() };

            var day1 = new MealDay { Date = nov1, MealType = mealType, SchoolYear = "2026-2027" };
            var st1 = new PortionSettlement { MealDayId = day1.Id, ClassId = seed.ClassB, Version = 1, Count = 5, SettledBy = "admin", SettledAt = new DateTimeOffset(2026, 11, 1, 7, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime() };
            var s1 = new Serving { MealDayId = day1.Id, ClassId = seed.ClassB };
            var sv1 = new ServingVersion { ServingId = s1.Id, Version = 1, MenuVersionId = seed.MenuVersionId, SettlementId = st1.Id, SnapshotToken = new string('E', 64), ResponsibleStaffId = "staff", RecordedAt = new DateTimeOffset(2026, 11, 1, 11, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime() };
            var d1 = new ServedDish { ServingVersionId = sv1.Id, PlannedRecipeVersionId = seed.PlannedRecipeId, ActualRecipeVersionId = seed.PlannedRecipeId, ServedPortions = 5 };
            var u1 = new IngredientUse { ServedDishId = d1.Id, IngredientId = ing.Id, NutrientVersionId = nutV1.Id, Quantity = 100, Unit = "g", WeightBasis = "gross" };
            var a1 = new SourceAllocation { IngredientUseId = u1.Id, SourceEntryVersionId = sev1.Id, Quantity = 100, Unit = "g" };

            var day2 = new MealDay { Date = nov20, MealType = mealType, SchoolYear = "2026-2027" };
            var st2 = new PortionSettlement { MealDayId = day2.Id, ClassId = seed.ClassB, Version = 1, Count = 5, SettledBy = "admin", SettledAt = new DateTimeOffset(2026, 11, 20, 7, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime() };
            var s2 = new Serving { MealDayId = day2.Id, ClassId = seed.ClassB };
            var sv2 = new ServingVersion { ServingId = s2.Id, Version = 1, MenuVersionId = seed.MenuVersionId, SettlementId = st2.Id, SnapshotToken = new string('F', 64), ResponsibleStaffId = "staff", RecordedAt = new DateTimeOffset(2026, 11, 20, 11, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime() };
            var d2 = new ServedDish { ServingVersionId = sv2.Id, PlannedRecipeVersionId = seed.PlannedRecipeId, ActualRecipeVersionId = seed.PlannedRecipeId, ServedPortions = 5 };
            var u2 = new IngredientUse { ServedDishId = d2.Id, IngredientId = ing.Id, NutrientVersionId = nutV2.Id, Quantity = 100, Unit = "g", WeightBasis = "gross" };
            var a2 = new SourceAllocation { IngredientUseId = u2.Id, SourceEntryVersionId = sev2.Id, Quantity = 100, Unit = "g" };

            db.AddRange(sup, sr, ing, nutV1, nutV2, se1, se2, sev1, sev2, day1, st1, s1, sv1, d1, u1, a1, day2, st2, s2, sv2, d2, u2, a2);
            await db.SaveChangesAsync();
        }

        await Authorize(client, seed.Email, seed.Password);
        var draftRes = await client.PostAsJsonAsync("/api/admin/reports/drafts",
            new MonthlyReportCreateRequest(nov1, nov20, [seed.ClassB], [mealType], Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, draftRes.StatusCode);
        var draft = (await draftRes.Content.ReadFromJsonAsync<MonthlyReportView>())!;
        Assert.Equal("COMPLETE", draft.Payload.CompletenessStatus);
        var approvedRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
            new MonthlyReportApproveRequest(1, draft.InputsHash, "Approve multi-date"));
        Assert.Equal(HttpStatusCode.OK, approvedRes.StatusCode);
        var approved = (await approvedRes.Content.ReadFromJsonAsync<MonthlyReportApprovedView>())!;

        var recomputeUrl = $"/api/admin/reports/{draft.Id}/recomputations";
        var knownAt = new DateTimeOffset(2026, 11, 21, 10, 0, 0, TimeSpan.FromHours(7));
        var beforeLastMeal = new MonthlyReportRecomputeRequest(1, approved.ApprovedHash,
            new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.FromHours(7)), knownAt,
            "Mid-month scope must fail closed");
        async Task AssertRejectedWithoutArtifact(MonthlyReportRecomputeRequest request)
        {
            var response = await client.PostAsJsonAsync(recomputeUrl, request);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("HISTORICAL_INPUTS_INCOMPLETE", body.GetProperty("code").GetString());
            using var verifyScope = factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            Assert.Equal(0, await verifyDb.MonthlyReportRecomputations.CountAsync(x => x.MonthlyReportId == draft.Id));
        }

        Assert.Equal(new[] { nov1, nov20 }, approved.Document.Payload.Projection.Meals.Select(x => x.Date).Order().ToArray());
        await AssertRejectedWithoutArtifact(beforeLastMeal);

        // A current temporal read now omits Nov 20, but the approved projection still requires it.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            await db.MealDays.Where(x => x.Date == nov20 && x.MealType == mealType)
                .ExecuteUpdateAsync(x => x.SetProperty(day => day.IsCancelled, true));
            var current = await scope.ServiceProvider.GetRequiredService<IReportDraftReadRepository>()
                .ReadAsync(approved.Document.Payload.Projection.Scope, CancellationToken.None);
            Assert.Equal(new[] { nov1 }, current.Days.Select(x => x.Date).ToArray());
            Assert.DoesNotContain(current.Servings, x => x.MealDayId == approved.Document.Payload.Projection.Meals
                .Single(m => m.Date == nov20).MealDayId);
        }
        await AssertRejectedWithoutArtifact(beforeLastMeal with
        {
            ValidAt = new DateTimeOffset(2026, 11, 19, 23, 59, 0, TimeSpan.FromHours(7))
        });
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            await db.MealDays.Where(x => x.Date == nov20 && x.MealType == mealType)
                .ExecuteUpdateAsync(x => x.SetProperty(day => day.IsCancelled, false));
        }

        // 02:00 UTC+7 on 2026-11-20 is 2026-11-19T19:00:00Z (previous UTC day).
        // Must NOT fail with HISTORICAL_SOURCE_NOT_VALID_AT, and must pick nutV1 for Nov 1 and nutV2 for Nov 20.
        var validAt = new DateTimeOffset(2026, 11, 20, 2, 0, 0, TimeSpan.FromHours(7));
        var recomputeRes = await client.PostAsJsonAsync(recomputeUrl,
            new MonthlyReportRecomputeRequest(1, approved.ApprovedHash, validAt, knownAt, "UTC+7 multi-date check"));
        Assert.Equal(HttpStatusCode.Created, recomputeRes.StatusCode);
        var recomputed = (await recomputeRes.Content.ReadFromJsonAsync<MonthlyReportRecomputedView>())!;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            Assert.Equal(1, await db.MonthlyReportRecomputations.CountAsync(x => x.MonthlyReportId == draft.Id));
        }
        var m1 = recomputed.Document.Payload.Projection.Meals.Single(m => m.Date == nov1);
        var m2 = recomputed.Document.Payload.Projection.Meals.Single(m => m.Date == nov20);
        Assert.Equal(nutV1Id, m1.Serving!.Dishes[0].IngredientUses[0].NutrientVersionId);
        Assert.Equal(nutV2Id, m2.Serving!.Dishes[0].IngredientUses[0].NutrientVersionId);
        Assert.Equal(300m, recomputed.Document.Payload.Totals.Kcal.UnroundedTotalIfKnown);

        var csv = Encoding.UTF8.GetString(await client.GetByteArrayAsync(
            $"/api/reports/{draft.Id}/csv?view=recomputed&artifactId={recomputed.Document.ArtifactId:D}"));
        Assert.Contains("NUTRIENT_DELTA", csv);
        Assert.Contains("UTC+7 multi-date check", csv);
        Assert.Contains("LOT-NOV01", csv);
        Assert.Contains("LOT-NOV20", csv);
        Assert.Contains(nutV1Id.ToString(), csv);
        Assert.Contains(nutV2Id.ToString(), csv);

        var pdf = await client.GetByteArrayAsync(
            $"/api/reports/{draft.Id}/pdf?view=recomputed&artifactId={recomputed.Document.ArtifactId:D}");
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf[..5]));
    }

    [PostgresFact]
    public async Task HistoricalSourceRevision_ChoosesNewestKnownRevisionValidForMealDate()
    {
        using var factory = new MigratedFactory(new Barrier());
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        await AppendCompleteServing(factory, seed, seed.NutrientVersionId);
        await Authorize(client, seed.Email, seed.Password);
        var draft = await CreateMonthlyDraft(client, factory, seed);
        var approvedResponse = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
            new MonthlyReportApproveRequest(1, draft.InputsHash, "Source revision baseline"));
        Assert.Equal(HttpStatusCode.OK, approvedResponse.StatusCode);
        var approved = (await approvedResponse.Content.ReadFromJsonAsync<MonthlyReportApprovedView>())!;
        Guid newerId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var newer = new IngredientSourceEntryVersion
            {
                SourceEntryId = seed.SourceEntryId, Version = 2, PriorVersionId = seed.SourceV1,
                SupplierRevisionId = seed.SupplierV1, ReferenceDate = Day.AddDays(1),
                Quantity = 600, Unit = "g", LotRef = "FUTURE-RECEIPT",
                Reason = "Corrected receipt date", RecordedAt = At.AddDays(2)
            };
            newerId = newer.Id;
            db.IngredientSourceEntryVersions.Add(newer);
            await db.SaveChangesAsync();
        }
        var validAt = new DateTimeOffset(2026, 12, 1, 23, 0, 0, TimeSpan.FromHours(7));
        var knownAt = DateTimeOffset.UtcNow;
        var response = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/recomputations",
            new MonthlyReportRecomputeRequest(1, approved.ApprovedHash, validAt, knownAt,
                "Historical source selection"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var recomputed = (await response.Content.ReadFromJsonAsync<MonthlyReportRecomputedView>())!;
        var allocations = recomputed.Document.Payload.Projection.Meals.Single().Serving!.Dishes
            .SelectMany(x => x.IngredientUses).SelectMany(x => x.Allocations).ToArray();
        Assert.Contains(allocations, x => x.SourceEntryVersionId == seed.SourceV1 &&
            x.Source?.LotRef == "L1");
        Assert.DoesNotContain(allocations, x => x.SourceEntryVersionId == newerId);
        Assert.DoesNotContain(recomputed.Document.Payload.Projection.Meals.Single().Serving!.Dishes
            .SelectMany(x => x.IngredientUses).SelectMany(x => x.Allocations),
            x => x.Source?.LotRef == "FUTURE-RECEIPT");
    }

    [PostgresFact]
    public async Task MonthlyAcceptanceDryRun_ExactRecompute100To110Over1000gAndSupplierContactRedaction()
    {
        using var factory = new MigratedFactory(new Barrier());
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        const string secretContact = "0901-SECRET-CONTACT";
        Guid inspectorId;
        Guid supplierWithContactId;
        Guid sourceWithContactId;
        var inspectorEmail = "inspector-redact-" + Guid.NewGuid().ToString("N") + "@test.local";

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = (await manager.FindByEmailAsync(seed.Email))!;
            var inspector = new ApplicationUser { FullName = "Inspector Redact", UserName = inspectorEmail,
                Email = inspectorEmail, EmailConfirmed = true };
            Assert.True((await manager.CreateAsync(inspector, seed.Password)).Succeeded);
            inspectorId = inspector.Id;
            db.InspectorGrants.Add(new InspectorGrant { UserId = inspectorId,
                ExpiresOn = ActiveGrantExpiresOn(), GrantedById = admin.Id });

            var supplierWithContact = new SupplierRevision
            {
                SupplierId = seed.SupplierId, Version = 2, PriorVersionId = seed.SupplierV1,
                Name = "Contacted Farm", Reference = "ref-contact", Contact = secretContact,
                RecordedAt = At.AddMinutes(-30)
            };
            supplierWithContactId = supplierWithContact.Id;
            var sourceWithContact = new IngredientSourceEntryVersion
            {
                SourceEntryId = seed.SourceEntryId, Version = 2, PriorVersionId = seed.SourceV1,
                SupplierRevisionId = supplierWithContact.Id, ReferenceDate = Day,
                Quantity = 600, Unit = "g", DeliveryRef = "D1-C", LotRef = "L1-C",
                RecordedAt = At.AddMinutes(-20)
            };
            sourceWithContactId = sourceWithContact.Id;
            var v2 = new ServingVersion
            {
                ServingId = seed.ServingId, Version = 2, PriorVersionId = seed.ServingV1,
                MenuVersionId = seed.MenuVersionId, SettlementId = seed.SettlementV1,
                SnapshotToken = new string('C', 64), ResponsibleStaffId = "staff-text",
                CorrectionReason = "1000g complete serving with supplier contact",
                RecordedAt = At.AddMinutes(-10)
            };
            var dish = new ServedDish
            {
                ServingVersionId = v2.Id, PlannedRecipeVersionId = seed.PlannedRecipeId,
                ActualRecipeVersionId = seed.ActualRecipeId, ServedPortions = 20
            };
            var use = new IngredientUse
            {
                ServedDishId = dish.Id, IngredientId = seed.IngredientId,
                NutrientVersionId = seed.NutrientVersionId, Quantity = 1000m, Unit = "g", WeightBasis = "gross"
            };
            db.AddRange(supplierWithContact, sourceWithContact, v2, dish, use,
                new SourceAllocation { IngredientUseId = use.Id, SourceEntryVersionId = sourceWithContact.Id, Quantity = 600m, Unit = "g" },
                new SourceAllocation { IngredientUseId = use.Id, SourceEntryVersionId = seed.Source2, Quantity = 400m, Unit = "g" });
            await db.SaveChangesAsync();
        }

        await Authorize(client, seed.Email, seed.Password);
        var draft = await CreateMonthlyDraft(client, factory, seed);
        Assert.Equal("COMPLETE", draft.Payload.CompletenessStatus);
        Assert.Equal(1000m, draft.Payload.Totals.Kcal.UnroundedTotalIfKnown);
        var approveRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
            new MonthlyReportApproveRequest(1, draft.InputsHash, "Approve 1000g baseline"));
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);
        var approved = (await approveRes.Content.ReadFromJsonAsync<MonthlyReportApprovedView>())!;
        Assert.Equal(1000m, approved.Document.Payload.Totals.Kcal.UnroundedTotalIfKnown);
        var approvedBeforeJson = await client.GetStringAsync($"/api/admin/reports/{draft.Id}?view=as-approved");
        Assert.Contains(secretContact, approvedBeforeJson);
        var webJson = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var adminApproved = JsonSerializer.Deserialize<MonthlyReportApprovedView>(approvedBeforeJson, webJson)!;
        var adminUse = Assert.Single(Assert.Single(Assert.Single(adminApproved.Document.Payload.Projection.Meals)
            .Serving!.Dishes).IngredientUses);
        Assert.Equal(seed.IngredientId, adminUse.IngredientId);
        Assert.Equal(1000m, adminUse.Quantity);
        Assert.Equal("g", adminUse.Unit);
        Assert.Equal(2, adminUse.Allocations.Count);
        var adminContacted = Assert.Single(adminUse.Allocations, a => a.SourceEntryVersionId == sourceWithContactId);
        Assert.Equal(600m, adminContacted.Quantity);
        Assert.Equal("g", adminContacted.Unit);
        Assert.Equal(seed.SourceEntryId, adminContacted.Source!.SourceEntryId);
        Assert.Equal(2, adminContacted.Source.Version);
        Assert.Equal(supplierWithContactId, adminContacted.Source.SupplierRevisionId);
        Assert.Equal("Contacted Farm", adminContacted.Source.SupplierName);
        Assert.Equal(secretContact, adminContacted.Source.SupplierContact);
        var adminOther = Assert.Single(adminUse.Allocations, a => a.SourceEntryVersionId == seed.Source2);
        Assert.Equal(400m, adminOther.Quantity);
        Assert.Equal("g", adminOther.Unit);
        Assert.Equal("Other Farm", adminOther.Source!.SupplierName);
        Assert.Null(adminOther.Source.SupplierContact);

        var grantRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/inspector-scopes",
            new MonthlyReportReadEndpoints.InspectorScopeRequest(inspectorId, seed.ClassA, Day, Day));
        Assert.Equal(HttpStatusCode.Created, grantRes.StatusCode);

        await Authorize(client, inspectorEmail, seed.Password);
        var scopedRead = await client.GetAsync($"/api/reports/{draft.Id}");
        Assert.Equal(HttpStatusCode.OK, scopedRead.StatusCode);
        Assert.Contains("no-store", scopedRead.Headers.CacheControl?.ToString() ?? "");
        Assert.Equal("nosniff", Assert.Single(scopedRead.Headers.GetValues("X-Content-Type-Options")));
        var scopedText = await scopedRead.Content.ReadAsStringAsync();
        Assert.DoesNotContain(secretContact, scopedText);
        var scopedReport = JsonSerializer.Deserialize<MonthlyReportReadEndpoints.ScopedMonthlyReportResponse>(
            scopedText, webJson)!;
        Assert.True(scopedReport.Redacted);
        Assert.Equal(1000m, scopedReport.Payload.Totals.Kcal.UnroundedTotalIfKnown);
        var scopedUse = Assert.Single(Assert.Single(Assert.Single(scopedReport.Payload.Projection.Meals)
            .Serving!.Dishes).IngredientUses);
        Assert.Equal(seed.IngredientId, scopedUse.IngredientId);
        Assert.Equal(1000m, scopedUse.Quantity);
        Assert.Equal("g", scopedUse.Unit);
        Assert.Equal(2, scopedUse.Allocations.Count);
        var scopedContacted = Assert.Single(scopedUse.Allocations, a => a.SourceEntryVersionId == sourceWithContactId);
        Assert.Equal(600m, scopedContacted.Quantity);
        Assert.Equal("g", scopedContacted.Unit);
        Assert.Equal(seed.SourceEntryId, scopedContacted.Source!.SourceEntryId);
        Assert.Equal(2, scopedContacted.Source.Version);
        Assert.Equal(supplierWithContactId, scopedContacted.Source.SupplierRevisionId);
        Assert.Equal("Contacted Farm", scopedContacted.Source.SupplierName);
        Assert.Null(scopedContacted.Source.SupplierContact);
        var scopedOther = Assert.Single(scopedUse.Allocations, a => a.SourceEntryVersionId == seed.Source2);
        Assert.Equal(400m, scopedOther.Quantity);
        Assert.Equal("g", scopedOther.Unit);
        Assert.Equal("Other Farm", scopedOther.Source!.SupplierName);
        Assert.Null(scopedOther.Source.SupplierContact);

        var traceRes = await client.GetAsync($"/api/reports/{draft.Id}/trace");
        Assert.Equal(HttpStatusCode.OK, traceRes.StatusCode);
        Assert.Contains("no-store", traceRes.Headers.CacheControl?.ToString() ?? "");
        Assert.Equal("nosniff", Assert.Single(traceRes.Headers.GetValues("X-Content-Type-Options")));
        var traceText = await traceRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain(secretContact, traceText);
        var traceReport = JsonSerializer.Deserialize<MonthlyReportReadEndpoints.ScopedMonthlyReportTraceResponse>(
            traceText, webJson)!;
        var traceUse = Assert.Single(Assert.Single(Assert.Single(traceReport.Projection.Meals)
            .Serving!.Dishes).IngredientUses);
        Assert.Equal(2, traceUse.Allocations.Count);
        var traceContacted = Assert.Single(traceUse.Allocations, a => a.SourceEntryVersionId == sourceWithContactId);
        Assert.Equal(600m, traceContacted.Quantity);
        Assert.Null(traceContacted.Source!.SupplierContact);
        var traceOther = Assert.Single(traceUse.Allocations, a => a.SourceEntryVersionId == seed.Source2);
        Assert.Equal(400m, traceOther.Quantity);
        Assert.Equal("Other Farm", traceOther.Source!.SupplierName);

        var csvRes = await client.GetAsync($"/api/reports/{draft.Id}/csv");
        Assert.Equal(HttpStatusCode.OK, csvRes.StatusCode);
        Assert.Contains("no-store", csvRes.Headers.CacheControl?.ToString() ?? "");
        Assert.Equal("nosniff", Assert.Single(csvRes.Headers.GetValues("X-Content-Type-Options")));
        Assert.DoesNotContain(secretContact, Encoding.UTF8.GetString(await csvRes.Content.ReadAsByteArrayAsync()));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            db.IngredientVersions.Add(new IngredientVersion
            {
                IngredientId = seed.IngredientId, Version = 2,
                EnergyKcalPer100G = 110m, ProteinGPer100G = 10m, FatGPer100G = 5m, CarbGPer100G = 2m,
                EdibleFraction = 1m, EffectiveFrom = At.AddDays(-1),
                SupersedesId = seed.NutrientVersionId
            });
            await db.SaveChangesAsync();
        }

        await Authorize(client, seed.Email, seed.Password);
        var recomputeRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/recomputations",
            new MonthlyReportRecomputeRequest(1, approved.ApprovedHash,
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "Nutrient 100->110 over 1000g"));
        Assert.Equal(HttpStatusCode.Created, recomputeRes.StatusCode);
        var recomputed = (await recomputeRes.Content.ReadFromJsonAsync<MonthlyReportRecomputedView>())!;
        var kcalDelta = Assert.Single(recomputed.Document.Comparison.NutrientDeltas, x => x.Nutrient == "kcal");
        Assert.Equal(1000m, kcalDelta.Approved);
        Assert.Equal(1100m, kcalDelta.Recomputed);
        Assert.Equal(100m, kcalDelta.Delta);
        Assert.Equal(approvedBeforeJson, await client.GetStringAsync($"/api/admin/reports/{draft.Id}?view=as-approved"));
    }

    [PostgresFact]
    public async Task MonthlyExport58Columns_ClassRenameReflectsInCsvAndPdfWithoutMutatingFrozenPayloadOrHash()
    {
        using var factory = new MigratedFactory(new Barrier());
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);
        await AppendCompleteServing(factory, seed, seed.NutrientVersionId);

        string originalClassName;
        string originalIngredientName;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            originalClassName = (await db.Classes.AsNoTracking().SingleAsync(x => x.Id == seed.ClassA)).Name;
            originalIngredientName = (await db.Ingredients.AsNoTracking().SingleAsync(x => x.Id == seed.IngredientId)).Name;
        }

        await Authorize(client, seed.Email, seed.Password);
        var draft = await CreateMonthlyDraft(client, factory, seed);
        var approveRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
            new MonthlyReportApproveRequest(1, draft.InputsHash, "Approve before class rename"));
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);
        var approved = (await approveRes.Content.ReadFromJsonAsync<MonthlyReportApprovedView>())!;
        var approvedBeforeJson = await client.GetStringAsync($"/api/admin/reports/{draft.Id}?view=as-approved");

        var csvBeforeBytes = await client.GetByteArrayAsync($"/api/reports/{draft.Id}/csv");
        Assert.Equal(csvBeforeBytes, await client.GetByteArrayAsync($"/api/reports/{draft.Id}/csv"));
        var csvBefore = MonthlyReportReviewBlockersTests.ParseCsv(csvBeforeBytes);
        var h = csvBefore[0];
        Assert.Equal(58, h.Length);
        Assert.All(csvBefore, r => Assert.Equal(58, r.Length));

        static string Field(string[] headers, string[] row, string name) =>
            row[Array.IndexOf(headers, name)];

        static decimal NumField(string[] headers, string[] row, string name) =>
            decimal.Parse(Field(headers, row, name), System.Globalization.CultureInfo.InvariantCulture);

        var mealBefore = csvBefore.Single(r => Field(h, r, "kind") == "MEAL");
        Assert.Equal(originalClassName, Field(h, mealBefore, "classNameCurrent"));
        Assert.Equal("8", Field(h, mealBefore, "settledPortions"));
        Assert.Equal("", Field(h, mealBefore, "mealLevelServedPortions"));
        Assert.Equal("UNAVAILABLE", Field(h, mealBefore, "mealLevelServedPortionsStatus"));
        Assert.Equal("8", Field(h, mealBefore, "servedDishPortions"));
        Assert.Equal("1", Field(h, mealBefore, "dishCount"));
        Assert.Equal("", Field(h, mealBefore, "quantity"));
        Assert.Equal("", Field(h, mealBefore, "unit"));

        var inputBefore = csvBefore.Single(r => Field(h, r, "kind") == "NUTRIENT_INPUT");
        Assert.Equal(originalIngredientName, Field(h, inputBefore, "ingredientName"));
        Assert.Equal(100m, NumField(h, inputBefore, "kcalPer100G"));

        var tracesBefore = csvBefore.Where(r => Field(h, r, "kind") == "SOURCE_TRACE").ToArray();
        Assert.Equal(2, tracesBefore.Length);
        Assert.Contains(tracesBefore, r => NumField(h, r, "quantity") == 7.5m && Field(h, r, "deliveryRef") == "D1");
        Assert.Contains(tracesBefore, r => NumField(h, r, "quantity") == 5m && Field(h, r, "deliveryRef") == "D2");

        // Rename both ClassA and Ingredient in live DB AFTER approval.
        const string renamedClass = "Lớp Lá 1 (Đổi tên)";
        const string renamedIngredient = "Gạo ST25 (Đổi tên live DB)";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            await db.Classes.Where(x => x.Id == seed.ClassA)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Name, renamedClass));
            await db.Ingredients.Where(x => x.Id == seed.IngredientId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Name, renamedIngredient));
        }

        // Frozen approval JSON, ClassId, ApprovedHash, and audit metadata remain unchanged.
        Assert.Equal(approvedBeforeJson, await client.GetStringAsync($"/api/admin/reports/{draft.Id}?view=as-approved"));
        var approvedAfter = JsonSerializer.Deserialize<MonthlyReportApprovedView>(
            await client.GetStringAsync($"/api/admin/reports/{draft.Id}?view=as-approved"),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(approved.ApprovedHash, approvedAfter.ApprovedHash);
        Assert.Equal(seed.ClassA, Assert.Single(approvedAfter.Document.Payload.Projection.Meals).ClassId);

        // /csv reflects renamed classNameCurrent, keeps snapshot ingredientName (NEVER live Ingredient.Name), and is deterministic.
        var csvAfterBytes = await client.GetByteArrayAsync($"/api/reports/{draft.Id}/csv");
        Assert.Equal(csvAfterBytes, await client.GetByteArrayAsync($"/api/reports/{draft.Id}/csv"));
        var csvAfter = MonthlyReportReviewBlockersTests.ParseCsv(csvAfterBytes);
        var mealAfter = csvAfter.Single(r => Field(h, r, "kind") == "MEAL");
        Assert.Equal(seed.ClassA.ToString(), Field(h, mealAfter, "classId"));
        Assert.Equal(renamedClass, Field(h, mealAfter, "classNameCurrent"));
        var inputAfter = csvAfter.Single(r => Field(h, r, "kind") == "NUTRIENT_INPUT");
        Assert.Equal(renamedClass, Field(h, inputAfter, "classNameCurrent"));
        Assert.Equal(originalIngredientName, Field(h, inputAfter, "ingredientName"));
        Assert.DoesNotContain(renamedIngredient, Encoding.UTF8.GetString(csvAfterBytes));

        // /pdf renders cleanly after rename.
        var pdfAfterBytes = await client.GetByteArrayAsync($"/api/reports/{draft.Id}/pdf");
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfAfterBytes[..5]));
        using (var ms = new MemoryStream(pdfAfterBytes))
        using (var doc = PdfSharp.Pdf.IO.PdfReader.Open(ms, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
            Assert.True(doc.PageCount >= 1);

        // Recompute and verify 58-column RECOMPUTED CSV + PDF.
        var recomputeRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/recomputations",
            new MonthlyReportRecomputeRequest(1, approved.ApprovedHash, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "Post-rename recompute"));
        Assert.Equal(HttpStatusCode.Created, recomputeRes.StatusCode);
        var recomputed = (await recomputeRes.Content.ReadFromJsonAsync<MonthlyReportRecomputedView>())!;
        var recomputedCsvBytes = await client.GetByteArrayAsync(
            $"/api/reports/{draft.Id}/csv?view=recomputed&artifactId={recomputed.Document.ArtifactId:D}");
        var recomputedCsv = MonthlyReportReviewBlockersTests.ParseCsv(recomputedCsvBytes);
        Assert.All(recomputedCsv, r => Assert.Equal(58, r.Length));
        Assert.Contains(recomputedCsv, r => Field(h, r, "kind") == "NUTRIENT_DELTA");
        var recomputedTotal = recomputedCsv.Single(r => Field(h, r, "kind") == "TOTAL");
        Assert.Equal(approved.ApprovedHash, Field(h, recomputedTotal, "approvedHash"));

        var recomputedPdfBytes = await client.GetByteArrayAsync(
            $"/api/reports/{draft.Id}/pdf?view=recomputed&artifactId={recomputed.Document.ArtifactId:D}");
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(recomputedPdfBytes[..5]));
        using (var ms = new MemoryStream(recomputedPdfBytes))
        using (var doc = PdfSharp.Pdf.IO.PdfReader.Open(ms, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
            Assert.True(doc.PageCount >= 1);
    }
}
