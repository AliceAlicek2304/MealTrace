using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Security;
using Microsoft.EntityFrameworkCore;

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
        .AddEndpointFilter(ApplySensitiveReportHeadersAsync)
        .WithTags("Report drafts")
        .WithName("PreviewReportDraft")
        .Produces<ReportDraftPreview>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest);

        var reports = app.MapGroup("/api/admin/reports").RequireAuthorization(p => p.RequireRole(RoleNames.Admin))
            .AddEndpointFilter(ApplySensitiveReportHeadersAsync)
            .WithTags("Monthly report drafts");
        reports.MapPost("/drafts", async (MonthlyReportCreateRequest request,
            IMonthlyReportRepository repository, HttpContext http, CancellationToken ct) =>
        {
            if (!TryActor(http, out var actor)) return Results.Unauthorized();
            try
            {
                var result = await repository.CreateAsync(request, actor, ct);
                return Results.Created($"/api/admin/reports/{result.Id}", result);
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { code = "INVALID_DRAFT_SCOPE", detail = ex.Message }); }
            catch (MonthlyReportConflictException ex) { return Results.Conflict(new { code = ex.Code }); }
            catch (Exception ex) when (IsTransientConcurrencyConflict(ex))
            { return Results.Conflict(new { code = "CONCURRENT_DRAFT_WRITE" }); }
        }).WithName("CreateMonthlyReportDraft")
            .Produces<MonthlyReportView>(StatusCodes.Status201Created);
        reports.MapGet("/{id:guid}", async (Guid id, string? view,
            IMonthlyReportRepository repository, CancellationToken ct) =>
        {
            if (view is not null && view != "as-approved")
                return Results.BadRequest(new { code = "INVALID_REPORT_VIEW" });
            if (view == "as-approved")
            {
                var approved = await repository.ReadApprovedAsync(id, ct);
                return approved is null ? Results.NotFound() : Results.Ok(approved);
            }
            var result = await repository.ReadAsync(id, ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).WithName("ReadMonthlyReportDraft")
            .Produces<MonthlyReportView>(StatusCodes.Status200OK);
        reports.MapGet("/{id:guid}/versions/{version:int}", async (Guid id, int version,
            IMonthlyReportRepository repository, CancellationToken ct) =>
        {
            var result = await repository.ReadVersionAsync(id, version, ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).WithName("ReadMonthlyReportDraftVersion")
            .Produces<MonthlyReportView>(StatusCodes.Status200OK);
        reports.MapPost("/{id:guid}/revisions", async (Guid id, MonthlyReportRevisionRequest request,
            IMonthlyReportRepository repository, HttpContext http, CancellationToken ct) =>
        {
            if (!TryActor(http, out var actor)) return Results.Unauthorized();
            try { return Results.Created($"/api/admin/reports/{id}",
                await repository.ReviseAsync(id, request, actor, ct)); }
            catch (ArgumentException ex) { return Results.BadRequest(new { code = "INVALID_DRAFT_REVISION", detail = ex.Message }); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (MonthlyReportConflictException ex) { return Results.Conflict(new { code = ex.Code }); }
            catch (Exception ex) when (IsTransientConcurrencyConflict(ex))
            { return Results.Conflict(new { code = "CONCURRENT_DRAFT_WRITE" }); }
        }).WithName("ReviseMonthlyReportDraft")
            .Produces<MonthlyReportView>(StatusCodes.Status201Created);
        reports.MapPost("/{id:guid}/reject", async (Guid id, MonthlyReportRejectRequest request,
            IMonthlyReportRepository repository, HttpContext http, CancellationToken ct) =>
        {
            if (!TryActor(http, out var actor)) return Results.Unauthorized();
            try { return Results.Ok(await repository.RejectAsync(id, request, actor, ct)); }
            catch (ArgumentException ex) { return Results.BadRequest(new { code = "INVALID_DRAFT_REJECTION", detail = ex.Message }); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (MonthlyReportConflictException ex) { return Results.Conflict(new { code = ex.Code }); }
            catch (Exception ex) when (IsTransientConcurrencyConflict(ex))
            { return Results.Conflict(new { code = "CONCURRENT_DRAFT_WRITE" }); }
            catch (DbUpdateException ex) when
                (ex.InnerException is Npgsql.PostgresException { SqlState: "23505",
                    ConstraintName: "IX_MonthlyReportDraftEvents_MonthlyReportId_Version_Kind" })
            { return Results.Conflict(new { code = "DRAFT_REJECTED" }); }
        }).WithName("RejectMonthlyReportDraft")
            .Produces<MonthlyReportView>(StatusCodes.Status200OK);
        reports.MapPost("/{id:guid}/approve", async (Guid id, MonthlyReportApproveRequest request,
            IMonthlyReportRepository repository, HttpContext http, CancellationToken ct) =>
        {
            if (!TryActor(http, out var actor)) return Results.Unauthorized();
            try { return Results.Ok(await repository.ApproveAsync(id, request, actor, ct)); }
            catch (ArgumentException ex) { return Results.BadRequest(new { code = "INVALID_APPROVAL", detail = ex.Message }); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (MonthlyReportConflictException ex) { return Results.Conflict(new { code = ex.Code }); }
            catch (MonthlyReportIncompleteException ex)
            { return Results.UnprocessableEntity(new { code = ex.Code }); }
            catch (Exception ex) when (IsTransientConcurrencyConflict(ex))
            { return Results.Conflict(new { code = "CONCURRENT_REPORT_CHANGE" }); }
            catch (DbUpdateException ex) when
                (ex.InnerException is Npgsql.PostgresException { SqlState: "23505",
                    ConstraintName: "IX_MonthlyReports_ScopeHash_Approved" })
            { return Results.Conflict(new { code = "SCOPE_ALREADY_APPROVED" }); }
            catch (DbUpdateException ex) when
                (ex.InnerException is Npgsql.PostgresException
                {
                    SqlState: "23505",
                    ConstraintName: "IX_MonthlyReportApprovals_MonthlyReportId" or "IX_MonthlyReportApprovals_DraftVersionId"
                })
            { return Results.Conflict(new { code = "REPORT_ALREADY_APPROVED" }); }
        }).WithName("ApproveMonthlyReport")
            .Produces<MonthlyReportApprovedView>(StatusCodes.Status200OK);
        reports.MapPost("/{id:guid}/recomputations", async (Guid id,
            MonthlyReportRecomputeRequest request, IMonthlyReportRepository repository,
            HttpContext http, CancellationToken ct) =>
        {
            if (!TryActor(http, out var actor)) return Results.Unauthorized();
            try
            {
                var result = await repository.RecomputeAsync(id, request, actor, ct);
                return Results.Created($"/api/reports/{id}?view=recomputed&artifactId={result.Document.ArtifactId:D}", result);
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { code = "INVALID_RECOMPUTATION", detail = ex.Message }); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (MonthlyReportConflictException ex) { return Results.Conflict(new { code = ex.Code }); }
            catch (MonthlyReportIncompleteException ex)
            { return Results.UnprocessableEntity(new { code = ex.Code }); }
            catch (Exception ex) when (IsTransientConcurrencyConflict(ex))
            { return Results.Conflict(new { code = "CONCURRENT_REPORT_CHANGE" }); }
        }).WithName("RecomputeMonthlyReport")
            .Produces<MonthlyReportRecomputedView>(StatusCodes.Status201Created);
        return app;
    }

    internal static ValueTask<object?> ApplySensitiveReportHeadersAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var headers = context.HttpContext.Response.Headers;
        headers.CacheControl = "no-store, private";
        headers.Pragma = "no-cache";
        headers.XContentTypeOptions = "nosniff";
        return next(context);
    }

    private static bool IsTransientConcurrencyConflict(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is Npgsql.PostgresException { SqlState: "40001" or "40P01" })
                return true;
        }
        return false;
    }

    private static bool TryActor(HttpContext http, out string actor)
    {
        var candidate = http.User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(candidate))
        {
            actor = string.Empty;
            return false;
        }
        actor = candidate.Trim();
        return true;
    }
}
