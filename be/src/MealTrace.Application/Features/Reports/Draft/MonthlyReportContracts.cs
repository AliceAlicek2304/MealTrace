using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MealTrace.Application.Features.Reports.Draft;

public sealed record MonthlyReportCreateRequest(DateOnly PeriodStart, DateOnly PeriodEnd,
    Guid[] ClassIds, string[] MealTypes, Guid? ClientRequestId = null);
public sealed record MonthlyReportListRequest(DateOnly? PeriodStart, DateOnly? PeriodEnd,
    Guid? ClassId, string? State, int Page, int PageSize);
public sealed record MonthlyReportSummary(Guid Id, DateOnly PeriodStart, DateOnly PeriodEnd,
    Guid[] ClassIds, string[] MealTypes, int Version, string State, DateTimeOffset ReportCreatedAt);
public sealed record MonthlyReportPage(IReadOnlyList<MonthlyReportSummary> Items, int Total,
    int Page, int PageSize);
public sealed record MonthlyReportRevisionRequest(int ExpectedVersion, string InputsHash);
public sealed record MonthlyReportRejectRequest(int ExpectedVersion, string InputsHash, string Reason);
public sealed record MonthlyReportApproveRequest(int ExpectedVersion, string InputsHash, string Reason);
public sealed record MonthlyReportRecomputeRequest(int ExpectedVersion, string ApprovedHash,
    DateTimeOffset ValidAt, DateTimeOffset KnownAt, string Reason);
public sealed record MonthlyReportNutrientDelta(string Nutrient, decimal Approved, decimal Recomputed,
    decimal Delta);
public sealed record MonthlyReportInputDifference(Guid InputId, string Kind, string? ApprovedValue,
    string? RecomputedValue, string? Reason)
{
    public Guid? ClassId { get; init; }
}
public sealed record MonthlyReportComparison(IReadOnlyList<MonthlyReportNutrientDelta> NutrientDeltas,
    IReadOnlyList<MonthlyReportInputDifference> InputDifferences);
public sealed record MonthlyReportRecomputedDocument(Guid ReportId, Guid ArtifactId, string View,
    string ApprovedHash, string ApprovedByUserId, DateTimeOffset ApprovedAt,
    int DraftVersion, DateTimeOffset ValidAt, DateTimeOffset KnownAt,
    string Reason, string RecomputedByUserId, DateTimeOffset RecomputedAt,
    MonthlyReportPayload Payload, MonthlyReportComparison Comparison,
    string ReferenceStatus);
public sealed record MonthlyReportRecomputedView(string View, string Hash,
    MonthlyReportRecomputedDocument Document);
public sealed record NutrientSum(decimal KnownSum, int UnknownUses, decimal? UnroundedTotalIfKnown,
    decimal? RoundedTotalIfKnown = null);
public sealed record MonthlyReportTotals(int? SettledPortions, int? ServedDishPortions,
    int MissingSettlementMeals, int MissingServingMeals,
    NutrientSum Kcal, NutrientSum ProteinG, NutrientSum FatG, NutrientSum CarbG);
public sealed record MonthlyReportPayload(string AlgorithmVersion, ReportDraftPreview Projection,
    MonthlyReportTotals Totals, string CompletenessStatus, IReadOnlyList<DraftIssue> Issues);
public sealed record MonthlyReportView(Guid Id, int Version, string State, string InputsHash,
    string PayloadHash, MonthlyReportPayload Payload, DateTimeOffset CreatedAt);
public sealed record MonthlyReportApprovalDocument(Guid ReportId, Guid DraftVersionId, int Version,
    string InputsHash, string AlgorithmVersion, string RoundingVersion,
    string ApprovedByUserId, DateTimeOffset ApprovedAt, string Reason, MonthlyReportPayload Payload);
public sealed record MonthlyReportApprovedView(string State, string ApprovedHash,
    MonthlyReportApprovalDocument Document);

public sealed class MonthlyReportConflictException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
public sealed class MonthlyReportIncompleteException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public static class MonthlyReportCalculator
{
    public static MonthlyReportPayload Calculate(ReportDraftRequest scope, DraftReadData data)
    {
        var projection = ReportDraftCalculator.Calculate(scope, data, includeNutrition: true);
        var uses = projection.Meals.SelectMany(x => x.Serving?.Dishes ?? [])
            .SelectMany(x => x.IngredientUses).ToArray();
        var missingActualUses = projection.Meals.Count == 0 || projection.Meals.Any(x =>
            x.Serving is null || x.Serving.Dishes.Count == 0 ||
            x.Serving.Dishes.Any(d => d.IngredientUses.Count == 0));
        NutrientSum Sum(IEnumerable<decimal?> values, int digits)
        {
            var all = values.ToArray();
            var known = all.Where(x => x.HasValue).Sum(x => x!.Value);
            var missing = all.Count(x => !x.HasValue);
            var complete = !missingActualUses && missing == 0;
            return new(known, missing, complete ? known : null,
                complete ? Math.Round(known, digits, MidpointRounding.AwayFromZero) : null);
        }
        var missingSettlements = projection.Meals.Count(x => x.LatestSettlement is null);
        var hasSchoolWideSettlement = projection.Meals.Any(x => x.LatestSettlement is { ClassId: null });
        var missingServings = projection.Meals.Count(x => x.Serving is null);
        var totals = new MonthlyReportTotals(
            missingSettlements == 0 && !hasSchoolWideSettlement
                ? projection.Meals.Sum(x => x.LatestSettlement!.Count) : null,
            missingServings == 0 ? projection.Meals.SelectMany(x => x.Serving!.Dishes).Sum(x => x.ServedPortions) : null,
            missingSettlements, missingServings,
            Sum(uses.Select(x => x.Nutrition?.Kcal), 0), Sum(uses.Select(x => x.Nutrition?.ProteinG), 1),
            Sum(uses.Select(x => x.Nutrition?.FatG), 1), Sum(uses.Select(x => x.Nutrition?.CarbG), 1));
        var issues = projection.Issues.ToList();
        if (uses.Any(x => x.NutrientVersionId is null))
            issues.Add(new("MISSING_NUTRIENT_VERSION", "Unpinned nutrient inputs are not inferred."));
        var incomplete = missingActualUses || projection.Issues.Count > 0 ||
            projection.Meals.Any(x => x.Issues.Count > 0 || x.LatestSettlement is null) ||
            uses.Any(x => x.SourceStatus != "COMPLETE" || x.Nutrition?.Status != "COMPLETE");
        return new("actual-use-v2-monthly", projection, totals,
            incomplete ? "INCOMPLETE" : "COMPLETE", issues);
    }

    public static string CanonicalJson<T>(T value) => JsonSerializer.Serialize(value);
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
