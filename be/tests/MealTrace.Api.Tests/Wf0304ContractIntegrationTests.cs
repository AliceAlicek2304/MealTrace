using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
using MealTrace.Domain.Time;
using MealTrace.Infrastructure.Identity;
using MealTrace.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MealTrace.Api.Tests.AuthenticationTests;
using static MealTrace.Api.Tests.KitchenSettlementTests;
using static MealTrace.Api.Tests.MealExceptionTests;

namespace MealTrace.Api.Tests;

public sealed class Wf0304ContractIntegrationTests
{
    private static DateOnly FutureSchoolDay => SchoolTime.Today(DateTimeOffset.UtcNow).AddDays(16);
    private static DateTimeOffset VnAt(DateOnly date, int hour, int minute) =>
        new DateTimeOffset(date.ToDateTime(new TimeOnly(hour, minute)), SchoolTime.Offset).ToUniversalTime();

    private static async Task<(Guid MenuVersionId, Guid RecipeVersionId, Guid IngredientId, Guid NutrientVersionId, Guid SourceVersionId)> SeedKitchenMasterDataAsync(
        MealTraceDbContext db,
        Guid mealDayId,
        DateOnly mealDate,
        DateTimeOffset now)
    {
        var ingredient = new Ingredient { Name = "Thịt bò thăn " + Guid.NewGuid().ToString("N")[..6], Unit = "g" };
        var nutrient = new IngredientVersion
        {
            Ingredient = ingredient,
            Version = 1,
            EnergyKcalPer100G = 150m,
            ProteinGPer100G = 22m,
            FatGPer100G = 6m,
            CarbGPer100G = 0m,
            PricePerKg = 180000m,
            EdibleFraction = 1m,
            EffectiveFrom = now.AddDays(-2),
            RecordedAt = now,
            Source = "VDD"
        };
        var recipe = new Recipe { Name = "Bò xào " + Guid.NewGuid().ToString("N")[..6] };
        var recipeVer = new RecipeVersion { Recipe = recipe, Version = 1, RecordedAt = now, ServingBasis = 1 };
        var supplier = new Supplier { CreatedAt = now };
        var supplierRev = new SupplierRevision { SupplierId = supplier.Id, Version = 1, Name = "NCC Thực Phẩm Sạch", RecordedAt = now };
        var sourceEntry = new IngredientSourceEntry { IngredientId = ingredient.Id, CreatedAt = now };
        var sourceVer = new IngredientSourceEntryVersion
        {
            SourceEntryId = sourceEntry.Id,
            Version = 1,
            SupplierRevisionId = supplierRev.Id,
            ReferenceDate = mealDate,
            Quantity = 50000m,
            Unit = "g",
            DeliveryRef = "PNK-WF04",
            RecordedAt = now
        };
        var menu = new Menu { MealDayId = mealDayId, CreatedAt = now };
        var menuVer = new MenuVersion { MenuId = menu.Id, Version = 1, RecordedAt = now };
        db.AddRange(ingredient, nutrient, recipe, recipeVer, supplier, supplierRev, sourceEntry, sourceVer, menu, menuVer);
        db.MenuItems.Add(new MenuItem { MenuVersionId = menuVer.Id, RecipeVersionId = recipeVer.Id, PlannedPortions = 20, SortOrder = 1 });
        db.MenuTransitions.AddRange(
            new MenuTransition { MenuVersionId = menuVer.Id, Sequence = 1, State = "draft", At = now },
            new MenuTransition { MenuVersionId = menuVer.Id, Sequence = 2, State = "published", At = now });
        await db.SaveChangesAsync();
        return (menuVer.Id, recipeVer.Id, ingredient.Id, nutrient.Id, sourceVer.Id);
    }

    [Fact]
    public async Task ParentAbsences_DecisionsLateAbsence_AndWorkflowPendingCount_WorkEndToEnd()
    {
        var date = FutureSchoolDay;
        var clock = new TestClock();
        clock.Set(VnAt(date.AddDays(-1), 18, 0));

        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await factory.SeedUsersAsync();

        Guid studentId;
        Guid breakfastId;
        Guid lunchId;
        const string parentEmail = "wf03.parent@test.local";

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var parent = new ApplicationUser { FullName = "PH WF03", UserName = parentEmail, Email = parentEmail, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(parent, seed.Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(parent, RoleNames.Parent)).Succeeded);

            var student = new Student
            {
                StudentCode = "WF03-01",
                FullName = "Bé WF03",
                ClassId = seed.ClassId,
                Enrollments = [new Enrollment { ClassId = seed.ClassId, StartDate = date.AddDays(-3), RecordedAt = VnAt(date.AddDays(-3), 8, 0) }]
            };
            db.Students.Add(student);
            db.ParentStudents.Add(new ParentStudent { UserId = parent.Id, StudentId = student.Id });

            var breakfast = new MealDay { Date = date, SchoolYear = "2026-2027", MealType = "Breakfast", CutoffAt = SchoolTime.Cutoff(date, "Breakfast") };
            var lunch = new MealDay { Date = date, SchoolYear = "2026-2027", MealType = "Lunch", CutoffAt = SchoolTime.Cutoff(date, "Lunch") };
            db.MealDays.AddRange(breakfast, lunch);
            await db.SaveChangesAsync();
            studentId = student.Id;
            breakfastId = breakfast.Id;
            lunchId = lunch.Id;
        }

        // At D 06:30+07:00 -> Breakfast cutoff (D-1 21:00) passed, Lunch cutoff (D 07:00) still ahead.
        clock.Set(VnAt(date, 6, 30));
        await Authorize(client, parentEmail, seed.Password);
        var createRes = await client.PostAsJsonAsync("/api/parent/absences", new
        {
            studentId,
            fromDate = date,
            toDate = date,
            reason = "Sốt nhẹ lúc 06:30"
        });
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var createdJson = await createRes.Content.ReadFromJsonAsync<JsonElement>();
        var absenceId = createdJson.GetProperty("id").GetGuid();
        var affected = createdJson.GetProperty("affectedSessions").EnumerateArray().ToArray();
        Assert.Equal(2, affected.Length);
        Assert.Equal("Breakfast", affected[0].GetProperty("mealType").GetString());
        Assert.Equal("LATE_AFTER_CUTOFF", affected[0].GetProperty("impact").GetString());
        Assert.Equal("Lunch", affected[1].GetProperty("mealType").GetString());
        Assert.Equal("APPLIED_BEFORE_CUTOFF", affected[1].GetProperty("impact").GetString());

        // Decisions endpoint reflects lateAbsence on Breakfast only, without altering Breakfast WillEat
        await Authorize(client, seed.AdminEmail, seed.Password);
        var breakfastDecisions = await client.GetFromJsonAsync<JsonElement>($"/api/meal-days/{breakfastId}/decisions");
        var bItem = Assert.Single(breakfastDecisions.GetProperty("items").EnumerateArray());
        Assert.True(bItem.GetProperty("willEat").GetBoolean());
        Assert.Equal("DEFAULT", bItem.GetProperty("source").GetString());
        Assert.Equal(absenceId, bItem.GetProperty("lateAbsence").GetProperty("absenceId").GetGuid());
        Assert.Equal("Sốt nhẹ lúc 06:30", bItem.GetProperty("lateAbsence").GetProperty("reason").GetString());

        var lunchDecisions = await client.GetFromJsonAsync<JsonElement>($"/api/meal-days/{lunchId}/decisions");
        var lItem = Assert.Single(lunchDecisions.GetProperty("items").EnumerateArray());
        Assert.False(lItem.GetProperty("willEat").GetBoolean());
        Assert.Equal("PARENT_ABSENCE", lItem.GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, lItem.GetProperty("lateAbsence").ValueKind);

        // Replace absence -> also returns affectedSessions[]
        await Authorize(client, parentEmail, seed.Password);
        var replaceRes = await client.PostAsJsonAsync($"/api/parent/absences/{absenceId}/replace", new
        {
            studentId,
            fromDate = date,
            toDate = date.AddDays(1),
            reason = "Nghỉ thêm 1 ngày"
        });
        Assert.Equal(HttpStatusCode.OK, replaceRes.StatusCode);
        var replacedJson = await replaceRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, replacedJson.GetProperty("affectedSessions").GetArrayLength());

        // Settle Breakfast, create a pending amendment -> GET /api/meal-days/workflow shows pendingAmendmentCount == 1
        await Authorize(client, seed.AdminEmail, seed.Password);
        clock.Set(VnAt(date, 7, 1));
        (await client.PostAsync($"/api/meal-days/{breakfastId}/settle", null)).EnsureSuccessStatusCode();
        Guid settlementId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            settlementId = await db.PortionSettlements.Where(s => s.MealDayId == breakfastId && s.ClassId == seed.ClassId).Select(s => s.Id).SingleAsync();
        }
        (await client.PostAsJsonAsync($"/api/meal-days/{breakfastId}/amendments", new
        {
            classId = seed.ClassId,
            studentId,
            baseSettlementId = settlementId,
            willEat = false,
            reason = "Giảm suất do bé nghỉ"
        })).EnsureSuccessStatusCode();

        var workflow = await client.GetFromJsonAsync<JsonElement>($"/api/meal-days/workflow?date={date:yyyy-MM-dd}");
        var bfSummary = workflow.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == breakfastId);
        Assert.Equal(1, bfSummary.GetProperty("pendingAmendmentCount").GetInt32());
    }

    private static async Task<(Guid StudentId, Guid MealDayId)> SeedAbsenceBoundaryScenarioAsync(
        AuthTestFactory factory,
        string password,
        Guid classId,
        DateOnly date,
        DateTimeOffset cutoff,
        string parentEmail)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var parent = new ApplicationUser { FullName = "Phụ huynh mốc chốt", UserName = parentEmail, Email = parentEmail, EmailConfirmed = true };
        Assert.True((await users.CreateAsync(parent, password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(parent, RoleNames.Parent)).Succeeded);

        var student = new Student
        {
            StudentCode = "WF03-BND-01",
            FullName = "Bé Mốc Chốt",
            ClassId = classId,
            Enrollments = [new Enrollment { ClassId = classId, StartDate = date.AddDays(-3), RecordedAt = VnAt(date.AddDays(-3), 8, 0) }]
        };
        db.Students.Add(student);
        db.ParentStudents.Add(new ParentStudent { UserId = parent.Id, StudentId = student.Id });

        var lunch = new MealDay { Date = date, SchoolYear = "2026-2027", MealType = "Lunch", CutoffAt = cutoff };
        db.MealDays.Add(lunch);
        await db.SaveChangesAsync();
        return (student.Id, lunch.Id);
    }

    [Theory]
    [InlineData(-1, "APPLIED_BEFORE_CUTOFF", false, false)]
    [InlineData(0, "LATE_AFTER_CUTOFF", true, true)]
    [InlineData(1, "LATE_AFTER_CUTOFF", true, true)]
    public async Task ParentAbsenceCreate_AndDecisions_FollowStrictLessThanCutoffBoundary(
        int secondsOffset, string expectedImpact, bool expectedWillEat, bool expectLateAbsence)
    {
        var date = FutureSchoolDay;
        var cutoff = SchoolTime.Cutoff(date, "Lunch");
        var clock = new TestClock();
        clock.Set(cutoff.AddMinutes(-30));

        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await factory.SeedUsersAsync();
        const string parentEmail = "wf03.boundary.create@test.local";
        var (studentId, mealDayId) = await SeedAbsenceBoundaryScenarioAsync(factory, seed.Password, seed.ClassId, date, cutoff, parentEmail);

        var reportedAt = cutoff.AddSeconds(secondsOffset);
        clock.Set(reportedAt);
        await Authorize(client, parentEmail, seed.Password);
        var createRes = await client.PostAsJsonAsync("/api/parent/absences", new
        {
            studentId,
            fromDate = date,
            toDate = date,
            reason = "Xin nghỉ kiểm thử mốc chốt"
        });
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var createdJson = await createRes.Content.ReadFromJsonAsync<JsonElement>();
        var absenceId = createdJson.GetProperty("id").GetGuid();
        var session = Assert.Single(createdJson.GetProperty("affectedSessions").EnumerateArray());
        Assert.Equal(mealDayId, session.GetProperty("mealDayId").GetGuid());
        Assert.Equal(expectedImpact, session.GetProperty("impact").GetString());

        await Authorize(client, seed.AdminEmail, seed.Password);
        var decisions = await client.GetFromJsonAsync<JsonElement>($"/api/meal-days/{mealDayId}/decisions");
        var item = Assert.Single(decisions.GetProperty("items").EnumerateArray());
        Assert.Equal(expectedWillEat, item.GetProperty("willEat").GetBoolean());
        if (expectLateAbsence)
        {
            Assert.Equal("DEFAULT", item.GetProperty("source").GetString());
            var late = item.GetProperty("lateAbsence");
            Assert.NotEqual(JsonValueKind.Null, late.ValueKind);
            Assert.Equal(absenceId, late.GetProperty("absenceId").GetGuid());
            Assert.Equal(reportedAt, late.GetProperty("reportedAt").GetDateTimeOffset());
        }
        else
        {
            Assert.Equal("PARENT_ABSENCE", item.GetProperty("source").GetString());
            Assert.Equal(absenceId, item.GetProperty("absenceId").GetGuid());
            Assert.Equal(JsonValueKind.Null, item.GetProperty("lateAbsence").ValueKind);
        }
    }

    [Theory]
    [InlineData(-1, "APPLIED_BEFORE_CUTOFF")]
    [InlineData(0, "LATE_AFTER_CUTOFF")]
    [InlineData(1, "LATE_AFTER_CUTOFF")]
    public async Task ParentAbsenceReplace_FollowsStrictLessThanCutoffBoundary(int secondsOffset, string expectedImpact)
    {
        var date = FutureSchoolDay;
        var cutoff = SchoolTime.Cutoff(date, "Lunch");
        var clock = new TestClock();
        clock.Set(cutoff.AddMinutes(-30));

        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await factory.SeedUsersAsync();
        const string parentEmail = "wf03.boundary.replace@test.local";
        var (studentId, mealDayId) = await SeedAbsenceBoundaryScenarioAsync(factory, seed.Password, seed.ClassId, date, cutoff, parentEmail);

        await Authorize(client, parentEmail, seed.Password);
        var createRes = await client.PostAsJsonAsync("/api/parent/absences", new
        {
            studentId,
            fromDate = date,
            toDate = date,
            reason = "Đăng ký nghỉ ban đầu"
        });
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var originalId = (await createRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        clock.Set(cutoff.AddSeconds(secondsOffset));
        var replaceRes = await client.PostAsJsonAsync($"/api/parent/absences/{originalId}/replace", new
        {
            studentId,
            fromDate = date,
            toDate = date,
            reason = "Cập nhật lý do nghỉ tại mốc chốt"
        });
        Assert.Equal(HttpStatusCode.OK, replaceRes.StatusCode);
        var replacedJson = await replaceRes.Content.ReadFromJsonAsync<JsonElement>();
        var session = Assert.Single(replacedJson.GetProperty("affectedSessions").EnumerateArray());
        Assert.Equal(mealDayId, session.GetProperty("mealDayId").GetGuid());
        Assert.Equal(expectedImpact, session.GetProperty("impact").GetString());
    }

    [Fact]
    public async Task TeacherAndKitchenSeeOnlyPublishedDishesAfterSettlement()
    {
        var clock = new TestClock();
        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await SeedScenario(factory, clock);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        var day = await db.MealDays.SingleAsync(x => x.Id == seed.DayId);
        var menu = await SeedKitchenMasterDataAsync(db, day.Id, day.Date, clock.GetUtcNow());
        var version = await db.MenuVersions.SingleAsync(x => x.Id == menu.MenuVersionId);
        var next = new MenuVersion { MenuId = version.MenuId, Version = 2, RecordedAt = clock.GetUtcNow() };
        db.Add(next);
        db.MenuTransitions.Add(new MenuTransition { MenuVersionId = next.Id, Sequence = 1, State = "approved" });
        await db.SaveChangesAsync();
        await Authorize(client, seed.AdminEmail, seed.Password);
        clock.Set(seed.Cutoff);
        (await client.PostAsync($"/api/meal-days/{day.Id}/settle", null)).EnsureSuccessStatusCode();
        await Authorize(client, seed.TeacherEmail, seed.Password);
        var teacher = await client.GetFromJsonAsync<JsonElement>($"/api/meal-days/{day.Id}/portions");
        Assert.Equal(seed.ClassId, Assert.Single(teacher.GetProperty("classes").EnumerateArray()).GetProperty("classId").GetGuid());
        var published = teacher.GetProperty("publishedMenu");
        Assert.Equal(1, published.GetProperty("version").GetInt32());
        Assert.StartsWith("Bò xào ", Assert.Single(published.GetProperty("dishes").EnumerateArray()).GetString());
        var kitchen = await CreateKitchenUser(factory, seed);
        await Authorize(client, kitchen.Email!, seed.Password);
        var diff = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{day.Id}/diff");
        Assert.Equal(published.GetRawText(), diff.GetProperty("publishedMenu").GetRawText());
    }

    [Fact]
    public async Task PreparationLock_RbacAckPendingExpire_OverlapIdempotency_AndVisibilityCounters()
    {
        var clock = new TestClock();
        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await SeedScenario(factory, clock);

        // Add a second student to ForeignClassId so we can do a net-0 roster swap (OriginalCount == AppliedCount == 1, Diff == 0).
        Guid foreignSecondId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var date = (await db.MealDays.SingleAsync(d => d.Id == seed.DayId)).Date;
            var secondForeign = new Student
            {
                FullName = "Foreign second child",
                ClassId = seed.ForeignClassId,
                Enrollments = [new Enrollment { ClassId = seed.ForeignClassId, StartDate = date.AddDays(-1), RecordedAt = clock.GetUtcNow().AddHours(-1) }]
            };
            db.Students.Add(secondForeign);
            db.MealAbsences.Add(new MealAbsence
            {
                StudentId = secondForeign.Id,
                ReportedByUserId = db.MealAbsences.Select(a => a.ReportedByUserId).First(),
                FromDate = date,
                ToDate = date,
                Reason = "Foreign absent",
                ReportedAt = clock.GetUtcNow().AddMinutes(-1)
            });
            await db.SaveChangesAsync();
            foreignSecondId = secondForeign.Id;
        }

        await Authorize(client, seed.AdminEmail, seed.Password);
        clock.Set(seed.Cutoff);
        (await client.PostAsync($"/api/meal-days/{seed.DayId}/settle", null)).EnsureSuccessStatusCode();

        Guid classASettlementId;
        Guid classBSettlementId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            classASettlementId = await db.PortionSettlements.Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ClassId).Select(s => s.Id).SingleAsync();
            classBSettlementId = await db.PortionSettlements.Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ForeignClassId).Select(s => s.Id).SingleAsync();
        }

        var kitchen = await CreateKitchenUser(factory, seed);

        // Submit and manually reject one amendment on Class A, then submit a second PENDING amendment on Class A.
        await Authorize(client, seed.AdminEmail, seed.Password);
        var rejectedId = await EventId(await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ClassId,
            studentId = seed.AbsentId,
            baseSettlementId = classASettlementId,
            willEat = true,
            reason = "Sẽ bị từ chối thủ công"
        }));
        (await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments/{rejectedId}/review", new
        {
            approve = false,
            reason = "Từ chối thủ công"
        })).EnsureSuccessStatusCode();

        var pendingId = await EventId(await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ClassId,
            studentId = seed.AbsentId,
            baseSettlementId = classASettlementId,
            willEat = true,
            reason = "Phiếu chờ sẽ bị EXPIRED khi khóa chế biến"
        }));

        var diffBefore = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{seed.DayId}/diff");
        var token1 = diffBefore.GetProperty("snapshotToken").GetString()!;
        Assert.Equal(1, diffBefore.GetProperty("pendingAmendmentCount").GetInt32());
        Assert.False(diffBefore.GetProperty("isPreparationLocked").GetBoolean());

        // 1. Admin on preparation-lock -> 403
        var adminLock = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", new
        {
            snapshotToken = token1,
            classId = seed.ClassId
        });
        Assert.Equal(HttpStatusCode.Forbidden, adminLock.StatusCode);

        // 2. Kitchen before acknowledge -> 409 KITCHEN_ACK_REQUIRED
        await Authorize(client, kitchen.Email!, seed.Password);
        var unackedLock = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", new
        {
            snapshotToken = token1,
            classId = seed.ClassId
        });
        Assert.Equal(HttpStatusCode.Conflict, unackedLock.StatusCode);
        Assert.Equal("KITCHEN_ACK_REQUIRED", (await unackedLock.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // 3. Kitchen acknowledges token1
        (await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/acknowledge", new { snapshotToken = token1, note = "Đã nhận" })).EnsureSuccessStatusCode();

        // 4. Kitchen locks Class A without confirmClosePendingAmendments -> 409 PENDING_AMENDMENTS_EXIST with pendingCount=1
        var pendingBlocked = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", new
        {
            snapshotToken = token1,
            classId = seed.ClassId,
            confirmClosePendingAmendments = false
        });
        Assert.Equal(HttpStatusCode.Conflict, pendingBlocked.StatusCode);
        var pendingBody = await pendingBlocked.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PENDING_AMENDMENTS_EXIST", pendingBody.GetProperty("code").GetString());
        Assert.Equal(1, pendingBody.GetProperty("pendingCount").GetInt32());

        // 5. Confirm close -> 201 Created, expiredAmendmentCount=1
        object BuildLockClassARes(Guid[]? reviewed) => new
        {
            snapshotToken = token1,
            classId = seed.ClassId,
            confirmClosePendingAmendments = true,
            expectedPendingAmendmentIds = reviewed,
            note = "Bắt đầu nấu lớp A"
        };
        foreach (var stale in new Guid[]?[] { null, [], [Guid.Empty], [Guid.NewGuid()], [pendingId, pendingId], [pendingId, Guid.NewGuid()] })
        {
            var rejected = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", BuildLockClassARes(stale));
            Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
            var conflictBody = await rejected.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("PENDING_AMENDMENTS_CHANGED", conflictBody.GetProperty("code").GetString());
            Assert.Equal(1, conflictBody.GetProperty("pendingCount").GetInt32());
        }
        var lockClassARes = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", BuildLockClassARes([pendingId]));
        Assert.Equal(HttpStatusCode.Created, lockClassARes.StatusCode);
        var lockClassABody = await lockClassARes.Content.ReadFromJsonAsync<JsonElement>();
        var lockAId = lockClassABody.GetProperty("id").GetGuid();
        Assert.Equal(1, lockClassABody.GetProperty("expiredAmendmentCount").GetInt32());

        // 6. Verify EXPIRED vs REJECTED in amendments & audit logs + KitchenStatus + CanRequest=false
        var amendments = await client.GetFromJsonAsync<JsonElement>($"/api/meal-days/{seed.DayId}/amendments?classId={seed.ClassId}");
        Assert.False(amendments.GetProperty("canRequest").GetBoolean());
        var ks = amendments.GetProperty("kitchenStatus");
        Assert.True(ks.GetProperty("isCurrentAcknowledged").GetBoolean());
        Assert.True(ks.GetProperty("isPreparationLocked").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, ks.GetProperty("preparationLockedAt").ValueKind);
        Assert.False(ks.GetProperty("hasServing").GetBoolean());
        Assert.Equal(JsonValueKind.Null, ks.GetProperty("servingVersion").ValueKind);
        Assert.False(ks.GetProperty("isReportApproved").GetBoolean());
        var itemsById = amendments.GetProperty("items").EnumerateArray().ToDictionary(x => x.GetProperty("id").GetGuid());
        Assert.Equal("EXPIRED", itemsById[pendingId].GetProperty("status").GetString());
        Assert.Equal("REJECTED", itemsById[rejectedId].GetProperty("status").GetString());

        await Authorize(client, seed.AdminEmail, seed.Password);
        var auditRes = await client.GetFromJsonAsync<JsonElement>("/api/admin/audit-logs?action=portion.amend.resolve&pageSize=25");
        var auditItems = auditRes.GetProperty("items").EnumerateArray().ToDictionary(x => x.GetProperty("entityId").GetGuid());
        Assert.Equal("EXPIRED", auditItems[pendingId].GetProperty("after").GetProperty("outcome").GetString());
        Assert.Equal("REJECTED", auditItems[rejectedId].GetProperty("after").GetProperty("outcome").GetString());

        // 7. Repeat Class A lock with token1 -> 200 OK idempotent
        await Authorize(client, kitchen.Email!, seed.Password);
        var repeatA = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", new
        {
            snapshotToken = token1,
            classId = seed.ClassId
        });
        Assert.Equal(HttpStatusCode.OK, repeatA.StatusCode);
        Assert.Equal(lockAId, (await repeatA.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());

        // 8. Net-0 roster swap on Class B (remove ForeignId, add foreignSecondId -> OriginalCount==AppliedCount==1, Diff==0) advances token T1 -> T2
        await Authorize(client, seed.AdminEmail, seed.Password);
        var removeB = await EventId(await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ForeignClassId,
            studentId = seed.ForeignId,
            baseSettlementId = classBSettlementId,
            willEat = false,
            reason = "Đổi trẻ nghỉ"
        }));
        (await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments/{removeB}/review", new { approve = true, reason = "Duyệt giảm" })).EnsureSuccessStatusCode();
        Guid classBSwapV2Id;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            classBSwapV2Id = await db.PortionSettlements.Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ForeignClassId).OrderByDescending(s => s.Version).Select(s => s.Id).FirstAsync();
        }
        var addB = await EventId(await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ForeignClassId,
            studentId = foreignSecondId,
            baseSettlementId = classBSwapV2Id,
            willEat = true,
            reason = "Đổi trẻ ăn thay"
        }));
        (await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments/{addB}/review", new { approve = true, reason = "Duyệt tăng" })).EnsureSuccessStatusCode();

        // Check HasChangedSinceOriginal on Class B in both /search and /diff despite OriginalCount == AppliedCount == 1
        await Authorize(client, kitchen.Email!, seed.Password);
        var searchPage = await client.GetFromJsonAsync<JsonElement>("/api/kitchen/settlements/search");
        var summary = Assert.Single(searchPage.GetProperty("items").EnumerateArray(), x => x.GetProperty("mealDayId").GetGuid() == seed.DayId);
        Assert.False(summary.GetProperty("isPreparationLocked").GetBoolean());
        var summaryClasses = summary.GetProperty("classes").EnumerateArray().ToDictionary(c => c.GetProperty("classId").GetGuid());
        Assert.True(summaryClasses[seed.ClassId].GetProperty("isPreparationLocked").GetBoolean());
        Assert.False(summaryClasses[seed.ForeignClassId].GetProperty("isPreparationLocked").GetBoolean());
        Assert.Equal(0, summaryClasses[seed.ForeignClassId].GetProperty("diff").GetInt32());
        Assert.True(summaryClasses[seed.ForeignClassId].GetProperty("hasChangedSinceOriginal").GetBoolean());

        var diffAfterSwap = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{seed.DayId}/diff");
        var token2 = diffAfterSwap.GetProperty("snapshotToken").GetString()!;
        Assert.NotEqual(token1, token2);
        var diffB = diffAfterSwap.GetProperty("classDiffs").EnumerateArray().Single(c => c.GetProperty("classId").GetGuid() == seed.ForeignClassId);
        Assert.True(diffB.GetProperty("hasChangedSinceOriginal").GetBoolean());

        // 9. Acknowledge token2, then re-lock Class A with token2 -> 200 OK (existing.SnapshotToken == token1 != token2 STILL replays!)
        (await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/acknowledge", new { snapshotToken = token2 })).EnsureSuccessStatusCode();
        var relockAWithToken2 = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", new
        {
            snapshotToken = token2,
            classId = seed.ClassId
        });
        Assert.Equal(HttpStatusCode.OK, relockAWithToken2.StatusCode);
        Assert.Equal(lockAId, (await relockAWithToken2.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());

        // Class A amendment remains locked (409 KITCHEN_PREPARATION_LOCKED)
        await Authorize(client, seed.AdminEmail, seed.Password);
        var stillLockedA = await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ClassId,
            studentId = seed.AbsentId,
            baseSettlementId = classASettlementId,
            willEat = true,
            reason = "Vẫn phải bị khóa"
        });
        Assert.Equal(HttpStatusCode.Conflict, stillLockedA.StatusCode);
        Assert.Equal("KITCHEN_PREPARATION_LOCKED", (await stillLockedA.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // 10. Lock whole day (classId: null) after per-class lock -> 201 Created, locks Class B; repeat whole-day & Class B -> 200 OK
        await Authorize(client, kitchen.Email!, seed.Password);
        var lockWholeDay = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", new
        {
            snapshotToken = token2,
            classId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.Created, lockWholeDay.StatusCode);

        var repeatWholeDay = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", new
        {
            snapshotToken = token2,
            classId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.OK, repeatWholeDay.StatusCode);

        var lockClassBNow = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", new
        {
            snapshotToken = token2,
            classId = seed.ForeignClassId
        });
        Assert.Equal(HttpStatusCode.OK, lockClassBNow.StatusCode);

        var finalDiff = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{seed.DayId}/diff");
        Assert.True(finalDiff.GetProperty("isPreparationLocked").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, finalDiff.GetProperty("preparationLockedAt").ValueKind);
    }

    [Fact]
    public async Task PreparationLock_WholeDayFirst_MakesPerClassLockIdempotent200()
    {
        var clock = new TestClock();
        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await SeedScenario(factory, clock);
        await Authorize(client, seed.AdminEmail, seed.Password);
        clock.Set(seed.Cutoff);
        (await client.PostAsync($"/api/meal-days/{seed.DayId}/settle", null)).EnsureSuccessStatusCode();

        var kitchen = await CreateKitchenUser(factory, seed);
        await Authorize(client, kitchen.Email!, seed.Password);
        var diff = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{seed.DayId}/diff");
        var token = diff.GetProperty("snapshotToken").GetString()!;
        (await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/acknowledge", new { snapshotToken = token })).EnsureSuccessStatusCode();

        var whole = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", new { snapshotToken = token });
        Assert.Equal(HttpStatusCode.Created, whole.StatusCode);
        var wholeId = (await whole.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var perClass = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", new { snapshotToken = token, classId = seed.ClassId });
        Assert.Equal(HttpStatusCode.OK, perClass.StatusCode);
        Assert.Equal(wholeId, (await perClass.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task WholeDayLock_RejectsReplacedPendingIdEvenWhenCountIsUnchanged()
    {
        var clock = new TestClock();
        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await SeedScenario(factory, clock);
        await Authorize(client, seed.AdminEmail, seed.Password);
        clock.Set(seed.Cutoff);
        (await client.PostAsync($"/api/meal-days/{seed.DayId}/settle", null)).EnsureSuccessStatusCode();

        Guid classASettlementId;
        Guid classBSettlementId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            classASettlementId = await db.PortionSettlements.Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ClassId).Select(s => s.Id).SingleAsync();
            classBSettlementId = await db.PortionSettlements.Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ForeignClassId).Select(s => s.Id).SingleAsync();
        }

        // Create two pending amendments on Class A and Class B BEFORE locking
        var pendingA = await EventId(await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ClassId,
            studentId = seed.AbsentId,
            baseSettlementId = classASettlementId,
            willEat = true,
            reason = "Pending A"
        }));
        var pendingB = await EventId(await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ForeignClassId,
            baseSettlementId = classBSettlementId,
            willEat = true,
            quantity = 1,
            reason = "Pending B"
        }));

        var kitchen = await CreateKitchenUser(factory, seed);
        using var cook = factory.CreateClient();
        await Authorize(cook, kitchen.Email!, seed.Password);
        var path = $"/api/kitchen/settlements/{seed.DayId}";
        var diff = await cook.GetFromJsonAsync<JsonElement>($"{path}/diff");
        var token = diff.GetProperty("snapshotToken").GetString()!;
        (await cook.PostAsJsonAsync($"{path}/acknowledge", new { snapshotToken = token })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments/{pendingA}/review",
            new { approve = false, reason = "Thay phiếu cũ" })).EnsureSuccessStatusCode();
        var empty = await cook.PostAsJsonAsync($"{path}/preparation-lock", new
        {
            snapshotToken = token, classId = seed.ClassId, confirmClosePendingAmendments = true,
            expectedPendingAmendmentIds = new[] { pendingA }
        });
        Assert.Equal(HttpStatusCode.Conflict, empty.StatusCode);
        var none = await empty.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PENDING_AMENDMENTS_CHANGED", none.GetProperty("code").GetString());
        Assert.Equal(0, none.GetProperty("pendingCount").GetInt32());
        var replacement = await EventId(await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ClassId, studentId = seed.AbsentId, baseSettlementId = classASettlementId,
            willEat = true, reason = "Phiếu mới sau khi bếp xem"
        }));

        Task<HttpResponseMessage> Confirm(Guid first, Guid second) => cook.PostAsJsonAsync($"{path}/preparation-lock", new
        {
            snapshotToken = token, confirmClosePendingAmendments = true,
            expectedPendingAmendmentIds = new[] { first, second }
        });
        foreach (var stale in new[] { pendingA, pendingB })
        {
            var response = await Confirm(stale, pendingB);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var conflict = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("PENDING_AMENDMENTS_CHANGED", conflict.GetProperty("code").GetString());
            Assert.Equal(2, conflict.GetProperty("pendingCount").GetInt32());
        }
        var correct = await Confirm(pendingB, replacement);
        Assert.Equal(HttpStatusCode.Created, correct.StatusCode);
        Assert.Equal(2, (await correct.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("expiredAmendmentCount").GetInt32());
    }

    [Fact]
    public async Task Option8A_Guards_BlockCreateAndReview_ForPrepLock_Serving_AndApprovedReport()
    {
        var clock = new TestClock();
        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await SeedScenario(factory, clock);
        await Authorize(client, seed.AdminEmail, seed.Password);
        clock.Set(seed.Cutoff);
        (await client.PostAsync($"/api/meal-days/{seed.DayId}/settle", null)).EnsureSuccessStatusCode();

        Guid classASettlementId;
        Guid classBSettlementId;
        DateOnly mealDate;
        string mealType;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var day = await db.MealDays.SingleAsync(d => d.Id == seed.DayId);
            mealDate = day.Date;
            mealType = day.MealType;
            classASettlementId = await db.PortionSettlements.Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ClassId).Select(s => s.Id).SingleAsync();
            classBSettlementId = await db.PortionSettlements.Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ForeignClassId).Select(s => s.Id).SingleAsync();
        }

        // Create two pending amendments on Class A and Class B BEFORE locking
        var pendingA = await EventId(await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ClassId,
            studentId = seed.AbsentId,
            baseSettlementId = classASettlementId,
            willEat = true,
            reason = "Pending A"
        }));
        var pendingB = await EventId(await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ForeignClassId,
            baseSettlementId = classBSettlementId,
            willEat = true,
            quantity = 1,
            reason = "Pending B"
        }));

        // 1. Preparation lock on Class A -> create & review on Class A return 409 KITCHEN_PREPARATION_LOCKED
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            db.KitchenPreparationLocks.Add(new KitchenPreparationLock
            {
                MealDayId = seed.DayId,
                ClassId = seed.ClassId,
                SnapshotToken = new string('A', 64),
                LockedByUserId = seed.TeacherId
            });
            await db.SaveChangesAsync();
        }

        var createLocked = await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ClassId,
            studentId = seed.PresentId,
            baseSettlementId = classASettlementId,
            willEat = false,
            reason = "Attempt after lock"
        });
        Assert.Equal(HttpStatusCode.Conflict, createLocked.StatusCode);
        Assert.Equal("KITCHEN_PREPARATION_LOCKED", (await createLocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var reviewLocked = await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments/{pendingA}/review", new
        {
            approve = true,
            reason = "Attempt review after lock"
        });
        Assert.Equal(HttpStatusCode.Conflict, reviewLocked.StatusCode);
        Assert.Equal("KITCHEN_PREPARATION_LOCKED", (await reviewLocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // 2. Serving recorded on Class B -> create & review on Class B return 409 SERVING_ALREADY_RECORDED
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var menu = new Menu { MealDayId = seed.DayId };
            var mv = new MenuVersion { MenuId = menu.Id, Version = 1 };
            var serving = new Serving { MealDayId = seed.DayId, ClassId = seed.ForeignClassId };
            var sv = new ServingVersion
            {
                ServingId = serving.Id,
                Version = 1,
                MenuVersionId = mv.Id,
                SettlementId = classBSettlementId,
                SnapshotToken = new string('B', 64),
                ResponsibleStaffId = seed.TeacherId.ToString(),
                CookedPortions = 1,
                MealServedPortions = 1
            };
            db.AddRange(menu, mv, serving, sv);
            await db.SaveChangesAsync();
        }

        var createServing = await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ForeignClassId,
            baseSettlementId = classBSettlementId,
            willEat = false,
            quantity = 1,
            reason = "Attempt after serving"
        });
        Assert.Equal(HttpStatusCode.Conflict, createServing.StatusCode);
        Assert.Equal("SERVING_ALREADY_RECORDED", (await createServing.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var reviewServing = await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments/{pendingB}/review", new
        {
            approve = false,
            reason = "Attempt reject after serving"
        });
        Assert.Equal(HttpStatusCode.Conflict, reviewServing.StatusCode);
        Assert.Equal("SERVING_ALREADY_RECORDED", (await reviewServing.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // 3. Approved MonthlyReport covering (mealDate, ClassId, mealType lowercase) -> 409 REPORT_PERIOD_LOCKED (highest precedence)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var reportScope = new ReportDraftRequest(mealDate, mealDate, [seed.ClassId], [mealType.ToLowerInvariant()]);
            var scopeJson = MonthlyReportCalculator.CanonicalJson(reportScope);
            db.MonthlyReports.Add(new MonthlyReport
            {
                ScopeJson = scopeJson,
                ScopeHash = MonthlyReportCalculator.Hash(scopeJson),
                State = "APPROVED",
                CreatedByUserId = seed.TeacherId.ToString()
            });
            await db.SaveChangesAsync();
        }

        var amendmentsView = await client.GetFromJsonAsync<JsonElement>($"/api/meal-days/{seed.DayId}/amendments?classId={seed.ClassId}");
        Assert.True(amendmentsView.GetProperty("kitchenStatus").GetProperty("isReportApproved").GetBoolean());
        Assert.False(amendmentsView.GetProperty("canRequest").GetBoolean());

        var createReportLocked = await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ClassId,
            studentId = seed.PresentId,
            baseSettlementId = classASettlementId,
            willEat = false,
            reason = "Attempt after report approved"
        });
        Assert.Equal(HttpStatusCode.Conflict, createReportLocked.StatusCode);
        Assert.Equal("REPORT_PERIOD_LOCKED", (await createReportLocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var reviewReportLocked = await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments/{pendingA}/review", new
        {
            approve = true,
            reason = "Attempt review after report approved"
        });
        Assert.Equal(HttpStatusCode.Conflict, reviewReportLocked.StatusCode);
        Assert.Equal("REPORT_PERIOD_LOCKED", (await reviewReportLocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task ServingPortionValidation_ZeroServedDay_PendingExpireOnV1_AndReportDraftProjection()
    {
        var clock = new TestClock();
        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await SeedScenario(factory, clock);

        Guid menuVersionId;
        Guid recipeVersionId;
        Guid ingredientId;
        Guid nutrientVersionId;
        Guid sourceVersionId;
        DateOnly mealDate;
        string mealType;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var day = await db.MealDays.SingleAsync(d => d.Id == seed.DayId);
            mealDate = day.Date;
            mealType = day.MealType;
            (menuVersionId, recipeVersionId, ingredientId, nutrientVersionId, sourceVersionId) =
                await SeedKitchenMasterDataAsync(db, seed.DayId, day.Date, clock.GetUtcNow());
        }

        await Authorize(client, seed.AdminEmail, seed.Password);
        clock.Set(seed.Cutoff);
        (await client.PostAsync($"/api/meal-days/{seed.DayId}/settle", null)).EnsureSuccessStatusCode();

        Guid classASettlementId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            classASettlementId = await db.PortionSettlements.Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ClassId).Select(s => s.Id).SingleAsync();
        }

        // Pending amendment on Class A
        var pendingId = await EventId(await client.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ClassId,
            studentId = seed.AbsentId,
            baseSettlementId = classASettlementId,
            willEat = true,
            reason = "Xin bổ sung"
        }));

        var kitchen = await CreateKitchenUser(factory, seed);
        await Authorize(client, kitchen.Email!, seed.Password);
        var diff = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{seed.DayId}/diff");
        var token = diff.GetProperty("snapshotToken").GetString()!;
        (await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/acknowledge", new { snapshotToken = token })).EnsureSuccessStatusCode();

        var ingredientsPayload = new[]
        {
            new
            {
                ingredientId,
                nutrientVersionId,
                quantity = 500m,
                unit = "g",
                weightBasis = "gross",
                allocations = new[] { new { sourceEntryVersionId = sourceVersionId, quantity = 500m, unit = "g" } }
            }
        };

        // 1. Raw JSON missing cookedPortions or mealServedPortions -> 400 INVALID_PORTION_COUNTS (no inference from dish servedPortions!)
        var missingCooked = await client.PostAsJsonAsync("/api/kitchen/servings", new
        {
            clientRequestId = Guid.NewGuid(),
            mealDayId = seed.DayId,
            classId = seed.ClassId,
            menuVersionId,
            settlementId = classASettlementId,
            snapshotToken = token,
            mealServedPortions = 1,
            dishes = new[] { new { plannedRecipeVersionId = recipeVersionId, actualRecipeVersionId = recipeVersionId, servedPortions = 1, ingredients = ingredientsPayload } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, missingCooked.StatusCode);
        Assert.Equal("INVALID_PORTION_COUNTS", (await missingCooked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var missingServed = await client.PostAsJsonAsync("/api/kitchen/servings", new
        {
            clientRequestId = Guid.NewGuid(),
            mealDayId = seed.DayId,
            classId = seed.ClassId,
            menuVersionId,
            settlementId = classASettlementId,
            snapshotToken = token,
            cookedPortions = 1,
            dishes = new[] { new { plannedRecipeVersionId = recipeVersionId, actualRecipeVersionId = recipeVersionId, servedPortions = 1, ingredients = ingredientsPayload } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, missingServed.StatusCode);
        Assert.Equal("INVALID_PORTION_COUNTS", (await missingServed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // 2. dishCookedPortions <= 0 -> 400 INVALID_PORTION_COUNTS
        var badDishCooked = await client.PostAsJsonAsync("/api/kitchen/servings", new
        {
            clientRequestId = Guid.NewGuid(),
            mealDayId = seed.DayId,
            classId = seed.ClassId,
            menuVersionId,
            settlementId = classASettlementId,
            snapshotToken = token,
            cookedPortions = 1,
            mealServedPortions = 1,
            dishes = new[] { new { plannedRecipeVersionId = recipeVersionId, actualRecipeVersionId = recipeVersionId, servedPortions = 1, dishCookedPortions = 0, ingredients = ingredientsPayload } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, badDishCooked.StatusCode);
        Assert.Equal("INVALID_PORTION_COUNTS", (await badDishCooked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // 3. mealServedPortions == 0 when dish servedPortions > 0 -> 400 INVALID_PORTION_COUNTS
        var mismatchZero = await client.PostAsJsonAsync("/api/kitchen/servings", new
        {
            clientRequestId = Guid.NewGuid(),
            mealDayId = seed.DayId,
            classId = seed.ClassId,
            menuVersionId,
            settlementId = classASettlementId,
            snapshotToken = token,
            cookedPortions = 1,
            mealServedPortions = 0,
            varianceReason = "Nghỉ",
            dishes = new[] { new { plannedRecipeVersionId = recipeVersionId, actualRecipeVersionId = recipeVersionId, servedPortions = 1, ingredients = ingredientsPayload } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, mismatchZero.StatusCode);
        Assert.Equal("INVALID_PORTION_COUNTS", (await mismatchZero.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // 4. Variance without varianceReason (cooked != settled, or served != cooked, or dish == 0) -> 400 VARIANCE_REASON_REQUIRED
        var cookedDiffNoReason = await client.PostAsJsonAsync("/api/kitchen/servings", new
        {
            clientRequestId = Guid.NewGuid(),
            mealDayId = seed.DayId,
            classId = seed.ClassId,
            menuVersionId,
            settlementId = classASettlementId,
            snapshotToken = token,
            cookedPortions = 2,
            mealServedPortions = 2,
            dishes = new[] { new { plannedRecipeVersionId = recipeVersionId, actualRecipeVersionId = recipeVersionId, servedPortions = 2, ingredients = ingredientsPayload } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, cookedDiffNoReason.StatusCode);
        Assert.Equal("VARIANCE_REASON_REQUIRED", (await cookedDiffNoReason.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var zeroNoReason = await client.PostAsJsonAsync("/api/kitchen/servings", new
        {
            clientRequestId = Guid.NewGuid(),
            mealDayId = seed.DayId,
            classId = seed.ClassId,
            menuVersionId,
            settlementId = classASettlementId,
            snapshotToken = token,
            cookedPortions = 1,
            mealServedPortions = 0,
            dishes = new[] { new { plannedRecipeVersionId = recipeVersionId, actualRecipeVersionId = recipeVersionId, servedPortions = 0, ingredients = ingredientsPayload } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, zeroNoReason.StatusCode);
        Assert.Equal("VARIANCE_REASON_REQUIRED", (await zeroNoReason.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // 5. Valid 0-served day with pending amendment + confirmClosePendingAmendments = false -> 409 PENDING_AMENDMENTS_EXIST
        var zeroServingUnconfirmed = await client.PostAsJsonAsync("/api/kitchen/servings", new
        {
            clientRequestId = Guid.NewGuid(),
            mealDayId = seed.DayId,
            classId = seed.ClassId,
            menuVersionId,
            settlementId = classASettlementId,
            snapshotToken = token,
            cookedPortions = 1,
            mealServedPortions = 0,
            varianceReason = "Trẻ nghỉ đột xuất cả lớp",
            confirmClosePendingAmendments = false,
            dishes = new[] { new { plannedRecipeVersionId = recipeVersionId, actualRecipeVersionId = recipeVersionId, servedPortions = 0, dishCookedPortions = 1, ingredients = ingredientsPayload } }
        });
        Assert.Equal(HttpStatusCode.Conflict, zeroServingUnconfirmed.StatusCode);
        var pendingErr = await zeroServingUnconfirmed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PENDING_AMENDMENTS_EXIST", pendingErr.GetProperty("code").GetString());
        Assert.Equal(1, pendingErr.GetProperty("pendingCount").GetInt32());

        // 6. Confirm close -> 201 Created, pending amendment auto-expired, detail returns 0-served fields
        object BuildZeroServingConfirmed(Guid[]? reviewed) => new
        {
            clientRequestId = Guid.NewGuid(),
            mealDayId = seed.DayId,
            classId = seed.ClassId,
            menuVersionId,
            settlementId = classASettlementId,
            snapshotToken = token,
            cookedPortions = 1,
            mealServedPortions = 0,
            varianceReason = "Trẻ nghỉ đột xuất cả lớp",
            confirmClosePendingAmendments = true,
            expectedPendingAmendmentIds = reviewed,
            dishes = new[] { new { plannedRecipeVersionId = recipeVersionId, actualRecipeVersionId = recipeVersionId, servedPortions = 0, dishCookedPortions = 1, ingredients = ingredientsPayload } }
        };
        foreach (var stale in new Guid[]?[] { null, [], [Guid.Empty], [Guid.NewGuid()], [pendingId, pendingId], [pendingId, Guid.NewGuid()] })
        {
            var rejected = await client.PostAsJsonAsync("/api/kitchen/servings", BuildZeroServingConfirmed(stale));
            Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
            var conflictBody = await rejected.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("PENDING_AMENDMENTS_CHANGED", conflictBody.GetProperty("code").GetString());
            Assert.Equal(1, conflictBody.GetProperty("pendingCount").GetInt32());
        }
        var confirmedPayload = BuildZeroServingConfirmed([pendingId]);
        var zeroServingConfirmed = await client.PostAsJsonAsync("/api/kitchen/servings", confirmedPayload);
        Assert.Equal(HttpStatusCode.Created, zeroServingConfirmed.StatusCode);
        var created = (await zeroServingConfirmed.Content.ReadFromJsonAsync<ServingResponse>())!;
        var replay = await client.PostAsJsonAsync("/api/kitchen/servings", confirmedPayload);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(created.Id, (await replay.Content.ReadFromJsonAsync<ServingResponse>())!.Id);

        var detail = await client.GetFromJsonAsync<ServingDetailResponse>($"/api/kitchen/servings/{created.Id}");
        Assert.NotNull(detail);
        Assert.Equal(1, detail.CookedPortions);
        Assert.Equal(0, detail.MealServedPortions);
        Assert.Equal("Trẻ nghỉ đột xuất cả lớp", detail.VarianceReason);
        var detailDish = Assert.Single(detail.Dishes);
        Assert.Equal(0, detailDish.ServedPortions);
        Assert.Equal(1, detailDish.DishCookedPortions);

        // Pending amendment resolution is EXPIRED
        var amendments = await client.GetFromJsonAsync<JsonElement>($"/api/meal-days/{seed.DayId}/amendments?classId={seed.ClassId}");
        Assert.Equal("EXPIRED", amendments.GetProperty("items")[0].GetProperty("status").GetString());

        // 7. ReportDraftCalculator projection: Class A => 0 / RECORDED; ForeignClass legacy ServingVersion (null) => null / UNAVAILABLE
        using var checkScope = factory.Services.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        var foreignSettlement = await checkDb.PortionSettlements.SingleAsync(s => s.MealDayId == seed.DayId && s.ClassId == seed.ForeignClassId);
        var legacyServing = new Serving { MealDayId = seed.DayId, ClassId = seed.ForeignClassId };
        var legacyVer = new ServingVersion
        {
            ServingId = legacyServing.Id,
            Version = 1,
            MenuVersionId = menuVersionId,
            SettlementId = foreignSettlement.Id,
            SnapshotToken = token,
            ResponsibleStaffId = "legacy"
        };
        legacyVer.Dishes.Add(new ServedDish
        {
            ServingVersionId = legacyVer.Id,
            PlannedRecipeVersionId = recipeVersionId,
            ActualRecipeVersionId = recipeVersionId,
            ServedPortions = 1
        });
        checkDb.AddRange(legacyServing, legacyVer);
        await checkDb.SaveChangesAsync();

        var classes = await checkDb.Classes.AsNoTracking().Where(c => c.Id == seed.ClassId || c.Id == seed.ForeignClassId).ToListAsync();
        var days = await checkDb.MealDays.AsNoTracking().Where(d => d.Id == seed.DayId).ToListAsync();
        var settlements = await checkDb.PortionSettlements.AsNoTracking().Where(s => s.MealDayId == seed.DayId).ToListAsync();
        var servings = await checkDb.Servings.AsNoTracking()
            .Where(s => s.MealDayId == seed.DayId)
            .Include(s => s.Versions).ThenInclude(v => v.Dishes).ThenInclude(d => d.IngredientUses).ThenInclude(u => u.Allocations)
            .ToListAsync();

        var preview = ReportDraftCalculator.Calculate(
            new ReportDraftRequest(mealDate, mealDate, [seed.ClassId, seed.ForeignClassId], [mealType]),
            new DraftReadData(classes, days, settlements, servings, new Dictionary<Guid, DraftSource>()));

        var classALine = preview.Meals.Single(m => m.ClassId == seed.ClassId);
        Assert.Equal(0, classALine.MealLevelServedPortions);
        Assert.Equal("RECORDED", classALine.MealLevelServedPortionsStatus);
        Assert.Equal(1, classALine.Serving!.CookedPortions);
        Assert.Equal(0, classALine.Serving.MealServedPortions);
        Assert.Equal("Trẻ nghỉ đột xuất cả lớp", classALine.Serving.VarianceReason);
        Assert.Equal(1, Assert.Single(classALine.Serving.Dishes).DishCookedPortions);

        var classBLine = preview.Meals.Single(m => m.ClassId == seed.ForeignClassId);
        Assert.Null(classBLine.MealLevelServedPortions);
        Assert.Equal("UNAVAILABLE", classBLine.MealLevelServedPortionsStatus);
    }


    [PostgresFact]
    public async Task Postgres_PendingAddedWhileWaitingForMealDay_RejectsBothWrites()
    {
        var clock = new TestClock();
        using var factory = new AuthTestFactory(postgres: true, clock: clock);
        using var adminClient = factory.CreateClient();
        using var kitchenClient = factory.CreateClient();
        var seed = await SeedScenario(factory, clock);

        Guid menuVersionId;
        Guid recipeVersionId;
        Guid ingredientId;
        Guid nutrientVersionId;
        Guid sourceVersionId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var day = await db.MealDays.SingleAsync(d => d.Id == seed.DayId);
            (menuVersionId, recipeVersionId, ingredientId, nutrientVersionId, sourceVersionId) =
                await SeedKitchenMasterDataAsync(db, seed.DayId, day.Date, clock.GetUtcNow());
        }

        await Authorize(adminClient, seed.AdminEmail, seed.Password);
        clock.Set(seed.Cutoff);
        (await adminClient.PostAsync($"/api/meal-days/{seed.DayId}/settle", null)).EnsureSuccessStatusCode();

        Guid settlementId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            settlementId = await db.PortionSettlements
                .Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ClassId)
                .Select(s => s.Id)
                .SingleAsync();
        }

        var amendmentId = await EventId(await adminClient.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
        {
            classId = seed.ClassId,
            studentId = seed.AbsentId,
            baseSettlementId = settlementId,
            willEat = true,
            reason = "Serving race amendment"
        }));

        var kitchen = await CreateKitchenUser(factory, seed);
        await Authorize(kitchenClient, kitchen.Email!, seed.Password);
        var diff = await kitchenClient.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{seed.DayId}/diff");
        var token = diff.GetProperty("snapshotToken").GetString()!;
        (await kitchenClient.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/acknowledge", new { snapshotToken = token })).EnsureSuccessStatusCode();

        var servingPayload = new
        {
            clientRequestId = Guid.NewGuid(),
            mealDayId = seed.DayId,
            classId = seed.ClassId,
            menuVersionId,
            settlementId,
            snapshotToken = token,
            cookedPortions = 1,
            mealServedPortions = 1,
            confirmClosePendingAmendments = true,
            expectedPendingAmendmentIds = new[] { amendmentId },
            dishes = new[]
            {
                new
                {
                    plannedRecipeVersionId = recipeVersionId,
                    actualRecipeVersionId = recipeVersionId,
                    servedPortions = 1,
                    ingredients = new[]
                    {
                        new
                        {
                            ingredientId,
                            nutrientVersionId,
                            quantity = 500m,
                            unit = "g",
                            weightBasis = "gross",
                            allocations = new[] { new { sourceEntryVersionId = sourceVersionId, quantity = 500m, unit = "g" } }
                        }
                    }
                }
            }
        };


        using var writer = factory.Services.CreateScope();
        var context = writer.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync();
        await context.LockMealDayAsync(seed.DayId);
        var added = await context.PortionAmendments.AsNoTracking().SingleAsync(a => a.Id == amendmentId);
        added.Id = Guid.NewGuid();
        added.Students.Clear();
        added.IsQuantityOnly = true;
        added.StudentId = Guid.Empty;
        added.Reason = "New pending request";
        context.PortionAmendments.Add(added);
        await context.SaveChangesAsync();

        var firstAttempt = kitchenClient.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock",
            new { snapshotToken = token, classId = seed.ClassId });
        var serving = kitchenClient.PostAsJsonAsync("/api/kitchen/servings", servingPayload);
        var preparation = kitchenClient.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock",
            new { snapshotToken = token, classId = seed.ClassId, confirmClosePendingAmendments = true,
                expectedPendingAmendmentIds = new[] { amendmentId } });

        // Wait for this writer’s entire blocking chain, including tuple-lock waiters.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (await context.Database.SqlQueryRaw<int>("""
            WITH RECURSIVE blocked(pid) AS (
                SELECT pg_backend_pid()
                UNION
                SELECT a.pid FROM pg_stat_activity a JOIN blocked b ON b.pid = ANY(pg_blocking_pids(a.pid))
                WHERE a.datname = current_database() AND a.wait_event_type = 'Lock'
                  AND a.query LIKE '%MealDays%FOR UPDATE%'
            )
            SELECT count(*)::int AS "Value" FROM blocked WHERE pid <> pg_backend_pid()
            """).SingleAsync(timeout.Token) < 3)
        {
            await context.Database.ExecuteSqlRawAsync("SELECT pg_stat_clear_snapshot()", timeout.Token);
            await Task.Delay(25, timeout.Token);
        }
        await transaction.CommitAsync();
        var responses = await Task.WhenAll(serving, preparation, firstAttempt);
        Assert.Equal(HttpStatusCode.Conflict, responses[2].StatusCode);
        var initial = await responses[2].Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PENDING_AMENDMENTS_EXIST", initial.GetProperty("code").GetString());
        Assert.Equal(2, initial.GetProperty("pendingCount").GetInt32());
        foreach (var response in responses.Take(2))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("PENDING_AMENDMENTS_CHANGED", body.GetProperty("code").GetString());
            Assert.Equal(2, body.GetProperty("pendingCount").GetInt32());
        }
        Assert.False(await context.KitchenPreparationLocks.AnyAsync());
        Assert.False(await context.Servings.AnyAsync());
        Assert.False(await context.PortionAmendmentResolutions.AnyAsync());
        Assert.False(await context.ServingVersions.AnyAsync());
        Assert.False(await context.SourceAllocations.AnyAsync());
    }

    [PostgresFact]
    public async Task Postgres_Race_AdminReview_Vs_KitchenPreparationLock_NeverDeadlocksOrReturns500()
    {
        for (var iteration = 0; iteration < 4; iteration++)
        {
            var clock = new TestClock();
            using var factory = new AuthTestFactory(postgres: true, clock: clock);
            using var adminClient = factory.CreateClient();
            using var kitchenClient = factory.CreateClient();
            var seed = await SeedScenario(factory, clock);

            await Authorize(adminClient, seed.AdminEmail, seed.Password);
            clock.Set(seed.Cutoff);
            (await adminClient.PostAsync($"/api/meal-days/{seed.DayId}/settle", null)).EnsureSuccessStatusCode();

            Guid settlementId;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
                settlementId = await db.PortionSettlements
                    .Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ClassId)
                    .Select(s => s.Id)
                    .SingleAsync();
            }

            var amendmentId = await EventId(await adminClient.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
            {
                classId = seed.ClassId,
                studentId = seed.AbsentId,
                baseSettlementId = settlementId,
                willEat = true,
                reason = "Concurrency race amendment"
            }));

            var kitchen = await CreateKitchenUser(factory, seed);
            await Authorize(kitchenClient, kitchen.Email!, seed.Password);
            var diff = await kitchenClient.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{seed.DayId}/diff");
            var token = diff.GetProperty("snapshotToken").GetString()!;
            (await kitchenClient.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/acknowledge", new { snapshotToken = token })).EnsureSuccessStatusCode();

            var reviewTask = adminClient.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments/{amendmentId}/review", new
            {
                approve = true,
                reason = "Admin race approve"
            });
            var lockTask = kitchenClient.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/preparation-lock", new
            {
                snapshotToken = token,
                classId = seed.ClassId,
                confirmClosePendingAmendments = true,
                expectedPendingAmendmentIds = new[] { amendmentId },
                note = "Kitchen race lock"
            });

            var results = await Task.WhenAll(reviewTask, lockTask);
            var reviewRes = results[0];
            var lockRes = results[1];
            Assert.NotEqual(HttpStatusCode.InternalServerError, reviewRes.StatusCode);
            Assert.NotEqual(HttpStatusCode.InternalServerError, lockRes.StatusCode);

            using var verifyScope = factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var resolution = await verifyDb.PortionAmendmentResolutions.AsNoTracking().SingleAsync(r => r.AmendmentId == amendmentId);
            var lockCount = await verifyDb.KitchenPreparationLocks.AsNoTracking().CountAsync(l => l.MealDayId == seed.DayId);
            var settlementCount = await verifyDb.PortionSettlements.AsNoTracking().CountAsync(s => s.MealDayId == seed.DayId && s.ClassId == seed.ClassId);

            if (lockRes.StatusCode == HttpStatusCode.Created)
            {
                Assert.Equal(HttpStatusCode.Conflict, reviewRes.StatusCode);
                var reviewBody = await reviewRes.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal("KITCHEN_PREPARATION_LOCKED", reviewBody.GetProperty("code").GetString());
                Assert.Equal(PortionAmendmentResolution.Outcomes.Expired, resolution.Outcome);
                Assert.False(resolution.Approved);
                Assert.Equal(1, lockCount);
                Assert.Equal(1, settlementCount);
            }
            else
            {
                Assert.Equal(HttpStatusCode.OK, reviewRes.StatusCode);
                Assert.Equal(HttpStatusCode.Conflict, lockRes.StatusCode);
                var lockBody = await lockRes.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Contains(lockBody.GetProperty("code").GetString(), new[] { "STALE_SETTLEMENT", "PREPARATION_LOCK_CONFLICT" });
                Assert.Equal(PortionAmendmentResolution.Outcomes.Approved, resolution.Outcome);
                Assert.True(resolution.Approved);
                Assert.Equal(0, lockCount);
                Assert.Equal(2, settlementCount);
            }
        }
    }

    [PostgresFact]
    public async Task Postgres_Race_AdminReview_Vs_KitchenServingV1_NeverDeadlocksOrReturns500()
    {
        for (var iteration = 0; iteration < 4; iteration++)
        {
            var clock = new TestClock();
            using var factory = new AuthTestFactory(postgres: true, clock: clock);
            using var adminClient = factory.CreateClient();
            using var kitchenClient = factory.CreateClient();
            var seed = await SeedScenario(factory, clock);

            Guid menuVersionId;
            Guid recipeVersionId;
            Guid ingredientId;
            Guid nutrientVersionId;
            Guid sourceVersionId;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
                var day = await db.MealDays.SingleAsync(d => d.Id == seed.DayId);
                (menuVersionId, recipeVersionId, ingredientId, nutrientVersionId, sourceVersionId) =
                    await SeedKitchenMasterDataAsync(db, seed.DayId, day.Date, clock.GetUtcNow());
            }

            await Authorize(adminClient, seed.AdminEmail, seed.Password);
            clock.Set(seed.Cutoff);
            (await adminClient.PostAsync($"/api/meal-days/{seed.DayId}/settle", null)).EnsureSuccessStatusCode();

            Guid settlementId;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
                settlementId = await db.PortionSettlements
                    .Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ClassId)
                    .Select(s => s.Id)
                    .SingleAsync();
            }

            var amendmentId = await EventId(await adminClient.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments", new
            {
                classId = seed.ClassId,
                studentId = seed.AbsentId,
                baseSettlementId = settlementId,
                willEat = true,
                reason = "Serving race amendment"
            }));

            var kitchen = await CreateKitchenUser(factory, seed);
            await Authorize(kitchenClient, kitchen.Email!, seed.Password);
            var diff = await kitchenClient.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{seed.DayId}/diff");
            var token = diff.GetProperty("snapshotToken").GetString()!;
            (await kitchenClient.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/acknowledge", new { snapshotToken = token })).EnsureSuccessStatusCode();

            var servingPayload = new
            {
                clientRequestId = Guid.NewGuid(),
                mealDayId = seed.DayId,
                classId = seed.ClassId,
                menuVersionId,
                settlementId,
                snapshotToken = token,
                cookedPortions = 1,
                mealServedPortions = 1,
                confirmClosePendingAmendments = true,
                expectedPendingAmendmentIds = new[] { amendmentId },
                dishes = new[]
                {
                    new
                    {
                        plannedRecipeVersionId = recipeVersionId,
                        actualRecipeVersionId = recipeVersionId,
                        servedPortions = 1,
                        ingredients = new[]
                        {
                            new
                            {
                                ingredientId,
                                nutrientVersionId,
                                quantity = 500m,
                                unit = "g",
                                weightBasis = "gross",
                                allocations = new[] { new { sourceEntryVersionId = sourceVersionId, quantity = 500m, unit = "g" } }
                            }
                        }
                    }
                }
            };

            var reviewTask = adminClient.PostAsJsonAsync($"/api/meal-days/{seed.DayId}/amendments/{amendmentId}/review", new
            {
                approve = true,
                reason = "Admin race approve"
            });
            var servingTask = kitchenClient.PostAsJsonAsync("/api/kitchen/servings", servingPayload);

            var results = await Task.WhenAll(reviewTask, servingTask);
            var reviewRes = results[0];
            var servingRes = results[1];
            Assert.NotEqual(HttpStatusCode.InternalServerError, reviewRes.StatusCode);
            Assert.NotEqual(HttpStatusCode.InternalServerError, servingRes.StatusCode);

            using var verifyScope = factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var resolution = await verifyDb.PortionAmendmentResolutions.AsNoTracking().SingleAsync(r => r.AmendmentId == amendmentId);
            var servingCount = await verifyDb.Servings.AsNoTracking().CountAsync(s => s.MealDayId == seed.DayId && s.ClassId == seed.ClassId);
            var settlementCount = await verifyDb.PortionSettlements.AsNoTracking().CountAsync(s => s.MealDayId == seed.DayId && s.ClassId == seed.ClassId);

            if (servingRes.StatusCode == HttpStatusCode.Created)
            {
                Assert.Equal(HttpStatusCode.Conflict, reviewRes.StatusCode);
                var reviewBody = await reviewRes.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal("SERVING_ALREADY_RECORDED", reviewBody.GetProperty("code").GetString());
                Assert.Equal(PortionAmendmentResolution.Outcomes.Expired, resolution.Outcome);
                Assert.False(resolution.Approved);
                Assert.Equal(1, servingCount);
                Assert.Equal(1, settlementCount);
            }
            else
            {
                Assert.Equal(HttpStatusCode.OK, reviewRes.StatusCode);
                Assert.Equal(HttpStatusCode.Conflict, servingRes.StatusCode);
                var servingBody = await servingRes.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Contains(servingBody.GetProperty("code").GetString(), new[] { "STALE_SETTLEMENT", "SERVING_CONFLICT" });
                Assert.Equal(PortionAmendmentResolution.Outcomes.Approved, resolution.Outcome);
                Assert.True(resolution.Approved);
                Assert.Equal(0, servingCount);
                Assert.Equal(2, settlementCount);
            }
        }
    }
}
