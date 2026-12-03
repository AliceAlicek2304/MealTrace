using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Application.Dtos.Meals;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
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
    private sealed class Barrier : DbCommandInterceptor
    {
        private TaskCompletionSource<bool> _seen = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource<bool> _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _armed;
        public void Arm() => _armed = true;
        public Task Seen => _seen.Task;
        public void Release() => _release.TrySetResult(true);
        public override async ValueTask<System.Data.Common.DbDataReader> ReaderExecutedAsync(
            System.Data.Common.DbCommand command, CommandExecutedEventData eventData,
            System.Data.Common.DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (_armed && command.CommandText.Contains("FROM \"Classes\"", StringComparison.Ordinal) &&
                command.Transaction?.IsolationLevel == IsolationLevel.RepeatableRead)
            {
                _armed = false;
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
        Guid SourceV1, Guid Source2, Guid SupplierId, Guid SupplierV1);

    private static async Task AssertUnifiedMigrationsAsync(MealTraceDbContext db)
    {
        var known = db.Database.GetMigrations().OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Contains("20261130192444_ServingGraphIntegrityConstraints", known);
        Assert.Contains("20261202122951_ServingPhotoEvidence", known);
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
            Quantity = 1000, Unit = "g", WeightBasis = "gross" };
        var volume = new IngredientUse { ServedDishId = dish2.Id, IngredientId = volumeIngredient.Id,
            Quantity = 100, Unit = "ml", WeightBasis = "gross", MissingQuantity = 100, MissingReason = "No volume receipt" };
        var a1 = new SourceAllocation { IngredientUseId = use.Id, SourceEntryVersionId = sev1.Id, Quantity = 600, Unit = "g" };
        var a2 = new SourceAllocation { IngredientUseId = use.Id, SourceEntryVersionId = sev2.Id, Quantity = 400, Unit = "g" };
        db.AddRange(serving, v1, dish1, dish2, use, volume, a1, a2);
        await db.SaveChangesAsync();
        return new(admin, teacher, kitchen, parent, password, classA.Id, classB.Id, day.Id, st1.Id,
            v1.Id, serving.Id, mv.Id, plannedV.Id, actualV.Id, ingredient.Id, source1.Id, sev1.Id, sev2.Id, supplier.Id, sr1.Id);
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
                settlementB, token, v1Dishes));
        Assert.Equal(HttpStatusCode.Created, v1Response.StatusCode);
        var v1 = (await v1Response.Content.ReadFromJsonAsync<ServingResponse>())!;
        Assert.Equal(1, v1.Version);

        var v2Dishes = new List<ServedDishInput>
        {
            new(seed.PlannedRecipeId, seed.ActualRecipeId, 5, "Substitution", ingredients)
        };
        var v2Response = await client.PostAsJsonAsync($"/api/kitchen/servings/{v1.Id}/versions",
            new CreateServingVersionRequest(1, "Corrected dish", v2Dishes));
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
}
