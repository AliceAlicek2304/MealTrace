using System.Data;
using System.Data.Common;
using MealTrace.Application;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using MealTrace.Infrastructure;
using MealTrace.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static MealTrace.Api.Tests.AuthenticationTests;

namespace MealTrace.Api.Tests;

public sealed class ActualUseProjectionTests
{
    private sealed class ReadTransactionObserver : DbCommandInterceptor
    {
        public bool SawReadOnly { get; private set; }
        public override async ValueTask<int> NonQueryExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText == "SET TRANSACTION READ ONLY")
            {
                Assert.Equal(IsolationLevel.RepeatableRead, command.Transaction?.IsolationLevel);
                await using var check = command.Connection!.CreateCommand();
                check.Transaction = command.Transaction;
                check.CommandText = "SHOW transaction_read_only";
                Assert.Equal("on", await check.ExecuteScalarAsync(cancellationToken));
                SawReadOnly = true;
            }
            return result;
        }
    }

    private static (ServiceProvider Provider, ReadTransactionObserver Observer) CreatePostgresServices()
    {
        var connection = Environment.GetEnvironmentVariable("MEALTRACE_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Private test connection missing.");
        var expectedDatabase = Environment.GetEnvironmentVariable("MEALTRACE_TEST_DATABASE");
        var expectedUser = Environment.GetEnvironmentVariable("MEALTRACE_TEST_USER");
        var cs = new Npgsql.NpgsqlConnectionStringBuilder(connection);
        if (cs.Host != "127.0.0.1" || cs.Port is <= 0 or 5432 ||
            cs.Database != expectedDatabase || cs.Username != expectedUser ||
            string.IsNullOrWhiteSpace(cs.Password) || string.IsNullOrWhiteSpace(expectedDatabase) ||
            !string.IsNullOrWhiteSpace(cs.SearchPath) || cs.Pooling || cs.SslMode != Npgsql.SslMode.Disable)
            throw new InvalidOperationException("Projection test requires an isolated private PostgreSQL connection.");
        var observer = new ReadTransactionObserver();
        var services = new ServiceCollection();
        services.AddApplication();
        services.AddInfrastructure(connection, true);
        services.RemoveAll<DbContextOptions<MealTraceDbContext>>();
        services.AddDbContext<MealTraceDbContext>(options => options.UseNpgsql(connection).AddInterceptors(observer));
        return (services.BuildServiceProvider(), observer);
    }

    private static (SqliteConnection Connection, ServiceProvider Provider) CreateServices()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var services = new ServiceCollection();
        services.AddApplication();
        services.AddInfrastructure("Host=localhost;Database=unused;Username=unused;Password=unused", true);
        services.RemoveAll<DbContextOptions<MealTraceDbContext>>();
        services.AddDbContext<MealTraceDbContext>(options => options.UseSqlite(connection)
            .ReplaceService<IModelCustomizer, SqliteTestModelCustomizer>());
        return (connection, services.BuildServiceProvider());
    }

    private sealed record Fixture(Guid ServingId, Guid V1, Guid V2, Guid OtherVersion,
        Guid V1Use, Guid OldUse, Guid NewUse, Guid UnpinnedUse, Guid MissingDensityUse,
        Guid WrongOwnerUse, Guid OldPin, Guid NewPin, Guid DishId);

    private static async Task<Fixture> SeedAsync(MealTraceDbContext db, bool ensureCreated = true)
    {
        if (ensureCreated) await db.Database.EnsureCreatedAsync();
        var day = new MealDay { Date = new DateOnly(2026, 12, 1), MealType = "Lunch" };
        var schoolClass = new SchoolClass { Name = "1A", SchoolYear = "2026-2027" };
        var otherClass = new SchoolClass { Name = "1B", SchoolYear = "2026-2027" };
        var menu = new Menu { MealDayId = day.Id };
        var menuVersion = new MenuVersion { MenuId = menu.Id, Version = 1 };
        var settlement = new PortionSettlement { MealDayId = day.Id, ClassId = schoolClass.Id,
            Count = 1, SettledBy = "staff" };
        var recipe = new Recipe { Name = "Dish" };
        var recipeVersion = new RecipeVersion { RecipeId = recipe.Id, Version = 1 };
        var egg = new Ingredient { Name = "Egg", Unit = "g" };
        var milk = new Ingredient { Name = "Milk", Unit = "ml" };
        var old = new IngredientVersion { IngredientId = egg.Id, Version = 1, EnergyKcalPer100G = 100,
            ProteinGPer100G = 10, FatGPer100G = 5, CarbGPer100G = 2 };
        var newer = new IngredientVersion { IngredientId = egg.Id, Version = 2, EnergyKcalPer100G = 110,
            ProteinGPer100G = 10, FatGPer100G = 5, CarbGPer100G = 2 };
        var milkVersion = new IngredientVersion { IngredientId = milk.Id, Version = 1, EnergyKcalPer100G = 60,
            ProteinGPer100G = 3, FatGPer100G = 3, CarbGPer100G = 4, GramsPerMl = null };
        var serving = new Serving { MealDayId = day.Id, ClassId = schoolClass.Id };
        var v1 = new ServingVersion { ServingId = serving.Id, Version = 1, MenuVersionId = menuVersion.Id,
            SettlementId = settlement.Id, SnapshotToken = "one", ResponsibleStaffId = "staff" };
        var v2 = new ServingVersion { ServingId = serving.Id, Version = 2, PriorVersionId = v1.Id,
            MenuVersionId = menuVersion.Id, SettlementId = settlement.Id,
            SnapshotToken = "two", ResponsibleStaffId = "staff", CorrectionReason = "Updated" };
        var unrelated = new Serving { MealDayId = day.Id, ClassId = otherClass.Id };
        // A separate ServingVersion is enough to test isolation; it is never selected.
        var otherVersion = new ServingVersion { ServingId = unrelated.Id, Version = 1,
            MenuVersionId = menuVersion.Id, SettlementId = settlement.Id,
            SnapshotToken = "other", ResponsibleStaffId = "staff" };
        var firstDish = new ServedDish { ServingVersionId = v1.Id, PlannedRecipeVersionId = recipeVersion.Id,
            ActualRecipeVersionId = recipeVersion.Id, ServedPortions = 1 };
        var dish = new ServedDish { ServingVersionId = v2.Id, PlannedRecipeVersionId = recipeVersion.Id,
            ActualRecipeVersionId = recipeVersion.Id, ServedPortions = 1 };
        var otherDish = new ServedDish { ServingVersionId = otherVersion.Id,
            PlannedRecipeVersionId = recipeVersion.Id, ActualRecipeVersionId = recipeVersion.Id, ServedPortions = 1 };
        IngredientUse Use(Guid dishId, Guid ingredientId, Guid? pin, decimal quantity, string unit = "g") =>
            new() { ServedDishId = dishId, IngredientId = ingredientId, NutrientVersionId = pin,
                Quantity = quantity, Unit = unit, WeightBasis = "gross" };
        var first = Use(firstDish.Id, egg.Id, old.Id, 25);
        var oldUse = Use(dish.Id, egg.Id, old.Id, 50);
        oldUse.MissingQuantity = 5;
        oldUse.MissingReason = "No receipt";
        var newUse = Use(dish.Id, egg.Id, newer.Id, 50);
        var unpinned = Use(dish.Id, egg.Id, null, 25);
        var noDensity = Use(dish.Id, milk.Id, milkVersion.Id, 200, "ml");
        var wrongOwner = Use(dish.Id, egg.Id, milkVersion.Id, 10);
        var otherUse = Use(otherDish.Id, egg.Id, newer.Id, 99);

        db.AddRange(day, schoolClass, otherClass, menu, menuVersion, settlement, recipe, recipeVersion,
            egg, milk, old, newer, milkVersion, serving, unrelated, v1, v2, otherVersion,
            firstDish, dish, otherDish, first, oldUse, newUse, unpinned, noDensity,
            wrongOwner, otherUse);
        await db.SaveChangesAsync();
        return new(serving.Id, v1.Id, v2.Id, otherVersion.Id, first.Id, oldUse.Id,
            newUse.Id, unpinned.Id, noDensity.Id, wrongOwner.Id, old.Id, newer.Id, dish.Id);
    }

    [Fact]
    public async Task ReadsOnlyExplicitServingVersionAndExactMixedPins()
    {
        var (connection, provider) = CreateServices();
        using var ownedConnection = connection;
        using var ownedProvider = provider;
        using var scope = provider.CreateScope();
        var fixture = await SeedAsync(scope.ServiceProvider.GetRequiredService<MealTraceDbContext>());
        var service = scope.ServiceProvider.GetRequiredService<ActualUseProjectionService>();
        var v1 = await service.ReadAsync(fixture.V1);
        Assert.Equal(fixture.ServingId, v1.ServingId);
        Assert.Equal(1, v1.Version);
        Assert.Equal(fixture.V1Use, Assert.Single(v1.Uses).Nutrition.IngredientUseId);

        var v2 = await service.ReadAsync(fixture.V2);
        Assert.Equal(2, v2.Version);
        Assert.Equal(5, v2.Uses.Count);
        Assert.All(v2.Uses, line => Assert.Equal(fixture.DishId, line.ServedDishId));
        Assert.DoesNotContain(v2.Uses, line => line.Nutrition.IngredientUseId == fixture.V1Use);
        var old = v2.Uses.Single(x => x.Nutrition.IngredientUseId == fixture.OldUse);
        var newer = v2.Uses.Single(x => x.Nutrition.IngredientUseId == fixture.NewUse);
        Assert.Equal(fixture.OldPin, old.Nutrition.NutrientVersionId);
        Assert.Equal(fixture.NewPin, newer.Nutrition.NutrientVersionId);
        Assert.Equal(50m, old.Nutrition.Kcal);
        Assert.Equal(55m, newer.Nutrition.Kcal);
        Assert.Equal(5m, old.Nutrition.ProteinG);
        Assert.Equal(2.5m, old.Nutrition.FatG);
        Assert.Equal(1m, old.Nutrition.CarbG);
        Assert.Equal(50m, old.Nutrition.GrossGrams);
        Assert.Equal(5m, old.MissingQuantity);
        Assert.Equal("No receipt", old.MissingReason);
        Assert.True(old.Nutrition.HasPhysicalSourceGap);
        Assert.Equal("COMPLETE", old.Nutrition.Status);
    }

    [Fact]
    public async Task MissingPinDensityAndWrongOwnerStayExplicitPerUse()
    {
        var (connection, provider) = CreateServices();
        using var ownedConnection = connection;
        using var ownedProvider = provider;
        using var scope = provider.CreateScope();
        var fixture = await SeedAsync(scope.ServiceProvider.GetRequiredService<MealTraceDbContext>());
        var lines = (await scope.ServiceProvider.GetRequiredService<ActualUseProjectionService>()
            .ReadAsync(fixture.V2)).Uses.ToDictionary(x => x.Nutrition.IngredientUseId);
        var unpinned = lines[fixture.UnpinnedUse].Nutrition;
        Assert.Equal("INCOMPLETE", unpinned.Status);
        Assert.Contains("MISSING_NUTRIENT_VERSION", unpinned.Issues);
        Assert.Null(unpinned.Kcal);
        var density = lines[fixture.MissingDensityUse].Nutrition;
        Assert.Equal("INCOMPLETE", density.Status);
        Assert.Contains("MISSING_DENSITY", density.Issues);
        Assert.Null(density.GrossGrams);
        Assert.Null(density.Kcal);
        var mismatch = lines[fixture.WrongOwnerUse].Nutrition;
        Assert.Equal("UNSUPPORTED", mismatch.Status);
        Assert.Contains("NUTRIENT_INGREDIENT_MISMATCH", mismatch.Issues);
        Assert.Null(mismatch.Kcal);
    }

    [Fact]
    public async Task UnrelatedServingVersionDoesNotLeakAndMissingSelectionFails()
    {
        var (connection, provider) = CreateServices();
        using var ownedConnection = connection;
        using var ownedProvider = provider;
        using var scope = provider.CreateScope();
        var fixture = await SeedAsync(scope.ServiceProvider.GetRequiredService<MealTraceDbContext>());
        var service = scope.ServiceProvider.GetRequiredService<ActualUseProjectionService>();
        var other = await service.ReadAsync(fixture.OtherVersion);
        Assert.Single(other.Uses);
        Assert.DoesNotContain(other.Uses, x => x.Nutrition.IngredientUseId == fixture.OldUse);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.ReadAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReadAsync(Guid.Empty));
    }

    [PostgresFact]
    public async Task MigratedPostgres_ExplicitVersionsMixedPinsAndPhysicalSourceGap()
    {
        var (provider, observer) = CreatePostgresServices();
        using var ownedProvider = provider;
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", db.Database.ProviderName);
        var known = db.Database.GetMigrations().OrderBy(x => x, StringComparer.Ordinal).ToArray();
        var applied = (await db.Database.GetAppliedMigrationsAsync())
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(known);
        Assert.Equal(known, applied);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var fixture = await SeedAsync(db, ensureCreated: false);
        db.ChangeTracker.Clear();
        var service = scope.ServiceProvider.GetRequiredService<ActualUseProjectionService>();
        var before = await db.IngredientUses.AsNoTracking().CountAsync();

        var v1 = await service.ReadAsync(fixture.V1);
        Assert.Equal(fixture.V1, v1.ServingVersionId);
        Assert.Equal(fixture.ServingId, v1.ServingId);
        Assert.Equal(1, v1.Version);
        var v1Line = Assert.Single(v1.Uses);
        Assert.Equal(fixture.V1Use, v1Line.Nutrition.IngredientUseId);
        Assert.Equal(fixture.OldPin, v1Line.Nutrition.NutrientVersionId);
        Assert.Equal(25m, v1Line.Nutrition.Kcal);
        Assert.Equal("COMPLETE", v1Line.Nutrition.Status);
        Assert.False(v1Line.Nutrition.HasPhysicalSourceGap);

        var v2 = await service.ReadAsync(fixture.V2);
        Assert.Equal(fixture.V2, v2.ServingVersionId);
        Assert.Equal(fixture.ServingId, v2.ServingId);
        Assert.Equal(2, v2.Version);
        Assert.Equal(5, v2.Uses.Count);
        Assert.All(v2.Uses, line => Assert.Equal(fixture.DishId, line.ServedDishId));
        Assert.DoesNotContain(v2.Uses, line => line.Nutrition.IngredientUseId == fixture.V1Use);
        var lines = v2.Uses.ToDictionary(x => x.Nutrition.IngredientUseId);
        var old = lines[fixture.OldUse];
        var newer = lines[fixture.NewUse].Nutrition;
        Assert.Equal(fixture.OldPin, old.Nutrition.NutrientVersionId);
        Assert.Equal(fixture.NewPin, newer.NutrientVersionId);
        Assert.Equal(50m, old.Nutrition.Kcal);
        Assert.Equal(5m, old.Nutrition.ProteinG);
        Assert.Equal(2.5m, old.Nutrition.FatG);
        Assert.Equal(1m, old.Nutrition.CarbG);
        Assert.Equal(50m, old.Nutrition.GrossGrams);
        Assert.Equal(50m, old.Nutrition.EdibleGrams);
        Assert.Equal("COMPLETE", old.Nutrition.Status);
        Assert.Equal(5m, old.MissingQuantity);
        Assert.Equal("No receipt", old.MissingReason);
        Assert.True(old.Nutrition.HasPhysicalSourceGap);
        Assert.Equal(55m, newer.Kcal);
        Assert.Equal("COMPLETE", newer.Status);
        Assert.False(newer.HasPhysicalSourceGap);

        var unpinned = lines[fixture.UnpinnedUse].Nutrition;
        Assert.Null(unpinned.NutrientVersionId);
        Assert.Equal("INCOMPLETE", unpinned.Status);
        Assert.Contains("MISSING_NUTRIENT_VERSION", unpinned.Issues);
        Assert.Null(unpinned.Kcal);
        var density = lines[fixture.MissingDensityUse].Nutrition;
        Assert.Equal("INCOMPLETE", density.Status);
        Assert.Contains("MISSING_DENSITY", density.Issues);
        Assert.Null(density.GrossGrams);
        Assert.Null(density.Kcal);
        var mismatch = lines[fixture.WrongOwnerUse].Nutrition;
        Assert.Equal("UNSUPPORTED", mismatch.Status);
        Assert.Contains("NUTRIENT_INGREDIENT_MISMATCH", mismatch.Issues);
        Assert.Null(mismatch.Kcal);

        var other = await service.ReadAsync(fixture.OtherVersion);
        Assert.Single(other.Uses);
        Assert.DoesNotContain(other.Uses, line => line.Nutrition.IngredientUseId == fixture.OldUse);
        Assert.True(observer.SawReadOnly);
        Assert.Equal(before, await db.IngredientUses.AsNoTracking().CountAsync());
        Assert.Equal(5m, (await db.IngredientUses.AsNoTracking()
            .SingleAsync(x => x.Id == fixture.OldUse)).MissingQuantity);
        Assert.False(db.ChangeTracker.HasChanges());
    }
}
