using MealTrace.Domain.Entities;
using MealTrace.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MealTrace.Api.Tests;

public sealed class ServingPersistenceTests : IDisposable
{
    private readonly SqliteConnection _connection;

    public ServingPersistenceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    private MealTraceDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<MealTraceDbContext>()
            .UseSqlite(_connection)
            .Options;

        var db = new MealTraceDbContext(options);
        db.Database.EnsureCreated();
        return db;
    }

    [Fact]
    public void ServingConfiguration_HasExpectedMetadata()
    {
        using var db = CreateDbContext();
        var model = db.Model;

        var servingType = model.FindEntityType(typeof(Serving));
        Assert.NotNull(servingType);
        Assert.Equal(nameof(Serving.Id), servingType.FindPrimaryKey()?.Properties[0].Name);

        var servingVersionType = model.FindEntityType(typeof(ServingVersion));
        Assert.NotNull(servingVersionType);
        Assert.Equal(128, servingVersionType.FindProperty(nameof(ServingVersion.SnapshotToken))?.GetMaxLength());
        Assert.Equal(64, servingVersionType.FindProperty(nameof(ServingVersion.ResponsibleStaffId))?.GetMaxLength());
        Assert.Equal(500, servingVersionType.FindProperty(nameof(ServingVersion.CorrectionReason))?.GetMaxLength());
        Assert.Equal(500, servingVersionType.FindProperty(nameof(ServingVersion.VarianceReason))?.GetMaxLength());
        Assert.NotNull(servingVersionType.FindProperty(nameof(ServingVersion.CookedPortions)));
        Assert.NotNull(servingVersionType.FindProperty(nameof(ServingVersion.MealServedPortions)));
        Assert.Equal(64, servingVersionType.FindProperty(nameof(ServingVersion.RequestPayloadHash))?.GetMaxLength());

        var priorVersionFk = servingVersionType.GetForeignKeys()
            .Single(fk => fk.Properties.Select(p => p.Name).SequenceEqual([nameof(ServingVersion.PriorVersionId)]));
        Assert.Equal(typeof(ServingVersion), priorVersionFk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, priorVersionFk.DeleteBehavior);

        var priorVersionIndex = servingVersionType.GetIndexes()
            .Single(ix => ix.Properties.Select(p => p.Name).SequenceEqual([nameof(ServingVersion.PriorVersionId)]));
        Assert.True(priorVersionIndex.IsUnique);
        Assert.Equal("\"PriorVersionId\" IS NOT NULL", priorVersionIndex.GetFilter());

        var servingToVersionFk = servingVersionType.GetForeignKeys()
            .Single(fk => fk.Properties.Select(p => p.Name).SequenceEqual([nameof(ServingVersion.ServingId)]));
        Assert.Equal(DeleteBehavior.Restrict, servingToVersionFk.DeleteBehavior);

        var servedDishType = model.FindEntityType(typeof(ServedDish));
        Assert.NotNull(servedDishType);
        Assert.Equal(500, servedDishType.FindProperty(nameof(ServedDish.SubstitutionReason))?.GetMaxLength());
        Assert.NotNull(servedDishType.FindProperty(nameof(ServedDish.DishCookedPortions)));
        var versionToDishFk = servedDishType.GetForeignKeys()
            .Single(fk => fk.Properties.Select(p => p.Name).SequenceEqual([nameof(ServedDish.ServingVersionId)]));
        Assert.Equal(DeleteBehavior.Restrict, versionToDishFk.DeleteBehavior);

        var ingredientUseType = model.FindEntityType(typeof(IngredientUse));
        Assert.NotNull(ingredientUseType);
        Assert.Equal(20, ingredientUseType.FindProperty(nameof(IngredientUse.Unit))?.GetMaxLength());
        Assert.Equal(20, ingredientUseType.FindProperty(nameof(IngredientUse.WeightBasis))?.GetMaxLength());
        Assert.Equal(500, ingredientUseType.FindProperty(nameof(IngredientUse.MissingReason))?.GetMaxLength());
        Assert.Equal(18, ingredientUseType.FindProperty(nameof(IngredientUse.Quantity))?.GetPrecision());
        Assert.Equal(4, ingredientUseType.FindProperty(nameof(IngredientUse.Quantity))?.GetScale());
        var dishToUseFk = ingredientUseType.GetForeignKeys()
            .Single(fk => fk.Properties.Select(p => p.Name).SequenceEqual([nameof(IngredientUse.ServedDishId)]));
        Assert.Equal(DeleteBehavior.Restrict, dishToUseFk.DeleteBehavior);

        var sourceAllocationType = model.FindEntityType(typeof(SourceAllocation));
        Assert.NotNull(sourceAllocationType);
        Assert.Equal(20, sourceAllocationType.FindProperty(nameof(SourceAllocation.Unit))?.GetMaxLength());
        Assert.Equal(18, sourceAllocationType.FindProperty(nameof(SourceAllocation.Quantity))?.GetPrecision());
        Assert.Equal(4, sourceAllocationType.FindProperty(nameof(SourceAllocation.Quantity))?.GetScale());
        var useToAllocationFk = sourceAllocationType.GetForeignKeys()
            .Single(fk => fk.Properties.Select(p => p.Name).SequenceEqual([nameof(SourceAllocation.IngredientUseId)]));
        Assert.Equal(DeleteBehavior.Restrict, useToAllocationFk.DeleteBehavior);

        var lockType = model.FindEntityType(typeof(KitchenPreparationLock));
        Assert.NotNull(lockType);
        Assert.Equal(64, lockType.FindProperty(nameof(KitchenPreparationLock.SnapshotToken))?.GetMaxLength());
        Assert.Equal(256, lockType.FindProperty(nameof(KitchenPreparationLock.LockedByName))?.GetMaxLength());
        Assert.Equal(500, lockType.FindProperty(nameof(KitchenPreparationLock.Note))?.GetMaxLength());
        Assert.All(lockType.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
        var classLockIndex = lockType.GetIndexes()
            .Single(ix => ix.Properties.Select(p => p.Name).SequenceEqual([nameof(KitchenPreparationLock.MealDayId), nameof(KitchenPreparationLock.ClassId)]));
        Assert.True(classLockIndex.IsUnique);
        Assert.Equal("\"ClassId\" IS NOT NULL", classLockIndex.GetFilter());
        var dayLockIndex = lockType.GetIndexes()
            .Single(ix => ix.Properties.Select(p => p.Name).SequenceEqual([nameof(KitchenPreparationLock.MealDayId)]));
        Assert.True(dayLockIndex.IsUnique);
        Assert.Equal("\"ClassId\" IS NULL", dayLockIndex.GetFilter());
    }

    private static ServingVersion SeedServingVersion(MealTraceDbContext db)
    {
        var mealDay = new MealDay
        {
            Date = new DateOnly(2026, 11, 30),
            MealType = "LUNCH"
        };
        var schoolClass = new SchoolClass
        {
            Name = "1A",
            SchoolYear = "2026-2027"
        };
        var menu = new Menu { MealDayId = mealDay.Id };
        var menuVersion = new MenuVersion { MenuId = menu.Id, Version = 1 };
        var cutoff = new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(7));
        var settlement = new PortionSettlement
        {
            MealDay = mealDay,
            Class = schoolClass,
            ClassName = schoolClass.Name,
            Count = 1,
            CutoffAt = cutoff,
            SettledAt = cutoff.AddMinutes(1),
            SettledBy = "staff01"
        };
        var serving = new Serving { MealDay = mealDay, Class = schoolClass };
        var version = new ServingVersion
        {
            Serving = serving,
            MenuVersionId = menuVersion.Id,
            SettlementId = settlement.Id,
            SnapshotToken = "token123",
            ResponsibleStaffId = "staff01"
        };

        db.AddRange(mealDay, schoolClass, menu, menuVersion, settlement, serving, version);
        db.SaveChanges();
        return version;
    }

    [Fact]
    public void ServingHistory_IsAppendOnly_ModifiedThrowsInvalidOperationException()
    {
        using var db = CreateDbContext();
        var version = SeedServingVersion(db);

        version.CorrectionReason = "Modified";
        var ex = Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.Contains("Serving history is append-only", ex.Message);

        using var read = CreateDbContext();
        Assert.Null(read.ServingVersions.Single(x => x.Id == version.Id).CorrectionReason);
    }

    [Fact]
    public void ServingHistory_IsAppendOnly_DeletedThrowsInvalidOperationException()
    {
        using var db = CreateDbContext();
        var version = SeedServingVersion(db);
        var recipe = new Recipe { Name = "Fixture dish" };
        var recipeVersion = new RecipeVersion { Recipe = recipe, Version = 1 };
        var dish = new ServedDish
        {
            ServingVersion = version,
            PlannedRecipeVersionId = recipeVersion.Id,
            ActualRecipeVersionId = recipeVersion.Id,
            ServedPortions = 1
        };
        db.AddRange(recipe, recipeVersion, dish);
        db.SaveChanges();

        db.ServedDishes.Remove(dish);
        var ex = Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.Contains("Serving history is append-only", ex.Message);

        using var read = CreateDbContext();
        Assert.Equal(dish.Id, Assert.Single(read.ServedDishes).Id);
    }

    [Fact]
    public void ServedDish_AllowsZeroPortions_AndCheckConstraintsRejectInvalidPortions()
    {
        using var db = CreateDbContext();
        var version = SeedServingVersion(db);
        var recipe = new Recipe { Name = "Zero dish" };
        var recipeVersion = new RecipeVersion { Recipe = recipe, Version = 1 };
        var zeroDish = new ServedDish
        {
            ServingVersion = version,
            PlannedRecipeVersionId = recipeVersion.Id,
            ActualRecipeVersionId = recipeVersion.Id,
            ServedPortions = 0,
            DishCookedPortions = 10
        };
        db.AddRange(recipe, recipeVersion, zeroDish);
        db.SaveChanges();

        var negativeDish = new ServedDish
        {
            ServingVersion = version,
            PlannedRecipeVersionId = recipeVersion.Id,
            ActualRecipeVersionId = recipeVersion.Id,
            ServedPortions = -1
        };
        db.ServedDishes.Add(negativeDish);
        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        db.Entry(negativeDish).State = EntityState.Detached;

        var zeroDishCooked = new ServedDish
        {
            ServingVersion = version,
            PlannedRecipeVersionId = recipeVersion.Id,
            ActualRecipeVersionId = recipeVersion.Id,
            ServedPortions = 0,
            DishCookedPortions = 0
        };
        db.ServedDishes.Add(zeroDishCooked);
        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

    [Fact]
    public void KitchenPreparationLock_IsAppendOnly_ModifiedAndDeletedThrow()
    {
        using var db = CreateDbContext();
        var version = SeedServingVersion(db);
        var mealDayId = db.Servings.Single(s => s.Id == version.ServingId).MealDayId;
        var prepLock = new KitchenPreparationLock
        {
            MealDayId = mealDayId,
            SnapshotToken = new string('A', 64),
            LockedByUserId = Guid.NewGuid(),
            LockedByName = "Bếp",
            Note = "Khóa"
        };
        db.KitchenPreparationLocks.Add(prepLock);
        db.SaveChanges();

        prepLock.Note = "Sửa";
        var modEx = Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.Contains("append-only", modEx.Message);

        db.Entry(prepLock).State = EntityState.Unchanged;
        db.KitchenPreparationLocks.Remove(prepLock);
        var delEx = Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.Contains("append-only", delEx.Message);
    }
}
