using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Security;

namespace MealTrace.Api.Features;

public static class MonthlyReportDiscoveryEndpoints
{
    public static IEndpointRouteBuilder MapMonthlyReportDiscoveryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/reports", async (DateOnly? periodStart, DateOnly? periodEnd,
            Guid? classId, string? state, int? page, int? pageSize,
            IMonthlyReportRepository repository, CancellationToken ct) =>
        {
            var number = page ?? 1;
            var size = pageSize ?? 20;
            if (number < 1 || size is < 1 or > 50 ||
                (long)(number - 1) * size > int.MaxValue - size ||
                classId == Guid.Empty ||
                (periodStart is not null && periodEnd is not null && periodStart > periodEnd) ||
                (state is not null && state is not ("DRAFT" or "REJECTED" or "APPROVED")))
                return Results.BadRequest(new { code = "INVALID_REPORT_QUERY" });
            return Results.Ok(await repository.ListAsync(new(periodStart, periodEnd,
                classId, state, number, size), ct));
        })
        .RequireAuthorization(p => p.RequireRole(RoleNames.Admin))
        .AddEndpointFilter(ReportDraftEndpoints.ApplySensitiveReportHeadersAsync)
        .WithTags("Monthly report drafts")
        .WithName("ListMonthlyReports")
        .WithSummary("Tìm báo cáo tháng đã lưu")
        .WithDescription("Lọc chính xác periodStart, periodEnd, classId và state; mặc định page=1, pageSize=20, tối đa 50. Sắp xếp reportCreatedAt giảm dần rồi id giảm dần. Trả metadata để mở lại bằng GET /api/admin/reports/{id}; không trả payload.")
        .Produces<MonthlyReportPage>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest);
        return app;
    }
}
