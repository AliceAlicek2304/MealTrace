using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Security;

namespace MealTrace.Api.Features;

public static class ReportDraftEndpoints
{
    public static IEndpointRouteBuilder MapReportDraftEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/report-drafts/preview", async (ReportDraftRequest request,
            ReportDraftService service, CancellationToken ct) =>
        {
            try { return Results.Ok(await service.PreviewAsync(request, ct)); }
            catch (ArgumentException ex) { return Results.BadRequest(new { code = "INVALID_DRAFT_SCOPE", detail = ex.Message }); }
        })
        .RequireAuthorization(p => p.RequireRole(RoleNames.Admin))
        .WithTags("Report drafts")
        .WithName("PreviewReportDraft")
        .Produces<ReportDraftPreview>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest);
        return app;
    }
}
