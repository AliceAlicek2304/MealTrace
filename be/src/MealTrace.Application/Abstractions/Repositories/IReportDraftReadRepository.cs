using MealTrace.Application.Features.Reports.Draft;

namespace MealTrace.Application.Abstractions.Repositories;

public interface IReportDraftReadRepository
{
    Task<DraftReadData> ReadAsync(ReportDraftRequest request, CancellationToken ct);
}
