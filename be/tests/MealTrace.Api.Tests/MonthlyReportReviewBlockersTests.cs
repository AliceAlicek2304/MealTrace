using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using MealTrace.Api.Features;
using MealTrace.Application.Abstractions;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Application.Exceptions;
using MealTrace.Application.Features.Kitchen;
using MealTrace.Application.Features.Reports;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Application.Models.Persistence;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
using MealTrace.Infrastructure.Identity;
using MealTrace.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualBasic.FileIO;
using static MealTrace.Api.Tests.AuthenticationTests;

namespace MealTrace.Api.Tests;

public sealed class MonthlyReportReviewBlockersTests
{
    private static Guid Id(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:000000000000}");

    private sealed class KitchenTestActor : ICurrentActor
    {
        public Guid? UserId { get; } = Guid.NewGuid();
        public bool IsInRole(string role) => role == RoleNames.KitchenStaff;
    }

    private sealed class StubServingRepository(ServingSettlementValidationStatus status) : IServingRepository
    {
        private readonly Dictionary<Guid, Serving> _servings = new();
        public ServingSettlementValidationStatus Status { get; set; } = status;
        public bool IsLatestForClass { get; set; } = true;
        public List<(Guid SettlementId, string SnapshotToken)> ValidatedCalls { get; } = [];

        public Task<ServingVersion?> FindVersionByClientRequestIdAsync(Guid clientRequestId, CancellationToken ct = default) => Task.FromResult<ServingVersion?>(null);
        public Task<Serving?> FindServingWithVersionAsync(Guid servingId, CancellationToken ct = default) =>
            Task.FromResult(_servings.GetValueOrDefault(servingId));
        public Task<IReadOnlyDictionary<Guid, string>> FindIngredientNamesAsync(Guid[] ingredientIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
        public Task<Serving?> FindServingByClassAndMealDayAsync(Guid mealDayId, Guid classId, CancellationToken ct = default) =>
            Task.FromResult(_servings.Values.FirstOrDefault(s => s.MealDayId == mealDayId && s.ClassId == classId));
        public Task<bool> MealDayIsActiveAndMatchesClassAsync(Guid mealDayId, Guid classId, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> IsLatestSettlementForClassAsync(Guid settlementId, Guid mealDayId, Guid classId, CancellationToken ct = default) => Task.FromResult(IsLatestForClass);
        public Task<ServingSettlementValidationStatus> ValidateSettlementAsync(Guid settlementId, Guid mealDayId, Guid classId, string snapshotToken, CancellationToken ct = default)
        {
            ValidatedCalls.Add((settlementId, snapshotToken));
            return Task.FromResult(Status);
        }
        public Task<bool> RecipesExistAsync(Guid[] recipeVersionIds, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> IngredientsExistAsync(Guid[] ingredientIds, (Guid IngredientId, Guid NutrientVersionId)[] nutrientPairs, CancellationToken ct = default) => Task.FromResult(true);
        public Task<ServingMenuValidationStatus> ValidateMenuVersionAsync(Guid menuVersionId, Guid mealDayId, Guid[] plannedRecipeVersionIds, CancellationToken ct = default) =>
            Task.FromResult(ServingMenuValidationStatus.Valid);
        public Task<ServingSourceValidationStatus> ValidateSourceAllocationsAsync(Guid mealDayId, (Guid IngredientId, Guid SourceEntryVersionId, string Unit)[] allocations, CancellationToken ct = default) =>
            Task.FromResult(ServingSourceValidationStatus.Valid);
        public Task<MealDay?> LockMealDayAsync(Guid mealDayId, CancellationToken ct = default) =>
            Task.FromResult<MealDay?>(new MealDay { Id = mealDayId, MealType = "Lunch" });
        public Task<int?> FindSettlementCountAsync(Guid settlementId, CancellationToken ct = default) =>
            Task.FromResult<int?>(null);
        public Task<List<PortionAmendment>> ListPendingAmendmentsForUpdateAsync(Guid mealDayId, Guid classId, CancellationToken ct = default) =>
            Task.FromResult(new List<PortionAmendment>());
        public Task<string> GetActorNameAsync(Guid userId, CancellationToken ct = default) =>
            Task.FromResult("Nhân viên bếp");
        public void AddAmendmentResolutions(IEnumerable<PortionAmendmentResolution> resolutions) { }
        public void AddServing(Serving serving) => _servings[serving.Id] = serving;
        public void AddServingVersion(ServingVersion version) => _servings[version.ServingId].Versions.Add(version);
    }

    private sealed class NoOpDataTransaction : IDataTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class NoOpUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
        public Task<IDataTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IDataTransaction>(new NoOpDataTransaction());
        public Task<IDataTransaction> BeginTransactionAsync(System.Data.IsolationLevel isolation, CancellationToken cancellationToken = default) =>
            Task.FromResult<IDataTransaction>(new NoOpDataTransaction());
    }

    private static List<ServedDishInput> SampleDishes() =>
    [
        new ServedDishInput(
            PlannedRecipeVersionId: Id(100),
            ActualRecipeVersionId: Id(100),
            ServedPortions: 10,
            SubstitutionReason: null,
            Ingredients:
            [
                new IngredientUseInput(
                    IngredientId: Id(101),
                    NutrientVersionId: Id(102),
                    Quantity: 500m,
                    Unit: "g",
                    WeightBasis: "gross",
                    Allocations: [new SourceAllocationInput(Id(103), 500m, "g")],
                    SourceGap: null)
            ])
    ];

    [Fact]
    public async Task AddServingVersion_WithValidSettlementAndToken_RepinsWithoutMutatingV1()
    {
        var repo = new StubServingRepository(ServingSettlementValidationStatus.Valid);
        var service = new ServingService(repo, new NoOpUnitOfWork(), new KitchenTestActor(), TimeProvider.System);
        var st1 = Id(201);
        var st2 = Id(202);
        var created = await service.RecordServingAsync(new CreateServingRequest(
            Guid.NewGuid(), Id(10), Id(1), Id(40), st1, "token-v1", SampleDishes(), CookedPortions: 10, MealServedPortions: 10));

        var v2 = await service.AddServingVersionAsync(created.Id, new CreateServingVersionRequest(
            1, "Repin after portion amendment", SampleDishes(), st2, "token-v2", CookedPortions: 10, MealServedPortions: 10));

        Assert.Equal(2, v2.Version);
        Assert.Equal(created.VersionId, v2.PriorVersionId);
        var serving = (await repo.FindServingWithVersionAsync(created.Id))!;
        var persistedV1 = serving.Versions.Single(x => x.Version == 1);
        var persistedV2 = serving.Versions.Single(x => x.Version == 2);
        Assert.Equal(st1, persistedV1.SettlementId);
        Assert.Equal("token-v1", persistedV1.SnapshotToken);
        Assert.Equal(st2, persistedV2.SettlementId);
        Assert.Equal("token-v2", persistedV2.SnapshotToken);
        Assert.Contains(repo.ValidatedCalls, x => x.SettlementId == st2 && x.SnapshotToken == "token-v2");
    }

    [Fact]
    public async Task AddServingVersion_WithStaleOrPartialSettlementInput_FailsClosed()
    {
        var repo = new StubServingRepository(ServingSettlementValidationStatus.Valid);
        var service = new ServingService(repo, new NoOpUnitOfWork(), new KitchenTestActor(), TimeProvider.System);
        var created = await service.RecordServingAsync(new CreateServingRequest(
            Guid.NewGuid(), Id(10), Id(1), Id(40), Id(201), "token-v1", SampleDishes(), CookedPortions: 10, MealServedPortions: 10));

        var partialEx = await Assert.ThrowsAsync<KitchenException>(() => service.AddServingVersionAsync(
            created.Id, new CreateServingVersionRequest(1, "Missing token", SampleDishes(), Id(202), null, CookedPortions: 10, MealServedPortions: 10)));
        Assert.Equal(400, partialEx.Status);
        Assert.Equal("INVALID_SETTLEMENT_SNAPSHOT", partialEx.Code);

        repo.Status = ServingSettlementValidationStatus.Stale;
        var staleEx = await Assert.ThrowsAsync<KitchenException>(() => service.AddServingVersionAsync(
            created.Id, new CreateServingVersionRequest(1, "Stale settlement", SampleDishes(), Id(202), "old-token", CookedPortions: 10, MealServedPortions: 10)));
        Assert.Equal(409, staleEx.Status);
        Assert.Equal("STALE_SETTLEMENT", staleEx.Code);
    }

    [Fact]
    public async Task AddServingVersion_SameSettlementWhenClassSettlementCurrent_PreservesExistingPinWithoutRevalidating()
    {
        var repo = new StubServingRepository(ServingSettlementValidationStatus.Valid);
        var service = new ServingService(repo, new NoOpUnitOfWork(), new KitchenTestActor(), TimeProvider.System);
        var st1 = Id(201);
        var created = await service.RecordServingAsync(new CreateServingRequest(
            Guid.NewGuid(), Id(10), Id(1), Id(40), st1, "token-v1", SampleDishes(), CookedPortions: 10, MealServedPortions: 10));

        repo.Status = ServingSettlementValidationStatus.Unacknowledged;
        repo.ValidatedCalls.Clear();
        var v2 = await service.AddServingVersionAsync(created.Id, new CreateServingVersionRequest(
            1, "Edit v2 while another class bumped meal day token", SampleDishes(), st1, "token-v2-unacked", CookedPortions: 10, MealServedPortions: 10));

        Assert.Equal(2, v2.Version);
        Assert.Empty(repo.ValidatedCalls);
        var serving = (await repo.FindServingWithVersionAsync(created.Id))!;
        var persistedV2 = serving.Versions.Single(x => x.Version == 2);
        Assert.Equal(st1, persistedV2.SettlementId);
        Assert.Equal("token-v1", persistedV2.SnapshotToken);

        repo.IsLatestForClass = false;
        repo.Status = ServingSettlementValidationStatus.Stale;
        var staleEx = await Assert.ThrowsAsync<KitchenException>(() => service.AddServingVersionAsync(
            created.Id, new CreateServingVersionRequest(2, "Class settlement superseded", SampleDishes(), st1, "token-v1", CookedPortions: 10, MealServedPortions: 10)));
        Assert.Equal(409, staleEx.Status);
        Assert.Equal("STALE_SETTLEMENT", staleEx.Code);
    }

    [Fact]
    public void Calculator_SchoolWideSettlementAcrossMultipleClasses_DoesNotDoubleCountSettledPortions()
    {
        var day = new MealDay { Id = Id(10), Date = new DateOnly(2026, 12, 1), MealType = "Lunch", SchoolYear = "2026" };
        var classA = new SchoolClass { Id = Id(1), Name = "A", SchoolYear = "2026" };
        var classB = new SchoolClass { Id = Id(2), Name = "B", SchoolYear = "2026" };
        var schoolWide = new PortionSettlement
        {
            Id = Id(20), MealDayId = day.Id, ClassId = null, Version = 1, Count = 25,
            SettledBy = "admin", SettledAt = new DateTimeOffset(2026, 12, 1, 7, 0, 0, TimeSpan.FromHours(7))
        };
        var scope = new ReportDraftRequest(day.Date, day.Date, [classA.Id, classB.Id], ["Lunch"]);

        var schoolWidePayload = MonthlyReportCalculator.Calculate(scope, new DraftReadData(
            [classA, classB], [day], [schoolWide], [], new Dictionary<Guid, DraftSource>()));

        Assert.Null(schoolWidePayload.Totals.SettledPortions);
        Assert.Equal(0, schoolWidePayload.Totals.MissingSettlementMeals);
        Assert.All(schoolWidePayload.Projection.Meals, m => Assert.Null(m.LatestSettlement!.ClassId));

        var stA = new PortionSettlement { Id = Id(21), MealDayId = day.Id, ClassId = classA.Id, Version = 1, Count = 12, SettledBy = "admin" };
        var stB = new PortionSettlement { Id = Id(22), MealDayId = day.Id, ClassId = classB.Id, Version = 1, Count = 13, SettledBy = "admin" };
        var perClassPayload = MonthlyReportCalculator.Calculate(scope, new DraftReadData(
            [classA, classB], [day], [stA, stB], [], new Dictionary<Guid, DraftSource>()));
        Assert.Equal(25, perClassPayload.Totals.SettledPortions);
    }

    private static MonthlyReportPayload BuildPayload(
        Guid servingVersionId,
        Guid pinnedSettlementId,
        int servedPortions,
        decimal useQuantity,
        string useUnit,
        decimal alloc1Qty,
        decimal alloc2Qty,
        Guid nutrientVersionId,
        bool reverseOrder,
        string? correctionReason = null)
    {
        var day = new MealDay { Id = Id(10), Date = new DateOnly(2026, 12, 1), MealType = "Lunch", SchoolYear = "2026" };
        var cls = new SchoolClass { Id = Id(1), Name = "A", SchoolYear = "2026" };
        var st1 = new PortionSettlement { Id = Id(20), MealDayId = day.Id, ClassId = cls.Id, Version = 1, Count = 10, SettledBy = "admin" };
        var st2 = new PortionSettlement { Id = Id(21), MealDayId = day.Id, ClassId = cls.Id, Version = 2, Count = 12, SettledBy = "admin", SupersedesId = st1.Id, Reason = "Amended" };
        var serving = new Serving { Id = Id(30), MealDayId = day.Id, ClassId = cls.Id };
        var a1 = new SourceAllocation { Id = Guid.NewGuid(), SourceEntryVersionId = Id(61), Quantity = alloc1Qty, Unit = "g" };
        var a2 = new SourceAllocation { Id = Guid.NewGuid(), SourceEntryVersionId = Id(63), Quantity = alloc2Qty, Unit = "g" };
        var use1 = new IngredientUse
        {
            Id = Guid.NewGuid(), IngredientId = Id(51), NutrientVersionId = nutrientVersionId,
            Quantity = useQuantity, Unit = useUnit, WeightBasis = "gross",
            Allocations = reverseOrder ? [a2, a1] : [a1, a2]
        };
        var use2 = new IngredientUse
        {
            Id = Guid.NewGuid(), IngredientId = Id(52), NutrientVersionId = Id(92),
            Quantity = 200m, Unit = "g", WeightBasis = "edible",
            Allocations = [new SourceAllocation { Id = Guid.NewGuid(), SourceEntryVersionId = Id(65), Quantity = 200m, Unit = "g" }]
        };
        var dish1 = new ServedDish
        {
            Id = Guid.NewGuid(), PlannedRecipeVersionId = Id(71), ActualRecipeVersionId = Id(71),
            ServedPortions = servedPortions, IngredientUses = reverseOrder ? [use2, use1] : [use1, use2]
        };
        var dish2 = new ServedDish
        {
            Id = Guid.NewGuid(), PlannedRecipeVersionId = Id(72), ActualRecipeVersionId = Id(72),
            ServedPortions = 10, IngredientUses =
            [
                new IngredientUse
                {
                    Id = Guid.NewGuid(), IngredientId = Id(53), NutrientVersionId = Id(93),
                    Quantity = 100m, Unit = "g", WeightBasis = "gross",
                    Allocations = [new SourceAllocation { Id = Guid.NewGuid(), SourceEntryVersionId = Id(67), Quantity = 100m, Unit = "g" }]
                }
            ]
        };
        serving.Versions =
        [
            new ServingVersion
            {
                Id = servingVersionId, ServingId = serving.Id, Version = 1, MenuVersionId = Id(40),
                SettlementId = pinnedSettlementId, SnapshotToken = "tok", ResponsibleStaffId = "staff",
                CorrectionReason = correctionReason,
                Dishes = reverseOrder ? [dish2, dish1] : [dish1, dish2]
            }
        ];
        var sources = new Dictionary<Guid, DraftSource>
        {
            [Id(61)] = new(Id(61), Id(81), 1, Id(51), Id(91), "Farm A", "ref-a", day.Date, "D1", "L1"),
            [Id(63)] = new(Id(63), Id(82), 1, Id(51), Id(91), "Farm A", "ref-a", day.Date, "D2", "L2"),
            [Id(65)] = new(Id(65), Id(83), 1, Id(52), Id(91), "Farm A", "ref-a", day.Date, "D3", "L3"),
            [Id(67)] = new(Id(67), Id(84), 1, Id(53), Id(91), "Farm A", "ref-a", day.Date, "D4", "L4")
        };
        var pins = new Dictionary<Guid, IngredientVersion>
        {
            [Id(91)] = new() { Id = Id(91), IngredientId = Id(51), Version = 1, EnergyKcalPer100G = 100, ProteinGPer100G = 10, FatGPer100G = 5, CarbGPer100G = 2, EdibleFraction = 1 },
            [Id(92)] = new() { Id = Id(92), IngredientId = Id(52), Version = 1, EnergyKcalPer100G = 50, ProteinGPer100G = 5, FatGPer100G = 2, CarbGPer100G = 1, EdibleFraction = 1 },
            [Id(93)] = new() { Id = Id(93), IngredientId = Id(53), Version = 1, EnergyKcalPer100G = 80, ProteinGPer100G = 4, FatGPer100G = 1, CarbGPer100G = 10, EdibleFraction = 1 }
        };
        var scope = new ReportDraftRequest(day.Date, day.Date, [cls.Id], ["Lunch"]);
        return MonthlyReportCalculator.Calculate(scope, new DraftReadData([cls], [day], [st1, st2], [serving], sources, pins));
    }

    [Fact]
    public void Comparer_RegeneratedIdsAndReorderedRows_ProducesNoFalseInputDiffs()
    {
        var v1 = BuildPayload(Id(31), Id(20), servedPortions: 10, useQuantity: 1000m, useUnit: "g",
            alloc1Qty: 600m, alloc2Qty: 400m, nutrientVersionId: Id(91), reverseOrder: false);
        var v2 = BuildPayload(Id(32), Id(20), servedPortions: 10, useQuantity: 1000m, useUnit: " G ",
            alloc1Qty: 600m, alloc2Qty: 400m, nutrientVersionId: Id(91), reverseOrder: true, correctionReason: "Re-recorded");

        var comparison = MonthlyReportComparer.Compare(v1, v2);

        Assert.All(comparison.NutrientDeltas, d => Assert.Equal(0m, d.Delta));
        var onlyDiff = Assert.Single(comparison.InputDifferences);
        Assert.Equal("SERVING_VERSION", onlyDiff.Kind);
        Assert.Equal(Id(1), onlyDiff.ClassId);
        Assert.Equal("Re-recorded", onlyDiff.Reason);
    }

    [Fact]
    public void Comparer_DetectsQuantityUnitServedPortionsAndPinnedSettlementChanges()
    {
        var v1 = BuildPayload(Id(31), Id(20), servedPortions: 10, useQuantity: 1m, useUnit: "kg",
            alloc1Qty: 600m, alloc2Qty: 400m, nutrientVersionId: Id(91), reverseOrder: false);
        var v2 = BuildPayload(Id(32), Id(21), servedPortions: 12, useQuantity: 1200m, useUnit: "g",
            alloc1Qty: 800m, alloc2Qty: 400m, nutrientVersionId: Id(91), reverseOrder: true, correctionReason: "Portion adjustment");

        var comparison = MonthlyReportComparer.Compare(v1, v2);

        Assert.Contains(comparison.InputDifferences, d => d.Kind == "PINNED_SETTLEMENT" && d.ClassId == Id(1));
        Assert.Contains(comparison.InputDifferences, d => d.Kind == "SERVED_PORTIONS" && d.ApprovedValue == "10" && d.RecomputedValue == "12");
        Assert.Contains(comparison.InputDifferences, d => d.Kind == "INGREDIENT_QUANTITY" && d.ApprovedValue == "1000 g" && d.RecomputedValue == "1200 g");
        Assert.Contains(comparison.InputDifferences, d => d.Kind == "INGREDIENT_UNIT" && d.ApprovedValue == "kg" && d.RecomputedValue == "g");
        Assert.Contains(comparison.InputDifferences, d => d.Kind == "SOURCE_QUANTITY" && d.ApprovedValue == "600 g" && d.RecomputedValue == "800 g");
        Assert.DoesNotContain(comparison.InputDifferences, d => d.Kind == "INPUT_ID");
    }

    [Fact]
    public async Task PdfExport_ConcurrentColdStartAndLongTokensWithNewlines_Succeeds()
    {
        var payload = BuildPayload(Id(31), Id(20), servedPortions: 10, useQuantity: 1000m, useUnit: "g",
            alloc1Qty: 600m, alloc2Qty: 400m, nutrientVersionId: Id(91), reverseOrder: false);
        var longReason = "Dòng 1: hiệu chỉnh\r\nDòng 2:\t" + new string('X', 260) + "\nDòng 3: Tiếng Việt có dấu";
        var comparison = new MonthlyReportComparison(
            [new MonthlyReportNutrientDelta("kcal", 1000m, 1200m, 200m)],
            [new MonthlyReportInputDifference(Id(51), "INGREDIENT_QUANTITY", "1000 g", "1200 g", longReason) { ClassId = Id(1) }]);

        var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            MonthlyReportPdfExport.Write("RECOMPUTED", new string('a', 64), "user-1", DateTimeOffset.UtcNow,
                payload, longReason, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE",
                "user-2", DateTimeOffset.UtcNow.AddHours(-1), new string('b', 64), comparison))).ToArray();

        var results = await Task.WhenAll(tasks);
        foreach (var pdf in results)
        {
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf[..5]));
            using var stream = new MemoryStream(pdf);
            using var parsed = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
            Assert.True(parsed.PageCount >= 1);
        }
    }

    [Fact]
    public void PdfExport_ApprovedAndRecomputed_MultiPageSamples()
    {
        var start = new DateOnly(2026, 12, 1);
        var classes = new[] { "Mầm A", "Mầm B" }.Select((name, i) =>
            new SchoolClass { Id = Id(i + 1), Name = name, SchoolYear = "2026" }).ToArray();
        var days = Enumerable.Range(0, 6).Select(i => new MealDay
        {
            Id = Id(100 + i), Date = start.AddDays(i), MealType = "Lunch", SchoolYear = "2026"
        }).ToArray();
        var scope = new ReportDraftRequest(start, days.Last().Date, classes.Select(c => c.Id).ToArray(), ["Lunch"]);
        var settlements = new List<PortionSettlement>();
        var servings = new List<Serving>();
        var sources = new Dictionary<Guid, DraftSource>();
        var ingredients = new Dictionary<Guid, string> { [Id(51)] = "Gạo tẻ", [Id(52)] = "Đậu xanh" };
        var pins = new Dictionary<Guid, IngredientVersion>();
        var at = new DateTimeOffset(2026, 12, 8, 3, 0, 0, TimeSpan.Zero);
        foreach (var id in new[] { 91, 92, 93 })
        {
            var revised = id == 93;
            pins[Id(id)] = new IngredientVersion
            {
                Id = Id(id), IngredientId = Id(id == 92 ? 52 : 51), Version = revised ? 2 : 1,
                EffectiveFrom = at.AddDays(revised ? -2 : -10), RecordedAt = at.AddDays(revised ? 0 : -10),
                EnergyKcalPer100G = revised ? 110 : 100, ProteinGPer100G = 10, FatGPer100G = 5,
                CarbGPer100G = revised ? 4 : 2, EdibleFraction = 1
            };
        }
        int?[] served = [null, 0, 19, 21, 20, 20, 20, 20, 20, 20, 20, 20];
        for (var i = 0; i < served.Length; i++)
        {
            var day = days[i / 2];
            var room = classes[i % 2];
            var recorded = at.AddDays(i / 2 - 7);
            var settlement = new PortionSettlement { MealDayId = day.Id, ClassId = room.Id, Version = 1,
                Count = 20, SettledBy = "admin-id", SettledAt = recorded.AddHours(-2) };
            settlements.Add(settlement);
            if (i == 0)
                settlements.Add(new PortionSettlement { MealDayId = day.Id, ClassId = room.Id, Version = 2,
                    Count = 21, SupersedesId = settlement.Id, SettledBy = "admin-id", SettledAt = recorded.AddHours(1) });
            var serving = new Serving { MealDayId = day.Id, ClassId = room.Id };
            var version = new ServingVersion
            {
                ServingId = serving.Id, MenuVersionId = Id(200 + i / 2), SettlementId = settlement.Id,
                RecordedAt = recorded, SnapshotToken = "sample", ResponsibleStaffId = "staff-id",
                CookedPortions = i == 0 ? null : 20, MealServedPortions = served[i],
                VarianceReason = i switch { 1 => "Cả lớp nghỉ sau khi nấu", 2 => "Một trẻ nghỉ", 3 => "Thêm một trẻ", _ => null }
            };
            serving.Versions.Add(version);
            servings.Add(serving);
            for (int j = 0; j < 2; j++)
            {
                var source = Id(300 + i * 2 + j);
                var supplier = i == 0 && j == 0 ? "Nhà cung cấp " + new string('Á', 180) : "Nông trại mẫu";
                sources[source] = new(source, Guid.NewGuid(), 1, Id(51 + j), Guid.NewGuid(), supplier, null,
                    day.Date, $"PN-{i}-{j}", $"L-{i}-{j}", 100, "g", SourceRecordedAt: recorded.AddHours(-1));
                version.Dishes.Add(new ServedDish
                {
                    Id = Id(400 + i * 2 + j), ServingVersionId = version.Id, PlannedRecipeVersionId = Id(71 + j),
                    ActualRecipeVersionId = Id(71 + j), DishCookedPortions = version.CookedPortions,
                    ServedPortions = served[i] ?? 10,
                    IngredientUses = [new IngredientUse
                    {
                        IngredientId = Id(51 + j), NutrientVersionId = Id(91 + j), Quantity = 100, Unit = "g",
                        WeightBasis = "gross", Allocations = [new SourceAllocation
                            { SourceEntryVersionId = source, Quantity = 100, Unit = "g" }]
                    }]
                });
            }
        }
        var data = new DraftReadData(classes, days, settlements, servings, sources, pins, ingredients);
        var sample = MonthlyReportCalculator.Calculate(scope, data);
        Assert.Equal(241, sample.Totals.SettledPortions);
        Assert.Equal(420, sample.Totals.ServedDishPortions);
        Assert.Equal(2400m, sample.Totals.Kcal.RoundedTotalIfKnown);
        foreach (var serving in servings.TakeLast(2))
            serving.Versions.Single().Dishes.First().IngredientUses.Single().NutrientVersionId = Id(93);
        var updated = MonthlyReportCalculator.Calculate(scope, data);
        var comparison = MonthlyReportComparer.Compare(sample, updated);
        Assert.Equal(2420m, updated.Totals.Kcal.RoundedTotalIfKnown);
        Assert.Equal(2, comparison.InputDifferences.Count);
        var names = classes.ToDictionary(c => c.Id, c => c.Name);
        const string rounding = "monthly-sum-away-from-zero-v1";
        static string Hash<T>(T value) => MonthlyReportCalculator.Hash(MonthlyReportCalculator.CanonicalJson(value));
        var original = new MonthlyReportApprovalDocument(Id(700), Id(701), 1, Hash(sample.Projection),
            sample.AlgorithmVersion, rounding, "admin-id", at.AddDays(-1), "Đã kiểm tra", sample);
        var approvedHash = Hash(original);
        var revisedDoc = new MonthlyReportRecomputedDocument(original.ReportId, Id(702), "RECOMPUTED",
            approvedHash, original.ApprovedByUserId, original.ApprovedAt, 1, at.AddDays(-1), at,
            "Cập nhật định mức theo dữ liệu lịch sử", "recomputer-id", at.AddHours(1), updated, comparison,
            "UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE");
        var approved = MonthlyReportPdfExport.Write("AS_APPROVED", approvedHash, original.ApprovedByUserId,
            original.ApprovedAt, sample, original.Reason, approvedHash: approvedHash,
            roundingVersion: rounding, classNames: names);
        var recomputed = MonthlyReportPdfExport.Write("RECOMPUTED", Hash(revisedDoc),
            revisedDoc.RecomputedByUserId, revisedDoc.RecomputedAt, updated, revisedDoc.Reason,
            revisedDoc.ValidAt, revisedDoc.KnownAt, revisedDoc.ReferenceStatus, original.ApprovedByUserId,
            original.ApprovedAt, approvedHash, comparison, rounding, classNames: names, approvedPayload: sample);
        foreach (var bytes in new[] { approved, recomputed })
        {
            using var stream = new MemoryStream(bytes);
            using var parsed = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
            Assert.True(parsed.PageCount > 1);
        }
        var output = Environment.GetEnvironmentVariable("MEALTRACE_PDF_SAMPLE_DIR");
        if (string.IsNullOrWhiteSpace(output)) return;
        Directory.CreateDirectory(output);
        File.WriteAllBytes(Path.Combine(output, "as-approved.pdf"), approved);
        File.WriteAllBytes(Path.Combine(output, "recomputed.pdf"), recomputed);
    }

    private static readonly string[] ExpectedCsvHeaders58 =
    [
        "view", "kind", "periodStart", "periodEnd", "classId", "mealType",
        "mealDate", "servingVersionId", "pinnedSettlementId", "latestSettlementId",
        "ingredientUseId", "nutrientVersionId", "weightBasis", "sourceVersionId",
        "supplierRevisionId", "supplierName", "referenceDate", "lotRef", "sourceReason",
        "quantity", "unit", "kcal", "proteinG", "fatG", "carbG",
        "kcalPer100G", "proteinPer100G", "fatPer100G", "carbPer100G",
        "edibleFraction", "gramsPerMl", "grossGrams", "densityApplied", "edibleGrams",
        "algorithmVersion", "roundingVersion",
        "actor", "eventAt", "hash", "referenceStatus", "approvedBy", "approvedAt", "approvedHash",
        "reason", "validAt", "knownAt", "comparisonKind", "approvedValue", "recomputedValue", "delta",
        "classNameCurrent", "ingredientName", "deliveryRef", "settledPortions",
        "mealLevelServedPortions", "mealLevelServedPortionsStatus", "servedDishPortions", "dishCount"
    ];

    internal static List<string[]> ParseCsv(byte[] csv)
    {
        using var parser = new TextFieldParser(new MemoryStream(csv), Encoding.UTF8)
        {
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false
        };
        parser.SetDelimiters(",");

        var rows = new List<string[]>();
        while (!parser.EndOfData)
            rows.Add(parser.ReadFields()!);

        return rows;
    }

    private static string CellByHeader(string[] headers, string[] row, string name)
    {
        var idx = Array.IndexOf(headers, name);
        Assert.True(idx >= 0, $"Missing CSV header '{name}'.");
        return row[idx];
    }

    [Fact]
    public void CsvExport_IncludesBr061TraceabilityAndBr064RecomputedComparison()
    {
        var v1 = BuildPayload(Id(31), Id(20), servedPortions: 10, useQuantity: 1000m, useUnit: "g",
            alloc1Qty: 600m, alloc2Qty: 400m, nutrientVersionId: Id(91), reverseOrder: false);
        var v2 = BuildPayload(Id(32), Id(21), servedPortions: 12, useQuantity: 1200m, useUnit: "g",
            alloc1Qty: 800m, alloc2Qty: 400m, nutrientVersionId: Id(91), reverseOrder: false, correctionReason: "Adjusted");
        var comparison = MonthlyReportComparer.Compare(v1, v2);
        var validAt = new DateTimeOffset(2026, 12, 1, 2, 30, 0, TimeSpan.FromHours(7));
        var knownAt = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.FromHours(7));
        var classNames = new Dictionary<Guid, string> { [Id(1)] = "Lớp Mầm 1" };

        var bytes = MonthlyReportCsvExport.Write("RECOMPUTED", new string('c', 64), "actor-recompute", knownAt,
            v2, "UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE", "actor-approve", validAt, new string('a', 64),
            "Audit comparison reason", validAt, knownAt, comparison,
            "monthly-sum-away-from-zero-v1", classNames);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var csv = Encoding.UTF8.GetString(bytes);

        Assert.Contains("\"servingVersionId\"", csv);
        Assert.Contains("\"pinnedSettlementId\"", csv);
        Assert.Contains("\"latestSettlementId\"", csv);
        Assert.Contains("\"nutrientVersionId\"", csv);
        Assert.Contains("\"weightBasis\"", csv);
        Assert.Contains("\"referenceDate\"", csv);
        Assert.Contains("\"lotRef\"", csv);
        Assert.Contains("\"reason\"", csv);
        Assert.Contains("\"validAt\"", csv);
        Assert.Contains("\"knownAt\"", csv);
        Assert.Contains("\"NUTRIENT_DELTA\"", csv);
        Assert.Contains("\"INPUT_DIFFERENCE\"", csv);
        Assert.Contains("\"Audit comparison reason\"", csv);
        Assert.Contains(Id(32).ToString(), csv);
        Assert.Contains(Id(21).ToString(), csv);
        Assert.Contains(Id(91).ToString(), csv);
        Assert.Contains("\"gross\"", csv);
        Assert.Contains("\"L1\"", csv);
        Assert.Contains("\"2026-12-01\"", csv);

        var parsed = ParseCsv(bytes);
        var headers = parsed[0];
        Assert.Equal(58, headers.Length);
        Assert.Equal(ExpectedCsvHeaders58, headers);
        Assert.All(parsed, row => Assert.Equal(58, row.Length));

        var totalRow = parsed.Single(r => CellByHeader(headers, r, "kind") == "TOTAL");
        Assert.Equal("RECOMPUTED", CellByHeader(headers, totalRow, "view"));
        Assert.Equal("12", CellByHeader(headers, totalRow, "settledPortions"));
        Assert.Equal("22", CellByHeader(headers, totalRow, "servedDishPortions"));
        Assert.Equal("", CellByHeader(headers, totalRow, "classNameCurrent"));
        Assert.Equal("", CellByHeader(headers, totalRow, "dishCount"));

        var mealRow = parsed.Single(r => CellByHeader(headers, r, "kind") == "MEAL");
        Assert.Equal("", CellByHeader(headers, mealRow, "quantity"));
        Assert.Equal("", CellByHeader(headers, mealRow, "unit"));
        Assert.Equal("Lớp Mầm 1", CellByHeader(headers, mealRow, "classNameCurrent"));
        Assert.Equal("12", CellByHeader(headers, mealRow, "settledPortions"));
        Assert.Equal("", CellByHeader(headers, mealRow, "mealLevelServedPortions"));
        Assert.Equal("UNAVAILABLE", CellByHeader(headers, mealRow, "mealLevelServedPortionsStatus"));
        Assert.Equal("22", CellByHeader(headers, mealRow, "servedDishPortions"));
        Assert.Equal("2", CellByHeader(headers, mealRow, "dishCount"));

        var nutrientInput = parsed.Single(r => CellByHeader(headers, r, "kind") == "NUTRIENT_INPUT" &&
            CellByHeader(headers, r, "nutrientVersionId") == Id(91).ToString());
        Assert.Equal("1200", CellByHeader(headers, nutrientInput, "quantity"));
        Assert.Equal("g", CellByHeader(headers, nutrientInput, "unit"));
        Assert.Equal("gross", CellByHeader(headers, nutrientInput, "weightBasis"));
        Assert.Equal("100", CellByHeader(headers, nutrientInput, "kcalPer100G"));
        Assert.Equal("10", CellByHeader(headers, nutrientInput, "proteinPer100G"));
        Assert.Equal("5", CellByHeader(headers, nutrientInput, "fatPer100G"));
        Assert.Equal("2", CellByHeader(headers, nutrientInput, "carbPer100G"));
        Assert.Equal("1", CellByHeader(headers, nutrientInput, "edibleFraction"));
        Assert.Equal("1200", CellByHeader(headers, nutrientInput, "kcal"));
        Assert.Equal(v2.AlgorithmVersion, CellByHeader(headers, nutrientInput, "algorithmVersion"));
        Assert.Equal("monthly-sum-away-from-zero-v1", CellByHeader(headers, nutrientInput, "roundingVersion"));
        Assert.Equal(knownAt.ToUniversalTime().ToString("O"), CellByHeader(headers, nutrientInput, "eventAt"));
        Assert.Equal("Lớp Mầm 1", CellByHeader(headers, nutrientInput, "classNameCurrent"));
        Assert.Equal("", CellByHeader(headers, nutrientInput, "ingredientName"));

        var sourceTraces = parsed.Where(r => CellByHeader(headers, r, "kind") == "SOURCE_TRACE" &&
            CellByHeader(headers, r, "nutrientVersionId") == Id(91).ToString()).ToArray();
        Assert.Equal(2, sourceTraces.Length);
        Assert.Contains(sourceTraces, r => CellByHeader(headers, r, "quantity") == "800" && CellByHeader(headers, r, "deliveryRef") == "D1" && CellByHeader(headers, r, "lotRef") == "L1");
        Assert.Contains(sourceTraces, r => CellByHeader(headers, r, "quantity") == "400" && CellByHeader(headers, r, "deliveryRef") == "D2" && CellByHeader(headers, r, "lotRef") == "L2");

        var nutrientDeltas = parsed.Where(r => CellByHeader(headers, r, "kind") == "NUTRIENT_DELTA").ToArray();
        Assert.NotEmpty(nutrientDeltas);
        Assert.All(nutrientDeltas, r =>
        {
            for (var i = 50; i < 58; i++) Assert.Equal("", r[i]);
        });

        var inputDiffs = parsed.Where(r => CellByHeader(headers, r, "kind") == "INPUT_DIFFERENCE").ToArray();
        Assert.NotEmpty(inputDiffs);
        Assert.Contains(inputDiffs, r => CellByHeader(headers, r, "classNameCurrent") == "Lớp Mầm 1");
    }

    [Fact]
    public void CsvExport_PortionScenarios_Handles30x3Dishes_PinnedVsLatest_NullVsZero_AndSchoolWide()
    {
        var day = new MealDay { Id = Id(10), Date = new DateOnly(2026, 12, 1), MealType = "Lunch", SchoolYear = "2026" };
        var classA = new SchoolClass { Id = Id(1), Name = "Chồi 1", SchoolYear = "2026" };
        var classB = new SchoolClass { Id = Id(2), Name = "Chồi 2", SchoolYear = "2026" };
        var classNames = new Dictionary<Guid, string> { [classA.Id] = classA.Name, [classB.Id] = classB.Name };

        Serving BuildServing(Guid classId, Guid settlementId, params int[] dishPortions)
        {
            var serving = new Serving { Id = Guid.NewGuid(), MealDayId = day.Id, ClassId = classId };
            var sv = new ServingVersion
            {
                Id = Guid.NewGuid(), ServingId = serving.Id, Version = 1, MenuVersionId = Id(40),
                SettlementId = settlementId, SnapshotToken = "tok", ResponsibleStaffId = "staff",
                Dishes = dishPortions.Select((p, idx) => new ServedDish
                {
                    Id = Guid.NewGuid(),
                    PlannedRecipeVersionId = Id(70 + idx),
                    ActualRecipeVersionId = Id(70 + idx),
                    ServedPortions = p,
                    IngredientUses = []
                }).ToList()
            };
            serving.Versions = [sv];
            return serving;
        }

        // Case 1: 30 settled x 3 dishes (each 30 portions -> servedDishPortions=90, dishCount=3)
        // plus pinned=28 vs latest=30 -> uses latest=30.
        var pinned28 = new PortionSettlement { Id = Id(20), MealDayId = day.Id, ClassId = classA.Id, Version = 1, Count = 28, SettledBy = "admin", SettledAt = DateTimeOffset.UtcNow };
        var latest30 = new PortionSettlement { Id = Id(21), MealDayId = day.Id, ClassId = classA.Id, Version = 2, Count = 30, SettledBy = "admin", SettledAt = DateTimeOffset.UtcNow.AddMinutes(1), SupersedesId = pinned28.Id };
        var serving30x3 = BuildServing(classA.Id, pinned28.Id, 30, 30, 30);
        var payload30x3 = MonthlyReportCalculator.Calculate(
            new ReportDraftRequest(day.Date, day.Date, [classA.Id], ["Lunch"]),
            new DraftReadData([classA], [day], [pinned28, latest30], [serving30x3], new Dictionary<Guid, DraftSource>()));

        var csv30x3 = ParseCsv(MonthlyReportCsvExport.Write("AS_APPROVED", new string('a', 64), "admin", DateTimeOffset.UtcNow, payload30x3, classNames: classNames));
        var h = csv30x3[0];
        var total30x3 = csv30x3.Single(r => CellByHeader(h, r, "kind") == "TOTAL");
        var meal30x3 = csv30x3.Single(r => CellByHeader(h, r, "kind") == "MEAL");
        Assert.Equal("30", CellByHeader(h, total30x3, "settledPortions"));
        Assert.Equal("90", CellByHeader(h, total30x3, "servedDishPortions"));
        Assert.Equal(pinned28.Id.ToString(), CellByHeader(h, meal30x3, "pinnedSettlementId"));
        Assert.Equal(latest30.Id.ToString(), CellByHeader(h, meal30x3, "latestSettlementId"));
        Assert.Equal("30", CellByHeader(h, meal30x3, "settledPortions"));
        Assert.Equal("", CellByHeader(h, meal30x3, "mealLevelServedPortions"));
        Assert.Equal("UNAVAILABLE", CellByHeader(h, meal30x3, "mealLevelServedPortionsStatus"));
        Assert.Equal("90", CellByHeader(h, meal30x3, "servedDishPortions"));
        Assert.Equal("3", CellByHeader(h, meal30x3, "dishCount"));
        Assert.Equal("", CellByHeader(h, meal30x3, "quantity"));
        Assert.Equal("", CellByHeader(h, meal30x3, "unit"));

        // Case 2: 30/28/25 dish portions across 3 dishes -> servedDishPortions=83, dishCount=3
        var serving302825 = BuildServing(classA.Id, latest30.Id, 30, 28, 25);
        var payload302825 = MonthlyReportCalculator.Calculate(
            new ReportDraftRequest(day.Date, day.Date, [classA.Id], ["Lunch"]),
            new DraftReadData([classA], [day], [latest30], [serving302825], new Dictionary<Guid, DraftSource>()));
        var csv302825 = ParseCsv(MonthlyReportCsvExport.Write("AS_APPROVED", new string('a', 64), "admin", DateTimeOffset.UtcNow, payload302825, classNames: classNames));
        var meal302825 = csv302825.Single(r => CellByHeader(h, r, "kind") == "MEAL");
        Assert.Equal("83", CellByHeader(h, meal302825, "servedDishPortions"));
        Assert.Equal("3", CellByHeader(h, meal302825, "dishCount"));

        // Case 3: null vs 0 (Serving == null -> "", Serving != null with 0 portions -> "0")
        var payloadNullServing = MonthlyReportCalculator.Calculate(
            new ReportDraftRequest(day.Date, day.Date, [classA.Id], ["Lunch"]),
            new DraftReadData([classA], [day], [latest30], [], new Dictionary<Guid, DraftSource>()));
        var csvNullServing = ParseCsv(MonthlyReportCsvExport.Write("AS_APPROVED", new string('a', 64), "admin", DateTimeOffset.UtcNow, payloadNullServing, classNames: classNames));
        var mealNullServing = csvNullServing.Single(r => CellByHeader(h, r, "kind") == "MEAL");
        var totalNullServing = csvNullServing.Single(r => CellByHeader(h, r, "kind") == "TOTAL");
        Assert.Equal("", CellByHeader(h, mealNullServing, "servedDishPortions"));
        Assert.Equal("", CellByHeader(h, mealNullServing, "dishCount"));
        Assert.Equal("", CellByHeader(h, totalNullServing, "servedDishPortions"));

        var servingZero = BuildServing(classA.Id, latest30.Id, 0, 0);
        var payloadZero = MonthlyReportCalculator.Calculate(
            new ReportDraftRequest(day.Date, day.Date, [classA.Id], ["Lunch"]),
            new DraftReadData([classA], [day], [latest30], [servingZero], new Dictionary<Guid, DraftSource>()));
        var csvZero = ParseCsv(MonthlyReportCsvExport.Write("AS_APPROVED", new string('a', 64), "admin", DateTimeOffset.UtcNow, payloadZero, classNames: classNames));
        var mealZero = csvZero.Single(r => CellByHeader(h, r, "kind") == "MEAL");
        var totalZero = csvZero.Single(r => CellByHeader(h, r, "kind") == "TOTAL");
        Assert.Equal("0", CellByHeader(h, mealZero, "servedDishPortions"));
        Assert.Equal("2", CellByHeader(h, mealZero, "dishCount"));
        Assert.Equal("0", CellByHeader(h, totalZero, "servedDishPortions"));

        // Case 4: School-wide settlement (ClassId == null) shared between 2 classes -> empty settledPortions on both MEAL rows and TOTAL
        var schoolWide = new PortionSettlement { Id = Id(25), MealDayId = day.Id, ClassId = null, Version = 1, Count = 50, SettledBy = "admin", SettledAt = DateTimeOffset.UtcNow };
        var payloadSchoolWide = MonthlyReportCalculator.Calculate(
            new ReportDraftRequest(day.Date, day.Date, [classA.Id, classB.Id], ["Lunch"]),
            new DraftReadData([classA, classB], [day], [schoolWide], [], new Dictionary<Guid, DraftSource>()));
        var csvSchoolWide = ParseCsv(MonthlyReportCsvExport.Write("AS_APPROVED", new string('a', 64), "admin", DateTimeOffset.UtcNow, payloadSchoolWide, classNames: classNames));
        var totalSw = csvSchoolWide.Single(r => CellByHeader(h, r, "kind") == "TOTAL");
        var mealsSw = csvSchoolWide.Where(r => CellByHeader(h, r, "kind") == "MEAL").ToArray();
        Assert.Equal(2, mealsSw.Length);
        Assert.Equal("", CellByHeader(h, totalSw, "settledPortions"));
        Assert.All(mealsSw, m => Assert.Equal("", CellByHeader(h, m, "settledPortions")));
    }

    [Fact]
    public void CsvExport_OldSnapshotMissingIngredientName_SplitSource_DeliveryRef_FormulaInjection_AndMultiline()
    {
        var basePayload = BuildPayload(Id(31), Id(20), servedPortions: 10, useQuantity: 1200m, useUnit: "g",
            alloc1Qty: 800m, alloc2Qty: 400m, nutrientVersionId: Id(91), reverseOrder: false);
        var meal = basePayload.Projection.Meals.Single();
        var dish0 = meal.Serving!.Dishes.Single(d => d.IngredientUses.Count == 2);
        var splitUse = dish0.IngredientUses.Single(u => u.Allocations.Count == 2);
        var singleUse = dish0.IngredientUses.Single(u => u.Allocations.Count == 1);
        var useWithSnapshotName = splitUse with
        {
            IngredientName = "=SUM(1,1)\r\nGạo \"Tám\"",
            Allocations =
            [
                splitUse.Allocations[0] with
                {
                    Source = splitUse.Allocations[0].Source! with
                    {
                        SupplierName = "@EvilSupplier",
                        DeliveryRef = "-XK-001\nLine2",
                        LotRef = "+LOT-1"
                    }
                },
                splitUse.Allocations[1] with
                {
                    Source = splitUse.Allocations[1].Source! with
                    {
                        DeliveryRef = "XK-002",
                        LotRef = "LOT-2"
                    }
                }
            ]
        };
        var oldSnapshotUseNoName = singleUse with { IngredientName = null };
        var updatedPayload = basePayload with
        {
            Projection = basePayload.Projection with
            {
                Meals =
                [
                    meal with
                    {
                        Serving = meal.Serving with
                        {
                            Dishes = [dish0 with { IngredientUses = [useWithSnapshotName, oldSnapshotUseNoName] }]
                        }
                    }
                ]
            }
        };

        var nfdClassName = "+Lơ\u0301p\nChô\u0300i";
        var bytes = MonthlyReportCsvExport.Write("AS_APPROVED", new string('a', 64), "admin", DateTimeOffset.UtcNow,
            updatedPayload, classNames: new Dictionary<Guid, string> { [Id(1)] = nfdClassName });

        // Ensure CSV strings are not mutated with FormC normalization.
        Assert.Contains(nfdClassName, Encoding.UTF8.GetString(bytes));

        var parsed = ParseCsv(bytes);
        var h = parsed[0];
        Assert.Equal(58, h.Length);
        Assert.All(parsed, r => Assert.Equal(58, r.Length));

        var namedInput = parsed.Single(r => CellByHeader(h, r, "kind") == "NUTRIENT_INPUT" &&
            CellByHeader(h, r, "ingredientUseId") == useWithSnapshotName.Id.ToString());
        Assert.Equal("'" + nfdClassName, CellByHeader(h, namedInput, "classNameCurrent"));
        Assert.Equal("'=SUM(1,1)\r\nGạo \"Tám\"", CellByHeader(h, namedInput, "ingredientName"));
        Assert.Equal("1200", CellByHeader(h, namedInput, "quantity"));

        var oldInput = parsed.Single(r => CellByHeader(h, r, "kind") == "NUTRIENT_INPUT" &&
            CellByHeader(h, r, "ingredientUseId") == oldSnapshotUseNoName.Id.ToString());
        Assert.Equal("", CellByHeader(h, oldInput, "ingredientName"));

        var traces = parsed.Where(r => CellByHeader(h, r, "kind") == "SOURCE_TRACE" &&
            CellByHeader(h, r, "ingredientUseId") == useWithSnapshotName.Id.ToString()).ToArray();
        Assert.Equal(2, traces.Length);
        Assert.Contains(traces, r => CellByHeader(h, r, "quantity") == "800" &&
            CellByHeader(h, r, "supplierName") == "'@EvilSupplier" &&
            CellByHeader(h, r, "deliveryRef") == "'-XK-001\nLine2" &&
            CellByHeader(h, r, "lotRef") == "'+LOT-1");
        Assert.Contains(traces, r => CellByHeader(h, r, "quantity") == "400" &&
            CellByHeader(h, r, "deliveryRef") == "XK-002" &&
            CellByHeader(h, r, "lotRef") == "LOT-2");

        // Missing source artifact in SOURCE_TRACE leaves source metadata and deliveryRef empty without crashing.
        var missingSourceUse = oldSnapshotUseNoName with
        {
            Allocations = [oldSnapshotUseNoName.Allocations[0] with { Source = null }]
        };
        var missingSourcePayload = updatedPayload with
        {
            Projection = updatedPayload.Projection with
            {
                Meals =
                [
                    updatedPayload.Projection.Meals[0] with
                    {
                        Serving = updatedPayload.Projection.Meals[0].Serving! with
                        {
                            Dishes = [dish0 with { IngredientUses = [missingSourceUse] }]
                        }
                    }
                ]
            }
        };
        var missingSourceCsv = ParseCsv(MonthlyReportCsvExport.Write("AS_APPROVED", new string('a', 64), "admin", DateTimeOffset.UtcNow, missingSourcePayload));
        var missingTrace = missingSourceCsv.Single(r => CellByHeader(h, r, "kind") == "SOURCE_TRACE");
        Assert.Equal(missingSourceUse.Allocations[0].SourceEntryVersionId.ToString(), CellByHeader(h, missingTrace, "sourceVersionId"));
        Assert.Equal("", CellByHeader(h, missingTrace, "supplierName"));
        Assert.Equal("", CellByHeader(h, missingTrace, "deliveryRef"));
        Assert.Equal("", CellByHeader(h, missingTrace, "lotRef"));
    }

    [Fact]
    public void PdfExport_WordWrapAndSection2PageBreak_SucceedsWithNfcAndLotCode()
    {
        var payload = BuildPayload(Id(31), Id(20), servedPortions: 10, useQuantity: 1000m, useUnit: "g",
            alloc1Qty: 600m, alloc2Qty: 400m, nutrientVersionId: Id(91), reverseOrder: false);
        var meal = payload.Projection.Meals.Single();
        var nfdIngredient = "Ga\u0323o ta\u0301m tho\u031bm Ha\u0309i Ha\u0323u"; // NFD Vietnamese
        var multiDish = meal with
        {
            Serving = meal.Serving! with
            {
                Dishes = Enumerable.Range(0, 6).Select(i => meal.Serving.Dishes[0] with
                {
                    ServedPortions = 10 + i,
                    IngredientUses = meal.Serving.Dishes[0].IngredientUses.Select(u => u with
                    {
                        IngredientName = nfdIngredient,
                        Allocations = u.Allocations.Select(a => a with
                        {
                            Source = a.Source is null ? null : a.Source with
                            {
                                SupplierName = "Hợp tác xã Nông sản Sạch Đồng Bằng Sông Hồng",
                                LotRef = "LO-20261209-01",
                                DeliveryRef = "XK-20261209-0012"
                            }
                        }).ToArray()
                    }).ToArray()
                }).ToArray()
            }
        };
        var sample = payload with { Projection = payload.Projection with { Meals = [multiDish] } };
        var pdf = MonthlyReportPdfExport.Write("AS_APPROVED", new string('a', 64),
            "admin-id", new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.FromHours(7)),
            sample, "Đã kiểm tra đầy đủ", approvedHash: new string('a', 64),
            roundingVersion: "monthly-sum-away-from-zero-v1",
            classNames: new Dictionary<Guid, string> { [Id(1)] = "Mầm 1" });

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf[..5]));
        using var stream = new MemoryStream(pdf);
        using var parsed = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.True(parsed.PageCount > 1);
    }

    [Fact]
    public void PdfExport_RecomputedWithManyLongClassesAndNfd_SucceedsAndPaginates()
    {
        var basePayload = BuildPayload(Id(31), Id(20), servedPortions: 10, useQuantity: 1000m, useUnit: "g",
            alloc1Qty: 600m, alloc2Qty: 400m, nutrientVersionId: Id(91), reverseOrder: false);
        var templateMeal = basePayload.Projection.Meals.Single();
        var classIds = Enumerable.Range(1, 10).Select(Id).ToArray();
        var classNames = classIds.ToDictionary(
            id => id,
            id => $"Lơ\u0301p Mâ\u0300m Non Chất Lươ\u0323ng Cao {id.ToString()[..8]} – Cơ Sơ\u0309 Đô\u0300ng Bă\u0300ng Sông Hô\u0300ng");
        var meals = classIds.Select(cid => templateMeal with { ClassId = cid }).ToArray();
        var payload = basePayload with
        {
            Projection = basePayload.Projection with
            {
                Scope = basePayload.Projection.Scope with { ClassIds = classIds },
                Meals = meals
            }
        };
        var approvedHash = "9f8e7d6c5b4a39281716151413121110fedcba98765432100123456789abcdef";
        var recomputedHash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        var comparison = new MonthlyReportComparison(
            [new MonthlyReportNutrientDelta("kcal", 1000m, 1200m, 200m)],
            [new MonthlyReportInputDifference(Id(51), "INGREDIENT_QUANTITY", "1000 g", "1200 g", "Điều chỉnh số liệu") { ClassId = classIds[0] }]);

        var pdf = MonthlyReportPdfExport.Write("RECOMPUTED", recomputedHash, "recomputer",
            DateTimeOffset.UtcNow, payload, "Kiểm tra đối chiếu", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            "UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE", "approver", DateTimeOffset.UtcNow.AddDays(-1),
            approvedHash, comparison, "monthly-sum-away-from-zero-v1", classNames: classNames);
        var pdfNullApprovedHash = MonthlyReportPdfExport.Write("RECOMPUTED", recomputedHash, "recomputer",
            DateTimeOffset.UtcNow, payload, "Kiểm tra đối chiếu", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            "UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE", "approver", DateTimeOffset.UtcNow.AddDays(-1),
            null, comparison, "monthly-sum-away-from-zero-v1", classNames: classNames);

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf[..5]));
        Assert.NotEqual(pdf, pdfNullApprovedHash);
        using var stream = new MemoryStream(pdf);
        using var parsed = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.True(parsed.PageCount > 1);
    }

    [Fact]
    public async Task ReadTemporalAsync_MultiDatePeriod_ResolvesPerMealDateAndRespectsUtcPlus7Boundary()
    {
        using var factory = new AuthTestFactory();
        using var diScope = factory.Services.CreateScope();
        var db = diScope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        await db.Database.EnsureCreatedAsync();
        var repo = diScope.ServiceProvider.GetRequiredService<IReportDraftReadRepository>();

        var cls = new SchoolClass { Id = Id(1), Name = "A", SchoolYear = "2026-2027" };
        var day1 = new MealDay { Id = Id(10), Date = new DateOnly(2026, 12, 1), MealType = "Lunch", SchoolYear = "2026-2027" };
        var day2 = new MealDay { Id = Id(11), Date = new DateOnly(2026, 12, 20), MealType = "Lunch", SchoolYear = "2026-2027" };
        var menu1 = new Menu { Id = Id(41), MealDayId = day1.Id };
        var menu2 = new Menu { Id = Id(42), MealDayId = day2.Id };
        var mv1 = new MenuVersion { Id = Id(43), MenuId = menu1.Id, Version = 1 };
        var mv2 = new MenuVersion { Id = Id(44), MenuId = menu2.Id, Version = 1 };
        var recipe = new Recipe { Id = Id(70), Name = "Soup" };
        var rv = new RecipeVersion { Id = Id(71), RecipeId = recipe.Id, Version = 1 };
        var ingredient = new Ingredient { Id = Id(51), Name = "Rice", Unit = "g" };
        var supplier = new Supplier { Id = Id(90) };
        var sr = new SupplierRevision { Id = Id(91), SupplierId = supplier.Id, Version = 1, Name = "Farm", RecordedAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero) };
        var se1 = new IngredientSourceEntry { Id = Id(81), IngredientId = ingredient.Id };
        var se2 = new IngredientSourceEntry { Id = Id(82), IngredientId = ingredient.Id };
        var sev1 = new IngredientSourceEntryVersion
        {
            Id = Id(61), SourceEntryId = se1.Id, Version = 1, SupplierRevisionId = sr.Id,
            ReferenceDate = new DateOnly(2026, 12, 1), Quantity = 500, Unit = "g",
            RecordedAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(7))
        };
        var sev2 = new IngredientSourceEntryVersion
        {
            Id = Id(62), SourceEntryId = se2.Id, Version = 1, SupplierRevisionId = sr.Id,
            ReferenceDate = new DateOnly(2026, 12, 20), Quantity = 500, Unit = "g",
            RecordedAt = new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.FromHours(7))
        };
        var nutV1 = new IngredientVersion
        {
            Id = Id(151), IngredientId = ingredient.Id, Version = 1,
            EnergyKcalPer100G = 100, ProteinGPer100G = 10, FatGPer100G = 2, CarbGPer100G = 20, EdibleFraction = 1,
            EffectiveFrom = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.FromHours(7)),
            EffectiveTo = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.FromHours(7)),
            RecordedAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.FromHours(7))
        };
        var nutV2 = new IngredientVersion
        {
            Id = Id(152), IngredientId = ingredient.Id, Version = 2,
            EnergyKcalPer100G = 200, ProteinGPer100G = 15, FatGPer100G = 3, CarbGPer100G = 30, EdibleFraction = 1,
            EffectiveFrom = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.FromHours(7)),
            EffectiveTo = null,
            RecordedAt = new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.FromHours(7))
        };
        var nutV1RetroFix = new IngredientVersion
        {
            Id = Id(153), IngredientId = ingredient.Id, Version = 3,
            EnergyKcalPer100G = 120, ProteinGPer100G = 11, FatGPer100G = 2, CarbGPer100G = 22, EdibleFraction = 1,
            EffectiveFrom = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.FromHours(7)),
            EffectiveTo = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.FromHours(7)),
            SupersedesId = nutV1.Id,
            RecordedAt = new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.FromHours(7))
        };
        var st1 = new PortionSettlement { Id = Id(21), MealDayId = day1.Id, ClassId = cls.Id, Version = 1, Count = 10, SettledBy = "admin", SettledAt = new DateTimeOffset(2026, 12, 1, 7, 0, 0, TimeSpan.FromHours(7)) };
        var st2 = new PortionSettlement { Id = Id(22), MealDayId = day2.Id, ClassId = cls.Id, Version = 1, Count = 10, SettledBy = "admin", SettledAt = new DateTimeOffset(2026, 12, 20, 7, 0, 0, TimeSpan.FromHours(7)) };
        var s1 = new Serving { Id = Id(31), MealDayId = day1.Id, ClassId = cls.Id };
        var sv1 = new ServingVersion { Id = Id(32), ServingId = s1.Id, Version = 1, MenuVersionId = mv1.Id, SettlementId = st1.Id, SnapshotToken = "t1", ResponsibleStaffId = "s", RecordedAt = new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.FromHours(7)) };
        var d1 = new ServedDish { Id = Id(33), ServingVersionId = sv1.Id, PlannedRecipeVersionId = rv.Id, ActualRecipeVersionId = rv.Id, ServedPortions = 10 };
        var u1 = new IngredientUse { Id = Id(34), ServedDishId = d1.Id, IngredientId = ingredient.Id, NutrientVersionId = nutV1.Id, Quantity = 100, Unit = "g", WeightBasis = "gross" };
        var al1 = new SourceAllocation { Id = Id(35), IngredientUseId = u1.Id, SourceEntryVersionId = sev1.Id, Quantity = 100, Unit = "g" };

        var s2 = new Serving { Id = Id(36), MealDayId = day2.Id, ClassId = cls.Id };
        var sv2 = new ServingVersion { Id = Id(37), ServingId = s2.Id, Version = 1, MenuVersionId = mv2.Id, SettlementId = st2.Id, SnapshotToken = "t2", ResponsibleStaffId = "s", RecordedAt = new DateTimeOffset(2026, 12, 20, 11, 0, 0, TimeSpan.FromHours(7)) };
        var d2 = new ServedDish { Id = Id(38), ServingVersionId = sv2.Id, PlannedRecipeVersionId = rv.Id, ActualRecipeVersionId = rv.Id, ServedPortions = 10 };
        var u2 = new IngredientUse { Id = Id(39), ServedDishId = d2.Id, IngredientId = ingredient.Id, NutrientVersionId = nutV2.Id, Quantity = 100, Unit = "g", WeightBasis = "gross" };
        var al2 = new SourceAllocation { Id = Id(40), IngredientUseId = u2.Id, SourceEntryVersionId = sev2.Id, Quantity = 100, Unit = "g" };

        db.AddRange(cls, day1, day2, menu1, menu2, mv1, mv2, recipe, rv, ingredient, supplier, sr, se1, se2, sev1, sev2,
            nutV1, nutV2, nutV1RetroFix, st1, st2, s1, sv1, d1, u1, al1, s2, sv2, d2, u2, al2);
        await db.SaveChangesAsync();

        var scope = new ReportDraftRequest(day1.Date, day2.Date, [cls.Id], ["Lunch"]);

        // 02:00 UTC+7 on 2026-12-20 is 2026-12-19T19:00:00Z (previous UTC date!) — must accept Dec 20 receipt.
        // knownAt before Dec 25 -> Dec 1 uses nutV1 (100 kcal), Dec 20 uses nutV2 (200 kcal).
        var validEarlyMorningVn = new DateTimeOffset(2026, 12, 20, 2, 0, 0, TimeSpan.FromHours(7));
        var knownBeforeFix = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.FromHours(7));
        var beforeFix = MonthlyReportCalculator.Calculate(scope, await repo.ReadTemporalAsync(scope, validEarlyMorningVn, knownBeforeFix, CancellationToken.None));
        Assert.Equal("COMPLETE", beforeFix.CompletenessStatus);
        var meal1Before = beforeFix.Projection.Meals.Single(m => m.Date == day1.Date);
        var meal2Before = beforeFix.Projection.Meals.Single(m => m.Date == day2.Date);
        Assert.Equal(nutV1.Id, meal1Before.Serving!.Dishes[0].IngredientUses[0].NutrientVersionId);
        Assert.Equal(nutV2.Id, meal2Before.Serving!.Dishes[0].IngredientUses[0].NutrientVersionId);
        Assert.Equal(300m, beforeFix.Totals.Kcal.UnroundedTotalIfKnown);

        // knownAt after Dec 25 -> Dec 1 picks retroactive fix nutV1RetroFix (120 kcal), Dec 20 stays nutV2 (200 kcal).
        var knownAfterFix = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.FromHours(7));
        var afterFix = MonthlyReportCalculator.Calculate(scope, await repo.ReadTemporalAsync(scope, validEarlyMorningVn, knownAfterFix, CancellationToken.None));
        var meal1After = afterFix.Projection.Meals.Single(m => m.Date == day1.Date);
        var meal2After = afterFix.Projection.Meals.Single(m => m.Date == day2.Date);
        Assert.Equal(nutV1RetroFix.Id, meal1After.Serving!.Dishes[0].IngredientUses[0].NutrientVersionId);
        Assert.Equal(nutV2.Id, meal2After.Serving!.Dishes[0].IngredientUses[0].NutrientVersionId);
        Assert.Equal(320m, afterFix.Totals.Kcal.UnroundedTotalIfKnown);
    }

    [Fact]
    public async Task AuthenticatedHttpEndpoints_PersistDistinctJwtSubActorsAndReturnNoStoreHeaders()
    {
        using var factory = new AuthTestFactory();
        using var client = factory.CreateClient();
        var seeded = await factory.SeedUsersAsync();
        Guid admin1Id;
        Guid admin2Id;
        var admin2Email = "admin2@test.local";
        var dayDate = new DateOnly(2026, 12, 1);
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            admin1Id = (await users.FindByEmailAsync(seeded.AdminEmail))!.Id;
            var admin2 = new ApplicationUser { FullName = "Admin Two", UserName = admin2Email, Email = admin2Email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(admin2, seeded.Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(admin2, RoleNames.Admin)).Succeeded);
            admin2Id = admin2.Id;

            var day = new MealDay { Id = Id(510), Date = dayDate, MealType = "Lunch", SchoolYear = "2026-2027" };
            var menu = new Menu { Id = Id(511), MealDayId = day.Id };
            var mv = new MenuVersion { Id = Id(512), MenuId = menu.Id, Version = 1 };
            var recipe = new Recipe { Id = Id(513), Name = "Rice" };
            var rv = new RecipeVersion { Id = Id(514), RecipeId = recipe.Id, Version = 1 };
            var ing = new Ingredient { Id = Id(515), Name = "Grain", Unit = "g" };
            var nut = new IngredientVersion { Id = Id(516), IngredientId = ing.Id, Version = 1, EnergyKcalPer100G = 100, ProteinGPer100G = 10, FatGPer100G = 5, CarbGPer100G = 2, EdibleFraction = 1, EffectiveFrom = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), RecordedAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero) };
            var sup = new Supplier { Id = Id(517) };
            var sr = new SupplierRevision { Id = Id(518), SupplierId = sup.Id, Version = 1, Name = "Supplier One", RecordedAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero) };
            var se = new IngredientSourceEntry { Id = Id(519), IngredientId = ing.Id };
            var sev = new IngredientSourceEntryVersion { Id = Id(520), SourceEntryId = se.Id, Version = 1, SupplierRevisionId = sr.Id, ReferenceDate = dayDate, Quantity = 100, Unit = "g", LotRef = "LOT-1", RecordedAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero) };
            var st = new PortionSettlement { Id = Id(521), MealDayId = day.Id, ClassId = seeded.ClassId, Version = 1, Count = 10, SettledBy = admin1Id.ToString(), SettledAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero) };
            var serving = new Serving { Id = Id(522), MealDayId = day.Id, ClassId = seeded.ClassId };
            var sv = new ServingVersion { Id = Id(523), ServingId = serving.Id, Version = 1, MenuVersionId = mv.Id, SettlementId = st.Id, SnapshotToken = "tok", ResponsibleStaffId = "staff", RecordedAt = new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero) };
            var dish = new ServedDish { Id = Id(524), ServingVersionId = sv.Id, PlannedRecipeVersionId = rv.Id, ActualRecipeVersionId = rv.Id, ServedPortions = 10 };
            var use = new IngredientUse { Id = Id(525), ServedDishId = dish.Id, IngredientId = ing.Id, NutrientVersionId = nut.Id, Quantity = 100, Unit = "g", WeightBasis = "gross" };
            var alloc = new SourceAllocation { Id = Id(526), IngredientUseId = use.Id, SourceEntryVersionId = sev.Id, Quantity = 100, Unit = "g" };
            db.AddRange(day, menu, mv, recipe, rv, ing, nut, sup, sr, se, sev, st, serving, sv, dish, use, alloc);
            await db.SaveChangesAsync();
        }

        var token1 = await LoginAsync(client, seeded.AdminEmail, seeded.Password);
        var token2 = await LoginAsync(client, admin2Email, seeded.Password);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);
        var draftRes = await client.PostAsJsonAsync("/api/admin/reports/drafts",
            new MonthlyReportCreateRequest(dayDate, dayDate, [seeded.ClassId], ["Lunch"], Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, draftRes.StatusCode);
        Assert.Contains("no-store", draftRes.Headers.CacheControl?.ToString() ?? "");
        Assert.Equal("nosniff", Assert.Single(draftRes.Headers.GetValues("X-Content-Type-Options")));
        var draft = (await draftRes.Content.ReadFromJsonAsync<MonthlyReportView>())!;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);
        var approveRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/approve",
            new MonthlyReportApproveRequest(1, draft.InputsHash, "Approved by Admin 2"));
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);
        var approved = (await approveRes.Content.ReadFromJsonAsync<MonthlyReportApprovedView>())!;
        Assert.Equal(admin2Id.ToString(), approved.Document.ApprovedByUserId);
        Assert.NotEqual("admin", approved.Document.ApprovedByUserId);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);
        var recomputeRes = await client.PostAsJsonAsync($"/api/admin/reports/{draft.Id}/recomputations",
            new MonthlyReportRecomputeRequest(1, approved.ApprovedHash,
                new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.FromHours(7)),
                DateTimeOffset.UtcNow, "Recomputed by Admin 1"));
        Assert.Equal(HttpStatusCode.Created, recomputeRes.StatusCode);
        var recomputed = (await recomputeRes.Content.ReadFromJsonAsync<MonthlyReportRecomputedView>())!;
        Assert.Equal(admin1Id.ToString(), recomputed.Document.RecomputedByUserId);
        Assert.Equal(admin2Id.ToString(), recomputed.Document.ApprovedByUserId);
        Assert.Equal($"/api/reports/{draft.Id}?view=recomputed&artifactId={recomputed.Document.ArtifactId:D}",
            recomputeRes.Headers.Location?.ToString());

        var getRecomputed = await client.GetAsync(recomputeRes.Headers.Location!);
        Assert.Equal(HttpStatusCode.OK, getRecomputed.StatusCode);
        Assert.Contains("no-store", getRecomputed.Headers.CacheControl?.ToString() ?? "");
        Assert.Equal("nosniff", Assert.Single(getRecomputed.Headers.GetValues("X-Content-Type-Options")));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var reportRow = await db.MonthlyReports.AsNoTracking().SingleAsync(x => x.Id == draft.Id);
            var approvalRow = await db.MonthlyReportApprovals.AsNoTracking().SingleAsync(x => x.MonthlyReportId == draft.Id);
            var recomputeRow = await db.MonthlyReportRecomputations.AsNoTracking().SingleAsync(x => x.Id == recomputed.Document.ArtifactId);
            Assert.Equal(admin1Id.ToString(), reportRow.CreatedByUserId);
            Assert.Equal(admin2Id.ToString(), approvalRow.ApprovedByUserId);
            Assert.Equal(admin1Id.ToString(), recomputeRow.ActorUserId);
            Assert.Equal(approvalRow.ApprovedHash, MonthlyReportCalculator.Hash(approvalRow.CanonicalPayloadJson));
            Assert.Contains(admin2Id.ToString(), approvalRow.CanonicalPayloadJson);
            Assert.DoesNotContain("\"ApprovedByUserId\":\"admin\"", approvalRow.CanonicalPayloadJson);
        }
    }

    private static async Task<(
        Guid AdminId,
        Guid ClassId,
        ReportDraftRequest Scope,
        string ScopeJson,
        string ScopeHash,
        MonthlyReportPayload LivePayload,
        object PreMigrationPayload,
        string HistoricalPayloadJson,
        string HistoricalPayloadHash,
        string HistoricalInputsHash)> SeedPreMigrationReportContextAsync(AuthTestFactory factory, DateOnly dayDate)
    {
        var seeded = await factory.SeedUsersAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var adminId = (await users.FindByEmailAsync(seeded.AdminEmail))!.Id;

        var day = new MealDay { Id = Id(610), Date = dayDate, MealType = "Lunch", SchoolYear = "2026-2027" };
        var menu = new Menu { Id = Id(611), MealDayId = day.Id };
        var mv = new MenuVersion { Id = Id(612), MenuId = menu.Id, Version = 1 };
        var recipe = new Recipe { Id = Id(613), Name = "Cháo thịt" };
        var rv = new RecipeVersion { Id = Id(614), RecipeId = recipe.Id, Version = 1 };
        var ing = new Ingredient { Id = Id(615), Name = "Gạo tẻ", Unit = "g" };
        var nut = new IngredientVersion
        {
            Id = Id(616), IngredientId = ing.Id, Version = 1,
            EnergyKcalPer100G = 100, ProteinGPer100G = 10, FatGPer100G = 5, CarbGPer100G = 20, EdibleFraction = 1,
            EffectiveFrom = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero),
            RecordedAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero)
        };
        var sup = new Supplier { Id = Id(617) };
        var sr = new SupplierRevision
        {
            Id = Id(618), SupplierId = sup.Id, Version = 1, Name = "NCC Gạo Sạch",
            RecordedAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero)
        };
        var se = new IngredientSourceEntry { Id = Id(619), IngredientId = ing.Id };
        var sev = new IngredientSourceEntryVersion
        {
            Id = Id(620), SourceEntryId = se.Id, Version = 1, SupplierRevisionId = sr.Id,
            ReferenceDate = dayDate, Quantity = 100, Unit = "g", LotRef = "LOT-PREMIG",
            RecordedAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(7))
        };
        var st = new PortionSettlement
        {
            Id = Id(621), MealDayId = day.Id, ClassId = seeded.ClassId, Version = 1, Count = 10,
            SettledBy = adminId.ToString(), SettledAt = new DateTimeOffset(2026, 12, 1, 7, 0, 0, TimeSpan.FromHours(7))
        };
        var serving = new Serving { Id = Id(622), MealDayId = day.Id, ClassId = seeded.ClassId };
        var sv = new ServingVersion
        {
            Id = Id(623), ServingId = serving.Id, Version = 1, MenuVersionId = mv.Id,
            SettlementId = st.Id, SnapshotToken = "tok-pre", ResponsibleStaffId = "staff-pre",
            RecordedAt = new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.FromHours(7))
        };
        var dish = new ServedDish
        {
            Id = Id(624), ServingVersionId = sv.Id, PlannedRecipeVersionId = rv.Id,
            ActualRecipeVersionId = rv.Id, ServedPortions = 10
        };
        var use = new IngredientUse
        {
            Id = Id(625), ServedDishId = dish.Id, IngredientId = ing.Id,
            NutrientVersionId = nut.Id, Quantity = 100, Unit = "g", WeightBasis = "gross"
        };
        var alloc = new SourceAllocation
        {
            Id = Id(626), IngredientUseId = use.Id, SourceEntryVersionId = sev.Id, Quantity = 100, Unit = "g"
        };
        db.AddRange(day, menu, mv, recipe, rv, ing, nut, sup, sr, se, sev, st, serving, sv, dish, use, alloc);
        await db.SaveChangesAsync();

        var reader = scope.ServiceProvider.GetRequiredService<IReportDraftReadRepository>();
        var reportScope = new ReportDraftRequest(dayDate, dayDate, [seeded.ClassId], ["Lunch"]);
        var scopeJson = MonthlyReportCalculator.CanonicalJson(reportScope);
        var scopeHash = MonthlyReportCalculator.Hash(scopeJson);
        var livePayload = MonthlyReportCalculator.Calculate(reportScope, await reader.ReadAsync(reportScope, CancellationToken.None));

        var preMigrationProjection = ReportDraftPreviewTests.ToPreMigrationProjectionSnapshot(livePayload.Projection);
        var preMigrationProjectionJson = MonthlyReportCalculator.CanonicalJson(preMigrationProjection);
        var historicalInputsHash = MonthlyReportCalculator.Hash(preMigrationProjectionJson);
        var preMigrationPayload = new
        {
            livePayload.AlgorithmVersion,
            Projection = preMigrationProjection,
            livePayload.Totals,
            livePayload.CompletenessStatus,
            livePayload.Issues
        };
        var historicalPayloadJson = MonthlyReportCalculator.CanonicalJson(preMigrationPayload);
        var historicalPayloadHash = MonthlyReportCalculator.Hash(historicalPayloadJson);

        Assert.DoesNotContain("\"CookedPortions\"", historicalPayloadJson);
        Assert.DoesNotContain("\"MealServedPortions\"", historicalPayloadJson);
        Assert.DoesNotContain("\"VarianceReason\"", historicalPayloadJson);
        Assert.DoesNotContain("\"DishCookedPortions\"", historicalPayloadJson);

        return (adminId, seeded.ClassId, reportScope, scopeJson, scopeHash, livePayload,
            preMigrationPayload, historicalPayloadJson, historicalPayloadHash, historicalInputsHash);
    }

    [Fact]
    public async Task PreMigrationDraft_ApproveAsync_SucceedsWithoutStaleInputsAndPreservesInputsHash()
    {
        using var factory = new AuthTestFactory();
        var ctx = await SeedPreMigrationReportContextAsync(factory, new DateOnly(2026, 12, 1));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IMonthlyReportRepository>();

        var draftReport = new MonthlyReport
        {
            Id = Id(630),
            ScopeJson = ctx.ScopeJson,
            ScopeHash = ctx.ScopeHash,
            State = "DRAFT",
            CurrentVersion = 1,
            CreatedByUserId = ctx.AdminId.ToString()
        };
        var draftVersion = new MonthlyReportDraftVersion
        {
            Id = Id(631),
            MonthlyReportId = draftReport.Id,
            Version = 1,
            CanonicalPayloadJson = ctx.HistoricalPayloadJson,
            PayloadHash = ctx.HistoricalPayloadHash,
            InputsHash = ctx.HistoricalInputsHash,
            NutritionStatus = ctx.LivePayload.Projection.NutritionStatus,
            CompletenessStatus = ctx.LivePayload.CompletenessStatus,
            CreatedByUserId = ctx.AdminId.ToString()
        };
        db.MonthlyReports.Add(draftReport);
        db.MonthlyReportDraftVersions.Add(draftVersion);
        await db.SaveChangesAsync();

        var approved = await repository.ApproveAsync(
            draftReport.Id,
            new MonthlyReportApproveRequest(1, ctx.HistoricalInputsHash, "Duyệt nháp tiền migration"),
            ctx.AdminId.ToString(),
            CancellationToken.None);

        Assert.Equal("APPROVED", approved.State);
        Assert.Equal(ctx.HistoricalInputsHash, approved.Document.InputsHash);
    }

    [Fact]
    public async Task PreMigrationApprovedReport_ReadApprovedAndRecompute_PreserveApprovedHashWithZeroSpuriousDiffs()
    {
        using var factory = new AuthTestFactory();
        var ctx = await SeedPreMigrationReportContextAsync(factory, new DateOnly(2026, 12, 1));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IMonthlyReportRepository>();

        var historicalReport = new MonthlyReport
        {
            Id = Id(640),
            ScopeJson = ctx.ScopeJson,
            ScopeHash = ctx.ScopeHash,
            State = "APPROVED",
            CurrentVersion = 1,
            CreatedByUserId = ctx.AdminId.ToString()
        };
        var historicalDraftVersion = new MonthlyReportDraftVersion
        {
            Id = Id(641),
            MonthlyReportId = historicalReport.Id,
            Version = 1,
            CanonicalPayloadJson = ctx.HistoricalPayloadJson,
            PayloadHash = ctx.HistoricalPayloadHash,
            InputsHash = ctx.HistoricalInputsHash,
            NutritionStatus = ctx.LivePayload.Projection.NutritionStatus,
            CompletenessStatus = ctx.LivePayload.CompletenessStatus,
            CreatedByUserId = ctx.AdminId.ToString()
        };
        var approvedAt = new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(7));
        const string rounding = "monthly-sum-away-from-zero-v1";
        var historicalApprovalDoc = new
        {
            ReportId = historicalReport.Id,
            DraftVersionId = historicalDraftVersion.Id,
            Version = 1,
            InputsHash = ctx.HistoricalInputsHash,
            ctx.LivePayload.AlgorithmVersion,
            RoundingVersion = rounding,
            ApprovedByUserId = ctx.AdminId.ToString(),
            ApprovedAt = approvedAt,
            Reason = "Đã duyệt trước migration",
            Payload = ctx.PreMigrationPayload
        };
        var historicalApprovalJson = MonthlyReportCalculator.CanonicalJson(historicalApprovalDoc);
        var historicalApprovedHash = MonthlyReportCalculator.Hash(historicalApprovalJson);
        db.MonthlyReports.Add(historicalReport);
        db.MonthlyReportDraftVersions.Add(historicalDraftVersion);
        db.MonthlyReportApprovals.Add(new MonthlyReportApproval
        {
            Id = Id(642),
            MonthlyReportId = historicalReport.Id,
            DraftVersionId = historicalDraftVersion.Id,
            DraftVersion = 1,
            InputsHash = ctx.HistoricalInputsHash,
            AlgorithmVersion = ctx.LivePayload.AlgorithmVersion,
            RoundingVersion = rounding,
            CanonicalPayloadJson = historicalApprovalJson,
            ApprovedHash = historicalApprovedHash,
            ApprovedByUserId = ctx.AdminId.ToString(),
            ApprovedAt = approvedAt,
            Reason = "Đã duyệt trước migration"
        });
        await db.SaveChangesAsync();

        var readApproved = await repository.ReadApprovedAsync(historicalReport.Id, CancellationToken.None);
        Assert.NotNull(readApproved);
        Assert.Equal("APPROVED", readApproved.State);
        Assert.Equal(historicalApprovedHash, readApproved.ApprovedHash);
        Assert.False(await db.MonthlyReportDraftEvents.AsNoTracking().AnyAsync(e => e.MonthlyReportId == historicalReport.Id));

        var validAt = new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.FromHours(7));
        var knownAt = DateTimeOffset.UtcNow;
        var recomputed = await repository.RecomputeAsync(
            historicalReport.Id,
            new MonthlyReportRecomputeRequest(1, historicalApprovedHash, validAt, knownAt, "Đối chiếu báo cáo tiền migration"),
            ctx.AdminId.ToString(),
            CancellationToken.None);

        Assert.Equal("RECOMPUTED", recomputed.View);
        Assert.Equal(historicalApprovedHash, recomputed.Document.ApprovedHash);
        Assert.All(recomputed.Document.Comparison.NutrientDeltas, d => Assert.Equal(0m, d.Delta));
        Assert.Empty(recomputed.Document.Comparison.InputDifferences);
    }
}
