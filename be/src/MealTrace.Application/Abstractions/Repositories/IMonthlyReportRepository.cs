using MealTrace.Application.Features.Reports.Draft;

namespace MealTrace.Application.Abstractions.Repositories;

public interface IMonthlyReportRepository
{
    Task<MonthlyReportPage> ListAsync(MonthlyReportListRequest request, CancellationToken ct);
    Task<MonthlyReportView> CreateAsync(MonthlyReportCreateRequest request, string actor, CancellationToken ct);
    Task<MonthlyReportView?> ReadAsync(Guid id, CancellationToken ct);
    Task<MonthlyReportView?> ReadVersionAsync(Guid id, int version, CancellationToken ct);
    Task<MonthlyReportApprovedView?> ReadApprovedAsync(Guid id, CancellationToken ct);
    Task<MonthlyReportRecomputedView> RecomputeAsync(Guid id, MonthlyReportRecomputeRequest request,
        string actor, CancellationToken ct);
    Task<MonthlyReportRecomputedView?> ReadRecomputedAsync(Guid id, Guid artifactId, CancellationToken ct);
    Task<MonthlyReportApprovedView> ApproveAsync(Guid id, MonthlyReportApproveRequest request, string actor, CancellationToken ct);
    Task<MonthlyReportView> ReviseAsync(Guid id, MonthlyReportRevisionRequest request, string actor, CancellationToken ct);
    Task<MonthlyReportView> RejectAsync(Guid id, MonthlyReportRejectRequest request, string actor, CancellationToken ct);
}
