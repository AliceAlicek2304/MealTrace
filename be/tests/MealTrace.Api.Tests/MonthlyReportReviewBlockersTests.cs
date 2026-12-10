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
        public List<(Guid SettlementId, string SnapshotToken)> ValidatedCalls { get; } = [];

        public Task<ServingVersion?> FindVersionByClientRequestIdAsync(Guid clientRequestId, CancellationToken ct = default) => Task.FromResult<ServingVersion?>(null);
        public Task<Serving?> FindServingWithVersionAsync(Guid servingId, CancellationToken ct = default) =>
            Task.FromResult(_servings.GetValueOrDefault(servingId));
        public Task<IReadOnlyDictionary<Guid, string>> FindIngredientNamesAsync(Guid[] ingredientIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
        public Task<Serving?> FindServingByClassAndMealDayAsync(Guid mealDayId, Guid classId, CancellationToken ct = default) =>
            Task.FromResult(_servings.Values.FirstOrDefault(s => s.MealDayId == mealDayId && s.ClassId == classId));
        public Task<bool> MealDayIsActiveAndMatchesClassAsync(Guid mealDayId, Guid classId, CancellationToken ct = default) => Task.FromResult(true);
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
        public void AddServing(Serving serving) => _servings[serving.Id] = serving;
        public void AddServingVersion(ServingVersion version) => _servings[version.ServingId].Versions.Add(version);
    }

    private sealed class NoOpUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
        public Task<IDataTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IDataTransaction> BeginTransactionAsync(System.Data.IsolationLevel isolation, CancellationToken cancellationToken = default) => throw new NotSupportedException();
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
            Guid.NewGuid(), Id(10), Id(1), Id(40), st1, "token-v1", SampleDishes()));

        var v2 = await service.AddServingVersionAsync(created.Id, new CreateServingVersionRequest(
            1, "Repin after portion amendment", SampleDishes(), st2, "token-v2"));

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
            Guid.NewGuid(), Id(10), Id(1), Id(40), Id(201), "token-v1", SampleDishes()));

        var partialEx = await Assert.ThrowsAsync<KitchenException>(() => service.AddServingVersionAsync(
            created.Id, new CreateServingVersionRequest(1, "Missing token", SampleDishes(), Id(202), null)));
        Assert.Equal(400, partialEx.Status);
        Assert.Equal("INVALID_SETTLEMENT_SNAPSHOT", partialEx.Code);

        repo.Status = ServingSettlementValidationStatus.Stale;
        var staleEx = await Assert.ThrowsAsync<KitchenException>(() => service.AddServingVersionAsync(
            created.Id, new CreateServingVersionRequest(1, "Stale settlement", SampleDishes(), Id(202), "old-token")));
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
        var payload = BuildPayload(Id(31), Id(20), servedPortions: 10, useQuantity: 1000m, useUnit: "g",
            alloc1Qty: 600m, alloc2Qty: 400m, nutrientVersionId: Id(91), reverseOrder: false);
        var meal = payload.Projection.Meals.Single();
        var longSupplier = "Nhà cung cấp " + new string('Á', 180);
        var meals = Enumerable.Range(0, 12).Select(i => meal with
        {
            Date = meal.Date.AddDays(i),
            Serving = meal.Serving! with
            {
                Dishes = meal.Serving.Dishes.Select(d => d with
                {
                    IngredientUses = d.IngredientUses.Select(u => u with
                    {
                        Allocations = u.Allocations.Select(a => a with
                        {
                            Source = a.Source is null ? null : a.Source with { SupplierName = longSupplier }
                        }).ToArray()
                    }).ToArray()
                }).ToArray()
            }
        }).ToArray();
        var sample = payload with { Projection = payload.Projection with { Meals = meals } };
        var at = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(7));
        var approved = MonthlyReportPdfExport.Write("AS_APPROVED", new string('a', 64),
            "admin-id", at, sample, "Đã kiểm tra", approvedHash: new string('a', 64),
            roundingVersion: "monthly-sum-away-from-zero-v1");
        var comparison = new MonthlyReportComparison(
            [new MonthlyReportNutrientDelta("kcal", 1000, 1200, 200)],
            [new MonthlyReportInputDifference(Id(51), "INGREDIENT_QUANTITY", "1000 g", "1200 g",
                "Điều chỉnh theo chứng từ")]);
        var recomputed = MonthlyReportPdfExport.Write("RECOMPUTED", new string('b', 64),
            "recomputer-id", at, sample, "Tính lại theo dữ liệu lịch sử", at, at,
            "UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE", "admin-id", at.AddDays(-1),
            new string('a', 64), comparison, "monthly-sum-away-from-zero-v1");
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

        var bytes = MonthlyReportCsvExport.Write("RECOMPUTED", new string('c', 64), "actor-recompute", knownAt,
            v2, "UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE", "actor-approve", validAt, new string('a', 64),
            "Audit comparison reason", validAt, knownAt, comparison,
            "monthly-sum-away-from-zero-v1");
        var csv = Encoding.UTF8.GetString(bytes);

        Assert.Contains("\"Loại dòng\"", csv);
        Assert.Contains("\"Kỳ báo cáo\"", csv);
        Assert.Contains("\"Ngày ăn\"", csv);
        Assert.Contains("\"Lớp\"", csv);
        Assert.Contains("\"Bữa ăn\"", csv);
        Assert.Contains("\"Nguyên liệu / Chỉ tiêu\"", csv);
        Assert.Contains("\"Số lượng\"", csv);
        Assert.Contains("\"Đơn vị\"", csv);
        Assert.Contains("\"Nhà cung cấp\"", csv);
        Assert.Contains("\"Ngày phiếu nguồn\"", csv);
        Assert.Contains("\"Số lô / Chứng từ\"", csv);
        Assert.Contains("\"Kcal\"", csv);
        Assert.Contains("\"Đạm (g)\"", csv);
        Assert.Contains("\"Béo (g)\"", csv);
        Assert.Contains("\"Carb (g)\"", csv);
        Assert.Contains("\"Trạng thái / Ghi chú\"", csv);
        Assert.Contains("\"Mã kiểm tra (SHA-256)\"", csv);
        Assert.Contains("\"Tổng hợp\"", csv);
        Assert.Contains("\"Bữa ăn\"", csv);
        Assert.Contains("\"Dinh dưỡng\"", csv);
        Assert.Contains("\"Truy xuất nguồn\"", csv);
        Assert.Contains("\"Chênh lệch\"", csv);
        Assert.Contains("RECOMPUTED", csv);
        Assert.Contains("Audit comparison reason", csv);
        Assert.Contains(Id(91).ToString(), csv);
        Assert.Contains("khối lượng thô", csv);
        Assert.Contains("Lô: L1", csv);
        Assert.Contains("01/12/2026", csv);
        Assert.Contains(",1200,\"g\"", csv);
        Assert.Contains(v2.AlgorithmVersion, csv);
        Assert.Contains("monthly-sum-away-from-zero-v1", csv);

        var lines = csv.TrimStart('\uFEFF').Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var headers = lines[0].TrimEnd('\r').Split(',');
        Assert.Equal(17, headers.Length);
        Assert.All(lines, line => Assert.Equal(17, SplitCsvLine(line.TrimEnd('\r')).Length));
        var nutrientInput = SplitCsvLine(lines.Single(x => x.StartsWith("\"Dinh dưỡng\",", StringComparison.Ordinal) &&
            x.Contains(Id(91).ToString(), StringComparison.Ordinal)).TrimEnd('\r'));
        string Field(string name) => nutrientInput[Array.IndexOf(headers.Select(x => x.Trim('"')).ToArray(), name)];
        Assert.Equal("1200", Field("Số lượng"));
        Assert.Equal("g", Field("Đơn vị"));
        Assert.Equal("1200", Field("Kcal"));
        Assert.Equal("120", Field("Đạm (g)"));
        Assert.Equal("60", Field("Béo (g)"));
        Assert.Equal("24", Field("Carb (g)"));
        Assert.Contains("100 kcal", Field("Trạng thái / Ghi chú"));
        Assert.Contains("10g đạm", Field("Trạng thái / Ghi chú"));
        Assert.Contains("5g béo", Field("Trạng thái / Ghi chú"));
        Assert.Contains("2g carb", Field("Trạng thái / Ghi chú"));
        Assert.Equal(new string('c', 64), Field("Mã kiểm tra (SHA-256)"));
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

    private static string[] SplitCsvLine(string line)
    {
        var cells = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (ch == ',' && !inQuotes)
            {
                cells.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(ch);
            }
        }
        cells.Add(current.ToString());
        return [.. cells];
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
}
