using System.Data;
using System.Text.Json;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Time;
using Microsoft.EntityFrameworkCore;

namespace MealTrace.Infrastructure.Persistence.Repositories;

internal sealed class MonthlyReportRepository(MealTraceDbContext db, IReportDraftReadRepository reader)
    : IMonthlyReportRepository
{
    private bool Postgres => db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;

    public async Task<MonthlyReportPage> ListAsync(MonthlyReportListRequest request, CancellationToken ct)
    {
        var start = request.PeriodStart?.ToString("yyyy-MM-dd");
        var end = request.PeriodEnd?.ToString("yyyy-MM-dd");
        var classId = request.ClassId?.ToString("D");
        // ScopeJson is stored as text. Filter in SQL before pagination; only the selected page is deserialized.
        var reports = Postgres
            ? db.MonthlyReports.FromSqlInterpolated($"""
                SELECT * FROM "MonthlyReports" WHERE
                  (CAST({start} AS text) IS NULL OR "ScopeJson"::jsonb->>'PeriodStart' = CAST({start} AS text)) AND
                  (CAST({end} AS text) IS NULL OR "ScopeJson"::jsonb->>'PeriodEnd' = CAST({end} AS text)) AND
                  (CAST({classId} AS text) IS NULL OR ("ScopeJson"::jsonb->'ClassIds') ? CAST({classId} AS text))
                """)
            : db.MonthlyReports.FromSqlInterpolated($"""
                SELECT * FROM "MonthlyReports" WHERE
                  ({start} IS NULL OR json_extract("ScopeJson", '$.PeriodStart') = {start}) AND
                  ({end} IS NULL OR json_extract("ScopeJson", '$.PeriodEnd') = {end}) AND
                  ({classId} IS NULL OR EXISTS (
                      SELECT 1 FROM json_each("ScopeJson", '$.ClassIds') WHERE value = {classId}))
                """);
        var current = reports.AsNoTracking().Select(report => new
        {
            report.Id, report.ScopeJson, report.CurrentVersion, report.CreatedAt,
            State = report.State == "APPROVED" ? "APPROVED" :
                db.MonthlyReportDraftEvents.Any(e => e.MonthlyReportId == report.Id &&
                    e.Version == report.CurrentVersion && e.Kind == "REJECTED") ? "REJECTED" : "DRAFT"
        });
        if (request.State is not null) current = current.Where(x => x.State == request.State);
        var total = await current.CountAsync(ct);
        var page = await current.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToListAsync(ct);
        var items = page.Select(x =>
        {
            var scope = JsonSerializer.Deserialize<ReportDraftRequest>(x.ScopeJson)
                ?? throw new InvalidOperationException("Stored monthly report scope missing.");
            return new MonthlyReportSummary(x.Id, scope.PeriodStart, scope.PeriodEnd,
                scope.ClassIds, scope.MealTypes, x.CurrentVersion, x.State, x.CreatedAt);
        }).ToArray();
        return new(items, total, request.Page, request.PageSize);
    }

    public async Task<MonthlyReportView> CreateAsync(MonthlyReportCreateRequest request, string actor, CancellationToken ct)
    {
        var scope = ReportDraftService.NormalizeScope(new(request.PeriodStart, request.PeriodEnd,
            request.ClassIds, request.MealTypes));
        if (request.ClientRequestId == Guid.Empty) throw new ArgumentException("Invalid client request ID.");
        var scopeJson = MonthlyReportCalculator.CanonicalJson(scope);
        var scopeHash = MonthlyReportCalculator.Hash(scopeJson);
        try { return await CreateOnceAsync(request, scope, scopeJson, scopeHash, actor, ct); }
        catch (DbUpdateException ex) when (request.ClientRequestId is not null &&
            ex.InnerException is Npgsql.PostgresException { SqlState: "23505",
                ConstraintName: "IX_MonthlyReports_ClientRequestId" })
        {
            // A concurrent request committed this client key after our snapshot began.
            db.ChangeTracker.Clear();
            var existing = await db.MonthlyReports.AsNoTracking()
                .SingleAsync(x => x.ClientRequestId == request.ClientRequestId, ct);
            if (existing.ScopeHash != scopeHash)
                throw new MonthlyReportConflictException("IDEMPOTENCY_SCOPE_CONFLICT");
            return await LoadViewAsync(existing.Id, ct) ?? throw new InvalidOperationException("Draft version missing.");
        }
    }

    private async Task<MonthlyReportView> CreateOnceAsync(MonthlyReportCreateRequest request,
        ReportDraftRequest scope, string scopeJson, string scopeHash, string actor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(
            Postgres ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
        if (request.ClientRequestId is { } clientId)
        {
            var existing = await db.MonthlyReports.AsNoTracking()
                .SingleOrDefaultAsync(x => x.ClientRequestId == clientId, ct);
            if (existing is not null)
            {
                if (existing.ScopeHash != scopeHash) throw new MonthlyReportConflictException("IDEMPOTENCY_SCOPE_CONFLICT");
                var previous = await LoadViewAsync(existing.Id, ct) ?? throw new InvalidOperationException("Draft version missing.");
                await tx.CommitAsync(ct);
                return previous;
            }
        }
        var data = await reader.ReadAsync(scope, ct);
        if (data.Classes.Count != scope.ClassIds.Length)
            throw new ArgumentException("One or more selected classes do not exist.");
        var payload = MonthlyReportCalculator.Calculate(scope, data);
        var report = new MonthlyReport { ClientRequestId = request.ClientRequestId,
            ScopeJson = scopeJson, ScopeHash = scopeHash, CreatedByUserId = actor };
        var version = MakeVersion(report.Id, 1, null, payload, actor);
        db.MonthlyReports.Add(report);
        db.MonthlyReportDraftVersions.Add(version);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(report, version, "DRAFT");
    }

    public async Task<MonthlyReportView?> ReadAsync(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(
            Postgres ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
        if (Postgres) await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
        var view = await LoadViewAsync(id, ct);
        await tx.CommitAsync(ct);
        return view;
    }

    public async Task<MonthlyReportView?> ReadVersionAsync(Guid id, int number, CancellationToken ct)
    {
        if (number < 1) return null;
        await using var tx = await db.Database.BeginTransactionAsync(
            Postgres ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
        if (Postgres) await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
        var report = await db.MonthlyReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (report is null) return null;
        var version = await db.MonthlyReportDraftVersions.AsNoTracking()
            .SingleOrDefaultAsync(x => x.MonthlyReportId == id && x.Version == number, ct);
        if (version is null) return null;
        var rejected = await db.MonthlyReportDraftEvents.AsNoTracking().AnyAsync(x => x.MonthlyReportId == id &&
            x.Version == number && x.Kind == "REJECTED", ct);
        var view = View(report, version, rejected ? "REJECTED" :
            report.State == "APPROVED" && report.CurrentVersion == number ? "APPROVED" : "DRAFT");
        await tx.CommitAsync(ct);
        return view;
    }

    public async Task<MonthlyReportApprovedView?> ReadApprovedAsync(Guid id, CancellationToken ct)
    {
        var approval = await db.MonthlyReportApprovals.AsNoTracking()
            .SingleOrDefaultAsync(x => x.MonthlyReportId == id, ct);
        if (approval is null) return null;
        if (MonthlyReportCalculator.Hash(approval.CanonicalPayloadJson) != approval.ApprovedHash)
            throw new InvalidOperationException("Approved monthly report hash mismatch.");
        var document = JsonSerializer.Deserialize<MonthlyReportApprovalDocument>(approval.CanonicalPayloadJson)
            ?? throw new InvalidOperationException("Approved monthly report document missing.");
        return new("APPROVED", approval.ApprovedHash, document);
    }

    public async Task<MonthlyReportRecomputedView> RecomputeAsync(Guid id,
        MonthlyReportRecomputeRequest request, string actor, CancellationToken ct)
    {
        if (request.ExpectedVersion < 1 || request.ApprovedHash?.Length != 64 ||
            !request.ApprovedHash.All(Uri.IsHexDigit) || string.IsNullOrWhiteSpace(request.Reason) ||
            request.Reason.Length > 2000 || request.ValidAt == default || request.KnownAt == default ||
            request.ValidAt > request.KnownAt || request.KnownAt > DateTimeOffset.UtcNow)
            throw new ArgumentException("Expected version, approved hash, validAt, knownAt and reason are required.");
        await using var tx = await db.Database.BeginTransactionAsync(
            Postgres ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
        var report = await db.MonthlyReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new KeyNotFoundException("Monthly report not found.");
        if (report.State != "APPROVED" || report.CurrentVersion != request.ExpectedVersion)
            throw new MonthlyReportConflictException("EXPECTED_REPORT_STATE_CONFLICT");
        var approval = await db.MonthlyReportApprovals.AsNoTracking()
            .SingleOrDefaultAsync(x => x.MonthlyReportId == id, ct)
            ?? throw new MonthlyReportConflictException("APPROVAL_MISSING");
        if (!string.Equals(approval.ApprovedHash, request.ApprovedHash, StringComparison.OrdinalIgnoreCase))
            throw new MonthlyReportConflictException("APPROVED_HASH_CONFLICT");
        if (MonthlyReportCalculator.Hash(approval.CanonicalPayloadJson) != approval.ApprovedHash)
            throw new InvalidOperationException("Approved monthly report hash mismatch.");
        var approved = JsonSerializer.Deserialize<MonthlyReportApprovalDocument>(approval.CanonicalPayloadJson)
            ?? throw new InvalidOperationException("Approved document missing.");
        // The approved projection is the frozen set of included meals. Current temporal Serving
        // rows can omit a meal, so they cannot establish whether ValidAt covers the full report.
        var validSchoolDate = SchoolTime.Today(request.ValidAt);
        if (approved.Payload.Projection.Meals.Any(meal => meal.Date > validSchoolDate))
            throw new MonthlyReportIncompleteException("HISTORICAL_INPUTS_INCOMPLETE");
        var scope = JsonSerializer.Deserialize<ReportDraftRequest>(report.ScopeJson)
            ?? throw new InvalidOperationException("Stored scope missing.");
        var evidence = await reader.ReadTemporalAsync(scope, request.ValidAt, request.KnownAt, ct);
        var payload = MonthlyReportCalculator.Calculate(scope, evidence);
        var approvedKeys = approved.Payload.Projection.Meals.Select(x => (x.MealDayId, x.ClassId)).Order().ToArray();
        var recomputedKeys = payload.Projection.Meals.Select(x => (x.MealDayId, x.ClassId)).Order().ToArray();
        if (!approvedKeys.SequenceEqual(recomputedKeys))
            throw new MonthlyReportIncompleteException("HISTORICAL_MEAL_SCOPE_UNAVAILABLE");
        if (payload.CompletenessStatus != "COMPLETE")
        {
            if (payload.Issues.Count > 0 && payload.Issues.All(i => i.Code == "STALE_PINNED_SETTLEMENT"))
                throw new MonthlyReportIncompleteException("HISTORICAL_SETTLEMENT_STALE");
            throw new MonthlyReportIncompleteException("HISTORICAL_INPUTS_INCOMPLETE");
        }
        var artifactId = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow;
        var document = new MonthlyReportRecomputedDocument(id, artifactId, "RECOMPUTED",
            approval.ApprovedHash, approved.ApprovedByUserId, approved.ApprovedAt,
            approval.DraftVersion, request.ValidAt.ToUniversalTime(),
            request.KnownAt.ToUniversalTime(), request.Reason.Trim(), actor, at, payload,
            MonthlyReportComparer.Compare(approved.Payload, payload),
            "UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE");
        var json = MonthlyReportCalculator.CanonicalJson(document);
        var hash = MonthlyReportCalculator.Hash(json);
        db.MonthlyReportRecomputations.Add(new MonthlyReportRecomputation
        {
            Id = artifactId, MonthlyReportId = id, ApprovalId = approval.Id,
            ApprovedHash = approval.ApprovedHash, ValidAt = document.ValidAt,
            KnownAt = document.KnownAt, Reason = document.Reason, ActorUserId = actor,
            RecomputedAt = at, CanonicalPayloadJson = json, PayloadHash = hash
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new("RECOMPUTED", hash, document);
    }

    public async Task<MonthlyReportRecomputedView?> ReadRecomputedAsync(Guid id, Guid artifactId,
        CancellationToken ct)
    {
        var row = await db.MonthlyReportRecomputations.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == artifactId && x.MonthlyReportId == id, ct);
        if (row is null) return null;
        if (MonthlyReportCalculator.Hash(row.CanonicalPayloadJson) != row.PayloadHash)
            throw new InvalidOperationException("Recomputed monthly report hash mismatch.");
        var document = JsonSerializer.Deserialize<MonthlyReportRecomputedDocument>(row.CanonicalPayloadJson)
            ?? throw new InvalidOperationException("Recomputed document missing.");
        return new("RECOMPUTED", row.PayloadHash, document);
    }

    public async Task<MonthlyReportApprovedView> ApproveAsync(Guid id, MonthlyReportApproveRequest request,
        string actor, CancellationToken ct)
    {
        if (request.ExpectedVersion < 1 || request.InputsHash?.Length != 64 ||
            !request.InputsHash.All(Uri.IsHexDigit) || string.IsNullOrWhiteSpace(request.Reason) ||
            request.Reason.Length > 2000)
            throw new ArgumentException("Expected version, SHA-256 inputs hash, and reason are required.");
        await using var tx = await db.Database.BeginTransactionAsync(
            Postgres ? IsolationLevel.ReadCommitted : IsolationLevel.Serializable, ct);
        var (report, current) = await GetCurrentAsync(id, request.ExpectedVersion, request.InputsHash, ct,
            lockReport: true);
        if (await db.MonthlyReports.AsNoTracking().AnyAsync(x =>
            x.ScopeHash == report.ScopeHash && x.State == "APPROVED" && x.Id != id, ct))
            throw new MonthlyReportConflictException("SCOPE_ALREADY_APPROVED");
        var scope = JsonSerializer.Deserialize<ReportDraftRequest>(report.ScopeJson)
            ?? throw new InvalidOperationException("Stored scope missing.");
        if (Postgres)
        {
            // Acquire targeted row locks only for MealDays and Servings in scope, ordered by Id to stay
            // deadlock-free with SettlePortionsAsync and PortionAmendmentService (which lock MealDays first).
            var lockedDayIds = await db.MealDays.FromSqlInterpolated($"""
                SELECT * FROM "MealDays"
                WHERE "Date" >= {scope.PeriodStart} AND "Date" <= {scope.PeriodEnd}
                  AND "MealType" = ANY({scope.MealTypes})
                ORDER BY "Id"
                FOR UPDATE
                """).AsNoTracking().Select(x => x.Id).ToArrayAsync(ct);
            if (lockedDayIds.Length > 0)
            {
                await db.Servings.FromSqlInterpolated($"""
                    SELECT * FROM "Servings"
                    WHERE "MealDayId" = ANY({lockedDayIds})
                      AND "ClassId" = ANY({scope.ClassIds})
                    ORDER BY "Id"
                    FOR UPDATE
                    """).AsNoTracking().Select(x => x.Id).ToListAsync(ct);
            }
        }
        var data = await reader.ReadAsync(scope, ct);
        var payload = MonthlyReportCalculator.Calculate(scope, data);
        var liveInputsHash = MonthlyReportCalculator.Hash(MonthlyReportCalculator.CanonicalJson(payload.Projection));
        if (liveInputsHash != current.InputsHash ||
            MonthlyReportCalculator.Hash(MonthlyReportCalculator.CanonicalJson(payload)) != current.PayloadHash)
            throw new MonthlyReportConflictException("STALE_INPUTS");
        if (MonthlyReportCalculator.Hash(current.CanonicalPayloadJson) != current.PayloadHash)
            throw new MonthlyReportConflictException("DRAFT_PAYLOAD_HASH_CONFLICT");
        var uses = payload.Projection.Meals.SelectMany(x => x.Serving?.Dishes ?? [])
            .SelectMany(x => x.IngredientUses).ToArray();
        if (payload.Projection.Meals.Count == 0 || payload.Projection.Meals.Any(x =>
                x.Serving is null || x.Serving.Dishes.Count == 0 || x.LatestSettlement is null ||
                x.PinnedSettlement is null ||
                x.Serving.Dishes.Any(d => d.IngredientUses.Count == 0)) ||
            uses.Any(x => x.SourceStatus != "COMPLETE" || x.Allocations.Count == 0 ||
                x.Allocations.Any(a => a.Source is null)))
            throw new MonthlyReportIncompleteException("REPORT_SOURCE_INCOMPLETE");
        if (payload.Projection.Meals.Any(x => x.PinnedSettlement!.Id != x.LatestSettlement!.Id))
            throw new MonthlyReportIncompleteException("REPORT_SETTLEMENT_STALE");
        if (uses.Any(x => x.NutrientVersionId is null || x.NutrientVersion is null ||
                x.Nutrition?.Status != "COMPLETE" || x.Nutrition.Kcal is null ||
                x.Nutrition.ProteinG is null || x.Nutrition.FatG is null || x.Nutrition.CarbG is null) ||
            payload.CompletenessStatus != "COMPLETE")
            throw new MonthlyReportIncompleteException("REPORT_NUTRITION_INCOMPLETE");
        var at = DateTimeOffset.UtcNow;
        const string rounding = "monthly-sum-away-from-zero-v1";
        var document = new MonthlyReportApprovalDocument(id, current.Id, current.Version,
            current.InputsHash, payload.AlgorithmVersion, rounding, actor, at, request.Reason.Trim(), payload);
        var json = MonthlyReportCalculator.CanonicalJson(document);
        var approval = new MonthlyReportApproval { MonthlyReportId = id, DraftVersionId = current.Id,
            DraftVersion = current.Version, InputsHash = current.InputsHash,
            AlgorithmVersion = payload.AlgorithmVersion, RoundingVersion = rounding,
            CanonicalPayloadJson = json, ApprovedHash = MonthlyReportCalculator.Hash(json),
            ApprovedByUserId = actor, ApprovedAt = at, Reason = request.Reason.Trim() };
        int changed;
        try
        {
            changed = await db.MonthlyReports.Where(x => x.Id == id && x.CurrentVersion == current.Version &&
                x.State == "DRAFT").ExecuteUpdateAsync(s => s.SetProperty(x => x.State, "APPROVED"), ct);
        }
        catch (Npgsql.PostgresException ex) when (ex.SqlState == "23505" &&
            ex.ConstraintName == "IX_MonthlyReports_ScopeHash_Approved")
        {
            throw new MonthlyReportConflictException("SCOPE_ALREADY_APPROVED");
        }
        if (changed != 1) throw new MonthlyReportConflictException("EXPECTED_VERSION_CONFLICT");
        db.MonthlyReportApprovals.Add(approval);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new("APPROVED", approval.ApprovedHash, document);
    }

    public async Task<MonthlyReportView> ReviseAsync(Guid id, MonthlyReportRevisionRequest request, string actor, CancellationToken ct)
    {
        if (request.ExpectedVersion < 1 || string.IsNullOrWhiteSpace(request.InputsHash))
            throw new ArgumentException("Expected version and inputs hash are required.");
        await using var tx = await db.Database.BeginTransactionAsync(
            Postgres ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
        var (report, current) = await GetCurrentAsync(id, request.ExpectedVersion, request.InputsHash, ct, allowRejected: true);
        var scope = JsonSerializer.Deserialize<ReportDraftRequest>(report.ScopeJson)
            ?? throw new InvalidOperationException("Stored scope missing.");
        var data = await reader.ReadAsync(scope, ct);
        var payload = MonthlyReportCalculator.Calculate(scope, data);
        var next = MakeVersion(id, current.Version + 1, current.Id, payload, actor);
        if (next.InputsHash == current.InputsHash)
            throw new MonthlyReportConflictException("UNCHANGED_INPUTS");
        var changed = await db.MonthlyReports.Where(x => x.Id == id && x.CurrentVersion == current.Version && x.State == "DRAFT")
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.CurrentVersion, next.Version), ct);
        if (changed != 1) throw new MonthlyReportConflictException("EXPECTED_VERSION_CONFLICT");
        db.MonthlyReportDraftVersions.Add(next);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(report, next, "DRAFT");
    }

    public async Task<MonthlyReportView> RejectAsync(Guid id, MonthlyReportRejectRequest request, string actor, CancellationToken ct)
    {
        if (request.ExpectedVersion < 1 || string.IsNullOrWhiteSpace(request.InputsHash) ||
            string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 2000)
            throw new ArgumentException("Expected version, inputs hash, and reason are required.");
        await using var tx = await db.Database.BeginTransactionAsync(
            Postgres ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
        var (report, current) = await GetCurrentAsync(id, request.ExpectedVersion, request.InputsHash, ct);
        var scope = JsonSerializer.Deserialize<ReportDraftRequest>(report.ScopeJson)
            ?? throw new InvalidOperationException("Stored scope missing.");
        var data = await reader.ReadAsync(scope, ct);
        var liveHash = MonthlyReportCalculator.Hash(MonthlyReportCalculator.CanonicalJson(
            MonthlyReportCalculator.Calculate(scope, data).Projection));
        if (liveHash != current.InputsHash)
            throw new MonthlyReportConflictException("STALE_INPUTS");
        db.MonthlyReportDraftEvents.Add(new MonthlyReportDraftEvent { MonthlyReportId = id,
            Version = current.Version, Reason = request.Reason.Trim(), ActorUserId = actor });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(report, current, "REJECTED");
    }

    private async Task<(MonthlyReport Report, MonthlyReportDraftVersion Current)> GetCurrentAsync(
        Guid id, int expectedVersion, string inputsHash, CancellationToken ct, bool allowRejected = false,
        bool lockReport = true)
    {
        var report = lockReport && Postgres
            ? (await db.MonthlyReports.FromSqlInterpolated($"SELECT * FROM \"MonthlyReports\" WHERE \"Id\" = {id} FOR UPDATE")
                .AsNoTracking().ToListAsync(ct)).SingleOrDefault()
            : await db.MonthlyReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        report = report
            ?? throw new KeyNotFoundException("Monthly report not found.");
        if (report.State != "DRAFT") throw new MonthlyReportConflictException("REPORT_ALREADY_APPROVED");
        if (report.CurrentVersion != expectedVersion)
            throw new MonthlyReportConflictException("EXPECTED_VERSION_CONFLICT");
        var current = await db.MonthlyReportDraftVersions.AsNoTracking()
            .SingleAsync(x => x.MonthlyReportId == id && x.Version == expectedVersion, ct);
        if (current.InputsHash != inputsHash)
            throw new MonthlyReportConflictException("INPUTS_HASH_CONFLICT");
        if (!allowRejected && await db.MonthlyReportDraftEvents.AsNoTracking().AnyAsync(x => x.MonthlyReportId == id &&
            x.Version == expectedVersion && x.Kind == "REJECTED", ct))
            throw new MonthlyReportConflictException("DRAFT_REJECTED");
        return (report, current);
    }

    private async Task<MonthlyReportView?> LoadViewAsync(Guid id, CancellationToken ct)
    {
        var report = await db.MonthlyReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (report is null) return null;
        var version = await db.MonthlyReportDraftVersions.AsNoTracking()
            .SingleAsync(x => x.MonthlyReportId == id && x.Version == report.CurrentVersion, ct);
        var rejected = await db.MonthlyReportDraftEvents.AsNoTracking().AnyAsync(x => x.MonthlyReportId == id &&
            x.Version == report.CurrentVersion && x.Kind == "REJECTED", ct);
        return View(report, version, rejected ? "REJECTED" : report.State);
    }

    private static MonthlyReportDraftVersion MakeVersion(Guid id, int number, Guid? prior,
        MonthlyReportPayload payload, string actor)
    {
        var json = MonthlyReportCalculator.CanonicalJson(payload);
        var inputs = MonthlyReportCalculator.CanonicalJson(payload.Projection);
        return new() { MonthlyReportId = id, Version = number, PriorVersionId = prior,
            CanonicalPayloadJson = json, PayloadHash = MonthlyReportCalculator.Hash(json),
            InputsHash = MonthlyReportCalculator.Hash(inputs), NutritionStatus = payload.Projection.NutritionStatus,
            CompletenessStatus = payload.CompletenessStatus, CreatedByUserId = actor };
    }

    private static MonthlyReportView View(MonthlyReport report, MonthlyReportDraftVersion version, string state)
    {
        if (MonthlyReportCalculator.Hash(version.CanonicalPayloadJson) != version.PayloadHash)
            throw new InvalidOperationException("Frozen monthly report payload hash mismatch.");
        var payload = JsonSerializer.Deserialize<MonthlyReportPayload>(version.CanonicalPayloadJson)
            ?? throw new InvalidOperationException("Frozen monthly report payload missing.");
        return new(report.Id, version.Version, state, version.InputsHash, version.PayloadHash,
            payload, version.CreatedAt);
    }
}
