using MealTrace.Domain.Entities;
using MealTrace.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using static MealTrace.Api.Tests.AuthenticationTests;

namespace MealTrace.Api.Tests;

/// <summary>
/// Validates the Serving graph (Serving → ServingVersion → ServedDish → IngredientUse → SourceAllocation)
/// against Hùng's published-menu and supplier/source models.
///
/// Check 1: a ServingVersion's MenuVersionId must be a PUBLISHED menu version whose Menu belongs to the
///          same MealDayId as the Serving.
/// Check 2: every SourceAllocation's SourceEntryVersionId must belong to a receipt (IngredientSourceEntry)
///          of the SAME IngredientId as its IngredientUse, and that receipt version must reach an existing
///          SupplierRevisionId.
///
/// Database FKs enforce referenced menu/source-version existence. Published state, MealDay matching,
/// and source-to-ingredient ownership still require the joined checks below.
/// </summary>
public sealed class ServingValidationTests : IDisposable
{
    private const string MenuVersionMissing = "MENU_VERSION_MISSING";
    private const string MenuMealDayMismatch = "MENU_MEAL_DAY_MISMATCH";
    private const string MenuVersionNotPublished = "MENU_VERSION_NOT_PUBLISHED";
    private const string SourceEntryVersionMissing = "SOURCE_ENTRY_VERSION_MISSING";
    private const string SourceIngredientMismatch = "SOURCE_INGREDIENT_MISMATCH";
    private const string SupplierRevisionMissing = "SUPPLIER_REVISION_MISSING";

    private readonly SqliteConnection _connection;

    public ServingValidationTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        using (var pragma = _connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA foreign_keys = ON;";
            pragma.ExecuteNonQuery();
        }
        using var db = CreateDbContext();
        db.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    private MealTraceDbContext CreateDbContext() => new(new DbContextOptionsBuilder<MealTraceDbContext>()
        .UseSqlite(_connection)
        .ReplaceService<IModelCustomizer, SqliteTestModelCustomizer>()
        .Options);

    // ───────────────────────── Check 1: published MenuVersionId ↔ MealDayId ─────────────────────────

    [Fact]
    public void PublishedMenuVersion_BelongsToTheServingMealDay()
    {
        Seeded seed;
        using (var db = CreateDbContext()) seed = Seed(db);

        using var read = CreateDbContext();
        var servingMealDayId = read.Servings.Single(x => x.Id == seed.ServingId).MealDayId;
        var menuMealDayId = (from mv in read.MenuVersions
                             where mv.Id == seed.MenuVersionId
                             join m in read.Menus on mv.MenuId equals m.Id
                             select m.MealDayId).Single();

        Assert.Equal(seed.MealDayId, servingMealDayId);
        Assert.Equal(servingMealDayId, menuMealDayId);
        Assert.Empty(ValidatePublishedMenu(read, seed.ServingVersionId));
    }

    [Fact]
    public void MenuVersionOfAnotherMealDay_IsRejected()
    {
        Seeded seed;
        using (var db = CreateDbContext()) seed = Seed(db, new SeedOptions(ServingPointsAtMenuOfOtherMealDay: true));

        using var read = CreateDbContext();
        var violations = ValidatePublishedMenu(read, seed.ServingVersionId);

        // The other day's menu IS published, so the only problem is the MealDay relation.
        Assert.Contains(MenuMealDayMismatch, violations);
        Assert.DoesNotContain(MenuVersionNotPublished, violations);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("submitted")]
    [InlineData("approved")]
    [InlineData("rejected")]
    public void MenuVersionWhoseLatestTransitionIsNotPublished_IsRejected(string latestState)
    {
        Seeded seed;
        using (var db = CreateDbContext()) seed = Seed(db, new SeedOptions(MenuStates: LifecycleEndingAt(latestState)));

        using var read = CreateDbContext();
        var violations = ValidatePublishedMenu(read, seed.ServingVersionId);

        Assert.Contains(MenuVersionNotPublished, violations);
        Assert.DoesNotContain(MenuMealDayMismatch, violations);
    }

    [Fact]
    public void UnknownMenuVersionId_IsRejectedByForeignKey()
    {
        using var db = CreateDbContext();
        var seed = Seed(db);
        var current = db.ServingVersions.Single(x => x.Id == seed.ServingVersionId);
        db.ServingVersions.Add(new ServingVersion
        {
            ServingId = seed.ServingId,
            Version = current.Version + 1,
            PriorVersionId = current.Id,
            MenuVersionId = Guid.NewGuid(),
            SettlementId = current.SettlementId,
            SnapshotToken = current.SnapshotToken,
            ResponsibleStaffId = "kitchen-01"
        });

        var exception = Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        Assert.Equal(787, Assert.IsType<SqliteException>(exception.InnerException).SqliteExtendedErrorCode);
        using var read = CreateDbContext();
        Assert.Single(read.ServingVersions);
    }

    // ───────────── Check 2: IngredientId ↔ SourceEntryVersionId ↔ SupplierRevisionId ─────────────

    [Fact]
    public void AllocationIngredient_MatchesSourceReceiptIngredient_AndReachesItsSupplierRevision()
    {
        Seeded seed;
        using (var db = CreateDbContext()) seed = Seed(db);

        using var read = CreateDbContext();
        var traces = TraceAllocations(read, seed.ServingVersionId);

        Assert.Equal(2, traces.Count);
        Assert.All(traces, t =>
        {
            Assert.Equal(seed.EggId, t.UsedIngredientId);
            Assert.Equal(seed.EggId, t.ReceiptIngredientId);
            Assert.Empty(t.Violations);
        });
        // Each allocation reaches the supplier revision recorded on ITS OWN receipt version.
        Assert.Equal(seed.RevisionAId, traces.Single(t => t.SourceEntryVersionId == seed.EggReceiptAVersionId).SupplierRevisionId);
        Assert.Equal(seed.RevisionBId, traces.Single(t => t.SourceEntryVersionId == seed.EggReceiptBVersionId).SupplierRevisionId);
    }

    [Fact]
    public void AllocationFromReceiptOfAnotherIngredient_IsRejected()
    {
        Seeded seed;
        using (var db = CreateDbContext()) seed = Seed(db, new SeedOptions(SecondAllocationFromRiceReceipt: true));

        using var read = CreateDbContext();
        var traces = TraceAllocations(read, seed.ServingVersionId);

        var good = traces.Single(t => t.SourceEntryVersionId == seed.EggReceiptAVersionId);
        var bad = traces.Single(t => t.SourceEntryVersionId == seed.RiceReceiptVersionId);
        Assert.Empty(good.Violations);
        Assert.Equal(seed.EggId, bad.UsedIngredientId);
        Assert.Equal(seed.RiceId, bad.ReceiptIngredientId);
        Assert.Equal(SourceIngredientMismatch, Assert.Single(bad.Violations));
    }

    [Fact]
    public void AllocationToUnknownSourceEntryVersion_IsRejectedByForeignKey()
    {
        using var db = CreateDbContext();
        var seed = Seed(db);
        var ingredientUseId = db.IngredientUses.Single(x => x.ServedDish.ServingVersionId == seed.ServingVersionId).Id;
        db.SourceAllocations.Add(new SourceAllocation
        {
            IngredientUseId = ingredientUseId,
            SourceEntryVersionId = Guid.NewGuid(),
            Quantity = 100,
            Unit = "g"
        });

        var exception = Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        Assert.Equal(787, Assert.IsType<SqliteException>(exception.InnerException).SqliteExtendedErrorCode);
        using var read = CreateDbContext();
        Assert.Equal(2, read.SourceAllocations.Count());
    }

    [Fact]
    public void SourceEntryVersion_CannotPointAtAnUnknownSupplierRevision()
    {
        Seeded seed;
        using (var db = CreateDbContext()) seed = Seed(db);

        using var write = CreateDbContext();
        write.IngredientSourceEntryVersions.Add(new IngredientSourceEntryVersion
        {
            SourceEntryId = seed.EggReceiptAEntryId,
            Version = 2,
            SupplierRevisionId = Guid.NewGuid(), // no such SupplierRevision
            ReferenceDate = new DateOnly(2026, 11, 29),
            Quantity = 600,
            Unit = "g"
        });

        // This link IS database-enforced (restrictive FK), so a dangling SupplierRevisionId can never be stored.
        Assert.Throws<DbUpdateException>(() => write.SaveChanges());
    }

    // ───────────── Port sanity: Serving is now the stable parent, history lives on ServingVersion ─────────────

    [Fact]
    public void Serving_IsTheStableParent_AndVersionDataLivesOnServingVersion()
    {
        foreach (var moved in new[] { "MenuVersionId", "SettlementId", "SnapshotToken", "Version", "RecordedAt", "ResponsibleStaffId", "Dishes" })
        {
            Assert.Null(typeof(Serving).GetProperty(moved));
            Assert.NotNull(typeof(ServingVersion).GetProperty(moved));
        }
        Assert.NotNull(typeof(Serving).GetProperty(nameof(Serving.Versions)));
        Assert.Null(typeof(ServedDish).GetProperty("ServingId"));
        Assert.NotNull(typeof(ServedDish).GetProperty(nameof(ServedDish.ServingVersionId)));

        using var db = CreateDbContext();
        var serving = db.Model.FindEntityType(typeof(Serving))!;
        Assert.Contains(serving.GetIndexes(), ix => ix.IsUnique &&
            ix.Properties.Select(p => p.Name).SequenceEqual([nameof(Serving.MealDayId), nameof(Serving.ClassId)]));
        var dishFk = db.Model.FindEntityType(typeof(ServedDish))!.GetForeignKeys()
            .Single(fk => fk.Properties.Select(p => p.Name).SequenceEqual([nameof(ServedDish.ServingVersionId)]));
        Assert.Equal(typeof(ServingVersion), dishFk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, dishFk.DeleteBehavior);
    }

    [Fact]
    public void ServingHistory_IsAppendOnly()
    {
        Seeded seed;
        using (var db = CreateDbContext()) seed = Seed(db);

        using var write = CreateDbContext();
        var version = write.ServingVersions.Single(x => x.Id == seed.ServingVersionId);
        version.CorrectionReason = "edited in place";

        var ex = Assert.Throws<InvalidOperationException>(() => write.SaveChanges());
        Assert.Contains("Serving history is append-only", ex.Message);
    }

    // ─────────────────────────────────── Validation rules ───────────────────────────────────

    private static IReadOnlyList<string> ValidatePublishedMenu(MealTraceDbContext db, Guid servingVersionId)
    {
        var link = (from sv in db.ServingVersions
                    where sv.Id == servingVersionId
                    join s in db.Servings on sv.ServingId equals s.Id
                    select new { sv.MenuVersionId, ServingMealDayId = s.MealDayId }).Single();

        var menu = (from mv in db.MenuVersions
                    where mv.Id == link.MenuVersionId
                    join m in db.Menus on mv.MenuId equals m.Id
                    select new { m.MealDayId }).SingleOrDefault();
        if (menu is null) return [MenuVersionMissing];

        var violations = new List<string>();
        if (menu.MealDayId != link.ServingMealDayId) violations.Add(MenuMealDayMismatch);

        // A menu version's state is its latest transition (MenuVersion is immutable; transitions are append-only).
        var latestState = db.MenuTransitions
            .Where(t => t.MenuVersionId == link.MenuVersionId)
            .OrderByDescending(t => t.Sequence)
            .Select(t => t.State)
            .FirstOrDefault();
        if (latestState != "published") violations.Add(MenuVersionNotPublished);
        return violations;
    }

    private sealed record AllocationTrace(
        Guid AllocationId,
        Guid SourceEntryVersionId,
        Guid UsedIngredientId,
        Guid? ReceiptIngredientId,
        Guid? SupplierRevisionId,
        IReadOnlyList<string> Violations);

    private static List<AllocationTrace> TraceAllocations(MealTraceDbContext db, Guid servingVersionId)
    {
        var allocations = (from dish in db.ServedDishes
                           where dish.ServingVersionId == servingVersionId
                           from ingredientUse in dish.IngredientUses
                           from allocation in ingredientUse.Allocations
                           select new { allocation.Id, allocation.SourceEntryVersionId, ingredientUse.IngredientId }).ToList();

        var versionIds = allocations.Select(a => a.SourceEntryVersionId).Distinct().ToList();
        var versions = db.IngredientSourceEntryVersions.Where(v => versionIds.Contains(v.Id)).ToDictionary(v => v.Id);
        var entryIds = versions.Values.Select(v => v.SourceEntryId).Distinct().ToList();
        var entries = db.IngredientSourceEntries.Where(e => entryIds.Contains(e.Id)).ToDictionary(e => e.Id);
        var revisionIds = versions.Values.Select(v => v.SupplierRevisionId).Distinct().ToList();
        var revisions = db.SupplierRevisions.Where(r => revisionIds.Contains(r.Id)).ToDictionary(r => r.Id);

        var traces = new List<AllocationTrace>();
        foreach (var a in allocations)
        {
            var violations = new List<string>();
            Guid? receiptIngredientId = null;
            Guid? supplierRevisionId = null;

            if (!versions.TryGetValue(a.SourceEntryVersionId, out var version) ||
                !entries.TryGetValue(version.SourceEntryId, out var entry))
            {
                violations.Add(SourceEntryVersionMissing);
            }
            else
            {
                receiptIngredientId = entry.IngredientId;
                if (entry.IngredientId != a.IngredientId) violations.Add(SourceIngredientMismatch);
                if (revisions.ContainsKey(version.SupplierRevisionId)) supplierRevisionId = version.SupplierRevisionId;
                else violations.Add(SupplierRevisionMissing);
            }

            traces.Add(new AllocationTrace(a.Id, a.SourceEntryVersionId, a.IngredientId, receiptIngredientId, supplierRevisionId, violations));
        }
        return traces;
    }

    // ─────────────────────────────────────── Seeding ───────────────────────────────────────

    private sealed record SeedOptions(
        bool ServingPointsAtMenuOfOtherMealDay = false,
        string[]? MenuStates = null,
        bool SecondAllocationFromRiceReceipt = false);

    private sealed record Seeded(
        Guid MealDayId, Guid ServingId, Guid ServingVersionId, Guid MenuVersionId,
        Guid EggId, Guid RiceId,
        Guid EggReceiptAEntryId, Guid EggReceiptAVersionId, Guid EggReceiptBVersionId, Guid RiceReceiptVersionId,
        Guid RevisionAId, Guid RevisionBId);

    private static string[] LifecycleEndingAt(string state) => state switch
    {
        "draft" => ["draft"],
        "submitted" => ["draft", "submitted"],
        "approved" => ["draft", "submitted", "approved"],
        "rejected" => ["draft", "submitted", "rejected"],
        _ => ["draft", "submitted", "approved", "published"]
    };

    /// <summary>
    /// Default graph = the 1,000 g egg example: one ServedDish, one IngredientUse (egg), two allocations
    /// 600 g (supplier A) + 400 g (supplier B), served against a published menu for the same MealDay.
    /// </summary>
    private static Seeded Seed(MealTraceDbContext db, SeedOptions? options = null)
    {
        options ??= new SeedOptions();

        // Stage 1: master data
        var egg = new Ingredient { Name = "Egg", Unit = "g" };
        var rice = new Ingredient { Name = "Rice", Unit = "g" };
        var supplierA = new Supplier();
        var supplierB = new Supplier();
        var mealDay = new MealDay { Date = new DateOnly(2026, 11, 30), MealType = "LUNCH" };
        var otherMealDay = new MealDay { Date = new DateOnly(2026, 12, 1), MealType = "LUNCH" };
        var schoolClass = new SchoolClass { Name = "1A", SchoolYear = "2026-2027" };
        db.AddRange(egg, rice, supplierA, supplierB, mealDay, otherMealDay, schoolClass);
        db.SaveChanges();

        var recipe = new Recipe { Name = "Egg dish" };
        var recipeVersion = new RecipeVersion { Recipe = recipe, Version = 1 };
        var cutoff = new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(7));
        var settlement = new PortionSettlement
        {
            MealDayId = mealDay.Id,
            ClassId = schoolClass.Id,
            ClassName = schoolClass.Name,
            Count = 30,
            CutoffAt = cutoff,
            SettledAt = cutoff.AddMinutes(1),
            SettledBy = "test"
        };
        db.AddRange(recipe, recipeVersion, settlement);
        db.SaveChanges();

        // Stage 2: Hùng's immutable supplier/source and published-menu models
        var revisionA = new SupplierRevision { SupplierId = supplierA.Id, Version = 1, Name = "Farm A" };
        var revisionB = new SupplierRevision { SupplierId = supplierB.Id, Version = 1, Name = "Farm B" };
        var eggEntryA = new IngredientSourceEntry { IngredientId = egg.Id };
        var eggEntryB = new IngredientSourceEntry { IngredientId = egg.Id };
        var riceEntry = new IngredientSourceEntry { IngredientId = rice.Id };
        var menu = new Menu { MealDayId = mealDay.Id };
        var otherMenu = new Menu { MealDayId = otherMealDay.Id };
        db.AddRange(revisionA, revisionB, eggEntryA, eggEntryB, riceEntry, menu, otherMenu);
        db.SaveChanges();

        var eggReceiptA = NewReceipt(eggEntryA, revisionA, 600);
        var eggReceiptB = NewReceipt(eggEntryB, revisionB, 400);
        var riceReceipt = NewReceipt(riceEntry, revisionA, 500);
        var menuVersion = new MenuVersion { MenuId = menu.Id, Version = 1 };
        var otherMenuVersion = new MenuVersion { MenuId = otherMenu.Id, Version = 1 };
        db.AddRange(eggReceiptA, eggReceiptB, riceReceipt, menuVersion, otherMenuVersion);
        db.SaveChanges();

        db.MenuItems.AddRange(
            new MenuItem { MenuVersionId = menuVersion.Id, RecipeVersionId = recipeVersion.Id, PlannedPortions = 30 },
            new MenuItem { MenuVersionId = otherMenuVersion.Id, RecipeVersionId = recipeVersion.Id, PlannedPortions = 30 });
        db.SaveChanges();

        AddTransitions(db, menuVersion, options.MenuStates ?? LifecycleEndingAt("published"));
        AddTransitions(db, otherMenuVersion, LifecycleEndingAt("published"));
        db.SaveChanges();

        // Stage 3: the Serving graph under test
        var menuVersionId = options.ServingPointsAtMenuOfOtherMealDay ? otherMenuVersion.Id
            : menuVersion.Id;
        var serving = new Serving { MealDay = mealDay, Class = schoolClass };
        var version = new ServingVersion
        {
            Serving = serving,
            MenuVersionId = menuVersionId,
            SettlementId = settlement.Id,
            SnapshotToken = "snapshot-1",
            ResponsibleStaffId = "kitchen-01"
        };
        var dish = new ServedDish
        {
            ServingVersion = version,
            PlannedRecipeVersionId = recipeVersion.Id,
            ActualRecipeVersionId = recipeVersion.Id,
            ServedPortions = 30
        };
        var ingredientUse = new IngredientUse { ServedDish = dish, IngredientId = egg.Id, Quantity = 1000, Unit = "g", WeightBasis = "gross" };
        var secondSource = options.SecondAllocationFromRiceReceipt ? riceReceipt.Id
            : eggReceiptB.Id;
        db.AddRange(serving, version, dish, ingredientUse,
            new SourceAllocation { IngredientUse = ingredientUse, SourceEntryVersionId = eggReceiptA.Id, Quantity = 600, Unit = "g" },
            new SourceAllocation { IngredientUse = ingredientUse, SourceEntryVersionId = secondSource, Quantity = 400, Unit = "g" });
        db.SaveChanges();

        return new Seeded(mealDay.Id, serving.Id, version.Id, menuVersionId,
            egg.Id, rice.Id,
            eggEntryA.Id, eggReceiptA.Id, eggReceiptB.Id, riceReceipt.Id,
            revisionA.Id, revisionB.Id);
    }

    private static IngredientSourceEntryVersion NewReceipt(IngredientSourceEntry entry, SupplierRevision revision, decimal grams) => new()
    {
        SourceEntryId = entry.Id,
        Version = 1,
        SupplierRevisionId = revision.Id,
        ReferenceDate = new DateOnly(2026, 11, 29),
        Quantity = grams,
        Unit = "g"
    };

    private static void AddTransitions(MealTraceDbContext db, MenuVersion menuVersion, string[] states)
    {
        for (var i = 0; i < states.Length; i++)
            db.MenuTransitions.Add(new MenuTransition { MenuVersionId = menuVersion.Id, Sequence = i + 1, State = states[i] });
    }
}
