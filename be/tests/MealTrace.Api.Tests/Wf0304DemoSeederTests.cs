using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Application.Features.Kitchen;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
using MealTrace.Domain.Time;
using MealTrace.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MealTrace.Api.Tests.AuthenticationTests;
using static MealTrace.Api.Tests.MealExceptionTests;

namespace MealTrace.Api.Tests;

public sealed class Wf0304DemoSeederTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a connection string")]
    [InlineData("Host=mealtrace-db.onrender.com;Database=mealtrace_demo;Username=postgres")]
    [InlineData("Host=db.abcdef.supabase.co;Database=mealtrace_local;Username=postgres")]
    [InlineData("Host=192.168.1.50;Database=mealtrace_demo;Username=postgres")]
    [InlineData("Host=localhost,db.render.com;Database=mealtrace_demo;Username=postgres")]
    [InlineData("Host=127.0.0.1;Username=postgres")]
    [InlineData("Host=127.0.0.1;Database=mealtrace;Username=postgres")]
    [InlineData("Host=localhost;Database=mealtrace_prod;Username=postgres")]
    [InlineData("Host=127.0.0.1;Database=mealtrace_ci;Username=postgres")]
    public void EnsureSafeLocalDemoConnection_RejectsRemoteAndNonDemoDatabases(string? connectionString)
    {
        Assert.Throws<InvalidOperationException>(() =>
            Wf0304DemoSeeder.EnsureSafeLocalDemoConnection(connectionString));
    }

    [Theory]
    [InlineData("Host=127.0.0.1;Port=5432;Database=mealtrace_wf0304_demo;Username=postgres")]
    [InlineData("Host=LOCALHOST;Database=MealTrace_Local;Username=postgres")]
    [InlineData("Host=::1;Database=wf0304_demo;Username=postgres")]
    public void EnsureSafeLocalDemoConnection_AcceptsLoopbackDemoOrLocalDatabases(string connectionString)
    {
        Wf0304DemoSeeder.EnsureSafeLocalDemoConnection(connectionString);
    }

    [Fact]
    public async Task SeedAsync_RejectsNonDemoConnectionBeforeTouchingDatabase()
    {
        using var factory = new AuthTestFactory();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Wf0304DemoSeeder.SeedAsync(factory.Services));
    }

    [PostgresFact]
    public async Task SeedAsync_SeedsAllWf01ToWf06Scenarios_AndIsIdempotentOnRepeat()
    {
        var clock = CreateDaytimeDemoClock(out var today, out var demoNow);
        using var factory = new AuthTestFactory(postgres: true, clock: clock);
        var demoPassword = $"Aa1!{Guid.NewGuid():N}";
        factory.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["Seed:DemoPassword"] = demoPassword;
        using var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
        }

        await Wf0304DemoSeeder.SeedForIntegrationTestAsync(factory.Services);
        await Wf0304DemoSeeder.SeedForIntegrationTestAsync(factory.Services);

        var yesterday = today.AddDays(-1);
        var tomorrow = today.AddDays(1);
        var monthStart = today.AddDays(-30);

        Guid mam1Id;
        Guid choi1Id;
        Guid la1Id;
        Guid todayBreakfastId;
        Guid todayLunchId;
        Guid todaySnackId;
        Guid yesterdayLunchId;
        Guid plus3LunchId;
        Guid plus4LunchId;
        Guid todayLunchMenuVersionId;
        Guid todayBreakfastLa1ServingVersionId;
        Guid porkId;
        Guid porkVersionId;
        Guid porkSourceVersionId;
        Guid riceId;
        Guid riceV1Id;
        Guid riceV2Id;
        Guid riceSourceVersionId;
        Guid comThitRecipeVerId;
        Guid canhRecipeVerId;
        Guid la1ApprovedReportId;
        Guid la1RecompArtifactId;
        Guid choi1IncompleteDraftId;
        Guid sc201Id;
        Guid hm201Id;
        Guid sc206Id;
        Guid sc204AmendId;
        Guid sc205AmendId;
        Guid la1SnackSettlementId;
        Guid activeSampleId;
        Guid activeSamplePhotoId;
        Guid disposedSampleId;
        Guid approvedServingPhotoId;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();

            // WF-01: 11 users including Inspector (0 roles in RoleNames.All + active InspectorGrant) & unlinked parent ph.moi
            Assert.Equal(11, await db.Users.CountAsync());
            var inspector = await db.Users.AsNoTracking().SingleAsync(u => u.Email == Wf0304DemoSeeder.InspectorEmail);
            Assert.Empty(await db.UserRoles.AsNoTracking().Where(ur => ur.UserId == inspector.Id).ToListAsync());
            var grant = await db.InspectorGrants.AsNoTracking().SingleAsync(g => g.UserId == inspector.Id);
            Assert.True(grant.ExpiresOn >= today.AddDays(29));

            var phMoi = await db.Users.AsNoTracking().SingleAsync(u => u.Email == "ph.moi@demo.mealtrace.local");
            Assert.False(await db.ParentStudents.AsNoTracking().AnyAsync(ps => ps.UserId == phMoi.Id));
            Assert.Equal(2, await db.ParentLinkRequests.AsNoTracking().CountAsync(r => r.ParentId == phMoi.Id && r.Status == "PENDING"));
            Assert.Equal(1, await db.ParentLinkRequests.AsNoTracking().CountAsync(r => r.Status == "APPROVED"));

            var classes = await db.Classes.AsNoTracking()
                .Where(c => c.SchoolYear == Wf0304DemoSeeder.DemoSchoolYear)
                .ToDictionaryAsync(c => c.Name);
            Assert.Equal(3, classes.Count);
            mam1Id = classes["Mầm 1 - Hoa Mai"].Id;
            choi1Id = classes["Chồi 1 - Hướng Dương"].Id;
            la1Id = classes["Lá 1 - Sơn Ca"].Id;

            Assert.Equal(67, await db.Students.CountAsync());
            Assert.Equal(22, await db.Enrollments.CountAsync(e => e.ClassId == mam1Id && e.EndDate == null));
            Assert.Equal(24, await db.Enrollments.CountAsync(e => e.ClassId == choi1Id && e.EndDate == null));
            Assert.Equal(21, await db.Enrollments.CountAsync(e => e.ClassId == la1Id && e.EndDate == null));

            sc201Id = (await db.Students.AsNoTracking().SingleAsync(s => s.StudentCode == "SC-201")).Id;
            hm201Id = (await db.Students.AsNoTracking().SingleAsync(s => s.StudentCode == "HM-201")).Id;
            sc206Id = (await db.Students.AsNoTracking().SingleAsync(s => s.StudentCode == "SC-206")).Id;

            // WF-02: 8 ingredients, 16 nutrient reference ranges, 3 suppliers (Minh Tâm has 2 revisions), 11 source entries, 7 recipes, 44 meal days/menus, 42 snapshots
            Assert.Equal(8, await db.Ingredients.CountAsync());
            Assert.Equal(16, await db.NutrientReferenceRanges.CountAsync());
            Assert.Equal(3, await db.Suppliers.CountAsync());
            Assert.Equal(4, await db.SupplierRevisions.CountAsync());
            Assert.Equal(11, await db.IngredientSourceEntries.CountAsync());
            Assert.Equal(7, await db.Recipes.CountAsync());
            Assert.Equal(44, await db.MealDays.CountAsync());
            Assert.Equal(44, await db.Menus.CountAsync());
            Assert.Equal(42, await db.MenuNutritionSnapshots.CountAsync());

            var milk = await db.Ingredients.Include(i => i.Versions).AsNoTracking()
                .SingleAsync(i => i.Name == "Sữa tươi tiệt trùng không đường");
            Assert.Equal("ml", milk.Unit);
            Assert.Equal(1.03m, milk.Versions.Single().GramsPerMl);

            todayBreakfastId = (await db.MealDays.AsNoTracking()
                .SingleAsync(d => d.Date == today && d.MealType == "Breakfast")).Id;
            todayLunchId = (await db.MealDays.AsNoTracking()
                .SingleAsync(d => d.Date == today && d.MealType == "Lunch")).Id;
            todaySnackId = (await db.MealDays.AsNoTracking()
                .SingleAsync(d => d.Date == today && d.MealType == "Snack")).Id;
            yesterdayLunchId = (await db.MealDays.AsNoTracking()
                .SingleAsync(d => d.Date == yesterday && d.MealType == "Lunch")).Id;
            plus3LunchId = (await db.MealDays.AsNoTracking()
                .SingleAsync(d => d.Date == today.AddDays(3) && d.MealType == "Lunch")).Id;
            plus4LunchId = (await db.MealDays.AsNoTracking()
                .SingleAsync(d => d.Date == today.AddDays(4) && d.MealType == "Lunch")).Id;

            todayLunchMenuVersionId = await db.Menus.AsNoTracking()
                .Where(m => m.MealDayId == todayLunchId)
                .Join(db.MenuVersions.AsNoTracking(), m => m.Id, mv => mv.MenuId, (_, mv) => mv.Id)
                .SingleAsync();

            var todayBreakfastLa1Serving = await db.Servings.AsNoTracking()
                .Include(s => s.Versions)
                .SingleAsync(s => s.MealDayId == todayBreakfastId && s.ClassId == la1Id);
            todayBreakfastLa1ServingVersionId = todayBreakfastLa1Serving.Versions.Single().Id;
            Assert.False(await db.ServingPhotos.AsNoTracking().AnyAsync(p => p.ServingId == todayBreakfastLa1Serving.Id));
            Assert.False(await db.FoodSamples.AsNoTracking().AnyAsync(fs => fs.Dish.ServingVersionId == todayBreakfastLa1ServingVersionId));

            var pork = await db.Ingredients.Include(i => i.Versions).AsNoTracking()
                .SingleAsync(i => i.Name == "Thịt nạc thăn");
            var rice = await db.Ingredients.Include(i => i.Versions).AsNoTracking()
                .SingleAsync(i => i.Name == "Gạo tẻ thơm");
            porkId = pork.Id;
            porkVersionId = pork.Versions.Single().Id;
            riceId = rice.Id;
            Assert.Equal(2, rice.Versions.Count);
            riceV1Id = rice.Versions.Single(v => v.Version == 1).Id;
            riceV2Id = rice.Versions.Single(v => v.Version == 2).Id;

            porkSourceVersionId = (await db.IngredientSourceEntryVersions.AsNoTracking()
                .SingleAsync(s => s.DeliveryRef == "PNK-THIT-MINHTAM-01")).Id;
            riceSourceVersionId = (await db.IngredientSourceEntryVersions.AsNoTracking()
                .SingleAsync(s => s.DeliveryRef == "PNK-GAO-01")).Id;

            comThitRecipeVerId = await db.Recipes.AsNoTracking()
                .Where(r => r.Name == "Cơm thịt kho trứng")
                .Join(db.RecipeVersions.AsNoTracking(), r => r.Id, rv => rv.RecipeId, (_, rv) => rv)
                .OrderByDescending(rv => rv.Version)
                .Select(rv => rv.Id)
                .FirstAsync();
            canhRecipeVerId = await db.Recipes.AsNoTracking()
                .Where(r => r.Name == "Canh rau ngót thịt bằm")
                .Join(db.RecipeVersions.AsNoTracking(), r => r.Id, rv => rv.RecipeId, (_, rv) => rv.Id)
                .SingleAsync();

            // WF-03/04 Today Breakfast
            var breakfastSettlements = await db.PortionSettlements.AsNoTracking()
                .Where(s => s.MealDayId == todayBreakfastId)
                .ToListAsync();
            Assert.Equal(4, breakfastSettlements.Count);
            Assert.Equal(20, breakfastSettlements.Single(s => s.ClassId == mam1Id).Count);
            Assert.Equal(21, breakfastSettlements.Single(s => s.ClassId == choi1Id && s.Version == 1).Count);
            Assert.Equal(20, breakfastSettlements.Single(s => s.ClassId == choi1Id && s.Version == 2).Count);
            Assert.Equal(20, breakfastSettlements.Single(s => s.ClassId == la1Id).Count);

            var breakfastAmendments = await db.PortionAmendments.Include(a => a.Resolution).AsNoTracking()
                .Where(a => a.BaseSettlement.MealDayId == todayBreakfastId)
                .ToListAsync();
            Assert.Equal(4, breakfastAmendments.Count);
            Assert.Single(breakfastAmendments, a => a.Resolution is null);
            Assert.Single(breakfastAmendments, a => a.Resolution?.Outcome == PortionAmendmentResolution.Outcomes.Approved);
            Assert.Single(breakfastAmendments, a => a.Resolution?.Outcome == PortionAmendmentResolution.Outcomes.Rejected);
            Assert.Single(breakfastAmendments, a => a.Resolution?.Outcome == PortionAmendmentResolution.Outcomes.Expired);

            // Today Lunch & Snack settlements (20/20/20)
            var lunchSettlements = await db.PortionSettlements.AsNoTracking()
                .Where(s => s.MealDayId == todayLunchId)
                .ToListAsync();
            Assert.Equal(3, lunchSettlements.Count);
            Assert.All(lunchSettlements, s => Assert.Equal(20, s.Count));

            var snackSettlements = await db.PortionSettlements.AsNoTracking()
                .Where(s => s.MealDayId == todaySnackId)
                .ToListAsync();
            Assert.Equal(3, snackSettlements.Count);
            Assert.All(snackSettlements, s => Assert.Equal(20, s.Count));
            la1SnackSettlementId = snackSettlements.Single(s => s.ClassId == la1Id).Id;

            var snackAmendments = await db.PortionAmendments.Include(a => a.Resolution).AsNoTracking()
                .Where(a => a.BaseSettlement.MealDayId == todaySnackId && a.Resolution == null)
                .OrderBy(a => a.StudentCode)
                .ToListAsync();
            Assert.Equal(2, snackAmendments.Count);
            sc204AmendId = snackAmendments.Single(a => a.StudentCode == "SC-204").Id;
            sc205AmendId = snackAmendments.Single(a => a.StudentCode == "SC-205").Id;

            var prepLock = Assert.Single(await db.KitchenPreparationLocks.AsNoTracking().ToListAsync());
            Assert.Equal(todayBreakfastId, prepLock.MealDayId);
            Assert.Equal(mam1Id, prepLock.ClassId);

            Assert.Equal(67, await db.StudentAttendanceRecords.CountAsync(r => r.AttendanceDate == today));

            // WF-05: 90 historical + 1 today breakfast CookingPreparations & Servings; 2 FoodSamples; 1 approved ServingPhoto
            Assert.Equal(91, await db.CookingPreparations.CountAsync());
            Assert.Equal(91, await db.Servings.CountAsync());

            var samples = await db.FoodSamples.Include(s => s.Photos).AsNoTracking()
                .OrderBy(s => s.Code)
                .ToListAsync();
            Assert.Equal(2, samples.Count);
            var activeSample = Assert.Single(samples, s => s.DisposedAt == null);
            var disposedSample = Assert.Single(samples, s => s.DisposedAt != null);
            Assert.Equal($"MT-{yesterday:yyMMdd}-DEMO0001", activeSample.Code);
            Assert.Equal($"MT-{yesterday:yyMMdd}-DEMO0002", disposedSample.Code);
            activeSampleId = activeSample.Id;
            activeSamplePhotoId = Assert.Single(activeSample.Photos).Id;
            disposedSampleId = disposedSample.Id;

            var approvedPhoto = Assert.Single(await db.ServingPhotos.AsNoTracking().ToListAsync());
            Assert.Equal("APPROVED", approvedPhoto.ReviewState);
            approvedServingPhotoId = approvedPhoto.Id;

            // WF-06: Lá 1 APPROVED + Recomputed + InspectorScope; Chồi 1 DRAFT; Mầm 1 none
            Assert.Equal(2, await db.MonthlyReports.CountAsync());
            var approvedReport = await db.MonthlyReports.AsNoTracking().SingleAsync(r => r.State == "APPROVED");
            la1ApprovedReportId = approvedReport.Id;
            la1RecompArtifactId = Assert.Single(await db.MonthlyReportRecomputations.AsNoTracking()
                .Where(r => r.MonthlyReportId == la1ApprovedReportId)
                .ToListAsync()).Id;
            Assert.Single(await db.MonthlyReportInspectorScopes.AsNoTracking()
                .Where(s => s.UserId == inspector.Id && s.MonthlyReportId == la1ApprovedReportId && s.RevokedAt == null)
                .ToListAsync());
            choi1IncompleteDraftId = (await db.MonthlyReports.AsNoTracking().SingleAsync(r => r.State == "DRAFT")).Id;
        }

        // ---- WF-01: Unlinked parent ph.moi & Inspector role isolation ----
        await Authorize(client, "ph.moi@demo.mealtrace.local", demoPassword);
        var moiStudents = await client.GetFromJsonAsync<JsonElement[]>("/api/parent/students");
        Assert.NotNull(moiStudents);
        Assert.Empty(moiStudents);
        var moiLinks = await client.GetFromJsonAsync<JsonElement>("/api/parent/link-requests?status=PENDING");
        Assert.Equal(2, moiLinks.GetProperty("total").GetInt32());

        await Authorize(client, Wf0304DemoSeeder.InspectorEmail, demoPassword);
        var inspectorMe = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Empty(inspectorMe.GetProperty("roles").EnumerateArray());
        Assert.NotEqual(JsonValueKind.Null, inspectorMe.GetProperty("inspectorAccessUntil").ValueKind);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/reports/{la1ApprovedReportId}?view=as-approved")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/reports/{la1ApprovedReportId}?view=recomputed&artifactId={la1RecompArtifactId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/reports/{la1ApprovedReportId}/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/reports")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/kitchen/settlements")).StatusCode);

        // ---- WF-02: Parent sees only Published menus (not today+3 APPROVED or today+4 DRAFT) ----
        await Authorize(client, "ph.an@demo.mealtrace.local", demoPassword);
        var parentMenus = await client.GetFromJsonAsync<JsonElement>(
            $"/api/parent/students/{hm201Id}/menus?from={today:yyyy-MM-dd}&to={today.AddDays(4):yyyy-MM-dd}");
        var visibleMealDayIds = parentMenus.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("mealDayId").GetGuid())
            .ToArray();
        Assert.DoesNotContain(plus3LunchId, visibleMealDayIds);
        Assert.DoesNotContain(plus4LunchId, visibleMealDayIds);

        await Authorize(client, "admin.wf0304@demo.mealtrace.local", demoPassword);
        var adminFutureMenus = await client.GetFromJsonAsync<JsonElement>(
            $"/api/kitchen/menus?from={today.AddDays(3):yyyy-MM-dd}&to={today.AddDays(4):yyyy-MM-dd}");
        var plus3Item = adminFutureMenus.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("mealDayId").GetGuid() == plus3LunchId);
        Assert.Equal("approved", plus3Item.GetProperty("latest").GetProperty("state").GetString());
        var plus4Item = adminFutureMenus.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("mealDayId").GetGuid() == plus4LunchId);
        Assert.Equal("draft", plus4Item.GetProperty("latest").GetProperty("state").GetString());

        var pendingLinkReview = await client.GetFromJsonAsync<JsonElement>("/api/student-link-requests?status=PENDING");
        Assert.Equal(2, pendingLinkReview.GetProperty("total").GetInt32());

        // ---- WF-03: Multi-child Parent (ph.khang) & Teacher (gv.mam) ----
        await Authorize(client, "ph.khang@demo.mealtrace.local", demoPassword);
        var children = await client.GetFromJsonAsync<JsonElement[]>("/api/parent/students");
        Assert.NotNull(children);
        Assert.Equal(2, children.Length);
        var choiChild = children.Single(c => c.GetProperty("studentCode").GetString() == "HD-201");
        var khangChildId = choiChild.GetProperty("studentId").GetGuid();

        var absenceRes = await client.PostAsJsonAsync("/api/parent/absences", new
        {
            studentId = khangChildId,
            fromDate = today,
            toDate = tomorrow,
            reason = "Gia đình đưa bé đi khám tổng quát"
        });
        Assert.Equal(HttpStatusCode.Created, absenceRes.StatusCode);
        var absenceJson = await absenceRes.Content.ReadFromJsonAsync<JsonElement>();
        var affected = absenceJson.GetProperty("affectedSessions").EnumerateArray().ToArray();
        Assert.Equal(6, affected.Length);
        Assert.Contains(affected, s => s.GetProperty("impact").GetString() == "LATE_AFTER_CUTOFF");
        Assert.Contains(affected, s => s.GetProperty("impact").GetString() == "APPLIED_BEFORE_CUTOFF");

        // Parent (ph.khang) downloads approved ServingPhoto from Yesterday Lunch Lá 1 (for SC-201)
        var parentPhotoList = await client.GetFromJsonAsync<JsonElement>($"/api/parent/students/{sc201Id}/photos");
        var parentPhotoItem = Assert.Single(parentPhotoList.GetProperty("items").EnumerateArray());
        Assert.Equal(approvedServingPhotoId, parentPhotoItem.GetProperty("id").GetGuid());
        var servingPhotoRes = await client.GetAsync($"/api/parent/students/{sc201Id}/photos/{approvedServingPhotoId}/content");
        Assert.Equal(HttpStatusCode.OK, servingPhotoRes.StatusCode);
        Assert.Equal("image/png", servingPhotoRes.Content.Headers.ContentType?.MediaType);

        // Teacher (gv.mam) sees all 3 discrepancy types on Mầm 1
        await Authorize(client, "gv.mam@demo.mealtrace.local", demoPassword);
        var attendance = await client.GetFromJsonAsync<JsonElement>(
            $"/api/teacher/attendance?classId={mam1Id}&date={today:yyyy-MM-dd}");
        var attendanceStudents = attendance.GetProperty("students").EnumerateArray().ToArray();
        Assert.Equal(22, attendanceStudents.Length);

        var hm201 = attendanceStudents.Single(s => s.GetProperty("studentCode").GetString() == "HM-201");
        Assert.Equal("PRESENT_WITHOUT_PORTION",
            hm201.GetProperty("sessions").EnumerateArray()
                .Single(x => x.GetProperty("mealType").GetString() == "Breakfast")
                .GetProperty("discrepancy").GetString());

        var hm202 = attendanceStudents.Single(s => s.GetProperty("studentCode").GetString() == "HM-202");
        Assert.Equal("PARTIAL_LATE", hm202.GetProperty("dayAbsenceSummary").GetString());
        Assert.Equal("ABSENT_LATE_REPORT_HAS_PORTION",
            hm202.GetProperty("sessions").EnumerateArray()
                .Single(x => x.GetProperty("mealType").GetString() == "Breakfast")
                .GetProperty("discrepancy").GetString());

        var hm204 = attendanceStudents.Single(s => s.GetProperty("studentCode").GetString() == "HM-204");
        Assert.Equal("ABSENT_UNREPORTED_HAS_PORTION",
            hm204.GetProperty("sessions").EnumerateArray()
                .Single(x => x.GetProperty("mealType").GetString() == "Breakfast")
                .GetProperty("discrepancy").GetString());

        // ---- WF-04: Today Breakfast "Cần xác nhận lại", Option 8A locks, and Today Snack 2-pending swap ----
        await Authorize(client, "bep.wf0304@demo.mealtrace.local", demoPassword);
        var breakfastDiff = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{todayBreakfastId}/diff");
        Assert.False(breakfastDiff.GetProperty("isAcknowledged").GetBoolean());
        var todaySettlements = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements?date={today:yyyy-MM-dd}");
        var breakfastKitchenSummary = todaySettlements.EnumerateArray()
            .Single(x => x.GetProperty("mealDayId").GetGuid() == todayBreakfastId);
        Assert.False(breakfastKitchenSummary.GetProperty("isAcknowledged").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, breakfastKitchenSummary.GetProperty("lastAcknowledgedAt").ValueKind);

        var snackDiff = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{todaySnackId}/diff");
        Assert.True(snackDiff.GetProperty("isAcknowledged").GetBoolean());
        var snackToken = snackDiff.GetProperty("snapshotToken").GetString()!;

        // 1) Try locking Today Snack Lá 1 without confirming 2 pending amendments -> 409 PENDING_AMENDMENTS_EXIST (pendingCount = 2)
        var snackLockFirst = await client.PostAsJsonAsync($"/api/kitchen/settlements/{todaySnackId}/preparation-lock",
            new LockPreparationRequest(snackToken, la1Id, ConfirmClosePendingAmendments: false));
        Assert.Equal(HttpStatusCode.Conflict, snackLockFirst.StatusCode);
        var snackLockFirstJson = await snackLockFirst.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PENDING_AMENDMENTS_EXIST", snackLockFirstJson.GetProperty("code").GetString());
        Assert.Equal(2, snackLockFirstJson.GetProperty("pendingCount").GetInt32());

        // 2) Swap 1 of 2 pending requests (Admin rejects SC-204, Teacher gv.la requests SC-206) keeping pendingCount = 2
        await Authorize(client, "admin.wf0304@demo.mealtrace.local", demoPassword);
        var rejectSc204 = await client.PostAsJsonAsync(
            $"/api/meal-days/{todaySnackId}/amendments/{sc204AmendId}/review",
            new { approve = false, reason = "Phụ huynh báo bé ở lại ăn bữa xế bình thường" });
        Assert.Equal(HttpStatusCode.OK, rejectSc204.StatusCode);

        await Authorize(client, "gv.la@demo.mealtrace.local", demoPassword);
        var addSc206 = await client.PostAsJsonAsync($"/api/meal-days/{todaySnackId}/amendments", new
        {
            classId = la1Id,
            studentId = sc206Id,
            baseSettlementId = la1SnackSettlementId,
            willEat = false,
            reason = "Bé xin về sớm trước giờ ăn xế"
        });
        Assert.Equal(HttpStatusCode.OK, addSc206.StatusCode);
        var sc206AmendId = (await addSc206.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // 3) Kitchen retries lock with stale [sc204, sc205] -> 409 PENDING_AMENDMENTS_CHANGED (pendingCount = 2)
        await Authorize(client, "bep.wf0304@demo.mealtrace.local", demoPassword);
        var snackLockStale = await client.PostAsJsonAsync($"/api/kitchen/settlements/{todaySnackId}/preparation-lock",
            new LockPreparationRequest(snackToken, la1Id, ConfirmClosePendingAmendments: true)
            {
                ExpectedPendingAmendmentIds = [sc204AmendId, sc205AmendId]
            });
        Assert.Equal(HttpStatusCode.Conflict, snackLockStale.StatusCode);
        var snackLockStaleJson = await snackLockStale.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PENDING_AMENDMENTS_CHANGED", snackLockStaleJson.GetProperty("code").GetString());
        Assert.Equal(2, snackLockStaleJson.GetProperty("pendingCount").GetInt32());

        // 4) Kitchen sends fresh [sc205, sc206] -> 201 Created, expiring 2 pending amendments
        var snackLockFresh = await client.PostAsJsonAsync($"/api/kitchen/settlements/{todaySnackId}/preparation-lock",
            new LockPreparationRequest(snackToken, la1Id, ConfirmClosePendingAmendments: true, Note: "Khóa chế biến xế sau khi đối chiếu")
            {
                ExpectedPendingAmendmentIds = [sc205AmendId, sc206AmendId]
            });
        Assert.Equal(HttpStatusCode.Created, snackLockFresh.StatusCode);
        Assert.Equal(2, (await snackLockFresh.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("expiredAmendmentCount").GetInt32());

        // Admin checks Option 8A locks & workflow counts
        await Authorize(client, "admin.wf0304@demo.mealtrace.local", demoPassword);
        var workflow = await client.GetFromJsonAsync<JsonElement>($"/api/meal-days/workflow?date={today:yyyy-MM-dd}");
        var breakfastSummary = workflow.GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("id").GetGuid() == todayBreakfastId);
        Assert.Equal(1, breakfastSummary.GetProperty("pendingAmendmentCount").GetInt32());

        var breakfastDecisions = await client.GetFromJsonAsync<JsonElement>(
            $"/api/meal-days/{todayBreakfastId}/decisions?classId={mam1Id}&pageSize=50");
        var hm202Decision = breakfastDecisions.GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("studentCode").GetString() == "HM-202");
        Assert.True(hm202Decision.GetProperty("willEat").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, hm202Decision.GetProperty("lateAbsence").ValueKind);

        var mamAmendments = await client.GetFromJsonAsync<JsonElement>(
            $"/api/meal-days/{todayBreakfastId}/amendments?classId={mam1Id}");
        Assert.False(mamAmendments.GetProperty("canRequest").GetBoolean());
        Assert.True(mamAmendments.GetProperty("kitchenStatus").GetProperty("isPreparationLocked").GetBoolean());
        var mamStatuses = mamAmendments.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("status").GetString())
            .ToArray();
        Assert.Contains("REJECTED", mamStatuses);
        Assert.Contains("EXPIRED", mamStatuses);

        var choiAmendments = await client.GetFromJsonAsync<JsonElement>(
            $"/api/meal-days/{todayBreakfastId}/amendments?classId={choi1Id}");
        Assert.True(choiAmendments.GetProperty("canRequest").GetBoolean());
        var choiStatuses = choiAmendments.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("status").GetString())
            .ToArray();
        Assert.Contains("APPROVED", choiStatuses);
        Assert.Contains("PENDING", choiStatuses);
        var mamCurrentId = mamAmendments.GetProperty("current").GetProperty("id").GetGuid();

        var lockedAttempt = await client.PostAsJsonAsync($"/api/meal-days/{todayBreakfastId}/amendments", new
        {
            classId = mam1Id,
            baseSettlementId = mamCurrentId,
            willEat = true,
            quantity = 1,
            reason = "Thử tạo khi đã khóa chế biến"
        });
        Assert.Equal(HttpStatusCode.Conflict, lockedAttempt.StatusCode);
        Assert.Equal("KITCHEN_PREPARATION_LOCKED",
            (await lockedAttempt.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var la1Amendments = await client.GetFromJsonAsync<JsonElement>(
            $"/api/meal-days/{todayBreakfastId}/amendments?classId={la1Id}");
        var la1CurrentId = la1Amendments.GetProperty("current").GetProperty("id").GetGuid();
        var servingAttempt = await client.PostAsJsonAsync($"/api/meal-days/{todayBreakfastId}/amendments", new
        {
            classId = la1Id,
            baseSettlementId = la1CurrentId,
            willEat = false,
            quantity = 1,
            reason = "Thử tạo khi đã có Serving"
        });
        Assert.Equal(HttpStatusCode.Conflict, servingAttempt.StatusCode);
        Assert.Equal("SERVING_ALREADY_RECORDED",
            (await servingAttempt.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var yestLa1Amendments = await client.GetFromJsonAsync<JsonElement>(
            $"/api/meal-days/{yesterdayLunchId}/amendments?classId={la1Id}");
        var yestLa1CurrentId = yestLa1Amendments.GetProperty("current").GetProperty("id").GetGuid();
        var reportAttempt = await client.PostAsJsonAsync($"/api/meal-days/{yesterdayLunchId}/amendments", new
        {
            classId = la1Id,
            baseSettlementId = yestLa1CurrentId,
            willEat = false,
            quantity = 1,
            reason = "Thử tạo trong kỳ báo cáo đã duyệt"
        });
        Assert.Equal(HttpStatusCode.Conflict, reportAttempt.StatusCode);
        Assert.Equal("REPORT_PERIOD_LOCKED",
            (await reportAttempt.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // ---- WF-06: Approved immutable vs Recomputed nutrient/supplier diff + Incomplete draft blocked 422 + Mầm 1 clean create & approve ----
        var approvedRes = await client.GetFromJsonAsync<JsonElement>($"/api/admin/reports/{la1ApprovedReportId}?view=as-approved");
        Assert.Equal("APPROVED", approvedRes.GetProperty("state").GetString());
        var recompRes = await client.GetFromJsonAsync<JsonElement>(
            $"/api/reports/{la1ApprovedReportId}?view=recomputed&artifactId={la1RecompArtifactId}");
        var deltas = recompRes.GetProperty("comparison").GetProperty("nutrientDeltas").EnumerateArray().ToArray();
        Assert.All(deltas, d => Assert.True(d.GetProperty("delta").GetDecimal() > 0m));
        var inputDiffs = recompRes.GetProperty("comparison").GetProperty("inputDifferences").EnumerateArray().ToArray();
        Assert.Contains(inputDiffs, d => d.GetProperty("kind").GetString() == "NUTRIENT_VERSION");
        Assert.Contains(inputDiffs, d => d.GetProperty("kind").GetString() == "SUPPLIER_NAME");

        var choiDraft = await client.GetFromJsonAsync<JsonElement>($"/api/admin/reports/{choi1IncompleteDraftId}");
        Assert.Equal("INCOMPLETE", choiDraft.GetProperty("payload").GetProperty("completenessStatus").GetString());
        var choiApproveAttempt = await client.PostAsJsonAsync($"/api/admin/reports/{choi1IncompleteDraftId}/approve",
            new MonthlyReportApproveRequest(
                choiDraft.GetProperty("version").GetInt32(),
                choiDraft.GetProperty("inputsHash").GetString()!,
                "Thử duyệt báo cáo Chồi 1 đang thiếu nguồn"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, choiApproveAttempt.StatusCode);
        Assert.Equal("REPORT_SOURCE_INCOMPLETE",
            (await choiApproveAttempt.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var mamDraftRes = await client.PostAsJsonAsync("/api/admin/reports/drafts",
            new MonthlyReportCreateRequest(monthStart, yesterday, [mam1Id], ["Lunch"], Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, mamDraftRes.StatusCode);
        var mamDraft = await mamDraftRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("COMPLETE", mamDraft.GetProperty("payload").GetProperty("completenessStatus").GetString());
        var mamReportId = mamDraft.GetProperty("id").GetGuid();
        var mamApproveRes = await client.PostAsJsonAsync($"/api/admin/reports/{mamReportId}/approve",
            new MonthlyReportApproveRequest(
                mamDraft.GetProperty("version").GetInt32(),
                mamDraft.GetProperty("inputsHash").GetString()!,
                "Duyệt mới báo cáo 30 ngày lớp Mầm 1"));
        Assert.Equal(HttpStatusCode.OK, mamApproveRes.StatusCode);

        // ---- WF-05: FoodSamples + Today Breakfast clean mobile sample upload + Today Lunch 20/19, 20/0, 20/21 ----
        await Authorize(client, "bep.wf0304@demo.mealtrace.local", demoPassword);

        var activeSampleDetail = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/food-samples/{activeSampleId}");
        Assert.Equal(JsonValueKind.Null, activeSampleDetail.GetProperty("sample").GetProperty("disposedAt").ValueKind);
        var samplePhotoRes = await client.GetAsync($"/api/kitchen/food-samples/{activeSampleId}/photos/{activeSamplePhotoId}/content");
        Assert.Equal(HttpStatusCode.OK, samplePhotoRes.StatusCode);
        Assert.Equal("image/png", samplePhotoRes.Content.Headers.ContentType?.MediaType);

        var disposedSampleDetail = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/food-samples/{disposedSampleId}");
        Assert.NotEqual(JsonValueKind.Null, disposedSampleDetail.GetProperty("sample").GetProperty("disposedAt").ValueKind);

        // Today Breakfast Lá 1 has 0 FoodSamples -> mobile can capture immediately
        var breakfastDishes = await client.GetFromJsonAsync<JsonElement[]>(
            $"/api/kitchen/food-samples/dishes?servingVersionId={todayBreakfastLa1ServingVersionId}");
        Assert.NotNull(breakfastDishes);
        var breakfastDishId = Assert.Single(breakfastDishes).GetProperty("servedDishId").GetGuid();
        var nowUtc = demoNow;
        var sampleMeta = new
        {
            clientSampleId = Guid.NewGuid(),
            clientPhotoId = Guid.NewGuid(),
            servingVersionId = todayBreakfastLa1ServingVersionId,
            servedDishId = breakfastDishId,
            code = $"MT-{today:yyMMdd}-MOBI0001",
            quantity = 150m,
            unit = "g",
            location = "Tủ lưu mẫu sáng",
            takenAt = nowUtc,
            capturedAt = nowUtc
        };
        using (var form = new MultipartFormDataContent())
        {
            form.Add(JsonContent.Create(sampleMeta), "metadata");
            form.Add(new ByteArrayContent(PhotoEvidenceTests.BuildTestJpeg(true))
            {
                Headers = { ContentType = new MediaTypeHeaderValue("image/jpeg") }
            }, "file", "breakfast-sample.jpg");
            var uploadRes = await client.PostAsync("/api/kitchen/food-samples", form);
            Assert.Equal(HttpStatusCode.Created, uploadRes.StatusCode);
        }

        // Today Lunch 20/19, 20/0, 20/21 clean runway
        var lunchDiff = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{todayLunchId}/diff");
        Assert.True(lunchDiff.GetProperty("isAcknowledged").GetBoolean());
        var lunchToken = lunchDiff.GetProperty("snapshotToken").GetString()!;

        Guid lunchMamSettlementId;
        Guid lunchChoiSettlementId;
        Guid lunchLaSettlementId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            lunchMamSettlementId = (await db.PortionSettlements.AsNoTracking()
                .SingleAsync(s => s.MealDayId == todayLunchId && s.ClassId == mam1Id)).Id;
            lunchChoiSettlementId = (await db.PortionSettlements.AsNoTracking()
                .SingleAsync(s => s.MealDayId == todayLunchId && s.ClassId == choi1Id)).Id;
            lunchLaSettlementId = (await db.PortionSettlements.AsNoTracking()
                .SingleAsync(s => s.MealDayId == todayLunchId && s.ClassId == la1Id)).Id;
        }

        var scenarios = new[]
        {
            (ClassId: mam1Id, SettlementId: lunchMamSettlementId, Cooked: 20, Served: 19, Reason: "1 trẻ ăn ít, dư 1 suất"),
            (ClassId: choi1Id, SettlementId: lunchChoiSettlementId, Cooked: 20, Served: 0, Reason: "Lớp nghỉ ăn đột xuất do bảo trì phòng học"),
            (ClassId: la1Id, SettlementId: lunchLaSettlementId, Cooked: 20, Served: 21, Reason: "Chia thêm 1 suất phụ cho trẻ ăn khỏe"),
        };

        foreach (var item in scenarios)
        {
            var servingRequest = new CreateServingRequest(
                ClientRequestId: Guid.NewGuid(),
                MealDayId: todayLunchId,
                ClassId: item.ClassId,
                MenuVersionId: todayLunchMenuVersionId,
                SettlementId: item.SettlementId,
                SnapshotToken: lunchToken,
                Dishes:
                [
                    new ServedDishInput(
                        PlannedRecipeVersionId: comThitRecipeVerId,
                        ActualRecipeVersionId: comThitRecipeVerId,
                        ServedPortions: item.Served,
                        SubstitutionReason: null,
                        Ingredients:
                        [
                            new IngredientUseInput(
                                porkId, porkVersionId, 1300m, "g", "gross",
                                [new SourceAllocationInput(porkSourceVersionId, 1300m, "g")], null),
                            new IngredientUseInput(
                                riceId, riceV2Id, 1600m, "g", "gross",
                                [new SourceAllocationInput(riceSourceVersionId, 1600m, "g")], null),
                        ],
                        DishCookedPortions: item.Cooked),
                    new ServedDishInput(
                        PlannedRecipeVersionId: canhRecipeVerId,
                        ActualRecipeVersionId: canhRecipeVerId,
                        ServedPortions: item.Served,
                        SubstitutionReason: null,
                        Ingredients:
                        [
                            new IngredientUseInput(
                                porkId, porkVersionId, 500m, "g", "gross",
                                [new SourceAllocationInput(porkSourceVersionId, 500m, "g")], null),
                        ],
                        DishCookedPortions: item.Cooked),
                ],
                CookedPortions: item.Cooked,
                MealServedPortions: item.Served,
                VarianceReason: item.Reason);

            var postServing = await client.PostAsJsonAsync("/api/kitchen/servings", servingRequest);
            Assert.Equal(HttpStatusCode.Created, postServing.StatusCode);
        }

        Assert.NotEqual(riceV1Id, riceV2Id);
    }

    [PostgresFact]
    public async Task BeforeLunchSnackCutoff_0517Utc7_SnackAmendmentReturns409_PreservingBusinessRule()
    {
        var today = AnchorPastSchoolDate(1);
        var clock = new FixedClock(VnAt(today, 5, 17));
        using var factory = new AuthTestFactory(postgres: true, clock: clock);
        var demoPassword = $"Aa1!{Guid.NewGuid():N}";
        factory.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["Seed:DemoPassword"] = demoPassword;
        using var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
        }

        await Wf0304DemoSeeder.SeedForIntegrationTestAsync(factory.Services);

        Guid la1Id;
        Guid todaySnackId;
        Guid sc206Id;
        Guid la1SnackSettlementId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            la1Id = (await db.Classes.AsNoTracking()
                .SingleAsync(c => c.SchoolYear == Wf0304DemoSeeder.DemoSchoolYear && c.Name == "Lá 1 - Sơn Ca")).Id;
            todaySnackId = (await db.MealDays.AsNoTracking()
                .SingleAsync(d => d.Date == today && d.MealType == "Snack")).Id;
            sc206Id = (await db.Students.AsNoTracking().SingleAsync(s => s.StudentCode == "SC-206")).Id;
            la1SnackSettlementId = await db.PortionSettlements.AsNoTracking()
                .Where(s => s.MealDayId == todaySnackId && s.ClassId == la1Id)
                .OrderByDescending(s => s.Version)
                .Select(s => s.Id)
                .FirstAsync();
        }

        await Authorize(client, "gv.la@demo.mealtrace.local", demoPassword);
        var res = await client.PostAsJsonAsync($"/api/meal-days/{todaySnackId}/amendments", new
        {
            classId = la1Id,
            studentId = sc206Id,
            baseSettlementId = la1SnackSettlementId,
            willEat = false,
            reason = "Bé xin về sớm trước giờ ăn xế"
        });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        var errorJson = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Chỉ điều chỉnh phiên đang hoạt động sau khi đã chốt.", errorJson.GetProperty("message").GetString());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static DateTimeOffset VnAt(DateOnly date, int hour, int minute) =>
        new DateTimeOffset(date.ToDateTime(new TimeOnly(hour, minute)), SchoolTime.Offset).ToUniversalTime();

    private static DateOnly AnchorPastSchoolDate(int daysBack = 1) =>
        SchoolTime.Today(DateTimeOffset.UtcNow).AddDays(-daysBack);

    private static FixedClock CreateDaytimeDemoClock(out DateOnly today, out DateTimeOffset demoNow)
    {
        today = AnchorPastSchoolDate(1);
        demoNow = VnAt(today, 10, 0);
        return new FixedClock(demoNow);
    }

    [PostgresFact]
    public async Task MultiDayAbsence_DaytimeAndAfter21hUtc7_ProducesExpectedPerSessionImpacts()
    {
        // Anchor yesterday so both 10:00 and 21:30 remain <= DateTimeOffset.UtcNow at all hours without recomputation timestamp clamping.
        var baseDate = AnchorPastSchoolDate(1);
        var tomorrow = baseDate.AddDays(1);
        var dayAfterTomorrow = baseDate.AddDays(2);

        // 1. Daytime golden window: 10:00+07:00 (Today has Breakfast/Lunch/Snack -> 3 late / 3 timely on [today, tomorrow])
        await AssertAtClockAsync(
            clockNow: VnAt(baseDate, 10, 0),
            baseDate: baseDate,
            tomorrow: tomorrow,
            dayAfterTomorrow: dayAfterTomorrow,
            expectedKhangLateCount: 3,
            expectedKhangTimelyCount: 3,
            expectTomorrowBreakfastLateForKhang: false,
            expectedChiReplaceLateCount: 3,
            expectedChiReplaceTimelyCount: 6,
            expectedTomorrowBreakfastWillEatAfterCancel: true,
            expectedTomorrowLunchWillEatAfterCancel: true);

        // 2. After 21:00 UTC+7: 21:30+07:00 (tomorrow Breakfast cutoff today 21:00+07:00 has passed -> 4 late / 2 timely)
        await AssertAtClockAsync(
            clockNow: VnAt(baseDate, 21, 30),
            baseDate: baseDate,
            tomorrow: tomorrow,
            dayAfterTomorrow: dayAfterTomorrow,
            expectedKhangLateCount: 4,
            expectedKhangTimelyCount: 2,
            expectTomorrowBreakfastLateForKhang: true,
            expectedChiReplaceLateCount: 4,
            expectedChiReplaceTimelyCount: 5,
            expectedTomorrowBreakfastWillEatAfterCancel: false,
            expectedTomorrowLunchWillEatAfterCancel: true);
    }

    private static async Task AssertAtClockAsync(
        DateTimeOffset clockNow,
        DateOnly baseDate,
        DateOnly tomorrow,
        DateOnly dayAfterTomorrow,
        int expectedKhangLateCount,
        int expectedKhangTimelyCount,
        bool expectTomorrowBreakfastLateForKhang,
        int expectedChiReplaceLateCount,
        int expectedChiReplaceTimelyCount,
        bool expectedTomorrowBreakfastWillEatAfterCancel,
        bool expectedTomorrowLunchWillEatAfterCancel)
    {
        using var factory = new AuthTestFactory(postgres: true, clock: new FixedClock(clockNow));
        var demoPassword = $"Aa1!{Guid.NewGuid():N}";
        factory.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["Seed:DemoPassword"] = demoPassword;
        using var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
        }

        await Wf0304DemoSeeder.SeedForIntegrationTestAsync(factory.Services);

        Guid mam1Id;
        Guid hd201Id;
        Guid hm203Id;
        Guid tomorrowBreakfastId;
        Guid tomorrowLunchId;
        Guid phChiOriginalAbsenceId;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            mam1Id = (await db.Classes.AsNoTracking()
                .SingleAsync(c => c.SchoolYear == Wf0304DemoSeeder.DemoSchoolYear && c.Name == "Mầm 1 - Hoa Mai")).Id;
            hd201Id = (await db.Students.AsNoTracking().SingleAsync(s => s.StudentCode == "HD-201")).Id;
            hm203Id = (await db.Students.AsNoTracking().SingleAsync(s => s.StudentCode == "HM-203")).Id;
            tomorrowBreakfastId = (await db.MealDays.AsNoTracking()
                .SingleAsync(d => d.Date == tomorrow && d.MealType == "Breakfast")).Id;
            tomorrowLunchId = (await db.MealDays.AsNoTracking()
                .SingleAsync(d => d.Date == tomorrow && d.MealType == "Lunch")).Id;

            var phChiAbsence = await db.MealAbsences.AsNoTracking()
                .SingleAsync(a => a.StudentId == hm203Id && a.CancelledAt == null);
            Assert.True(phChiAbsence.ReportedAt < VnAt(baseDate, 21, 0));
            phChiOriginalAbsenceId = phChiAbsence.Id;
        }

        // ph.khang submits [today, tomorrow] -> 6 sessions total (3 on today + 3 on tomorrow)
        await Authorize(client, "ph.khang@demo.mealtrace.local", demoPassword);
        var khangRes = await client.PostAsJsonAsync("/api/parent/absences", new
        {
            studentId = hd201Id,
            fromDate = baseDate,
            toDate = tomorrow,
            reason = "Kiểm tra ảnh hưởng báo vắng nhiều ngày theo khung giờ"
        });
        Assert.Equal(HttpStatusCode.Created, khangRes.StatusCode);
        var khangJson = await khangRes.Content.ReadFromJsonAsync<JsonElement>();
        var khangAffected = khangJson.GetProperty("affectedSessions").EnumerateArray().ToArray();
        Assert.Equal(6, khangAffected.Length);
        Assert.Equal(expectedKhangLateCount,
            khangAffected.Count(s => s.GetProperty("impact").GetString() == "LATE_AFTER_CUTOFF"));
        Assert.Equal(expectedKhangTimelyCount,
            khangAffected.Count(s => s.GetProperty("impact").GetString() == "APPLIED_BEFORE_CUTOFF"));

        var khangTomorrowBreakfast = khangAffected.Single(s =>
            DateOnly.Parse(s.GetProperty("date").GetString()!) == tomorrow &&
            s.GetProperty("mealType").GetString() == "Breakfast");
        Assert.Equal(
            expectTomorrowBreakfastLateForKhang ? "LATE_AFTER_CUTOFF" : "APPLIED_BEFORE_CUTOFF",
            khangTomorrowBreakfast.GetProperty("impact").GetString());

        // ph.chi replaces [today, today+3] -> [today, today+2] (9 sessions total), then cancels
        await Authorize(client, "ph.chi@demo.mealtrace.local", demoPassword);
        var replaceRes = await client.PostAsJsonAsync($"/api/parent/absences/{phChiOriginalAbsenceId}/replace", new
        {
            studentId = hm203Id,
            fromDate = baseDate,
            toDate = dayAfterTomorrow,
            reason = "Điều chỉnh lịch về quê còn 3 ngày"
        });
        Assert.Equal(HttpStatusCode.OK, replaceRes.StatusCode);
        var replaceJson = await replaceRes.Content.ReadFromJsonAsync<JsonElement>();
        var chiAffected = replaceJson.GetProperty("affectedSessions").EnumerateArray().ToArray();
        Assert.Equal(9, chiAffected.Length);
        Assert.Equal(expectedChiReplaceLateCount,
            chiAffected.Count(s => s.GetProperty("impact").GetString() == "LATE_AFTER_CUTOFF"));
        Assert.Equal(expectedChiReplaceTimelyCount,
            chiAffected.Count(s => s.GetProperty("impact").GetString() == "APPLIED_BEFORE_CUTOFF"));

        var replacedAbsenceId = replaceJson.GetProperty("id").GetGuid();
        var cancelRes = await client.PostAsync($"/api/parent/absences/{replacedAbsenceId}/cancel", null);
        Assert.Equal(HttpStatusCode.NoContent, cancelRes.StatusCode);

        // Verify Admin decisions on tomorrow Breakfast & tomorrow Lunch after cancellation
        await Authorize(client, "admin.wf0304@demo.mealtrace.local", demoPassword);
        var breakfastDecisions = await client.GetFromJsonAsync<JsonElement>(
            $"/api/meal-days/{tomorrowBreakfastId}/decisions?classId={mam1Id}&pageSize=50");
        var hm203Breakfast = breakfastDecisions.GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("studentCode").GetString() == "HM-203");
        Assert.Equal(expectedTomorrowBreakfastWillEatAfterCancel, hm203Breakfast.GetProperty("willEat").GetBoolean());

        var lunchDecisions = await client.GetFromJsonAsync<JsonElement>(
            $"/api/meal-days/{tomorrowLunchId}/decisions?classId={mam1Id}&pageSize=50");
        var hm203Lunch = lunchDecisions.GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("studentCode").GetString() == "HM-203");
        Assert.Equal(expectedTomorrowLunchWillEatAfterCancel, hm203Lunch.GetProperty("willEat").GetBoolean());
    }

    [PostgresFact]
    public async Task Seed_LoadsConfiguredRealPhotosPerSlot_PreservesExifStrippedSha256_AndServesViaApi()
    {
        var tempPhotosDir = Path.Combine(Path.GetTempPath(), $"mealtrace-demo-photos-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(tempPhotosDir, "food-samples"));
        Directory.CreateDirectory(Path.Combine(tempPhotosDir, "serving-photos"));

        try
        {
            var activePngBytes = BuildMultiPixelPng(4, 4, 0x33, 0xAA, 0x55);
            var disposedJpegBytes = PhotoEvidenceTests.BuildTestJpeg(includeApp1Exif: true, includeCom: true);
            var trayPngBytes = BuildMultiPixelPng(6, 6, 0x20, 0x60, 0xD0);

            await File.WriteAllBytesAsync(Path.Combine(tempPhotosDir, "food-samples", "sample-active.png"), activePngBytes);
            await File.WriteAllBytesAsync(Path.Combine(tempPhotosDir, "food-samples", "sample-disposed.jpg"), disposedJpegBytes);
            await File.WriteAllBytesAsync(Path.Combine(tempPhotosDir, "serving-photos", "serving-tray.png"), trayPngBytes);

            using var factory = new AuthTestFactory(postgres: true, clock: CreateDaytimeDemoClock(out _, out _));
            var demoPassword = $"Aa1!{Guid.NewGuid():N}";
            var config = factory.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
            config["Seed:DemoPassword"] = demoPassword;
            config["Seed:DemoPhotosDir"] = tempPhotosDir;

            using var client = factory.CreateClient();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
            }

            var result = await Wf0304DemoSeeder.SeedForIntegrationTestWithResultAsync(factory.Services);
            Assert.True(result.Photos.DirectoryExists);
            Assert.True(result.Photos.PresentationReady);
            Assert.False(result.Photos.UsedExistingFallbackInDb);
            Assert.Empty(result.Photos.MissingSlots);
            Assert.Equal(3, result.Photos.Slots.Count);
            Assert.All(result.Photos.Slots, slot =>
            {
                Assert.Equal("file", slot.Source);
                Assert.False(slot.IsFallback1x1);
            });

            var activeSlot = result.Photos.Slots.Single(s => s.SlotKey == "sample-active");
            var disposedSlot = result.Photos.Slots.Single(s => s.SlotKey == "sample-disposed");
            var traySlot = result.Photos.Slots.Single(s => s.SlotKey == "serving-tray");
            Assert.Equal(3, new[] { activeSlot.ServedSha256, disposedSlot.ServedSha256, traySlot.ServedSha256 }.Distinct().Count());
            Assert.Equal("image/png", activeSlot.ContentType);
            Assert.Equal("image/jpeg", disposedSlot.ContentType);
            Assert.Equal("image/png", traySlot.ContentType);

            Guid activeSampleId;
            Guid activePhotoId;
            Guid disposedSampleId;
            Guid disposedPhotoId;
            Guid sc201Id;
            Guid trayServingPhotoId;

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
                var activeSample = await db.FoodSamples.AsNoTracking().Include(s => s.Photos)
                    .SingleAsync(s => s.Code == result.SampleCodes[0]);
                activeSampleId = activeSample.Id;
                var activePhoto = Assert.Single(activeSample.Photos);
                activePhotoId = activePhoto.Id;
                Assert.Equal(activeSlot.ServedSha256, activePhoto.ServedHash);
                Assert.Equal("image/png", activePhoto.ContentType);

                var disposedSample = await db.FoodSamples.AsNoTracking().Include(s => s.Photos)
                    .SingleAsync(s => s.Code == result.SampleCodes[1]);
                disposedSampleId = disposedSample.Id;
                var disposedPhoto = Assert.Single(disposedSample.Photos);
                disposedPhotoId = disposedPhoto.Id;
                Assert.Equal(disposedSlot.ServedSha256, disposedPhoto.ServedHash);
                Assert.Equal("image/jpeg", disposedPhoto.ContentType);
                Assert.NotEqual(disposedPhoto.OriginalHash, disposedPhoto.ServedHash);

                sc201Id = (await db.Students.AsNoTracking().SingleAsync(s => s.StudentCode == "SC-201")).Id;
                var trayPhoto = await db.ServingPhotos.AsNoTracking()
                    .OrderByDescending(p => p.ReceivedAt)
                    .FirstAsync(p => p.ServedSha256 == traySlot.ServedSha256);
                trayServingPhotoId = trayPhoto.Id;
                Assert.Equal("APPROVED", trayPhoto.ReviewState);
                Assert.True(trayPhoto.OriginalSizeBytes > activePngBytes.Length); // 6x6 > 4x4 non-1x1 real image
            }

            await Authorize(client, "bep.wf0304@demo.mealtrace.local", demoPassword);
            var activeRes = await client.GetAsync($"/api/kitchen/food-samples/{activeSampleId}/photos/{activePhotoId}/content");
            Assert.Equal(HttpStatusCode.OK, activeRes.StatusCode);
            Assert.Equal("image/png", activeRes.Content.Headers.ContentType?.MediaType);
            var activeServed = await activeRes.Content.ReadAsByteArrayAsync();
            Assert.Equal(activeSlot.ServedSha256, Convert.ToHexString(SHA256.HashData(activeServed)).ToLowerInvariant());

            var disposedRes = await client.GetAsync($"/api/kitchen/food-samples/{disposedSampleId}/photos/{disposedPhotoId}/content");
            Assert.Equal(HttpStatusCode.OK, disposedRes.StatusCode);
            Assert.Equal("image/jpeg", disposedRes.Content.Headers.ContentType?.MediaType);
            var disposedServed = await disposedRes.Content.ReadAsByteArrayAsync();
            Assert.Equal(disposedSlot.ServedSha256, Convert.ToHexString(SHA256.HashData(disposedServed)).ToLowerInvariant());
            Assert.True(disposedServed.AsSpan().IndexOf(Encoding.ASCII.GetBytes("GPS_LAT")) < 0);

            await Authorize(client, "ph.khang@demo.mealtrace.local", demoPassword);
            var parentListRes = await client.GetFromJsonAsync<JsonElement>($"/api/parent/students/{sc201Id}/photos");
            Assert.Contains(
                parentListRes.GetProperty("items").EnumerateArray(),
                item => item.GetProperty("id").GetGuid() == trayServingPhotoId);

            var trayRes = await client.GetAsync($"/api/parent/students/{sc201Id}/photos/{trayServingPhotoId}/content");
            Assert.Equal(HttpStatusCode.OK, trayRes.StatusCode);
            Assert.Equal("image/png", trayRes.Content.Headers.ContentType?.MediaType);
            var trayServed = await trayRes.Content.ReadAsByteArrayAsync();
            Assert.Equal(traySlot.ServedSha256, Convert.ToHexString(SHA256.HashData(trayServed)).ToLowerInvariant());
        }
        finally
        {
            if (Directory.Exists(tempPhotosDir))
                Directory.Delete(tempPhotosDir, recursive: true);
        }
    }

    [PostgresFact]
    public async Task Seed_PartialOrMissingDemoPhotosDir_UsesDistinctSlotFallbacks_AndFlagsNotPresentationReady()
    {
        var tempPhotosDir = Path.Combine(Path.GetTempPath(), $"mealtrace-partial-photos-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempPhotosDir);

        try
        {
            await File.WriteAllBytesAsync(
                Path.Combine(tempPhotosDir, "sample-active.png"),
                BuildMultiPixelPng(3, 3, 0x44, 0x99, 0x22));

            using var factory = new AuthTestFactory(postgres: true, clock: CreateDaytimeDemoClock(out _, out _));
            var demoPassword = $"Aa1!{Guid.NewGuid():N}";
            var config = factory.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
            config["Seed:DemoPassword"] = demoPassword;
            config["Seed:DemoPhotosDir"] = tempPhotosDir;

            using var client = factory.CreateClient();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
            }

            var run1 = await Wf0304DemoSeeder.SeedForIntegrationTestWithResultAsync(factory.Services);
            Assert.True(run1.Photos.DirectoryExists);
            Assert.False(run1.Photos.PresentationReady);
            Assert.Equal(["sample-disposed", "serving-tray"], run1.Photos.MissingSlots.OrderBy(x => x).ToArray());

            var activeSlot = run1.Photos.Slots.Single(s => s.SlotKey == "sample-active");
            var disposedSlot = run1.Photos.Slots.Single(s => s.SlotKey == "sample-disposed");
            var traySlot = run1.Photos.Slots.Single(s => s.SlotKey == "serving-tray");
            Assert.Equal("file", activeSlot.Source);
            Assert.False(activeSlot.IsFallback1x1);
            Assert.Equal("fallback-1x1", disposedSlot.Source);
            Assert.Equal("fallback-1x1", traySlot.Source);
            Assert.Equal(3, new[] { activeSlot.ServedSha256, disposedSlot.ServedSha256, traySlot.ServedSha256 }.Distinct().Count());

            // Same-day repeat run without changing DB must keep reporting not presentation-ready due to persisted 1x1 fallback
            config["Seed:DemoPhotosDir"] = Path.Combine(tempPhotosDir, "does-not-exist");
            var run2 = await Wf0304DemoSeeder.SeedForIntegrationTestWithResultAsync(factory.Services);
            Assert.False(run2.Photos.DirectoryExists);
            Assert.False(run2.Photos.PresentationReady);
            Assert.True(run2.Photos.UsedExistingFallbackInDb);
            Assert.Equal(["sample-disposed", "serving-tray"], run2.Photos.MissingSlots.OrderBy(x => x).ToArray());
        }
        finally
        {
            if (Directory.Exists(tempPhotosDir))
                Directory.Delete(tempPhotosDir, recursive: true);
        }
    }

    [PostgresFact]
    public async Task Seed_RejectsDuplicateOrCorruptConfiguredDemoPhotos()
    {
        var tempPhotosDir = Path.Combine(Path.GetTempPath(), $"mealtrace-invalid-photos-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempPhotosDir);

        try
        {
            var duplicatePng = BuildMultiPixelPng(2, 2, 0x10, 0x20, 0x30);
            await File.WriteAllBytesAsync(Path.Combine(tempPhotosDir, "sample-active.png"), duplicatePng);
            await File.WriteAllBytesAsync(Path.Combine(tempPhotosDir, "serving-tray.png"), duplicatePng);

            using var factory = new AuthTestFactory(postgres: true, clock: CreateDaytimeDemoClock(out _, out _));
            var config = factory.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
            config["Seed:DemoPassword"] = $"Aa1!{Guid.NewGuid():N}";
            config["Seed:DemoPhotosDir"] = tempPhotosDir;

            using var client = factory.CreateClient();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
            }

            var dupEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Wf0304DemoSeeder.SeedForIntegrationTestWithResultAsync(factory.Services));
            Assert.Contains("trùng nội dung", dupEx.Message, StringComparison.OrdinalIgnoreCase);

            // Replace duplicate with corrupt JPEG payload
            File.Delete(Path.Combine(tempPhotosDir, "serving-tray.png"));
            await File.WriteAllBytesAsync(Path.Combine(tempPhotosDir, "sample-disposed.jpg"), [0x01, 0x02, 0x03, 0x04]);

            var corruptEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Wf0304DemoSeeder.SeedForIntegrationTestWithResultAsync(factory.Services));
            Assert.Contains("sample-disposed", corruptEx.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(tempPhotosDir))
                Directory.Delete(tempPhotosDir, recursive: true);
        }
    }

    [PostgresFact]
    public async Task Seed_CrossDayReseed_RequiresReset_WhileSameDayIsIdempotent()
    {
        // Anchor both simulated days in the past so dayDPlus1 10:00+07:00 stays <= DateTimeOffset.UtcNow
        // when MonthlyReportRepository.RecomputeAsync validates KnownAt against wall clock at any hour.
        var dayD = AnchorPastSchoolDate(2);
        var dayDPlus1 = dayD.AddDays(1);
        var clock = new MutableClock(VnAt(dayD, 10, 0));

        using (var factory = new AuthTestFactory(postgres: true, clock: clock))
        {
            factory.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["Seed:DemoPassword"] =
                $"Aa1!{Guid.NewGuid():N}";
            using var client = factory.CreateClient();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
            }

            // Day D initial + same-day repeat -> succeeds
            await Wf0304DemoSeeder.SeedForIntegrationTestAsync(factory.Services);
            clock.Current = VnAt(dayD, 14, 0);
            await Wf0304DemoSeeder.SeedForIntegrationTestAsync(factory.Services);

            // Advance to Day D+1 without reset -> must block cleanly
            clock.Current = VnAt(dayDPlus1, 10, 0);
            var crossDayEx = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Wf0304DemoSeeder.SeedForIntegrationTestAsync(factory.Services));
            Assert.Contains("-Reset", crossDayEx.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(dayD.ToString("yyyy-MM-dd"), crossDayEx.Message);

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
                Assert.Equal(2, await db.MonthlyReports.AsNoTracking().CountAsync());
                Assert.Equal(2, await db.FoodSamples.AsNoTracking().CountAsync());
            }
        }

        // Clean DB at Day D+1 passes without error
        using var resetFactory = new AuthTestFactory(postgres: true, clock: new FixedClock(VnAt(dayDPlus1, 10, 0)));
        resetFactory.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["Seed:DemoPassword"] =
            $"Aa1!{Guid.NewGuid():N}";
        using var resetClient = resetFactory.CreateClient();
        using (var scope = resetFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
        }

        var nextDayResult = await Wf0304DemoSeeder.SeedForIntegrationTestWithResultAsync(resetFactory.Services);
        Assert.Equal(dayDPlus1, nextDayResult.Today);
        Assert.Contains($"MT-{dayD:yyMMdd}-DEMO0001", nextDayResult.SampleCodes);
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    private static byte[] BuildMultiPixelPng(int width, int height, byte red, byte green, byte blue)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 2; // RGB
        WriteChunk(ms, "IHDR"u8, ihdr);

        var rowSize = 1 + (width * 3);
        var rawScanlines = new byte[height * rowSize];
        for (var y = 0; y < height; y++)
        {
            var rowOffset = y * rowSize;
            rawScanlines[rowOffset] = 0x00;
            for (var x = 0; x < width; x++)
            {
                var px = rowOffset + 1 + (x * 3);
                rawScanlines[px] = (byte)(red ^ x);
                rawScanlines[px + 1] = (byte)(green ^ y);
                rawScanlines[px + 2] = blue;
            }
        }

        byte[] compressedIdat;
        using (var idatStream = new MemoryStream())
        {
            using (var zlib = new ZLibStream(idatStream, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(rawScanlines);
            }
            compressedIdat = idatStream.ToArray();
        }

        WriteChunk(ms, "IDAT"u8, compressedIdat);
        WriteChunk(ms, "IEND"u8, []);
        return ms.ToArray();

        static void WriteChunk(MemoryStream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
        {
            Span<byte> len = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(len, (uint)data.Length);
            stream.Write(len);

            var body = new byte[4 + data.Length];
            type.CopyTo(body);
            data.CopyTo(body.AsSpan(4));
            stream.Write(body);

            Span<byte> crcBytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(crcBytes, Crc32(body));
            stream.Write(crcBytes);
        }

        static uint Crc32(ReadOnlySpan<byte> data)
        {
            var crc = 0xFFFFFFFFu;
            foreach (var b in data)
            {
                crc ^= b;
                for (var i = 0; i < 8; i++)
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
            return crc ^ 0xFFFFFFFFu;
        }
    }
}
