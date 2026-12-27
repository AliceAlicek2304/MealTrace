using System.Security.Claims;
using System.Text.Json;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Features.Reports;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
using MealTrace.Domain.Time;
using MealTrace.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MealTrace.Api.Features;

public static class MonthlyReportReadEndpoints
{
    private sealed record FrozenRead(string View, string Hash, string Actor, DateTimeOffset At,
        MonthlyReportPayload Payload, string? Reason = null, DateTimeOffset? ValidAt = null,
        DateTimeOffset? KnownAt = null, MonthlyReportComparison? Comparison = null,
        string? ReferenceStatus = null, string? ApprovedBy = null,
        DateTimeOffset? ApprovedAt = null, string? ApprovedHash = null,
        string? RoundingVersion = null, MonthlyReportPayload? ApprovedPayload = null);
    public sealed record InspectorScopeRequest(Guid UserId, Guid ClassId, DateOnly FromDate,
        DateOnly ThroughDate);
    public sealed record ScopedMonthlyReportResponse(string View, string SourceHash, bool Redacted,
        string Actor, DateTimeOffset At, string? Reason, DateTimeOffset? ValidAt,
        DateTimeOffset? KnownAt, string? ReferenceStatus, string? ApprovedBy,
        DateTimeOffset? ApprovedAt, string? ApprovedHash, MonthlyReportPayload Payload,
        MonthlyReportComparison? Comparison);
    public sealed record ScopedMonthlyReportTraceResponse(string View, string SourceHash,
        ReportDraftPreview Projection);
    public sealed record InspectorScopeResponse(Guid Id, Guid UserId, Guid MonthlyReportId,
        Guid ClassId, DateOnly FromDate, DateOnly ThroughDate);

    public static IEndpointRouteBuilder MapMonthlyReportReadEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reports").RequireAuthorization()
            .AddEndpointFilter(ReportDraftEndpoints.ApplySensitiveReportHeadersAsync)
            .WithTags("Monthly reports");
        group.MapGet("/{id:guid}", async (Guid id, string? view, Guid? artifactId,
            HttpContext http, MealTraceDbContext db, IMonthlyReportRepository repository,
            CancellationToken ct) =>
        {
            if (!ValidView(view, artifactId)) return Results.BadRequest(new { code = "INVALID_REPORT_VIEW" });
            if (!await CanReadAsync(id, http, db, ct)) return Results.Forbid();
            var frozen = await LoadAsync(id, view, artifactId, repository, ct);
            return frozen is null ? Results.NotFound() : Results.Ok(new ScopedMonthlyReportResponse(
                frozen.View, frozen.Hash, true, frozen.Actor, frozen.At, frozen.Reason,
                frozen.ValidAt, frozen.KnownAt, frozen.ReferenceStatus, frozen.ApprovedBy,
                frozen.ApprovedAt, frozen.ApprovedHash, Redact(frozen.Payload), frozen.Comparison));
        }).WithName("ReadScopedMonthlyReport")
            .Produces<ScopedMonthlyReportResponse>(StatusCodes.Status200OK);
        group.MapGet("/{id:guid}/trace", async (Guid id, string? view, Guid? artifactId,
            HttpContext http, MealTraceDbContext db, IMonthlyReportRepository repository,
            CancellationToken ct) =>
        {
            if (!ValidView(view, artifactId)) return Results.BadRequest(new { code = "INVALID_REPORT_VIEW" });
            if (!await CanReadAsync(id, http, db, ct)) return Results.Forbid();
            var frozen = await LoadAsync(id, view, artifactId, repository, ct);
            return frozen is null ? Results.NotFound() : Results.Ok(new ScopedMonthlyReportTraceResponse(
                frozen.View, frozen.Hash, Redact(frozen.Payload).Projection));
        }).WithName("ReadScopedMonthlyReportTrace")
            .Produces<ScopedMonthlyReportTraceResponse>(StatusCodes.Status200OK);
        group.MapGet("/{id:guid}/csv", async (Guid id, string? view, Guid? artifactId,
            HttpContext http, MealTraceDbContext db, IMonthlyReportRepository repository,
            CancellationToken ct) =>
        {
            if (!ValidView(view, artifactId)) return Results.BadRequest(new { code = "INVALID_REPORT_VIEW" });
            if (!await CanReadAsync(id, http, db, ct)) return Results.Forbid();
            var frozen = await LoadAsync(id, view, artifactId, repository, ct);
            if (frozen is null) return Results.NotFound();
            var payload = Redact(frozen.Payload);
            var classNames = await LoadClassNamesAsync(payload, db, ct);
            var bytes = MonthlyReportCsvExport.Write(frozen.View, frozen.Hash,
                frozen.Actor, frozen.At, payload, frozen.ReferenceStatus,
                frozen.ApprovedBy, frozen.ApprovedAt, frozen.ApprovedHash,
                frozen.Reason, frozen.ValidAt, frozen.KnownAt, frozen.Comparison,
                frozen.RoundingVersion, classNames);
            return Results.File(bytes, "text/csv; charset=utf-8", $"mealtrace-{frozen.View.ToLowerInvariant()}-{id}.csv");
        }).WithName("ExportScopedMonthlyReportCsv")
            .Produces<Stream>(StatusCodes.Status200OK, "text/csv");
        group.MapGet("/{id:guid}/pdf", async (Guid id, string? view, Guid? artifactId,
            HttpContext http, MealTraceDbContext db, IMonthlyReportRepository repository,
            CancellationToken ct) =>
        {
            if (!ValidView(view, artifactId)) return Results.BadRequest(new { code = "INVALID_REPORT_VIEW" });
            if (!await CanReadAsync(id, http, db, ct)) return Results.Forbid();
            var frozen = await LoadAsync(id, view, artifactId, repository, ct);
            if (frozen is null) return Results.NotFound();
            var payload = Redact(frozen.Payload);
            var (ingredientNames, classNames) = await LoadDisplayNamesAsync(payload, db, ct);
            var bytes = MonthlyReportPdfExport.Write(frozen.View, frozen.Hash,
                frozen.Actor, frozen.At, payload, frozen.Reason,
                frozen.ValidAt, frozen.KnownAt, frozen.ReferenceStatus,
                frozen.ApprovedBy, frozen.ApprovedAt, frozen.ApprovedHash, frozen.Comparison,
                frozen.RoundingVersion, ingredientNames, classNames, frozen.ApprovedPayload);
            return Results.File(bytes, "application/pdf", $"mealtrace-{frozen.View.ToLowerInvariant()}-{id}.pdf");
        }).WithName("ExportScopedMonthlyReportPdf")
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf");

        var admin = app.MapGroup("/api/admin/reports").RequireAuthorization(p => p.RequireRole(RoleNames.Admin))
            .AddEndpointFilter(ReportDraftEndpoints.ApplySensitiveReportHeadersAsync);
        admin.MapPost("/{id:guid}/inspector-scopes", async (Guid id, InspectorScopeRequest request,
            HttpContext http, MealTraceDbContext db, CancellationToken ct) =>
        {
            if (!Guid.TryParse(http.User.FindFirstValue("sub") ?? http.User.FindFirstValue(ClaimTypes.NameIdentifier),
                out var adminId))
                return Results.Unauthorized();
            if (request.UserId == Guid.Empty || request.ClassId == Guid.Empty ||
                request.FromDate == default || request.ThroughDate < request.FromDate)
                return Results.BadRequest(new { code = "INVALID_INSPECTOR_SCOPE" });
            var report = await db.MonthlyReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (report is null) return Results.NotFound();
            if (report.State != "APPROVED")
                return Results.Conflict(new { code = "REPORT_NOT_APPROVED" });
            var scope = JsonSerializer.Deserialize<ReportDraftRequest>(report.ScopeJson)!;
            if (!scope.ClassIds.Contains(request.ClassId) || request.FromDate != scope.PeriodStart ||
                request.ThroughDate != scope.PeriodEnd)
                return Results.BadRequest(new { code = "INVALID_INSPECTOR_SCOPE" });
            var today = SchoolTime.Today(DateTimeOffset.UtcNow);
            if (!await db.InspectorGrants.AsNoTracking().AnyAsync(x => x.UserId == request.UserId &&
                x.ExpiresOn >= today, ct))
                return Results.BadRequest(new { code = "INSPECTOR_GRANT_INACTIVE" });
            if (await db.MonthlyReportInspectorScopes.AsNoTracking().AnyAsync(x =>
                x.UserId == request.UserId && x.MonthlyReportId == id && x.ClassId == request.ClassId &&
                x.RevokedAt == null, ct))
                return Results.Conflict(new { code = "INSPECTOR_SCOPE_ALREADY_ACTIVE" });
            var row = new MonthlyReportInspectorScope { UserId = request.UserId,
                MonthlyReportId = id, ClassId = request.ClassId, FromDate = request.FromDate,
                ThroughDate = request.ThroughDate, GrantedById = adminId };
            db.MonthlyReportInspectorScopes.Add(row);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException
                { SqlState: "23505", ConstraintName: "IX_MonthlyReportInspectorScopes_Active_User_Report_Class" })
            {
                return Results.Conflict(new { code = "INSPECTOR_SCOPE_ALREADY_ACTIVE" });
            }
            return Results.Created($"/api/admin/reports/{id}/inspector-scopes/{row.Id}",
                new InspectorScopeResponse(row.Id, row.UserId, row.MonthlyReportId,
                    row.ClassId, row.FromDate, row.ThroughDate));
        }).WithName("GrantMonthlyReportInspectorScope")
            .Produces<InspectorScopeResponse>(StatusCodes.Status201Created);
        admin.MapDelete("/{id:guid}/inspector-scopes/{scopeId:guid}", async (Guid id,
            Guid scopeId, MealTraceDbContext db, CancellationToken ct) =>
        {
            var changed = await db.MonthlyReportInspectorScopes.Where(x => x.Id == scopeId &&
                x.MonthlyReportId == id && x.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow), ct);
            return changed == 1 ? Results.NoContent() : Results.NotFound();
        }).WithName("RevokeMonthlyReportInspectorScope")
            .Produces(StatusCodes.Status204NoContent);
        return app;
    }

    private static bool ValidView(string? view, Guid? artifactId) =>
        (view is null or "as-approved" && artifactId is null) ||
        (view == "recomputed" && artifactId is { } id && id != Guid.Empty);

    private static async Task<FrozenRead?> LoadAsync(Guid id, string? view, Guid? artifactId,
        IMonthlyReportRepository repository, CancellationToken ct)
    {
        if (view == "recomputed")
        {
            var recomputed = await repository.ReadRecomputedAsync(id, artifactId!.Value, ct);
            if (recomputed is null) return null;
            var approval = await repository.ReadApprovedAsync(id, ct)
                ?? throw new InvalidOperationException("Recomputed approval missing.");
            return new("RECOMPUTED", recomputed.Hash,
                recomputed.Document.RecomputedByUserId, recomputed.Document.RecomputedAt,
                recomputed.Document.Payload, recomputed.Document.Reason,
                recomputed.Document.ValidAt, recomputed.Document.KnownAt,
                recomputed.Document.Comparison, recomputed.Document.ReferenceStatus,
                recomputed.Document.ApprovedByUserId, recomputed.Document.ApprovedAt,
                recomputed.Document.ApprovedHash, approval.Document.RoundingVersion, approval.Document.Payload);
        }
        var approved = await repository.ReadApprovedAsync(id, ct);
        return approved is null ? null : new("AS_APPROVED", approved.ApprovedHash,
            approved.Document.ApprovedByUserId, approved.Document.ApprovedAt,
            approved.Document.Payload, approved.Document.Reason,
            ApprovedBy: approved.Document.ApprovedByUserId,
            ApprovedAt: approved.Document.ApprovedAt, ApprovedHash: approved.ApprovedHash,
            RoundingVersion: approved.Document.RoundingVersion);
    }

    private static async Task<bool> CanReadAsync(Guid id, HttpContext http,
        MealTraceDbContext db, CancellationToken ct)
    {
        if (http.User.IsInRole(RoleNames.Admin)) return true;
        if (RoleNames.All.Any(http.User.IsInRole) ||
            !Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return false;
        var report = await db.MonthlyReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (report is null) return false;
        var scope = JsonSerializer.Deserialize<ReportDraftRequest>(report.ScopeJson);
        if (scope is null) return false;
        var today = SchoolTime.Today(DateTimeOffset.UtcNow);
        if (!await db.InspectorGrants.AsNoTracking().AnyAsync(x => x.UserId == userId &&
            x.ExpiresOn >= today, ct)) return false;
        var grants = await db.MonthlyReportInspectorScopes.AsNoTracking().Where(x =>
            x.UserId == userId && x.MonthlyReportId == id && x.RevokedAt == null).ToListAsync(ct);
        return scope.ClassIds.All(classId => grants.Any(x => x.ClassId == classId &&
            x.FromDate <= scope.PeriodStart && x.ThroughDate >= scope.PeriodEnd));
    }

    private static async Task<IReadOnlyDictionary<Guid, string>> LoadClassNamesAsync(
        MonthlyReportPayload payload, MealTraceDbContext db, CancellationToken ct)
    {
        var classIds = payload.Projection.Meals.Select(x => x.ClassId)
            .Concat(payload.Projection.Scope.ClassIds).Distinct().ToArray();
        return classIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Classes.AsNoTracking()
                .Where(x => classIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
    }

    private static async Task<(IReadOnlyDictionary<Guid, string> IngredientNames, IReadOnlyDictionary<Guid, string> ClassNames)>
        LoadDisplayNamesAsync(MonthlyReportPayload payload, MealTraceDbContext db, CancellationToken ct)
    {
        var ingredientIds = payload.Projection.Meals.SelectMany(x => x.Serving?.Dishes ?? [])
            .SelectMany(x => x.IngredientUses).Select(x => x.IngredientId).Distinct().ToArray();
        var ingredientNames = ingredientIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Ingredients.AsNoTracking()
                .Where(x => ingredientIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var classNames = await LoadClassNamesAsync(payload, db, ct);
        return (ingredientNames, classNames);
    }

    private static MonthlyReportPayload Redact(MonthlyReportPayload payload) => payload with
    {
        Projection = payload.Projection with
        {
            Meals = payload.Projection.Meals.Select(meal => meal with
            {
                Serving = meal.Serving is null ? null : meal.Serving with
                {
                    Dishes = meal.Serving.Dishes.Select(dish => dish with
                    {
                        IngredientUses = dish.IngredientUses.Select(use => use with
                        {
                            Allocations = use.Allocations.Select(a => a with
                            { Source = a.Source is null ? null : a.Source with { SupplierContact = null } }).ToArray()
                        }).ToArray()
                    }).ToArray()
                }
            }).ToArray()
        }
    };
}
