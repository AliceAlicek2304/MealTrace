using MealTrace.Application.Features.Reports.Draft;

namespace MealTrace.Application.Abstractions.Repositories;

public interface IReportDraftReadRepository
{
    Task<DraftReadData> ReadAsync(ReportDraftRequest request, CancellationToken ct);
    Task<DraftReadData> ReadTemporalAsync(ReportDraftRequest request, DateTimeOffset validAt,
        DateTimeOffset knownAt, CancellationToken ct);
}
