using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
using MealTrace.Domain.Time;
using MealTrace.Infrastructure.Identity;
using MealTrace.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static MealTrace.Api.Tests.AuthenticationTests;
using static MealTrace.Api.Tests.KitchenSettlementTests;
using static MealTrace.Api.Tests.MealExceptionTests;

namespace MealTrace.Api.Tests;

public sealed class TeacherAttendanceTests
{
    private static DateOnly FutureDate =>
        SchoolTime.Today(DateTimeOffset.UtcNow).AddDays(14);

    private static DateTimeOffset VnAt(DateOnly date, int hour, int minute) =>
        new DateTimeOffset(date.ToDateTime(new TimeOnly(hour, minute)), SchoolTime.Offset).ToUniversalTime();

    [Fact]
    public async Task ParentAbsenceAt0630_AcrossBreakfastLunchSnack_ComputesPartialLateAndSummaries()
    {
        var date = FutureDate;
        var clock = new TestClock();
        clock.Set(VnAt(date.AddDays(-1), 20, 0));

        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await factory.SeedUsersAsync();

        Guid partialLateId;
        Guid allTimelyId;
        Guid allLateId;
        Guid cancelledLateId;
        Guid noAbsenceId;
        Guid breakfastId;
        Guid lunchId;
        Guid snackId;
        const string parentEmail = "attendance.parent@test.local";

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var parent = new ApplicationUser
            {
                FullName = "Phụ huynh điểm danh",
                UserName = parentEmail,
                Email = parentEmail,
                EmailConfirmed = true
            };
            Assert.True((await users.CreateAsync(parent, seed.Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(parent, RoleNames.Parent)).Succeeded);

            db.TeacherAssignments.Add(new TeacherAssignment { UserId = seed.TeacherId, ClassId = seed.ClassId });

            Student MakeChild(string code, string name) => new()
            {
                StudentCode = code,
                FullName = name,
                ClassId = seed.ClassId,
                Enrollments =
                [
                    new Enrollment
                    {
                        ClassId = seed.ClassId,
                        StartDate = date.AddDays(-5),
                        RecordedAt = VnAt(date.AddDays(-5), 8, 0)
                    }
                ]
            };

            var partial = MakeChild("HS01", "Bé Partial Late");
            var timely = MakeChild("HS02", "Bé All Timely");
            var late = MakeChild("HS03", "Bé All Late");
            var cancelled = MakeChild("HS04", "Bé Cancelled Late");
            var none = MakeChild("HS05", "Bé No Absence");
            db.Students.AddRange(partial, timely, late, cancelled, none);

            db.ParentStudents.AddRange(
                new ParentStudent { UserId = parent.Id, StudentId = partial.Id },
                new ParentStudent { UserId = parent.Id, StudentId = timely.Id },
                new ParentStudent { UserId = parent.Id, StudentId = late.Id },
                new ParentStudent { UserId = parent.Id, StudentId = cancelled.Id },
                new ParentStudent { UserId = parent.Id, StudentId = none.Id });

            var breakfast = new MealDay
            {
                Date = date,
                SchoolYear = "2026-2027",
                MealType = "Breakfast",
                CutoffAt = SchoolTime.Cutoff(date, "Breakfast")
            };
            var lunch = new MealDay
            {
                Date = date,
                SchoolYear = "2026-2027",
                MealType = "Lunch",
                CutoffAt = SchoolTime.Cutoff(date, "Lunch")
            };
            var snack = new MealDay
            {
                Date = date,
                SchoolYear = "2026-2027",
                MealType = "Snack",
                CutoffAt = SchoolTime.Cutoff(date, "Snack")
            };
            db.MealDays.AddRange(breakfast, lunch, snack);
            await db.SaveChangesAsync();

            partialLateId = partial.Id;
            allTimelyId = timely.Id;
            allLateId = late.Id;
            cancelledLateId = cancelled.Id;
            noAbsenceId = none.Id;
            breakfastId = breakfast.Id;
            lunchId = lunch.Id;
            snackId = snack.Id;
        }

        // At D-1 20:00: timely & cancelled-late parents report before Breakfast cutoff (D-1 21:00).
        await Authorize(client, parentEmail, seed.Password);
        (await client.PostAsJsonAsync("/api/parent/absences", new
        {
            studentId = allTimelyId,
            fromDate = date,
            toDate = date,
            reason = "Xin nghỉ sớm từ tối hôm trước"
        })).EnsureSuccessStatusCode();

        var cancelCreateRes = await client.PostAsJsonAsync("/api/parent/absences", new
        {
            studentId = cancelledLateId,
            fromDate = date,
            toDate = date,
            reason = "Nghỉ dự kiến"
        });
        cancelCreateRes.EnsureSuccessStatusCode();
        var cancelAbsenceId = (await cancelCreateRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // At D-1 21:30 (after Breakfast cutoff, before Lunch/Snack cutoff): cancel the absence -> CANCELLED_LATE on Breakfast only.
        clock.Set(VnAt(date.AddDays(-1), 21, 30));
        (await client.PostAsync($"/api/parent/absences/{cancelAbsenceId}/cancel", null)).EnsureSuccessStatusCode();

        // At D 06:30+07:00: report absence -> LATE for Breakfast, TIMELY for Lunch & Snack -> PARTIAL_LATE.
        clock.Set(VnAt(date, 6, 30));
        (await client.PostAsJsonAsync("/api/parent/absences", new
        {
            studentId = partialLateId,
            fromDate = date,
            toDate = date,
            reason = "Sáng 06:30 mới báo nghỉ"
        })).EnsureSuccessStatusCode();

        // Settle Breakfast at 21:00+ and Lunch at 07:00+, keep Snack unsettled, lock Lunch & add Serving on Breakfast.
        await Authorize(client, seed.AdminEmail, seed.Password);
        clock.Set(VnAt(date, 7, 1));
        (await client.PostAsync($"/api/meal-days/{breakfastId}/settle", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/meal-days/{lunchId}/settle", null)).EnsureSuccessStatusCode();

        // At D 07:30: report absence -> LATE across all 3 sessions -> ALL_LATE.
        clock.Set(VnAt(date, 7, 30));
        await Authorize(client, parentEmail, seed.Password);
        (await client.PostAsJsonAsync("/api/parent/absences", new
        {
            studentId = allLateId,
            fromDate = date,
            toDate = date,
            reason = "Báo muộn cả ngày"
        })).EnsureSuccessStatusCode();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var menu = new Menu { MealDayId = breakfastId };
            var menuVer = new MenuVersion { MenuId = menu.Id, Version = 1 };
            var serving = new Serving { MealDayId = breakfastId, ClassId = seed.ClassId };
            var settlement = db.PortionSettlements.First(s => s.MealDayId == breakfastId && s.ClassId == seed.ClassId);
            var servingVer = new ServingVersion
            {
                ServingId = serving.Id,
                Version = 1,
                MenuVersionId = menuVer.Id,
                SettlementId = settlement.Id,
                SnapshotToken = new string('A', 64),
                ResponsibleStaffId = seed.TeacherId.ToString(),
                CookedPortions = 3,
                MealServedPortions = 3
            };
            var prepLock = new KitchenPreparationLock
            {
                MealDayId = lunchId,
                ClassId = seed.ClassId,
                SnapshotToken = new string('B', 64),
                LockedByUserId = seed.TeacherId
            };
            db.AddRange(menu, menuVer, serving, servingVer, prepLock);
            await db.SaveChangesAsync();
        }

        await Authorize(client, seed.TeacherEmail, seed.Password);
        var res = await client.GetFromJsonAsync<JsonElement>($"/api/teacher/attendance?classId={seed.ClassId}&date={date:yyyy-MM-dd}");
        var students = res.GetProperty("students").EnumerateArray().ToDictionary(x => x.GetProperty("studentId").GetGuid());

        // 1. PARTIAL_LATE child (06:30+07:00)
        var p = students[partialLateId];
        Assert.Equal("PARTIAL_LATE", p.GetProperty("dayAbsenceSummary").GetString());
        var pSessions = p.GetProperty("sessions").EnumerateArray().ToArray();
        Assert.Equal(3, pSessions.Length);
        Assert.Equal("Breakfast", pSessions[0].GetProperty("mealType").GetString());
        Assert.Equal("LATE", pSessions[0].GetProperty("parentAbsenceStatus").GetString());
        Assert.NotEqual(JsonValueKind.Null, pSessions[0].GetProperty("parentAbsenceReportedAt").ValueKind);
        Assert.True(pSessions[0].GetProperty("isSettled").GetBoolean());
        Assert.True(pSessions[0].GetProperty("hasServing").GetBoolean());
        Assert.False(pSessions[0].GetProperty("isPreparationLocked").GetBoolean());
        Assert.True(pSessions[0].GetProperty("willEat").GetBoolean());

        Assert.Equal("Lunch", pSessions[1].GetProperty("mealType").GetString());
        Assert.Equal("TIMELY", pSessions[1].GetProperty("parentAbsenceStatus").GetString());
        Assert.True(pSessions[1].GetProperty("isSettled").GetBoolean());
        Assert.True(pSessions[1].GetProperty("isPreparationLocked").GetBoolean());
        Assert.False(pSessions[1].GetProperty("hasServing").GetBoolean());
        Assert.False(pSessions[1].GetProperty("willEat").GetBoolean());

        Assert.Equal("Snack", pSessions[2].GetProperty("mealType").GetString());
        Assert.Equal("TIMELY", pSessions[2].GetProperty("parentAbsenceStatus").GetString());
        Assert.False(pSessions[2].GetProperty("isSettled").GetBoolean());
        Assert.False(pSessions[2].GetProperty("willEat").GetBoolean());

        // 2. ALL_TIMELY child
        var t = students[allTimelyId];
        Assert.Equal("ALL_TIMELY", t.GetProperty("dayAbsenceSummary").GetString());
        Assert.All(t.GetProperty("sessions").EnumerateArray(), s =>
        {
            Assert.Equal("TIMELY", s.GetProperty("parentAbsenceStatus").GetString());
            Assert.False(s.GetProperty("willEat").GetBoolean());
        });

        // 3. ALL_LATE child
        var l = students[allLateId];
        Assert.Equal("ALL_LATE", l.GetProperty("dayAbsenceSummary").GetString());
        Assert.All(l.GetProperty("sessions").EnumerateArray(), s =>
        {
            Assert.Equal("LATE", s.GetProperty("parentAbsenceStatus").GetString());
            Assert.True(s.GetProperty("willEat").GetBoolean());
        });

        // 4. CANCELLED_LATE child (Breakfast cancelled late -> still no Breakfast portion; Lunch & Snack cancelled before cutoff -> NONE & willEat=true)
        var c = students[cancelledLateId];
        Assert.Equal("NONE", c.GetProperty("dayAbsenceSummary").GetString());
        var cSessions = c.GetProperty("sessions").EnumerateArray().ToArray();
        Assert.Equal("CANCELLED_LATE", cSessions[0].GetProperty("parentAbsenceStatus").GetString());
        Assert.NotEqual(JsonValueKind.Null, cSessions[0].GetProperty("parentAbsenceReportedAt").ValueKind);
        Assert.False(cSessions[0].GetProperty("willEat").GetBoolean());
        Assert.Equal("NONE", cSessions[1].GetProperty("parentAbsenceStatus").GetString());
        Assert.True(cSessions[1].GetProperty("willEat").GetBoolean());
        Assert.Equal("NONE", cSessions[2].GetProperty("parentAbsenceStatus").GetString());
        Assert.True(cSessions[2].GetProperty("willEat").GetBoolean());

        // 5. NONE child
        var n = students[noAbsenceId];
        Assert.Equal("NONE", n.GetProperty("dayAbsenceSummary").GetString());
        Assert.All(n.GetProperty("sessions").EnumerateArray(), s =>
        {
            Assert.Equal("NONE", s.GetProperty("parentAbsenceStatus").GetString());
            Assert.Equal(JsonValueKind.Null, s.GetProperty("parentAbsenceReportedAt").ValueKind);
            Assert.True(s.GetProperty("willEat").GetBoolean());
            Assert.Equal("NONE", s.GetProperty("discrepancy").GetString());
        });
    }

    [Fact]
    public async Task PutAttendanceAndGetReconciliation_ComputesAllDiscrepancyCodes()
    {
        var date = FutureDate;
        var clock = new TestClock();
        clock.Set(VnAt(date.AddDays(-1), 18, 0));

        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await factory.SeedUsersAsync();

        Guid unreportedAbsentId;
        Guid lateReportAbsentId;
        Guid timelyPresentId;
        Guid normalPresentId;
        Guid timelyAbsentId;
        Guid unmarkedId;
        Guid mealDayId;
        const string parentEmail = "discrepancy.parent@test.local";

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var parent = new ApplicationUser
            {
                FullName = "Phụ huynh đối chiếu",
                UserName = parentEmail,
                Email = parentEmail,
                EmailConfirmed = true
            };
            Assert.True((await users.CreateAsync(parent, seed.Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(parent, RoleNames.Parent)).Succeeded);
            db.TeacherAssignments.Add(new TeacherAssignment { UserId = seed.TeacherId, ClassId = seed.ClassId });

            Student Child(string code) => new()
            {
                StudentCode = code,
                FullName = "Trẻ " + code,
                ClassId = seed.ClassId,
                Enrollments =
                [
                    new Enrollment
                    {
                        ClassId = seed.ClassId,
                        StartDate = date.AddDays(-2),
                        RecordedAt = VnAt(date.AddDays(-2), 9, 0)
                    }
                ]
            };

            var s1 = Child("D1");
            var s2 = Child("D2");
            var s3 = Child("D3");
            var s4 = Child("D4");
            var s5 = Child("D5");
            var s6 = Child("D6");
            db.Students.AddRange(s1, s2, s3, s4, s5, s6);
            db.ParentStudents.AddRange(
                new ParentStudent { UserId = parent.Id, StudentId = s2.Id },
                new ParentStudent { UserId = parent.Id, StudentId = s3.Id },
                new ParentStudent { UserId = parent.Id, StudentId = s5.Id });

            var lunch = new MealDay
            {
                Date = date,
                SchoolYear = "2026-2027",
                MealType = "Lunch",
                CutoffAt = SchoolTime.Cutoff(date, "Lunch")
            };
            db.MealDays.Add(lunch);
            await db.SaveChangesAsync();

            unreportedAbsentId = s1.Id;
            lateReportAbsentId = s2.Id;
            timelyPresentId = s3.Id;
            normalPresentId = s4.Id;
            timelyAbsentId = s5.Id;
            unmarkedId = s6.Id;
            mealDayId = lunch.Id;
        }

        // Before cutoff: s3 and s5 report absent
        await Authorize(client, parentEmail, seed.Password);
        (await client.PostAsJsonAsync("/api/parent/absences", new { studentId = timelyPresentId, fromDate = date, toDate = date, reason = "Nghỉ" })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/parent/absences", new { studentId = timelyAbsentId, fromDate = date, toDate = date, reason = "Nghỉ" })).EnsureSuccessStatusCode();

        // Settle at cutoff (07:00)
        await Authorize(client, seed.AdminEmail, seed.Password);
        clock.Set(VnAt(date, 7, 0));
        (await client.PostAsync($"/api/meal-days/{mealDayId}/settle", null)).EnsureSuccessStatusCode();

        // After cutoff (07:20): s2 reports absent late
        clock.Set(VnAt(date, 7, 20));
        await Authorize(client, parentEmail, seed.Password);
        (await client.PostAsJsonAsync("/api/parent/absences", new { studentId = lateReportAbsentId, fromDate = date, toDate = date, reason = "Báo muộn" })).EnsureSuccessStatusCode();

        // Teacher marks attendance
        await Authorize(client, seed.TeacherEmail, seed.Password);
        var putRes = await client.PutAsJsonAsync("/api/teacher/attendance", new
        {
            classId = seed.ClassId,
            date,
            records = new object[]
            {
                new { studentId = unreportedAbsentId, status = "ABSENT", note = "Nghỉ không phép" },
                new { studentId = lateReportAbsentId, status = "ABSENT", note = "Nghỉ báo muộn" },
                new { studentId = timelyPresentId, status = "PRESENT", note = "Đi học lại" },
                new { studentId = normalPresentId, status = "LATE", note = "Đi trễ" },
                new { studentId = timelyAbsentId, status = "ABSENT", note = (string?)null },
                new { studentId = unmarkedId, status = (string?)null, note = (string?)null }
            }
        });
        Assert.Equal(HttpStatusCode.NoContent, putRes.StatusCode);

        var body = await client.GetFromJsonAsync<JsonElement>($"/api/teacher/attendance?classId={seed.ClassId}&date={date:yyyy-MM-dd}");
        var byId = body.GetProperty("students").EnumerateArray().ToDictionary(x => x.GetProperty("studentId").GetGuid());

        Assert.Equal("ABSENT_UNREPORTED_HAS_PORTION", byId[unreportedAbsentId].GetProperty("sessions")[0].GetProperty("discrepancy").GetString());
        Assert.Equal("ABSENT_LATE_REPORT_HAS_PORTION", byId[lateReportAbsentId].GetProperty("sessions")[0].GetProperty("discrepancy").GetString());
        Assert.Equal("PRESENT_WITHOUT_PORTION", byId[timelyPresentId].GetProperty("sessions")[0].GetProperty("discrepancy").GetString());
        Assert.Equal("NONE", byId[normalPresentId].GetProperty("sessions")[0].GetProperty("discrepancy").GetString());
        Assert.Equal("NONE", byId[timelyAbsentId].GetProperty("sessions")[0].GetProperty("discrepancy").GetString());
        Assert.Equal("NONE", byId[unmarkedId].GetProperty("sessions")[0].GetProperty("discrepancy").GetString());
    }

    [Fact]
    public async Task TeacherAttendance_EnforcesRbac_AdminCanReadAnyClass_TeacherAssignedOnly()
    {
        var clock = new TestClock();
        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await SeedScenario(factory, clock);
        var kitchen = await CreateKitchenUser(factory, seed);
        var today = SchoolTime.Today(clock.GetUtcNow());

        // Anonymous -> 401
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/teacher/attendance?classId={seed.ClassId}&date={today:yyyy-MM-dd}")).StatusCode);

        // Parent & KitchenStaff -> 403
        await Authorize(client, "parent@test.local", seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/teacher/attendance?classId={seed.ClassId}&date={today:yyyy-MM-dd}")).StatusCode);
        await Authorize(client, kitchen.Email!, seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/teacher/attendance?classId={seed.ClassId}&date={today:yyyy-MM-dd}")).StatusCode);

        // Unassigned Teacher -> 403
        await Authorize(client, seed.TeacherEmail, seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/teacher/attendance?classId={seed.ForeignClassId}&date={today:yyyy-MM-dd}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/teacher/attendance?classId={seed.ClassId}&date={today:yyyy-MM-dd}")).StatusCode);

        // Admin -> 200 on both assigned and unassigned classes, 404 on unknown class, 403 on PUT
        await Authorize(client, seed.AdminEmail, seed.Password);
        var adminReadForeign = await client.GetAsync($"/api/teacher/attendance?classId={seed.ForeignClassId}&date={today:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, adminReadForeign.StatusCode);
        var adminMissingClass = await client.GetAsync($"/api/teacher/attendance?classId={Guid.NewGuid()}&date={today:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.NotFound, adminMissingClass.StatusCode);

        var adminPut = await client.PutAsJsonAsync("/api/teacher/attendance", new
        {
            classId = seed.ClassId,
            date = today,
            records = Array.Empty<object>()
        });
        Assert.Equal(HttpStatusCode.Forbidden, adminPut.StatusCode);
    }

    private static async Task<(Guid StudentId, Guid MealDayId)> SeedBoundaryAttendanceScenarioAsync(
        AuthTestFactory factory,
        string password,
        Guid teacherId,
        Guid classId,
        DateOnly date,
        DateTimeOffset cutoff,
        string parentEmail)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var parent = new ApplicationUser
        {
            FullName = "Phụ huynh kiểm thử mốc chốt",
            UserName = parentEmail,
            Email = parentEmail,
            EmailConfirmed = true
        };
        Assert.True((await users.CreateAsync(parent, password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(parent, RoleNames.Parent)).Succeeded);

        db.TeacherAssignments.Add(new TeacherAssignment { UserId = teacherId, ClassId = classId });

        var student = new Student
        {
            StudentCode = "BND-01",
            FullName = "Bé Mốc Chốt Điểm Danh",
            ClassId = classId,
            Enrollments =
            [
                new Enrollment
                {
                    ClassId = classId,
                    StartDate = date.AddDays(-3),
                    RecordedAt = VnAt(date.AddDays(-3), 8, 0)
                }
            ]
        };
        db.Students.Add(student);
        db.ParentStudents.Add(new ParentStudent { UserId = parent.Id, StudentId = student.Id });

        var lunch = new MealDay
        {
            Date = date,
            SchoolYear = "2026-2027",
            MealType = "Lunch",
            CutoffAt = cutoff
        };
        db.MealDays.Add(lunch);
        await db.SaveChangesAsync();
        return (student.Id, lunch.Id);
    }

    [Theory]
    [InlineData(-1, "TIMELY", false)]
    [InlineData(0, "LATE", true)]
    [InlineData(1, "LATE", true)]
    public async Task GetAttendance_ActiveAbsence_FollowsStrictLessThanCutoffBoundary(
        int secondsOffset, string expectedStatus, bool expectedWillEat)
    {
        var date = FutureDate;
        var cutoff = SchoolTime.Cutoff(date, "Lunch");
        var clock = new TestClock();
        clock.Set(cutoff.AddMinutes(-30));

        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await factory.SeedUsersAsync();
        const string parentEmail = "attendance.boundary.active@test.local";
        var (studentId, _) = await SeedBoundaryAttendanceScenarioAsync(factory, seed.Password, seed.TeacherId, seed.ClassId, date, cutoff, parentEmail);

        var reportedAt = cutoff.AddSeconds(secondsOffset);
        clock.Set(reportedAt);
        await Authorize(client, parentEmail, seed.Password);
        (await client.PostAsJsonAsync("/api/parent/absences", new
        {
            studentId,
            fromDate = date,
            toDate = date,
            reason = "Báo vắng sát giờ chốt"
        })).EnsureSuccessStatusCode();

        await Authorize(client, seed.TeacherEmail, seed.Password);
        var body = await client.GetFromJsonAsync<JsonElement>($"/api/teacher/attendance?classId={seed.ClassId}&date={date:yyyy-MM-dd}");
        var student = Assert.Single(body.GetProperty("students").EnumerateArray());
        var session = Assert.Single(student.GetProperty("sessions").EnumerateArray());
        Assert.Equal(expectedStatus, session.GetProperty("parentAbsenceStatus").GetString());
        Assert.Equal(expectedWillEat, session.GetProperty("willEat").GetBoolean());
        Assert.Equal(reportedAt, session.GetProperty("parentAbsenceReportedAt").GetDateTimeOffset());
    }

    [Theory]
    [InlineData(-1, "NONE", true)]
    [InlineData(0, "CANCELLED_LATE", false)]
    [InlineData(1, "CANCELLED_LATE", false)]
    public async Task GetAttendance_CancelledTimelyAbsence_FollowsStrictLessThanCutoffBoundary(
        int secondsOffset, string expectedStatus, bool expectedWillEat)
    {
        var date = FutureDate;
        var cutoff = SchoolTime.Cutoff(date, "Lunch");
        var clock = new TestClock();
        var originalReportedAt = cutoff.AddSeconds(-15);
        clock.Set(originalReportedAt);

        using var factory = new AuthTestFactory(clock: clock);
        using var client = factory.CreateClient();
        var seed = await factory.SeedUsersAsync();
        const string parentEmail = "attendance.boundary.cancelled@test.local";
        var (studentId, _) = await SeedBoundaryAttendanceScenarioAsync(factory, seed.Password, seed.TeacherId, seed.ClassId, date, cutoff, parentEmail);

        await Authorize(client, parentEmail, seed.Password);
        var createRes = await client.PostAsJsonAsync("/api/parent/absences", new
        {
            studentId,
            fromDate = date,
            toDate = date,
            reason = "Báo nghỉ trước giờ chốt"
        });
        createRes.EnsureSuccessStatusCode();
        var absenceId = (await createRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        clock.Set(cutoff.AddSeconds(secondsOffset));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/parent/absences/{absenceId}/cancel", null)).StatusCode);

        await Authorize(client, seed.TeacherEmail, seed.Password);
        var body = await client.GetFromJsonAsync<JsonElement>($"/api/teacher/attendance?classId={seed.ClassId}&date={date:yyyy-MM-dd}");
        var student = Assert.Single(body.GetProperty("students").EnumerateArray());
        var session = Assert.Single(student.GetProperty("sessions").EnumerateArray());
        Assert.Equal(expectedStatus, session.GetProperty("parentAbsenceStatus").GetString());
        Assert.Equal(expectedWillEat, session.GetProperty("willEat").GetBoolean());
        if (expectedStatus == "NONE")
        {
            Assert.Equal(JsonValueKind.Null, session.GetProperty("parentAbsenceReportedAt").ValueKind);
        }
        else
        {
            Assert.Equal(originalReportedAt, session.GetProperty("parentAbsenceReportedAt").GetDateTimeOffset());
        }
    }
}
