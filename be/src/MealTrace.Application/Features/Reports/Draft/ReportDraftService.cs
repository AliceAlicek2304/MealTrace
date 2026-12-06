using MealTrace.Application.Abstractions.Repositories;

namespace MealTrace.Application.Features.Reports.Draft;

public sealed class ReportDraftService(IReportDraftReadRepository reader)
{
    public async Task<ReportDraftPreview> PreviewAsync(ReportDraftRequest request, CancellationToken ct)
    {
        var scope = NormalizeScope(request);
        var data = await reader.ReadAsync(scope, ct);
        if (data.Classes.Count != scope.ClassIds.Length)
            throw new ArgumentException("One or more selected classes do not exist.");
        return ReportDraftCalculator.Calculate(scope, data);
    }

    public static ReportDraftRequest NormalizeScope(ReportDraftRequest request)
    {
        if (request is null || request.PeriodStart == default || request.PeriodEnd < request.PeriodStart ||
            request.PeriodEnd.DayNumber - request.PeriodStart.DayNumber > 30 ||
            request.ClassIds is null || request.ClassIds.Length is < 1 or > 50 ||
            request.ClassIds.Any(id => id == Guid.Empty) || request.ClassIds.Distinct().Count() != request.ClassIds.Length ||
            request.MealTypes is null || request.MealTypes.Length is < 1 or > 10 ||
            request.MealTypes.Any(x => string.IsNullOrWhiteSpace(x) || x != x.Trim() || x.Length > 60) ||
            request.MealTypes.Distinct(StringComparer.Ordinal).Count() != request.MealTypes.Length)
            throw new ArgumentException("Invalid report draft scope.");
        return request with {
            ClassIds = request.ClassIds.Order().ToArray(),
            MealTypes = request.MealTypes.Order(StringComparer.Ordinal).ToArray()
        };
    }
}
