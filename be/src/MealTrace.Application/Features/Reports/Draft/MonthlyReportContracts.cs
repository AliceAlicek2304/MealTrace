using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MealTrace.Application.Features.Reports.Draft;

public sealed record MonthlyReportCreateRequest(DateOnly PeriodStart, DateOnly PeriodEnd,
    Guid[] ClassIds, string[] MealTypes, Guid? ClientRequestId = null);
public sealed record MonthlyReportRevisionRequest(int ExpectedVersion, string InputsHash);
public sealed record MonthlyReportRejectRequest(int ExpectedVersion, string InputsHash, string Reason);
public sealed record NutrientSum(decimal KnownSum, int UnknownUses, decimal? UnroundedTotalIfKnown);
public sealed record MonthlyReportTotals(int? SettledPortions, int? ServedDishPortions,
    int MissingSettlementMeals, int MissingServingMeals,
    NutrientSum Kcal, NutrientSum ProteinG, NutrientSum FatG, NutrientSum CarbG);
public sealed record MonthlyReportPayload(string AlgorithmVersion, ReportDraftPreview Projection,
    MonthlyReportTotals Totals, string CompletenessStatus, IReadOnlyList<DraftIssue> Issues);
public sealed record MonthlyReportView(Guid Id, int Version, string State, string InputsHash,
    string PayloadHash, MonthlyReportPayload Payload, DateTimeOffset CreatedAt);

public sealed class MonthlyReportConflictException(string code) : Exception(code)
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
        NutrientSum Sum(IEnumerable<decimal?> values)
        {
            var all = values.ToArray();
            var known = all.Where(x => x.HasValue).Sum(x => x!.Value);
            var missing = all.Count(x => !x.HasValue);
            return new(known, missing, !missingActualUses && missing == 0 ? known : null);
        }
        var missingSettlements = projection.Meals.Count(x => x.LatestSettlement is null);
        var missingServings = projection.Meals.Count(x => x.Serving is null);
        var totals = new MonthlyReportTotals(
            missingSettlements == 0 ? projection.Meals.Sum(x => x.LatestSettlement!.Count) : null,
            missingServings == 0 ? projection.Meals.SelectMany(x => x.Serving!.Dishes).Sum(x => x.ServedPortions) : null,
            missingSettlements, missingServings,
            Sum(uses.Select(x => x.Nutrition?.Kcal)), Sum(uses.Select(x => x.Nutrition?.ProteinG)),
            Sum(uses.Select(x => x.Nutrition?.FatG)), Sum(uses.Select(x => x.Nutrition?.CarbG)));
        var issues = projection.Issues.ToList();
        issues.Add(new("MONTHLY_ROUNDING_UNRESOLVED", "No approved monthly rounding rule is configured."));
        issues.Add(new("HISTORICAL_CORRECTION_UNRESOLVED", "Historical correction policy is not settled."));
        if (uses.Any(x => x.NutrientVersionId is null))
            issues.Add(new("NULL_PIN_FALLBACK_UNRESOLVED", "Unpinned nutrient inputs are not inferred."));
        var incomplete = missingActualUses || projection.Meals.Any(x => x.Issues.Count > 0 || x.LatestSettlement is null) ||
            uses.Any(x => x.SourceStatus != "COMPLETE" || x.Nutrition?.Status != "COMPLETE");
        return new("actual-use-v1-unrounded", projection, totals,
            incomplete ? "INCOMPLETE" : "UNRESOLVED", issues);
    }

    public static string CanonicalJson<T>(T value) => JsonSerializer.Serialize(value);
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
