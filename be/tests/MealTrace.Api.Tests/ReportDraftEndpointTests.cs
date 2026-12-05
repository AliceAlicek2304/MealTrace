using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using MealTrace.Infrastructure.Identity;
using MealTrace.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using static MealTrace.Api.Tests.AuthenticationTests;

namespace MealTrace.Api.Tests;

public sealed class ReportDraftEndpointTests
{
    private sealed class StubMonthlyReportRepository : IMonthlyReportRepository
    {
        public string? LastActor { get; private set; }
        public Exception? NextFailure { get; set; }

        public Task<MonthlyReportView> CreateAsync(MonthlyReportCreateRequest request, string actor, CancellationToken ct)
        {
            LastActor = actor;
            if (NextFailure is not null) throw NextFailure;
            var scope = ReportDraftService.NormalizeScope(new(request.PeriodStart, request.PeriodEnd, request.ClassIds, request.MealTypes));
            var preview = new ReportDraftPreview("DRAFT", "INCOMPLETE", scope, [], []);
            var totals = new MonthlyReportTotals(0, 0, 0, 0, new(0, 0, 0, 0), new(0, 0, 0, 0), new(0, 0, 0, 0), new(0, 0, 0, 0));
            var payload = new MonthlyReportPayload("actual-use-v2-monthly", preview, totals, "INCOMPLETE", []);
            return Task.FromResult(new MonthlyReportView(Guid.NewGuid(), 1, "DRAFT", new string('a', 64), new string('b', 64), payload, DateTimeOffset.UtcNow));
        }

        public Task<MonthlyReportView?> ReadAsync(Guid id, CancellationToken ct) => Task.FromResult<MonthlyReportView?>(null);
        public Task<MonthlyReportView?> ReadVersionAsync(Guid id, int number, CancellationToken ct) => Task.FromResult<MonthlyReportView?>(null);

        public Task<MonthlyReportView> ReviseAsync(Guid id, MonthlyReportRevisionRequest request, string actor, CancellationToken ct)
        {
            LastActor = actor;
            throw NextFailure ?? new NotImplementedException();
        }

        public Task<MonthlyReportView> RejectAsync(Guid id, MonthlyReportRejectRequest request, string actor, CancellationToken ct)
        {
            LastActor = actor;
            throw NextFailure ?? new NotImplementedException();
        }

        public Task<MonthlyReportApprovedView> ApproveAsync(Guid id, MonthlyReportApproveRequest request, string actor, CancellationToken ct)
        {
            LastActor = actor;
            throw NextFailure ?? new NotImplementedException();
        }

        public Task<MonthlyReportApprovedView?> ReadApprovedAsync(Guid id, CancellationToken ct) => Task.FromResult<MonthlyReportApprovedView?>(null);

        public Task<MonthlyReportRecomputedView> RecomputeAsync(Guid id, MonthlyReportRecomputeRequest request, string actor, CancellationToken ct)
        {
            LastActor = actor;
            throw NextFailure ?? new NotImplementedException();
        }

        public Task<MonthlyReportRecomputedView?> ReadRecomputedAsync(Guid id, Guid artifactId, CancellationToken ct) => Task.FromResult<MonthlyReportRecomputedView?>(null);
    }

    private static PostgresException FakePostgresException(string sqlState) =>
        new("Simulated concurrent PostgreSQL conflict", "ERROR", "ERROR", sqlState);

    [Fact]
    public async Task MonthlyEndpoints_ResolveJwtSubActor_AndMapWrappedSerializationOrDeadlockTo409()
    {
        var stub = new StubMonthlyReportRepository();
        using var baseFactory = new AuthTestFactory();
        var seeded = await baseFactory.SeedUsersAsync();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IMonthlyReportRepository>();
                services.AddSingleton<IMonthlyReportRepository>(stub);
            }));
        using var client = factory.CreateClient();

        Guid adminId;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            adminId = (await users.FindByEmailAsync(seeded.AdminEmail))!.Id;
        }
        var token = await LoginAsync(client, seeded.AdminEmail, seeded.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var create = await client.PostAsJsonAsync("/api/admin/reports/drafts",
            new MonthlyReportCreateRequest(new(2026, 11, 1), new(2026, 11, 30), [seeded.ClassId], ["Lunch"], Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        Assert.Equal(adminId.ToString(), stub.LastActor);

        stub.NextFailure = new DbUpdateException("Wrapped 40001", FakePostgresException("40001"));
        var draftConflict = await client.PostAsJsonAsync("/api/admin/reports/drafts",
            new MonthlyReportCreateRequest(new(2026, 11, 1), new(2026, 11, 30), [seeded.ClassId], ["Lunch"], Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Conflict, draftConflict.StatusCode);
        Assert.Equal("CONCURRENT_DRAFT_WRITE", (await draftConflict.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        stub.NextFailure = new DbUpdateException("Wrapped 40P01", FakePostgresException("40P01"));
        var approveConflict = await client.PostAsJsonAsync($"/api/admin/reports/{Guid.NewGuid()}/approve",
            new MonthlyReportApproveRequest(1, new string('a', 64), "Concurrent test"));
        Assert.Equal(HttpStatusCode.Conflict, approveConflict.StatusCode);
        Assert.Equal("CONCURRENT_REPORT_CHANGE", (await approveConflict.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        stub.NextFailure = new DbUpdateException("Wrapped 40001", FakePostgresException("40001"));
        var recomputeConflict = await client.PostAsJsonAsync($"/api/admin/reports/{Guid.NewGuid()}/recomputations",
            new MonthlyReportRecomputeRequest(1, new string('a', 64), DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow, "Concurrent test"));
        Assert.Equal(HttpStatusCode.Conflict, recomputeConflict.StatusCode);
        Assert.Equal("CONCURRENT_REPORT_CHANGE", (await recomputeConflict.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task DbContext_BlocksModifiedOrDeletedMonthlyReportHistoryRows()
    {
        using var factory = new AuthTestFactory();
        await factory.SeedUsersAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();

        var report = new MonthlyReport { ScopeJson = "{}", ScopeHash = new string('a', 64), CreatedByUserId = "actor" };
        var version = new MonthlyReportDraftVersion
        {
            MonthlyReportId = report.Id, Version = 1, CreatedByUserId = "actor",
            CanonicalPayloadJson = "{}", PayloadHash = new string('b', 64), InputsHash = new string('c', 64)
        };
        var ev = new MonthlyReportDraftEvent { MonthlyReportId = report.Id, Version = 1, Kind = "REJECTED", Reason = "Test", ActorUserId = "actor" };
        var approval = new MonthlyReportApproval
        {
            MonthlyReportId = report.Id, DraftVersion = 1, DraftVersionId = version.Id,
            InputsHash = version.InputsHash, AlgorithmVersion = "v1", RoundingVersion = "r1",
            CanonicalPayloadJson = "{}", ApprovedHash = new string('d', 64), Reason = "Approved", ApprovedByUserId = "actor"
        };
        var recompute = new MonthlyReportRecomputation
        {
            MonthlyReportId = report.Id, ApprovalId = approval.Id, ApprovedHash = approval.ApprovedHash,
            ValidAt = DateTimeOffset.UtcNow, KnownAt = DateTimeOffset.UtcNow, Reason = "Recompute",
            ActorUserId = "actor", CanonicalPayloadJson = "{}", PayloadHash = new string('e', 64)
        };
        db.AddRange(report, version, ev, approval, recompute);
        await db.SaveChangesAsync();

        version.PayloadHash = new string('f', 64);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.Entry(version).State = EntityState.Unchanged;

        db.Remove(ev);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.Entry(ev).State = EntityState.Unchanged;

        approval.Reason = "Tampered";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.Entry(approval).State = EntityState.Unchanged;

        db.Remove(recompute);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }
}
