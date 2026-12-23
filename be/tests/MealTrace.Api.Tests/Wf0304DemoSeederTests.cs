using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Domain.Entities;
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
    public async Task SeedAsync_SeedsAllWf0304Scenarios_AndIsIdempotentOnRepeat()
    {
        using var factory = new AuthTestFactory(postgres: true);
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

        var today = SchoolTime.Today(DateTimeOffset.UtcNow);
        var yesterday = today.AddDays(-1);
        var tomorrow = today.AddDays(1);

        Guid mam1Id;
        Guid choi1Id;
        Guid la1Id;
        Guid todayBreakfastId;
        Guid todayLunchId;
        Guid yesterdayLunchId;
        Guid todayLunchMenuVersionId;
        Guid porkId;
        Guid porkVersionId;
        Guid porkSourceVersionId;
        Guid riceId;
        Guid riceVersionId;
        Guid riceSourceVersionId;
        Guid comThitRecipeVerId;
        Guid canhRecipeVerId;
        Guid approvedReportId;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();

            Assert.Equal(9, await db.Users.CountAsync());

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

            Assert.Equal(2, await db.Ingredients.CountAsync());
            Assert.Equal(4, await db.Recipes.CountAsync());
            Assert.Equal(9, await db.MealDays.CountAsync());
            Assert.Equal(9, await db.Menus.CountAsync());
            Assert.Equal(9, await db.MenuNutritionSnapshots.CountAsync());

            todayBreakfastId = (await db.MealDays.AsNoTracking()
                .SingleAsync(d => d.Date == today && d.MealType == "Breakfast")).Id;
            todayLunchId = (await db.MealDays.AsNoTracking()
                .SingleAsync(d => d.Date == today && d.MealType == "Lunch")).Id;
            yesterdayLunchId = (await db.MealDays.AsNoTracking()
                .SingleAsync(d => d.Date == yesterday && d.MealType == "Lunch")).Id;

            todayLunchMenuVersionId = await db.Menus.AsNoTracking()
                .Where(m => m.MealDayId == todayLunchId)
                .Join(db.MenuVersions.AsNoTracking(), m => m.Id, mv => mv.MenuId, (_, mv) => mv.Id)
                .SingleAsync();

            var pork = await db.Ingredients.Include(i => i.Versions).AsNoTracking()
                .SingleAsync(i => i.Name == "Thịt nạc thăn");
            var rice = await db.Ingredients.Include(i => i.Versions).AsNoTracking()
                .SingleAsync(i => i.Name == "Gạo tẻ thơm");
            porkId = pork.Id;
            porkVersionId = pork.Versions.Single().Id;
            riceId = rice.Id;
            riceVersionId = rice.Versions.Single().Id;

            porkSourceVersionId = (await db.IngredientSourceEntryVersions.AsNoTracking()
                .SingleAsync(s => s.DeliveryRef == "PNK-DEMO-THIT-01")).Id;
            riceSourceVersionId = (await db.IngredientSourceEntryVersions.AsNoTracking()
                .SingleAsync(s => s.DeliveryRef == "PNK-DEMO-GAO-01")).Id;

            comThitRecipeVerId = await db.Recipes.AsNoTracking()
                .Where(r => r.Name == "Cơm thịt kho trứng")
                .Join(db.RecipeVersions.AsNoTracking(), r => r.Id, rv => rv.RecipeId, (_, rv) => rv.Id)
                .SingleAsync();
            canhRecipeVerId = await db.Recipes.AsNoTracking()
                .Where(r => r.Name == "Canh rau ngót thịt bằm")
                .Join(db.RecipeVersions.AsNoTracking(), r => r.Id, rv => rv.RecipeId, (_, rv) => rv.Id)
                .SingleAsync();

            var breakfastSettlements = await db.PortionSettlements.AsNoTracking()
                .Where(s => s.MealDayId == todayBreakfastId)
                .ToListAsync();
            Assert.Equal(4, breakfastSettlements.Count);
            Assert.Equal(20, breakfastSettlements.Single(s => s.ClassId == mam1Id).Count);
            Assert.Equal(21, breakfastSettlements.Single(s => s.ClassId == choi1Id && s.Version == 1).Count);
            Assert.Equal(20, breakfastSettlements.Single(s => s.ClassId == choi1Id && s.Version == 2).Count);
            Assert.Equal(20, breakfastSettlements.Single(s => s.ClassId == la1Id).Count);

            var lunchSettlements = await db.PortionSettlements.AsNoTracking()
                .Where(s => s.MealDayId == todayLunchId)
                .ToListAsync();
            Assert.Equal(3, lunchSettlements.Count);
            Assert.All(lunchSettlements, s => Assert.Equal(20, s.Count));

            var amendments = await db.PortionAmendments.Include(a => a.Resolution).AsNoTracking()
                .Where(a => a.BaseSettlement.MealDayId == todayBreakfastId)
                .ToListAsync();
            Assert.Equal(4, amendments.Count);
            Assert.Single(amendments, a => a.Resolution is null);
            Assert.Single(amendments, a => a.Resolution?.Outcome == PortionAmendmentResolution.Outcomes.Approved);
            Assert.Single(amendments, a => a.Resolution?.Outcome == PortionAmendmentResolution.Outcomes.Rejected);
            Assert.Single(amendments, a => a.Resolution?.Outcome == PortionAmendmentResolution.Outcomes.Expired);

            var prepLock = Assert.Single(await db.KitchenPreparationLocks.AsNoTracking().ToListAsync());
            Assert.Equal(todayBreakfastId, prepLock.MealDayId);
            Assert.Equal(mam1Id, prepLock.ClassId);

            Assert.Equal(67, await db.StudentAttendanceRecords.CountAsync(r => r.AttendanceDate == today));

            var approvedReport = Assert.Single(await db.MonthlyReports.AsNoTracking()
                .Where(r => r.State == "APPROVED")
                .ToListAsync());
            approvedReportId = approvedReport.Id;
        }

        // 1. Multi-child Parent (ph.khang) sees 2 siblings & submits [today, tomorrow] showing LATE_AFTER_CUTOFF + APPLIED_BEFORE_CUTOFF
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
        Assert.Contains(affected, s => s.GetProperty("impact").GetString() == "LATE_AFTER_CUTOFF");
        Assert.Contains(affected, s => s.GetProperty("impact").GetString() == "APPLIED_BEFORE_CUTOFF");

        // 2. Teacher (gv.mam) sees all 3 discrepancy types on Mầm 1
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

        // 3. Admin sees pendingAmendmentCount = 1, lateAbsence, Option 8A locks, and approved report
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

        var approvedRes = await client.GetAsync($"/api/admin/reports/{approvedReportId}?view=as-approved");
        Assert.Equal(HttpStatusCode.OK, approvedRes.StatusCode);

        // 4. Kitchen (bep.wf0304) can immediately record 20/19, 20/0, 20/21 on Today Lunch
        await Authorize(client, "bep.wf0304@demo.mealtrace.local", demoPassword);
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
                                riceId, riceVersionId, 1600m, "g", "gross",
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
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static DateTimeOffset VnAt(DateOnly date, int hour, int minute) =>
        new DateTimeOffset(date.ToDateTime(new TimeOnly(hour, minute)), SchoolTime.Offset).ToUniversalTime();

    [PostgresFact]
    public async Task MultiDayAbsence_DaytimeAndAfter21hUtc7_ProducesExpectedPerSessionImpacts()
    {
        var baseDate = SchoolTime.Today(DateTimeOffset.UtcNow);
        var tomorrow = baseDate.AddDays(1);
        var dayAfterTomorrow = baseDate.AddDays(2);

        // 1. Daytime golden window: 10:00+07:00 (before today 21:00+07:00 Breakfast cutoff for tomorrow)
        await AssertAtClockAsync(
            clockNow: VnAt(baseDate, 10, 0),
            baseDate: baseDate,
            tomorrow: tomorrow,
            dayAfterTomorrow: dayAfterTomorrow,
            expectedKhangLateCount: 2,
            expectedKhangTimelyCount: 3,
            expectTomorrowBreakfastLateForKhang: false,
            expectedChiReplaceLateCount: 2,
            expectedChiReplaceTimelyCount: 6,
            expectedTomorrowBreakfastWillEatAfterCancel: true,
            expectedTomorrowLunchWillEatAfterCancel: true);

        // 2. After 21:00 UTC+7: 21:30+07:00 (tomorrow Breakfast cutoff today 21:00+07:00 has passed)
        await AssertAtClockAsync(
            clockNow: VnAt(baseDate, 21, 30),
            baseDate: baseDate,
            tomorrow: tomorrow,
            dayAfterTomorrow: dayAfterTomorrow,
            expectedKhangLateCount: 3,
            expectedKhangTimelyCount: 2,
            expectTomorrowBreakfastLateForKhang: true,
            expectedChiReplaceLateCount: 3,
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

        // ph.khang submits [today, tomorrow] -> 5 sessions total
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
        Assert.Equal(5, khangAffected.Length);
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

        // ph.chi replaces [today, today+3] -> [today, today+2] (8 sessions total), then cancels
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
        Assert.Equal(8, chiAffected.Length);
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
}
