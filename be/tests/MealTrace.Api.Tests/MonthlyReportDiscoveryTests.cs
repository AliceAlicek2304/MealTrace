using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using MealTrace.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Swashbuckle.AspNetCore.Swagger;
using static MealTrace.Api.Tests.AuthenticationTests;

namespace MealTrace.Api.Tests;

public sealed class MonthlyReportDiscoveryTests
{
    private static readonly DateOnly First = new(2026, 11, 1);
    private static readonly DateOnly Second = new(2026, 12, 1);

    private static async Task Authorize(HttpClient client, string email, string password)
    {
        client.DefaultRequestHeaders.Authorization = null;
        using var response = await client.PostAsJsonAsync("/api/auth/login", new { identifier = email, password });
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            json.GetProperty("accessToken").GetString());
    }

    private static async Task<MonthlyReportView> Create(HttpClient client, DateOnly period,
        Guid classId)
    {
        using var response = await client.PostAsJsonAsync("/api/admin/reports/drafts",
            new MonthlyReportCreateRequest(period, period, [classId], ["Lunch"], Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MonthlyReportView>())!;
    }

    [Fact]
    public async Task DiscoveryRequiresAdminAndValidatesQuery()
    {
        using var factory = new AuthTestFactory();
        using var client = factory.CreateClient();
        var users = await factory.SeedUsersAsync();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/admin/reports")).StatusCode);
        await Authorize(client, users.TeacherEmail, users.Password);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync("/api/admin/reports")).StatusCode);
        await Authorize(client, users.AdminEmail, users.Password);
        using var emptyResponse = await client.GetAsync("/api/admin/reports");
        Assert.Equal(HttpStatusCode.OK, emptyResponse.StatusCode);
        Assert.Equal("no-store, private", emptyResponse.Headers.CacheControl?.ToString());
        Assert.True(emptyResponse.Headers.TryGetValues("X-Content-Type-Options", out var contentTypeOptions));
        Assert.Contains("nosniff", contentTypeOptions);
        var empty = await emptyResponse.Content.ReadFromJsonAsync<MonthlyReportPage>();
        Assert.NotNull(empty);
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.Total);
        Assert.Equal(1, empty.Page);
        Assert.Equal(20, empty.PageSize);

        foreach (var query in new[] { "page=0", "pageSize=0", "pageSize=51",
                     "state=unknown", $"classId={Guid.Empty}",
                     "periodStart=2026-12-01&periodEnd=2026-11-01" })
        {
            using var invalid = await client.GetAsync("/api/admin/reports?" + query);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            var body = await invalid.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("INVALID_REPORT_QUERY", body.GetProperty("code").GetString());
        }

        var swagger = factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        Assert.True(swagger.Paths.ContainsKey("/api/admin/reports"));
        var operation = swagger.Paths["/api/admin/reports"].Operations[Microsoft.OpenApi.Models.OperationType.Get];
        Assert.NotNull(operation.Responses["200"].Content["application/json"].Schema.Reference);
    }

    [Fact]
    public async Task DiscoveryFiltersPaginatesStablyAndReopensSavedReport()
    {
        using var factory = new AuthTestFactory();
        using var client = factory.CreateClient();
        var users = await factory.SeedUsersAsync();
        await Authorize(client, users.AdminEmail, users.Password);
        Guid secondClass;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var room = new SchoolClass { Name = "Second", SchoolYear = "2026-2027" };
            db.Classes.Add(room);
            await db.SaveChangesAsync();
            secondClass = room.Id;
        }
        var first = await Create(client, First, users.ClassId);
        var second = await Create(client, Second, users.ClassId);
        var third = await Create(client, First, secondClass);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var rows = await db.MonthlyReports.Where(x =>
                x.Id == first.Id || x.Id == second.Id || x.Id == third.Id).ToListAsync();
            rows.Single(x => x.Id == first.Id).CreatedAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
            rows.Single(x => x.Id == second.Id).CreatedAt = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
            rows.Single(x => x.Id == third.Id).CreatedAt = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
            await db.SaveChangesAsync();
        }
        using var reject = await client.PostAsJsonAsync($"/api/admin/reports/{first.Id}/reject",
            new MonthlyReportRejectRequest(1, first.InputsHash, "Needs review"));
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);

        var pageOne = (await client.GetFromJsonAsync<MonthlyReportPage>(
            "/api/admin/reports?page=1&pageSize=2"))!;
        var pageTwo = (await client.GetFromJsonAsync<MonthlyReportPage>(
            "/api/admin/reports?page=2&pageSize=2"))!;
        Assert.Equal(3, pageOne.Total);
        Assert.Equal(2, pageOne.Items.Count);
        Assert.Single(pageTwo.Items);
        Assert.Equal(first.Id, pageTwo.Items[0].Id);
        Assert.Equal("REJECTED", pageTwo.Items[0].State);
        Assert.Equal(3, pageOne.Items.Concat(pageTwo.Items).Select(x => x.Id).Distinct().Count());
        var repeat = (await client.GetFromJsonAsync<MonthlyReportPage>(
            "/api/admin/reports?page=1&pageSize=2"))!;
        Assert.Equal(pageOne.Items.Select(x => x.Id), repeat.Items.Select(x => x.Id));

        var byPeriod = (await client.GetFromJsonAsync<MonthlyReportPage>(
            "/api/admin/reports?periodStart=2026-11-01&periodEnd=2026-11-01"))!;
        Assert.Equal(2, byPeriod.Total);
        Assert.Equal(new[] { first.Id, third.Id }.Order(), byPeriod.Items.Select(x => x.Id).Order());
        var byClass = (await client.GetFromJsonAsync<MonthlyReportPage>(
            $"/api/admin/reports?classId={users.ClassId}"))!;
        Assert.Equal(2, byClass.Total);
        Assert.DoesNotContain(byClass.Items, x => x.Id == third.Id);
        var byState = (await client.GetFromJsonAsync<MonthlyReportPage>(
            "/api/admin/reports?state=REJECTED"))!;
        Assert.Single(byState.Items);
        Assert.Equal(first.Id, byState.Items[0].Id);
        Assert.Empty((await client.GetFromJsonAsync<MonthlyReportPage>(
            "/api/admin/reports?state=APPROVED"))!.Items);

        var reopened = await client.GetFromJsonAsync<MonthlyReportView>(
            $"/api/admin/reports/{byState.Items[0].Id}");
        Assert.NotNull(reopened);
        Assert.Equal(first.Id, reopened.Id);
        Assert.Equal("REJECTED", reopened.State);
        Assert.Equal(first.InputsHash, reopened.InputsHash);
        Assert.Equal(First, byState.Items[0].PeriodStart);
        Assert.Equal(users.ClassId, Assert.Single(byState.Items[0].ClassIds));
    }

    [PostgresFact]
    public async Task DiscoveryFiltersAndReopensReportOnPrivatePostgres()
    {
        using var factory = new AuthTestFactory(postgres: true);
        using var client = factory.CreateClient();
        var users = await factory.SeedUsersAsync();
        await Authorize(client, users.AdminEmail, users.Password);
        var saved = await Create(client, First, users.ClassId);
        await Create(client, Second, users.ClassId);

        var page = (await client.GetFromJsonAsync<MonthlyReportPage>(
            $"/api/admin/reports?periodStart=2026-11-01&periodEnd=2026-11-01&classId={users.ClassId}&state=DRAFT&page=1&pageSize=1"))!;
        Assert.Equal(1, page.Total);
        var summary = Assert.Single(page.Items);
        Assert.Equal(saved.Id, summary.Id);
        Assert.Equal(First, summary.PeriodStart);
        Assert.Equal(users.ClassId, Assert.Single(summary.ClassIds));
        var detail = await client.GetFromJsonAsync<MonthlyReportView>($"/api/admin/reports/{summary.Id}");
        Assert.NotNull(detail);
        Assert.Equal(saved.InputsHash, detail.InputsHash);
    }

    [PostgresFact]
    public async Task DiscoveryHandlesOmittedOptionalFiltersEmptyResultsAndPagingOnPrivatePostgres()
    {
        using var factory = new AuthTestFactory(postgres: true);
        using var client = factory.CreateClient();
        var users = await factory.SeedUsersAsync();
        await Authorize(client, users.AdminEmail, users.Password);

        // Empty table with no optional filters (previously threw PostgreSQL 42P18)
        var initialEmpty = (await client.GetFromJsonAsync<MonthlyReportPage>("/api/admin/reports"))!;
        Assert.Equal(0, initialEmpty.Total);
        Assert.Empty(initialEmpty.Items);

        Guid secondClass;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var room = new SchoolClass { Name = "Second PG", SchoolYear = "2026-2027" };
            db.Classes.Add(room);
            await db.SaveChangesAsync();
            secondClass = room.Id;
        }

        var first = await Create(client, First, users.ClassId);
        var second = await Create(client, Second, users.ClassId);
        var third = await Create(client, First, secondClass);

        // No optional filters
        var all = (await client.GetFromJsonAsync<MonthlyReportPage>("/api/admin/reports?page=1&pageSize=20"))!;
        Assert.Equal(3, all.Total);
        Assert.Equal(3, all.Items.Count);

        // Omit periodStart only
        var omitStart = (await client.GetFromJsonAsync<MonthlyReportPage>(
            $"/api/admin/reports?periodEnd=2026-11-01&classId={users.ClassId}"))!;
        Assert.Equal(1, omitStart.Total);
        Assert.Equal(first.Id, Assert.Single(omitStart.Items).Id);

        // Omit periodEnd only
        var omitEnd = (await client.GetFromJsonAsync<MonthlyReportPage>(
            $"/api/admin/reports?periodStart=2026-12-01&classId={users.ClassId}"))!;
        Assert.Equal(1, omitEnd.Total);
        Assert.Equal(second.Id, Assert.Single(omitEnd.Items).Id);

        // Omit classId only
        var omitClass = (await client.GetFromJsonAsync<MonthlyReportPage>(
            "/api/admin/reports?periodStart=2026-11-01&periodEnd=2026-11-01"))!;
        Assert.Equal(2, omitClass.Total);
        Assert.Equal(new[] { first.Id, third.Id }.Order(), omitClass.Items.Select(x => x.Id).Order());

        // Paging with no optional filters
        var p1 = (await client.GetFromJsonAsync<MonthlyReportPage>("/api/admin/reports?page=1&pageSize=2"))!;
        var p2 = (await client.GetFromJsonAsync<MonthlyReportPage>("/api/admin/reports?page=2&pageSize=2"))!;
        var p3 = (await client.GetFromJsonAsync<MonthlyReportPage>("/api/admin/reports?page=3&pageSize=2"))!;
        Assert.Equal(3, p1.Total);
        Assert.Equal(2, p1.Items.Count);
        Assert.Single(p2.Items);
        Assert.Empty(p3.Items);
        Assert.Equal(3, p1.Items.Concat(p2.Items).Select(x => x.Id).Distinct().Count());

        // Empty result with filter
        var noMatch = (await client.GetFromJsonAsync<MonthlyReportPage>("/api/admin/reports?state=APPROVED"))!;
        Assert.Equal(0, noMatch.Total);
        Assert.Empty(noMatch.Items);
    }
}
