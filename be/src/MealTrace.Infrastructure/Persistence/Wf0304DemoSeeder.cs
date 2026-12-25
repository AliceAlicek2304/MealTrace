using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MealTrace.Application.Abstractions.Kitchen;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Application.Features.Kitchen;
using MealTrace.Application.Features.Meals;
using MealTrace.Application.Features.Portions;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
using MealTrace.Domain.Time;
using MealTrace.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MealTrace.Infrastructure.Persistence;

public static class Wf0304DemoSeeder
{
    public const string DefaultDemoDatabase = "mealtrace_wf0304_demo";
    public const string DemoSchoolYear = "2026-2027";

    private static readonly JsonSerializerOptions MenuSnapshotJsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    private static readonly string[] LocalHosts = ["localhost", "127.0.0.1", "::1"];

    private sealed record DemoAccountSpec(string Role, string Email, string FullName, string PhoneNumber);
    private sealed record StudentSeedSpec(string Code, string FullName, DateOnly DateOfBirth, string Gender);

    private static readonly DemoAccountSpec[] AccountSpecs =
    [
        new(RoleNames.Admin, "admin.wf0304@demo.mealtrace.local", "Nguyễn Minh Quân", "0911000001"),
        new(RoleNames.Teacher, "gv.mam@demo.mealtrace.local", "Trần Thị Thu Hà", "0911000002"),
        new(RoleNames.Teacher, "gv.choi@demo.mealtrace.local", "Lê Thị Ngọc Lan", "0911000003"),
        new(RoleNames.Teacher, "gv.la@demo.mealtrace.local", "Phạm Thị Thanh Tâm", "0911000004"),
        new(RoleNames.KitchenStaff, "bep.wf0304@demo.mealtrace.local", "Vũ Thị Hồng Hạnh", "0911000005"),
        new(RoleNames.Parent, "ph.an@demo.mealtrace.local", "Nguyễn Văn Hùng", "0911000011"),
        new(RoleNames.Parent, "ph.linh@demo.mealtrace.local", "Lê Thị Mai Anh", "0911000012"),
        new(RoleNames.Parent, "ph.khang@demo.mealtrace.local", "Phạm Quốc Dũng", "0911000013"),
        new(RoleNames.Parent, "ph.chi@demo.mealtrace.local", "Hoàng Thị Thanh Vân", "0911000014"),
    ];

    private static readonly StudentSeedSpec[] Mam1Roster =
    [
        new("HM-201", "Nguyễn Hoàng An", new(2023, 2, 14), "MALE"),
        new("HM-202", "Lê Bảo Linh", new(2023, 3, 22), "FEMALE"),
        new("HM-203", "Hoàng Minh Chi", new(2023, 4, 9), "FEMALE"),
        new("HM-204", "Trần Gia Huy", new(2023, 1, 18), "MALE"),
        new("HM-205", "Phạm Ngọc Diệp", new(2023, 5, 11), "FEMALE"),
        new("HM-206", "Vũ Đức Minh", new(2023, 6, 3), "MALE"),
        new("HM-207", "Đặng Thảo Vy", new(2023, 7, 19), "FEMALE"),
        new("HM-208", "Bùi Anh Khoa", new(2023, 8, 25), "MALE"),
        new("HM-209", "Đỗ Quỳnh Anh", new(2023, 2, 27), "FEMALE"),
        new("HM-210", "Ngô Tuấn Kiệt", new(2023, 9, 4), "MALE"),
        new("HM-211", "Hồ Khánh Ngọc", new(2023, 10, 12), "FEMALE"),
        new("HM-212", "Dương Nhật Minh", new(2023, 11, 8), "MALE"),
        new("HM-213", "Lý Hà My", new(2023, 1, 30), "FEMALE"),
        new("HM-214", "Võ Phúc Khang", new(2023, 3, 6), "MALE"),
        new("HM-215", "Trương Phương Linh", new(2023, 4, 21), "FEMALE"),
        new("HM-216", "Phan Bảo Nam", new(2023, 5, 29), "MALE"),
        new("HM-217", "Mai Tường Vi", new(2023, 6, 15), "FEMALE"),
        new("HM-218", "Đinh Quang Vinh", new(2023, 7, 2), "MALE"),
        new("HM-219", "Nguyễn Thùy Dương", new(2023, 8, 17), "FEMALE"),
        new("HM-220", "Lê Trọng Nhân", new(2023, 9, 23), "MALE"),
        new("HM-221", "Trần Yên Nhi", new(2023, 10, 5), "FEMALE"),
        new("HM-222", "Phạm Hải Đăng", new(2023, 12, 1), "MALE"),
    ];

    private static readonly StudentSeedSpec[] Choi1Roster =
    [
        new("HD-201", "Phạm Khôi Nguyên", new(2022, 1, 16), "MALE"),
        new("HD-202", "Nguyễn Ngọc Hân", new(2022, 2, 24), "FEMALE"),
        new("HD-203", "Trần Minh Khôi", new(2022, 3, 12), "MALE"),
        new("HD-204", "Lê Phương Thảo", new(2022, 4, 7), "FEMALE"),
        new("HD-205", "Vũ Thiên Ân", new(2022, 5, 19), "MALE"),
        new("HD-206", "Đặng Bảo Trâm", new(2022, 6, 28), "FEMALE"),
        new("HD-207", "Bùi Gia Hưng", new(2022, 7, 14), "MALE"),
        new("HD-208", "Hoàng Diệu Linh", new(2022, 8, 3), "FEMALE"),
        new("HD-209", "Đỗ Hoàng Quân", new(2022, 9, 21), "MALE"),
        new("HD-210", "Ngô Thanh Trúc", new(2022, 10, 9), "FEMALE"),
        new("HD-211", "Hồ Minh Triết", new(2022, 11, 17), "MALE"),
        new("HD-212", "Dương Cát Tường", new(2022, 12, 5), "FEMALE"),
        new("HD-213", "Lý Thành Đạt", new(2022, 1, 29), "MALE"),
        new("HD-214", "Võ Ngọc Bích", new(2022, 2, 11), "FEMALE"),
        new("HD-215", "Trương Quốc Thịnh", new(2022, 3, 30), "MALE"),
        new("HD-216", "Phan Nhã Uyên", new(2022, 4, 18), "FEMALE"),
        new("HD-217", "Mai Hoàng Phúc", new(2022, 5, 25), "MALE"),
        new("HD-218", "Đinh Khả Hân", new(2022, 6, 10), "FEMALE"),
        new("HD-219", "Nguyễn Đức Anh", new(2022, 7, 22), "MALE"),
        new("HD-220", "Lê Uyển Nhi", new(2022, 8, 13), "FEMALE"),
        new("HD-221", "Trần Công Minh", new(2022, 9, 6), "MALE"),
        new("HD-222", "Phạm Trà My", new(2022, 10, 27), "FEMALE"),
        new("HD-223", "Vũ Tiến Dũng", new(2022, 11, 4), "MALE"),
        new("HD-224", "Đặng Ngọc Mai", new(2022, 12, 19), "FEMALE"),
    ];

    private static readonly StudentSeedSpec[] La1Roster =
    [
        new("SC-201", "Phạm Gia Bảo", new(2021, 2, 10), "MALE"),
        new("SC-202", "Nguyễn Khánh Vân", new(2021, 3, 15), "FEMALE"),
        new("SC-203", "Trần Đức Thắng", new(2021, 4, 20), "MALE"),
        new("SC-204", "Lê Minh Thư", new(2021, 5, 8), "FEMALE"),
        new("SC-205", "Hoàng Tuấn Anh", new(2021, 6, 17), "MALE"),
        new("SC-206", "Vũ Ánh Dương", new(2021, 7, 26), "FEMALE"),
        new("SC-207", "Đặng Bảo Long", new(2021, 8, 11), "MALE"),
        new("SC-208", "Bùi Hải Yến", new(2021, 9, 2), "FEMALE"),
        new("SC-209", "Đỗ Nhật Hào", new(2021, 10, 14), "MALE"),
        new("SC-210", "Ngô Quỳnh Chi", new(2021, 11, 23), "FEMALE"),
        new("SC-211", "Hồ Duy Khánh", new(2021, 12, 7), "MALE"),
        new("SC-212", "Dương Gia Hân", new(2021, 1, 25), "FEMALE"),
        new("SC-213", "Lý Minh Hiếu", new(2021, 2, 18), "MALE"),
        new("SC-214", "Võ Thanh Hà", new(2021, 3, 29), "FEMALE"),
        new("SC-215", "Trương Bảo Trung", new(2021, 4, 13), "MALE"),
        new("SC-216", "Phan Kim Ngân", new(2021, 5, 22), "FEMALE"),
        new("SC-217", "Mai Xuân Trường", new(2021, 6, 4), "MALE"),
        new("SC-218", "Đinh Hồng Nhung", new(2021, 7, 16), "FEMALE"),
        new("SC-219", "Nguyễn Việt Hoàng", new(2021, 8, 28), "MALE"),
        new("SC-220", "Lê Thảo Nguyên", new(2021, 9, 19), "FEMALE"),
        new("SC-221", "Trần Quốc Huy", new(2021, 10, 31), "MALE"),
    ];

    public static void EnsureSafeLocalDemoConnection(string? connectionString) =>
        EnsureSafeLocalConnection(connectionString, requireDemoOrLocalDatabase: true);

    internal static void EnsureSafeLocalConnection(string? connectionString, bool requireDemoOrLocalDatabase)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Connection string for WF-03/04 demo seed cannot be null or empty.");

        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            throw new InvalidOperationException("Connection string for WF-03/04 demo seed is invalid.", ex);
        }

        var host = builder.Host?.Trim();
        if (string.IsNullOrWhiteSpace(host) || host.Contains(','))
        {
            throw new InvalidOperationException(
                $"Refusing to run WF-03/04 demo seed against non-local or multi-host target '{builder.Host}'.");
        }

        var isLoopback = LocalHosts.Any(allowed => string.Equals(host, allowed, StringComparison.OrdinalIgnoreCase));
        if (!isLoopback)
        {
            throw new InvalidOperationException(
                $"Refusing to run WF-03/04 demo seed against non-local host '{host}'. Allowed hosts: localhost, 127.0.0.1, ::1.");
        }

        var database = builder.Database?.Trim();
        if (string.IsNullOrWhiteSpace(database))
        {
            throw new InvalidOperationException("Refusing to run WF-03/04 demo seed without an explicit local Database name.");
        }

        if (requireDemoOrLocalDatabase &&
            !database.Contains("demo", StringComparison.OrdinalIgnoreCase) &&
            !database.Contains("local", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Refusing to run WF-03/04 demo seed on database '{database}'. Database name must contain 'demo' or 'local'.");
        }
    }

    public static Task SeedAsync(IServiceProvider services, CancellationToken ct = default) =>
        SeedInternalAsync(services, requireDemoOrLocalDatabase: true, applyMigrations: true, ct);

    internal static Task SeedForIntegrationTestAsync(
        IServiceProvider services,
        bool applyMigrations = false,
        CancellationToken ct = default) =>
        SeedInternalAsync(services, requireDemoOrLocalDatabase: false, applyMigrations: applyMigrations, ct);

    private static async Task SeedInternalAsync(
        IServiceProvider services,
        bool requireDemoOrLocalDatabase,
        bool applyMigrations,
        CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<MealTraceDbContext>();
        var configuration = sp.GetRequiredService<IConfiguration>();

        var configuredConnection = configuration.GetConnectionString("MealTrace");
        var effectiveConnection = db.Database.GetConnectionString() ?? configuredConnection;
        EnsureSafeLocalConnection(effectiveConnection, requireDemoOrLocalDatabase);
        if (!string.IsNullOrWhiteSpace(configuredConnection))
            EnsureSafeLocalConnection(configuredConnection, requireDemoOrLocalDatabase);

        var demoPassword = configuration["Seed:DemoPassword"];
        if (string.IsNullOrWhiteSpace(demoPassword) || demoPassword.Length < 8)
            throw new InvalidOperationException("Seed:DemoPassword must contain at least 8 characters.");

        if (applyMigrations)
            await db.Database.MigrateAsync(ct);

        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = sp.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var clock = sp.GetService<TimeProvider>() ?? TimeProvider.System;
        var mealDecisions = sp.GetRequiredService<MealDecisionService>();
        var nutrition = sp.GetRequiredService<INutritionService>();
        var monthlyReports = sp.GetRequiredService<IMonthlyReportRepository>();

        var today = SchoolTime.Today(clock.GetUtcNow());
        var yesterday = today.AddDays(-1);
        var tomorrow = today.AddDays(1);
        var dayAfterTomorrow = today.AddDays(2);

        var accounts = await EnsureAccountsAsync(db, users, roles, demoPassword, ct);
        var admin = accounts["admin.wf0304@demo.mealtrace.local"];
        var gvMam = accounts["gv.mam@demo.mealtrace.local"];
        var gvChoi = accounts["gv.choi@demo.mealtrace.local"];
        var gvLa = accounts["gv.la@demo.mealtrace.local"];
        var kitchen = accounts["bep.wf0304@demo.mealtrace.local"];
        var phAn = accounts["ph.an@demo.mealtrace.local"];
        var phLinh = accounts["ph.linh@demo.mealtrace.local"];
        var phKhang = accounts["ph.khang@demo.mealtrace.local"];
        var phChi = accounts["ph.chi@demo.mealtrace.local"];

        var year = await EnsureAcademicStructureAsync(db, today, admin.Id, ct);
        var yearStartUtc = VnAt(year.StartDate, 8, 0);

        var classes = await EnsureClassesAndTeachersAsync(db, gvMam, gvChoi, gvLa, ct);
        var mam1 = classes["Mầm 1 - Hoa Mai"];
        var choi1 = classes["Chồi 1 - Hướng Dương"];
        var la1 = classes["Lá 1 - Sơn Ca"];

        var students = await EnsureStudentsAndParentsAsync(
            db, mam1, choi1, la1, year.StartDate, yearStartUtc, admin.Id, phAn, phLinh, phKhang, phChi, ct);
        await db.SaveChangesAsync(ct);

        var masterData = await EnsureKitchenMasterDataAsync(db, yearStartUtc, today, admin.Id, kitchen.Id, ct);
        await db.SaveChangesAsync(ct);

        var days = await EnsureMealDaysAndMenusAsync(
            db, nutrition, masterData, yesterday, today, tomorrow, dayAfterTomorrow, admin.Id, ct);
        await db.SaveChangesAsync(ct);

        await EnsureAbsencesAndExceptionsAsync(
            db, students, days.TodayLunch, yesterday, today, admin.Id, gvMam, phAn, phLinh, phChi, ct);
        await db.SaveChangesAsync(ct);

        await EnsureSettlementsAmendmentsLocksServingsAndAttendanceAsync(
            db, mealDecisions, masterData, days, mam1, choi1, la1, students,
            yesterday, today, admin, gvMam, gvChoi, gvLa, kitchen, ct);
        await db.SaveChangesAsync(ct);

        db.ChangeTracker.Clear();
        await EnsureApprovedYesterdayReportAsync(db, monthlyReports, yesterday, la1.Id, admin.Id, ct);
    }

    private static DateTimeOffset VnAt(DateOnly date, int hour, int minute) =>
        new DateTimeOffset(date.ToDateTime(new TimeOnly(hour, minute)), SchoolTime.Offset).ToUniversalTime();

    private static async Task<Dictionary<string, ApplicationUser>> EnsureAccountsAsync(
        MealTraceDbContext db,
        UserManager<ApplicationUser> users,
        RoleManager<IdentityRole<Guid>> roles,
        string demoPassword,
        CancellationToken ct)
    {
        foreach (var role in RoleNames.All)
        {
            if (!await roles.RoleExistsAsync(role))
                EnsureSucceeded(await roles.CreateAsync(new IdentityRole<Guid>(role)), $"create role {role}");
        }

        var result = new Dictionary<string, ApplicationUser>(StringComparer.OrdinalIgnoreCase);
        foreach (var spec in AccountSpecs)
        {
            var user = await users.FindByEmailAsync(spec.Email);
            if (user is null)
            {
                user = new ApplicationUser
                {
                    Id = Guid.NewGuid(),
                    UserName = spec.Email,
                    Email = spec.Email,
                    EmailConfirmed = true,
                    FullName = spec.FullName,
                    PhoneNumber = spec.PhoneNumber,
                    PhoneNumberConfirmed = false,
                    IsActive = true
                };
                EnsureSucceeded(await users.CreateAsync(user, demoPassword), $"create demo user {spec.Email}");
            }
            else
            {
                var changed = false;
                if (string.IsNullOrWhiteSpace(user.PhoneNumber))
                {
                    if (await db.Users.AnyAsync(x => x.Id != user.Id && x.PhoneNumber == spec.PhoneNumber, ct))
                        throw new InvalidOperationException($"Demo phone {spec.PhoneNumber} is already assigned to another account.");
                    user.PhoneNumber = spec.PhoneNumber;
                    user.PhoneNumberConfirmed = false;
                    changed = true;
                }
                if (!user.IsActive)
                {
                    user.IsActive = true;
                    changed = true;
                }
                if (changed)
                    EnsureSucceeded(await users.UpdateAsync(user), $"update demo user {spec.Email}");
            }

            if (!await users.IsInRoleAsync(user, spec.Role))
                EnsureSucceeded(await users.AddToRoleAsync(user, spec.Role), $"assign role {spec.Role} to {spec.Email}");

            result[spec.Email] = user;
        }

        return result;
    }

    private static async Task<AcademicYear> EnsureAcademicStructureAsync(
        MealTraceDbContext db,
        DateOnly today,
        Guid adminId,
        CancellationToken ct)
    {
        var desiredStart = today.AddDays(-60);
        var desiredEnd = today.AddDays(180);

        var year = await db.AcademicYears.FirstOrDefaultAsync(x => x.Code == DemoSchoolYear, ct);
        if (year is null)
        {
            year = new AcademicYear
            {
                Code = DemoSchoolYear,
                StartDate = desiredStart,
                EndDate = desiredEnd
            };
            db.AcademicYears.Add(year);
        }
        else
        {
            if (year.StartDate > desiredStart) year.StartDate = desiredStart;
            if (year.EndDate < desiredEnd) year.EndDate = desiredEnd;
        }

        var schedule = await db.MealSchedules.FirstOrDefaultAsync(x => x.SchoolYear == DemoSchoolYear, ct);
        if (schedule is null)
        {
            db.MealSchedules.Add(new MealSchedule
            {
                SchoolYear = DemoSchoolYear,
                WeekdayMask = 127, // Sun..Sat so live demo works any day of the week
                MealTypesJson = "[\"Breakfast\",\"Lunch\",\"Snack\"]",
                Revision = 1
            });
        }

        await db.SaveChangesAsync(ct);
        _ = adminId;
        return year;
    }

    private static async Task<Dictionary<string, SchoolClass>> EnsureClassesAndTeachersAsync(
        MealTraceDbContext db,
        ApplicationUser gvMam,
        ApplicationUser gvChoi,
        ApplicationUser gvLa,
        CancellationToken ct)
    {
        var defs = new (string Name, ApplicationUser Teacher)[]
        {
            ("Mầm 1 - Hoa Mai", gvMam),
            ("Chồi 1 - Hướng Dương", gvChoi),
            ("Lá 1 - Sơn Ca", gvLa),
        };

        var existingClasses = await db.Classes
            .Where(c => c.SchoolYear == DemoSchoolYear)
            .ToDictionaryAsync(c => c.Name, ct);

        var result = new Dictionary<string, SchoolClass>(StringComparer.Ordinal);
        foreach (var (name, _) in defs)
        {
            if (!existingClasses.TryGetValue(name, out var cls))
            {
                cls = new SchoolClass { Name = name, SchoolYear = DemoSchoolYear };
                db.Classes.Add(cls);
            }
            result[name] = cls;
        }

        await db.SaveChangesAsync(ct);

        var classIds = result.Values.Select(c => c.Id).ToArray();
        var existingAssignments = await db.TeacherAssignments
            .Where(a => classIds.Contains(a.ClassId))
            .Select(a => new { a.UserId, a.ClassId })
            .ToListAsync(ct);

        foreach (var (name, teacher) in defs)
        {
            var cls = result[name];
            if (!existingAssignments.Any(a => a.UserId == teacher.Id && a.ClassId == cls.Id))
                db.TeacherAssignments.Add(new TeacherAssignment { UserId = teacher.Id, ClassId = cls.Id });
        }

        await db.SaveChangesAsync(ct);
        return result;
    }

    private static async Task<Dictionary<string, Student>> EnsureStudentsAndParentsAsync(
        MealTraceDbContext db,
        SchoolClass mam1,
        SchoolClass choi1,
        SchoolClass la1,
        DateOnly yearStart,
        DateTimeOffset yearStartUtc,
        Guid adminId,
        ApplicationUser phAn,
        ApplicationUser phLinh,
        ApplicationUser phKhang,
        ApplicationUser phChi,
        CancellationToken ct)
    {
        var allSpecs = Mam1Roster.Select(s => (Spec: s, Class: mam1))
            .Concat(Choi1Roster.Select(s => (Spec: s, Class: choi1)))
            .Concat(La1Roster.Select(s => (Spec: s, Class: la1)))
            .ToList();

        var codes = allSpecs.Select(x => x.Spec.Code).ToArray();
        var existingStudents = await db.Students
            .Where(s => codes.Contains(s.StudentCode))
            .ToDictionaryAsync(s => s.StudentCode, ct);

        var result = new Dictionary<string, Student>(StringComparer.Ordinal);
        foreach (var (spec, cls) in allSpecs)
        {
            if (!existingStudents.TryGetValue(spec.Code, out var student))
            {
                student = new Student
                {
                    StudentCode = spec.Code,
                    FullName = spec.FullName,
                    DateOfBirth = spec.DateOfBirth,
                    Gender = spec.Gender,
                    ClassId = cls.Id,
                    IsActive = true,
                    Enrollments =
                    [
                        new Enrollment
                        {
                            ClassId = cls.Id,
                            StartDate = yearStart,
                            EndDate = null,
                            RecordedAt = yearStartUtc,
                            RecordedByUserId = adminId,
                            Reason = "Ghi danh đầu năm học 2026-2027"
                        }
                    ]
                };
                db.Students.Add(student);
            }
            result[spec.Code] = student;
        }

        await db.SaveChangesAsync(ct);

        var parentLinks = new (ApplicationUser Parent, Student Child)[]
        {
            (phAn, result["HM-201"]),
            (phLinh, result["HM-202"]),
            (phChi, result["HM-203"]),
            (phKhang, result["HD-201"]),
            (phKhang, result["SC-201"]),
        };

        var childIds = parentLinks.Select(x => x.Child.Id).Distinct().ToArray();
        var existingLinks = await db.ParentStudents
            .Where(p => childIds.Contains(p.StudentId))
            .Select(p => new { p.UserId, p.StudentId })
            .ToListAsync(ct);

        foreach (var (parent, child) in parentLinks)
        {
            if (!existingLinks.Any(p => p.UserId == parent.Id && p.StudentId == child.Id))
                db.ParentStudents.Add(new ParentStudent { UserId = parent.Id, StudentId = child.Id });
        }

        return result;
    }

    private sealed record KitchenMasterData(
        Ingredient Pork,
        IngredientVersion PorkVersion,
        Ingredient Rice,
        IngredientVersion RiceVersion,
        IngredientSourceEntryVersion PorkSourceVersion,
        IngredientSourceEntryVersion RiceSourceVersion,
        RecipeVersion ChaoRecipeVersion,
        RecipeVersion ComThitRecipeVersion,
        RecipeVersion CanhRecipeVersion,
        RecipeVersion AltThitRimRecipeVersion);

    private static async Task<KitchenMasterData> EnsureKitchenMasterDataAsync(
        MealTraceDbContext db,
        DateTimeOffset yearStartUtc,
        DateOnly today,
        Guid adminId,
        Guid kitchenId,
        CancellationToken ct)
    {
        var (pork, porkVer) = await EnsureIngredientAsync(
            db,
            name: "Thịt nạc thăn",
            unit: "g",
            kcal: 143m,
            protein: 21m,
            fat: 6m,
            carb: 0m,
            edible: 1m,
            pricePerKg: 145000m,
            effectiveFrom: yearStartUtc,
            recordedAt: yearStartUtc,
            recordedBy: adminId,
            ct);

        var (rice, riceVer) = await EnsureIngredientAsync(
            db,
            name: "Gạo tẻ thơm",
            unit: "g",
            kcal: 345m,
            protein: 7.9m,
            fat: 1m,
            carb: 76m,
            edible: 1m,
            pricePerKg: 24000m,
            effectiveFrom: yearStartUtc,
            recordedAt: yearStartUtc,
            recordedBy: adminId,
            ct);

        var supplierRev = await db.SupplierRevisions
            .OrderByDescending(s => s.Version)
            .FirstOrDefaultAsync(s => s.Name == "HTX Thực phẩm Xanh Minh Tâm", ct);
        if (supplierRev is null)
        {
            var supplier = new Supplier { CreatedAt = yearStartUtc, CreatedByUserId = adminId };
            supplierRev = new SupplierRevision
            {
                SupplierId = supplier.Id,
                Version = 1,
                Name = "HTX Thực phẩm Xanh Minh Tâm",
                Contact = "02838123456",
                Reference = "VSATTP-2026-089",
                RecordedAt = yearStartUtc,
                RecordedByUserId = adminId
            };
            db.Suppliers.Add(supplier);
            db.SupplierRevisions.Add(supplierRev);
        }

        var sourceDate = today.AddDays(-2);
        var porkSourceVer = await EnsureSourceEntryAsync(
            db, pork.Id, supplierRev.Id, sourceDate, 500000m, "PNK-DEMO-THIT-01", "LOT-THIT-2026A", yearStartUtc, kitchenId, ct);
        var riceSourceVer = await EnsureSourceEntryAsync(
            db, rice.Id, supplierRev.Id, sourceDate, 500000m, "PNK-DEMO-GAO-01", "LOT-GAO-2026A", yearStartUtc, kitchenId, ct);

        var chaoVer = await EnsureRecipeAsync(
            db, "Cháo thịt bằm rau củ", yearStartUtc, adminId,
            [(porkVer.Id, 35m), (riceVer.Id, 45m)], ct);
        var comThitVer = await EnsureRecipeAsync(
            db, "Cơm thịt kho trứng", yearStartUtc, adminId,
            [(porkVer.Id, 65m), (riceVer.Id, 80m)], ct);
        var canhVer = await EnsureRecipeAsync(
            db, "Canh rau ngót thịt bằm", yearStartUtc, adminId,
            [(porkVer.Id, 25m)], ct);
        var altThitRimVer = await EnsureRecipeAsync(
            db, "Thịt rim mặn ngọt", yearStartUtc, adminId,
            [(porkVer.Id, 65m)], ct);

        return new KitchenMasterData(
            pork, porkVer, rice, riceVer,
            porkSourceVer, riceSourceVer,
            chaoVer, comThitVer, canhVer, altThitRimVer);
    }

    private static async Task<(Ingredient Ingredient, IngredientVersion Version)> EnsureIngredientAsync(
        MealTraceDbContext db,
        string name,
        string unit,
        decimal kcal,
        decimal protein,
        decimal fat,
        decimal carb,
        decimal edible,
        decimal pricePerKg,
        DateTimeOffset effectiveFrom,
        DateTimeOffset recordedAt,
        Guid recordedBy,
        CancellationToken ct)
    {
        var ingredient = await db.Ingredients
            .Include(i => i.Versions)
            .FirstOrDefaultAsync(i => i.Name == name && i.Unit == unit, ct);

        if (ingredient is null)
        {
            ingredient = new Ingredient { Name = name, Unit = unit };
            var version = new IngredientVersion
            {
                Ingredient = ingredient,
                Version = 1,
                EnergyKcalPer100G = kcal,
                ProteinGPer100G = protein,
                FatGPer100G = fat,
                CarbGPer100G = carb,
                EdibleFraction = edible,
                PricePerKg = pricePerKg,
                EffectiveFrom = effectiveFrom,
                RecordedAt = recordedAt,
                RecordedByUserId = recordedBy,
                Source = "Bảng thành phần dinh dưỡng Việt Nam (VDD)"
            };
            db.Ingredients.Add(ingredient);
            db.IngredientVersions.Add(version);
            return (ingredient, version);
        }

        var existingVersion = ingredient.Versions.OrderByDescending(v => v.Version).FirstOrDefault();
        if (existingVersion is null)
        {
            existingVersion = new IngredientVersion
            {
                IngredientId = ingredient.Id,
                Version = 1,
                EnergyKcalPer100G = kcal,
                ProteinGPer100G = protein,
                FatGPer100G = fat,
                CarbGPer100G = carb,
                EdibleFraction = edible,
                PricePerKg = pricePerKg,
                EffectiveFrom = effectiveFrom,
                RecordedAt = recordedAt,
                RecordedByUserId = recordedBy,
                Source = "Bảng thành phần dinh dưỡng Việt Nam (VDD)"
            };
            db.IngredientVersions.Add(existingVersion);
        }

        return (ingredient, existingVersion);
    }

    private static async Task<IngredientSourceEntryVersion> EnsureSourceEntryAsync(
        MealTraceDbContext db,
        Guid ingredientId,
        Guid supplierRevisionId,
        DateOnly referenceDate,
        decimal quantity,
        string deliveryRef,
        string lotRef,
        DateTimeOffset recordedAt,
        Guid recordedBy,
        CancellationToken ct)
    {
        var existing = await db.IngredientSourceEntryVersions
            .OrderByDescending(v => v.Version)
            .FirstOrDefaultAsync(v => v.DeliveryRef == deliveryRef, ct);
        if (existing is not null)
            return existing;

        var entry = new IngredientSourceEntry
        {
            IngredientId = ingredientId,
            CreatedAt = recordedAt,
            CreatedByUserId = recordedBy
        };
        var version = new IngredientSourceEntryVersion
        {
            SourceEntryId = entry.Id,
            Version = 1,
            SupplierRevisionId = supplierRevisionId,
            ReferenceDate = referenceDate,
            Quantity = quantity,
            Unit = "g",
            DeliveryRef = deliveryRef,
            LotRef = lotRef,
            RecordedAt = recordedAt,
            RecordedByUserId = recordedBy
        };
        db.IngredientSourceEntries.Add(entry);
        db.IngredientSourceEntryVersions.Add(version);
        return version;
    }

    private static async Task<RecipeVersion> EnsureRecipeAsync(
        MealTraceDbContext db,
        string name,
        DateTimeOffset recordedAt,
        Guid recordedBy,
        (Guid IngredientVersionId, decimal GramsPerPortion)[] lines,
        CancellationToken ct)
    {
        var recipe = await db.Recipes
            .Include(r => r.Versions)
            .FirstOrDefaultAsync(r => r.Name == name, ct);
        if (recipe is not null && recipe.Versions.Count > 0)
            return recipe.Versions.OrderByDescending(v => v.Version).First();

        if (recipe is null)
        {
            recipe = new Recipe { Name = name };
            db.Recipes.Add(recipe);
        }

        var version = new RecipeVersion
        {
            RecipeId = recipe.Id,
            Version = 1,
            RecordedAt = recordedAt,
            RecordedByUserId = recordedBy,
            ServingBasis = 1,
            RoundingKcalDecimals = 0,
            RoundingMacroDecimals = 1
        };
        db.RecipeVersions.Add(version);
        foreach (var (ingVerId, grams) in lines)
        {
            db.RecipeIngredients.Add(new RecipeIngredient
            {
                RecipeVersionId = version.Id,
                IngredientVersionId = ingVerId,
                GramsPerPortion = grams,
                Quantity = grams,
                Unit = "g",
                WeightBasis = "gross"
            });
        }
        return version;
    }

    private sealed record SeededMealDays(
        MealDay YesterdayLunch,
        MealDay TodayBreakfast,
        MealDay TodayLunch,
        MenuVersion YesterdayLunchMenuVersion,
        MenuVersion TodayBreakfastMenuVersion,
        MenuVersion TodayLunchMenuVersion);

    private static async Task<SeededMealDays> EnsureMealDaysAndMenusAsync(
        MealTraceDbContext db,
        INutritionService nutrition,
        KitchenMasterData master,
        DateOnly yesterday,
        DateOnly today,
        DateOnly tomorrow,
        DateOnly dayAfterTomorrow,
        Guid adminId,
        CancellationToken ct)
    {
        var publishedAtYesterday = VnAt(yesterday.AddDays(-2), 16, 0);
        var publishedAtToday = VnAt(yesterday.AddDays(-1), 16, 0);
        var publishedAtFuture = VnAt(yesterday, 16, 0);

        var yesterdayLunch = await EnsureMealDayAsync(db, yesterday, "Lunch", VnAt(yesterday, 7, 5), publishedAtYesterday, ct);
        var todayBreakfast = await EnsureMealDayAsync(db, today, "Breakfast", VnAt(yesterday, 21, 5), publishedAtToday, ct);
        var todayLunch = await EnsureMealDayAsync(db, today, "Lunch", VnAt(today, 7, 5), publishedAtToday, ct);

        var tomorrowBreakfast = await EnsureMealDayAsync(db, tomorrow, "Breakfast", null, publishedAtFuture, ct);
        var tomorrowLunch = await EnsureMealDayAsync(db, tomorrow, "Lunch", null, publishedAtFuture, ct);
        var tomorrowSnack = await EnsureMealDayAsync(db, tomorrow, "Snack", null, publishedAtFuture, ct);

        var dayAfterBreakfast = await EnsureMealDayAsync(db, dayAfterTomorrow, "Breakfast", null, publishedAtFuture, ct);
        var dayAfterLunch = await EnsureMealDayAsync(db, dayAfterTomorrow, "Lunch", null, publishedAtFuture, ct);
        var dayAfterSnack = await EnsureMealDayAsync(db, dayAfterTomorrow, "Snack", null, publishedAtFuture, ct);

        await db.SaveChangesAsync(ct);

        var recipeLookup = new Dictionary<Guid, (Guid RecipeId, string Name, int Version)>
        {
            [master.ChaoRecipeVersion.Id] = (master.ChaoRecipeVersion.RecipeId, "Cháo thịt bằm rau củ", master.ChaoRecipeVersion.Version),
            [master.ComThitRecipeVersion.Id] = (master.ComThitRecipeVersion.RecipeId, "Cơm thịt kho trứng", master.ComThitRecipeVersion.Version),
            [master.CanhRecipeVersion.Id] = (master.CanhRecipeVersion.RecipeId, "Canh rau ngót thịt bằm", master.CanhRecipeVersion.Version),
        };

        var nutritionCache = new Dictionary<Guid, NutritionResponse>();
        foreach (var (rvId, info) in recipeLookup)
        {
            nutritionCache[rvId] = await nutrition.CalculateAsync(info.RecipeId, info.Version, new NutritionQuery("pinned"), ct);
        }

        var yesterdayLunchMenu = await EnsurePublishedMenuAsync(
            db, yesterdayLunch, [master.ComThitRecipeVersion.Id, master.CanhRecipeVersion.Id], 60, publishedAtYesterday, adminId, recipeLookup, nutritionCache, ct);
        var todayBreakfastMenu = await EnsurePublishedMenuAsync(
            db, todayBreakfast, [master.ChaoRecipeVersion.Id], 65, publishedAtToday, adminId, recipeLookup, nutritionCache, ct);
        var todayLunchMenu = await EnsurePublishedMenuAsync(
            db, todayLunch, [master.ComThitRecipeVersion.Id, master.CanhRecipeVersion.Id], 60, publishedAtToday, adminId, recipeLookup, nutritionCache, ct);

        await EnsurePublishedMenuAsync(db, tomorrowBreakfast, [master.ChaoRecipeVersion.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);
        await EnsurePublishedMenuAsync(db, tomorrowLunch, [master.ComThitRecipeVersion.Id, master.CanhRecipeVersion.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);
        await EnsurePublishedMenuAsync(db, tomorrowSnack, [master.ChaoRecipeVersion.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);

        await EnsurePublishedMenuAsync(db, dayAfterBreakfast, [master.ChaoRecipeVersion.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);
        await EnsurePublishedMenuAsync(db, dayAfterLunch, [master.ComThitRecipeVersion.Id, master.CanhRecipeVersion.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);
        await EnsurePublishedMenuAsync(db, dayAfterSnack, [master.ChaoRecipeVersion.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);

        return new SeededMealDays(
            yesterdayLunch, todayBreakfast, todayLunch,
            yesterdayLunchMenu, todayBreakfastMenu, todayLunchMenu);
    }

    private static async Task<MealDay> EnsureMealDayAsync(
        MealTraceDbContext db,
        DateOnly date,
        string mealType,
        DateTimeOffset? settledAt,
        DateTimeOffset publishedAt,
        CancellationToken ct)
    {
        var day = await db.MealDays.FirstOrDefaultAsync(x => x.Date == date && x.MealType == mealType, ct);
        if (day is null)
        {
            day = new MealDay
            {
                Date = date,
                SchoolYear = DemoSchoolYear,
                MealType = mealType,
                CutoffAt = SchoolTime.Cutoff(date, mealType),
                SettledAt = settledAt,
                PublishedAt = publishedAt
            };
            db.MealDays.Add(day);
        }
        else
        {
            if (settledAt.HasValue && day.SettledAt is null) day.SettledAt = settledAt;
            if (day.PublishedAt is null) day.PublishedAt = publishedAt;
        }
        return day;
    }

    private static async Task<MenuVersion> EnsurePublishedMenuAsync(
        MealTraceDbContext db,
        MealDay day,
        Guid[] recipeVersionIds,
        int plannedPortions,
        DateTimeOffset at,
        Guid actorId,
        Dictionary<Guid, (Guid RecipeId, string Name, int Version)> recipeLookup,
        Dictionary<Guid, NutritionResponse> nutritionCache,
        CancellationToken ct)
    {
        var existingMenu = await db.Menus.AsNoTracking().FirstOrDefaultAsync(m => m.MealDayId == day.Id, ct);
        if (existingMenu is not null)
        {
            var existingVersion = await db.MenuVersions.AsNoTracking()
                .Where(mv => mv.MenuId == existingMenu.Id)
                .OrderByDescending(mv => mv.Version)
                .FirstAsync(ct);
            return existingVersion;
        }

        var menu = new Menu { MealDayId = day.Id, CreatedAt = at, CreatedByUserId = actorId };
        var menuVersion = new MenuVersion { MenuId = menu.Id, Version = 1, RecordedAt = at, RecordedByUserId = actorId };
        db.Menus.Add(menu);
        db.MenuVersions.Add(menuVersion);

        var dishPayloads = new List<MenuDishNutrition>();
        decimal kcal = 0m, protein = 0m, fat = 0m, carb = 0m;
        for (var i = 0; i < recipeVersionIds.Length; i++)
        {
            var rvId = recipeVersionIds[i];
            db.MenuItems.Add(new MenuItem
            {
                MenuVersionId = menuVersion.Id,
                RecipeVersionId = rvId,
                PlannedPortions = plannedPortions,
                SortOrder = i + 1
            });
            var info = recipeLookup[rvId];
            var calc = nutritionCache[rvId];
            foreach (var line in calc.Lines)
            {
                kcal += line.Contribution.Kcal;
                protein += line.Contribution.ProteinG;
                fat += line.Contribution.FatG ?? 0m;
                carb += line.Contribution.CarbG ?? 0m;
            }
            dishPayloads.Add(new MenuDishNutrition(rvId, info.RecipeId, info.Name, info.Version, plannedPortions, calc.PerServing, calc));
        }

        var rounding = RecipeService.DefaultRounding;
        var totals = new NutritionTotals(
            Math.Round(kcal, rounding.KcalDecimals, MidpointRounding.AwayFromZero),
            Math.Round(protein, rounding.ProteinDecimals, MidpointRounding.AwayFromZero),
            Math.Round(fat, rounding.ProteinDecimals, MidpointRounding.AwayFromZero),
            Math.Round(carb, rounding.ProteinDecimals, MidpointRounding.AwayFromZero));

        var payload = new MenuNutritionPayload(
            MenuService.AlgorithmVersion, rounding, dishPayloads, totals, null, "not_requested", null, []);
        var json = JsonSerializer.Serialize(payload, MenuSnapshotJsonOptions);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();

        db.MenuNutritionSnapshots.Add(new MenuNutritionSnapshot
        {
            MenuVersionId = menuVersion.Id,
            AlgorithmVersion = MenuService.AlgorithmVersion,
            AgeGroup = null,
            AgeComparisonStatus = payload.AgeComparisonStatus,
            PayloadJson = json,
            PayloadHash = hash,
            RecordedAt = at,
            RecordedByUserId = actorId
        });

        db.MenuTransitions.AddRange(
            new MenuTransition { MenuVersionId = menuVersion.Id, Sequence = 1, State = MenuStates.Draft, ActorUserId = actorId, At = at },
            new MenuTransition { MenuVersionId = menuVersion.Id, Sequence = 2, State = MenuStates.Submitted, ActorUserId = actorId, At = at.AddMinutes(1) },
            new MenuTransition { MenuVersionId = menuVersion.Id, Sequence = 3, State = MenuStates.Approved, ActorUserId = actorId, At = at.AddMinutes(2) },
            new MenuTransition { MenuVersionId = menuVersion.Id, Sequence = 4, State = MenuStates.Published, ActorUserId = actorId, At = at.AddMinutes(3) });

        return menuVersion;
    }

    private static async Task EnsureAbsencesAndExceptionsAsync(
        MealTraceDbContext db,
        Dictionary<string, Student> students,
        MealDay todayLunch,
        DateOnly yesterday,
        DateOnly today,
        Guid adminId,
        ApplicationUser gvMam,
        ApplicationUser phAn,
        ApplicationUser phLinh,
        ApplicationUser phChi,
        CancellationToken ct)
    {
        var specs = new (Student Student, Guid ReporterId, DateOnly From, DateOnly To, DateTimeOffset ReportedAt, string Reason)[]
        {
            // Yesterday (Lá 1 = 21 - 1 = 20)
            (students["SC-202"], adminId, yesterday, yesterday, VnAt(yesterday.AddDays(-1), 19, 0), "Bé đi khám sức khỏe định kỳ"),
            // Today - Mầm 1: HM-201 timely (yesterday 19:30), HM-202 late Breakfast / timely Lunch (today 06:30), HM-203 timely multi-day
            (students["HM-201"], phAn.Id, today, today, VnAt(yesterday, 19, 30), "Bé ho nhẹ, gia đình xin nghỉ ăn sáng"),
            (students["HM-202"], phLinh.Id, today, today, VnAt(today, 6, 30), "Gia đình nhắn cô lúc 6h30 bé nghỉ học hôm nay"),
            (students["HM-203"], phChi.Id, today, today.AddDays(3), VnAt(yesterday, 18, 0), "Gia đình về quê thăm ông bà 4 ngày"),
            // Today - Chồi 1: 3 timely for Breakfast (24 - 3 = 21) + 1 reported at 06:40 (late Breakfast -> amended, timely Lunch -> 24 - 4 = 20)
            (students["HD-202"], adminId, today, today, VnAt(yesterday, 18, 30), "Bé nghỉ ốm có xin phép cô"),
            (students["HD-203"], adminId, today, today, VnAt(yesterday, 18, 30), "Bé nghỉ việc gia đình"),
            (students["HD-207"], adminId, today, today, VnAt(yesterday, 18, 30), "Bé đi khám nha khoa buổi sáng"),
            (students["HD-204"], adminId, today, today, VnAt(today, 6, 40), "Phụ huynh báo bé sốt nhẹ lúc 06h40"),
            // Today - Lá 1: 1 timely (21 - 1 = 20)
            (students["SC-202"], adminId, today, today, VnAt(yesterday, 18, 45), "Phụ huynh báo nghỉ đúng hạn"),
        };

        var studentIds = specs.Select(s => s.Student.Id).Distinct().ToArray();
        var existingAbsences = await db.MealAbsences.AsNoTracking()
            .Where(a => studentIds.Contains(a.StudentId) && a.CancelledAt == null)
            .Select(a => new { a.StudentId, a.FromDate, a.ToDate })
            .ToListAsync(ct);

        foreach (var spec in specs)
        {
            if (!existingAbsences.Any(a => a.StudentId == spec.Student.Id && a.FromDate <= spec.To && a.ToDate >= spec.From))
            {
                db.MealAbsences.Add(new MealAbsence
                {
                    StudentId = spec.Student.Id,
                    ReportedByUserId = spec.ReporterId,
                    SchoolYear = DemoSchoolYear,
                    FromDate = spec.From,
                    ToDate = spec.To,
                    Reason = spec.Reason,
                    ReportedAt = spec.ReportedAt
                });
            }
        }

        // HM-201 came to school in the morning: restore Lunch portion before 07:00 cutoff so Mầm 1 today Lunch stays 20/20/20.
        var hm201 = students["HM-201"];
        if (!await db.MealRegistrations.AnyAsync(r => r.MealDayId == todayLunch.Id && r.StudentId == hm201.Id && r.Sequence == 1, ct))
        {
            db.MealRegistrations.Add(new MealRegistration
            {
                MealDayId = todayLunch.Id,
                StudentId = hm201.Id,
                Sequence = 1,
                WillEat = true,
                RecordedByUserId = gvMam.Id,
                RecordedByName = gvMam.FullName,
                RecordedAt = VnAt(today, 6, 50),
                Reason = "Phụ huynh đưa trẻ đi học lại trước giờ chốt bữa trưa"
            });
        }
    }

    private static async Task EnsureSettlementsAmendmentsLocksServingsAndAttendanceAsync(
        MealTraceDbContext db,
        MealDecisionService mealDecisions,
        KitchenMasterData master,
        SeededMealDays days,
        SchoolClass mam1,
        SchoolClass choi1,
        SchoolClass la1,
        Dictionary<string, Student> students,
        DateOnly yesterday,
        DateOnly today,
        ApplicationUser admin,
        ApplicationUser gvMam,
        ApplicationUser gvChoi,
        ApplicationUser gvLa,
        ApplicationUser kitchen,
        CancellationToken ct)
    {
        // 1. Ensure initial v1 settlements for Yesterday Lunch, Today Breakfast, Today Lunch
        await EnsureInitialSettlementsAsync(db, mealDecisions, days.YesterdayLunch, VnAt(yesterday, 7, 5), admin.Id.ToString(), ct);
        await EnsureInitialSettlementsAsync(db, mealDecisions, days.TodayBreakfast, VnAt(yesterday, 21, 5), admin.Id.ToString(), ct);
        await EnsureInitialSettlementsAsync(db, mealDecisions, days.TodayLunch, VnAt(today, 7, 5), admin.Id.ToString(), ct);
        await db.SaveChangesAsync(ct);

        // 2. Today Breakfast amendments & v2 for Chồi 1
        await EnsureTodayBreakfastAmendmentsAsync(
            db, days.TodayBreakfast, mam1, choi1, students, today, admin, gvMam, gvChoi, kitchen, ct);
        await db.SaveChangesAsync(ct);

        // 3. Kitchen acknowledgements (exact SHA-256 of latest class settlements per MealDay)
        await EnsureKitchenAcknowledgementAsync(
            db, days.YesterdayLunch, kitchen, VnAt(yesterday, 7, 20), "Bếp đã tiếp nhận bản chốt bữa trưa hôm qua.", ct);
        await EnsureKitchenAcknowledgementAsync(
            db, days.TodayBreakfast, kitchen, VnAt(today, 6, 40), "Bếp đã xác nhận bản chốt mới nhất (đã cập nhật Chồi 1 v2).", ct);
        await EnsureKitchenAcknowledgementAsync(
            db, days.TodayLunch, kitchen, VnAt(today, 7, 15), "Bếp đã tiếp nhận đủ 60 suất trưa (20/20/20).", ct);
        await db.SaveChangesAsync(ct);

        // 4. KitchenPreparationLock ONLY on Mầm 1 for Today Breakfast
        var todayBreakfastToken = await ComputeSnapshotTokenAsync(db, days.TodayBreakfast.Id, ct);
        var mam1BreakfastSettlement = await db.PortionSettlements.AsNoTracking()
            .Where(s => s.MealDayId == days.TodayBreakfast.Id && s.ClassId == mam1.Id)
            .OrderByDescending(s => s.Version)
            .FirstAsync(ct);
        if (!await db.KitchenPreparationLocks.AnyAsync(l => l.MealDayId == days.TodayBreakfast.Id && l.ClassId == mam1.Id, ct))
        {
            db.KitchenPreparationLocks.Add(new KitchenPreparationLock
            {
                MealDayId = days.TodayBreakfast.Id,
                ClassId = mam1.Id,
                SettlementId = mam1BreakfastSettlement.Id,
                SnapshotToken = todayBreakfastToken,
                LockedAt = VnAt(today, 6, 45),
                LockedByUserId = kitchen.Id,
                LockedByName = kitchen.FullName,
                Note = "Bếp đã bắt đầu chế biến bữa sáng cho lớp Mầm 1 - Hoa Mai"
            });
        }

        // 5. Servings v1 for Lá 1 on Today Breakfast (20/19) & Yesterday Lunch (20/20)
        await EnsureLa1ServingAsync(
            db, days.TodayBreakfast, days.TodayBreakfastMenuVersion.Id, la1.Id, todayBreakfastToken,
            VnAt(today, 7, 35), kitchen.Id.ToString(),
            cookedPortions: 20, mealServedPortions: 19,
            varianceReason: "1 trẻ về sớm sau khi chia khẩu phần",
            dishes:
            [
                (master.ChaoRecipeVersion.Id, 19, 20,
                    [(master.Pork.Id, master.PorkVersion.Id, master.PorkSourceVersion.Id, 700m),
                     (master.Rice.Id, master.RiceVersion.Id, master.RiceSourceVersion.Id, 900m)])
            ],
            ct);

        var yesterdayLunchToken = await ComputeSnapshotTokenAsync(db, days.YesterdayLunch.Id, ct);
        await EnsureLa1ServingAsync(
            db, days.YesterdayLunch, days.YesterdayLunchMenuVersion.Id, la1.Id, yesterdayLunchToken,
            VnAt(yesterday, 11, 30), kitchen.Id.ToString(),
            cookedPortions: 20, mealServedPortions: 20,
            varianceReason: null,
            dishes:
            [
                (master.ComThitRecipeVersion.Id, 20, 20,
                    [(master.Pork.Id, master.PorkVersion.Id, master.PorkSourceVersion.Id, 1300m),
                     (master.Rice.Id, master.RiceVersion.Id, master.RiceSourceVersion.Id, 1600m)]),
                (master.CanhRecipeVersion.Id, 20, 20,
                    [(master.Pork.Id, master.PorkVersion.Id, master.PorkSourceVersion.Id, 500m)])
            ],
            ct);

        // 6. Teacher Attendance on Today across all 3 classes
        await EnsureTodayAttendanceAsync(db, mam1, choi1, la1, students, today, gvMam, gvChoi, gvLa, ct);
    }

    private static async Task EnsureInitialSettlementsAsync(
        MealTraceDbContext db,
        MealDecisionService mealDecisions,
        MealDay day,
        DateTimeOffset settledAt,
        string actor,
        CancellationToken ct)
    {
        var existingClassIds = await db.PortionSettlements.AsNoTracking()
            .Where(s => s.MealDayId == day.Id && s.ClassId != null)
            .Select(s => s.ClassId!.Value)
            .Distinct()
            .ToListAsync(ct);

        if (existingClassIds.Count >= 3)
            return;

        var decisions = await mealDecisions.ReadAsync(day, settledAt, ct: ct);
        var snapshots = PortionService.CreateSnapshots(day, decisions, actor, settledAt);
        foreach (var snapshot in snapshots)
        {
            if (snapshot.ClassId.HasValue && !existingClassIds.Contains(snapshot.ClassId.Value))
                db.PortionSettlements.Add(snapshot);
        }
    }

    private static async Task EnsureTodayBreakfastAmendmentsAsync(
        MealTraceDbContext db,
        MealDay todayBreakfast,
        SchoolClass mam1,
        SchoolClass choi1,
        Dictionary<string, Student> students,
        DateOnly today,
        ApplicationUser admin,
        ApplicationUser gvMam,
        ApplicationUser gvChoi,
        ApplicationUser kitchen,
        CancellationToken ct)
    {
        var mam1V1 = await db.PortionSettlements.AsNoTracking()
            .Include(s => s.Students)
            .Include(s => s.Decisions)
            .AsSplitQuery()
            .SingleAsync(s => s.MealDayId == todayBreakfast.Id && s.ClassId == mam1.Id && s.Version == 1, ct);

        var hm205 = students["HM-205"];
        if (!await db.PortionAmendments.AnyAsync(a => a.BaseSettlementId == mam1V1.Id && a.StudentId == hm205.Id, ct))
        {
            var enrollmentId = mam1V1.Decisions.FirstOrDefault(d => d.StudentId == hm205.Id)?.EnrollmentId;
            var rejected = new PortionAmendment
            {
                BaseSettlementId = mam1V1.Id,
                StudentId = hm205.Id,
                StudentName = hm205.FullName,
                StudentCode = hm205.StudentCode,
                EnrollmentId = enrollmentId,
                WasEating = true,
                WillEat = false,
                Quantity = 1,
                IsQuantityOnly = false,
                Students = [new PortionAmendmentStudent { StudentId = hm205.Id, StudentName = hm205.FullName, StudentCode = hm205.StudentCode, EnrollmentId = enrollmentId }],
                Reason = "Nhầm danh sách bé xin nghỉ ăn sáng",
                RequestedBy = gvMam.Id,
                RequestedByName = gvMam.FullName,
                RequestedAt = VnAt(today, 6, 15)
            };
            rejected.Resolution = new PortionAmendmentResolution
            {
                AmendmentId = rejected.Id,
                Approved = false,
                Outcome = PortionAmendmentResolution.Outcomes.Rejected,
                AppliedSettlementId = null,
                Reason = "Phụ huynh xác nhận lại trẻ vẫn ăn sáng",
                ReviewedBy = admin.Id,
                ReviewedByName = admin.FullName,
                ReviewedAt = VnAt(today, 6, 25)
            };
            db.PortionAmendments.Add(rejected);
        }

        var hm202 = students["HM-202"];
        if (!await db.PortionAmendments.AnyAsync(a => a.BaseSettlementId == mam1V1.Id && a.StudentId == hm202.Id, ct))
        {
            var enrollmentId = mam1V1.Decisions.FirstOrDefault(d => d.StudentId == hm202.Id)?.EnrollmentId;
            var expired = new PortionAmendment
            {
                BaseSettlementId = mam1V1.Id,
                StudentId = hm202.Id,
                StudentName = hm202.FullName,
                StudentCode = hm202.StudentCode,
                EnrollmentId = enrollmentId,
                WasEating = true,
                WillEat = false,
                Quantity = 1,
                IsQuantityOnly = false,
                Students = [new PortionAmendmentStudent { StudentId = hm202.Id, StudentName = hm202.FullName, StudentCode = hm202.StudentCode, EnrollmentId = enrollmentId }],
                Reason = "Đề xuất giảm 1 suất cho bé vắng báo trễ lúc 06:30",
                RequestedBy = gvMam.Id,
                RequestedByName = gvMam.FullName,
                RequestedAt = VnAt(today, 6, 35)
            };
            expired.Resolution = new PortionAmendmentResolution
            {
                AmendmentId = expired.Id,
                Approved = false,
                Outcome = PortionAmendmentResolution.Outcomes.Expired,
                AppliedSettlementId = null,
                Reason = "Hệ thống tự đóng: Bếp đã chốt xuất nấu trên bản suất hiện hành.",
                ReviewedBy = kitchen.Id,
                ReviewedByName = kitchen.FullName,
                ReviewedAt = VnAt(today, 6, 45)
            };
            db.PortionAmendments.Add(expired);
        }

        var choiV1 = await db.PortionSettlements.AsNoTracking()
            .Include(s => s.Students)
            .Include(s => s.Decisions)
            .AsSplitQuery()
            .SingleAsync(s => s.MealDayId == todayBreakfast.Id && s.ClassId == choi1.Id && s.Version == 1, ct);

        var choiV2 = await db.PortionSettlements.AsNoTracking()
            .Include(s => s.Students)
            .Include(s => s.Decisions)
            .AsSplitQuery()
            .FirstOrDefaultAsync(s => s.MealDayId == todayBreakfast.Id && s.ClassId == choi1.Id && s.Version == 2, ct);

        var hd204 = students["HD-204"];
        if (choiV2 is null && !await db.PortionAmendments.AnyAsync(a => a.BaseSettlementId == choiV1.Id && a.StudentId == hd204.Id, ct))
        {
            var enrollmentId = choiV1.Decisions.FirstOrDefault(d => d.StudentId == hd204.Id)?.EnrollmentId;
            var approvedAt = VnAt(today, 6, 20);
            var approvedAmendment = new PortionAmendment
            {
                BaseSettlementId = choiV1.Id,
                StudentId = hd204.Id,
                StudentName = hd204.FullName,
                StudentCode = hd204.StudentCode,
                EnrollmentId = enrollmentId,
                WasEating = true,
                WillEat = false,
                Quantity = 1,
                IsQuantityOnly = false,
                Students = [new PortionAmendmentStudent { StudentId = hd204.Id, StudentName = hd204.FullName, StudentCode = hd204.StudentCode, EnrollmentId = enrollmentId }],
                Reason = "Phụ huynh báo bé ốm đột xuất, đề nghị giảm 1 suất sáng",
                RequestedBy = gvChoi.Id,
                RequestedByName = gvChoi.FullName,
                RequestedAt = VnAt(today, 6, 10)
            };

            var sourceDecision = choiV1.Decisions.FirstOrDefault(d => d.StudentId == hd204.Id);
            choiV2 = new PortionSettlement
            {
                MealDayId = todayBreakfast.Id,
                ClassId = choi1.Id,
                ClassName = choi1.Name,
                Version = 2,
                Count = choiV1.Count - 1,
                KitchenAdjustment = choiV1.KitchenAdjustment,
                CutoffAt = choiV1.CutoffAt,
                SettledAt = approvedAt,
                SettledBy = admin.Id.ToString(),
                Reason = "Duyệt giảm 1 suất cho bé Lê Phương Thảo nghỉ ốm có xác nhận",
                SupersedesId = choiV1.Id,
                Students = choiV1.Students
                    .Where(s => s.StudentId != hd204.Id)
                    .Select(s => new SettlementStudent { StudentId = s.StudentId, StudentName = s.StudentName })
                    .ToList(),
                Decisions = choiV1.Decisions
                    .Where(d => d.StudentId != hd204.Id)
                    .Select(d => new SettlementDecision
                    {
                        StudentId = d.StudentId,
                        StudentName = d.StudentName,
                        StudentCode = d.StudentCode,
                        WillEat = d.WillEat,
                        EnrollmentId = d.EnrollmentId,
                        AbsenceId = d.AbsenceId,
                        ExceptionId = d.ExceptionId,
                        AmendmentId = d.AmendmentId,
                        Source = d.Source
                    })
                    .ToList()
            };
            choiV2.Decisions.Add(new SettlementDecision
            {
                StudentId = hd204.Id,
                StudentName = hd204.FullName,
                StudentCode = hd204.StudentCode,
                WillEat = false,
                EnrollmentId = enrollmentId,
                AbsenceId = sourceDecision?.AbsenceId,
                ExceptionId = sourceDecision?.ExceptionId,
                AmendmentId = approvedAmendment.Id,
                Source = "APPROVED_AMENDMENT"
            });

            approvedAmendment.Resolution = new PortionAmendmentResolution
            {
                AmendmentId = approvedAmendment.Id,
                Approved = true,
                Outcome = PortionAmendmentResolution.Outcomes.Approved,
                AppliedSettlement = choiV2,
                Reason = "Duyệt giảm 1 suất cho bé Lê Phương Thảo nghỉ ốm có xác nhận",
                ReviewedBy = admin.Id,
                ReviewedByName = admin.FullName,
                ReviewedAt = approvedAt
            };

            db.PortionSettlements.Add(choiV2);
            db.PortionAmendments.Add(approvedAmendment);
        }

        if (choiV2 is not null)
        {
            var hd205 = students["HD-205"];
            if (!await db.PortionAmendments.AnyAsync(a => a.BaseSettlementId == choiV2.Id && a.StudentId == hd205.Id, ct))
            {
                var enrollmentId = choiV2.Decisions.FirstOrDefault(d => d.StudentId == hd205.Id)?.EnrollmentId;
                db.PortionAmendments.Add(new PortionAmendment
                {
                    BaseSettlementId = choiV2.Id,
                    StudentId = hd205.Id,
                    StudentName = hd205.FullName,
                    StudentCode = hd205.StudentCode,
                    EnrollmentId = enrollmentId,
                    WasEating = true,
                    WillEat = false,
                    Quantity = 1,
                    IsQuantityOnly = false,
                    Students = [new PortionAmendmentStudent { StudentId = hd205.Id, StudentName = hd205.FullName, StudentCode = hd205.StudentCode, EnrollmentId = enrollmentId }],
                    Reason = "Phụ huynh xin cho bé nghỉ nửa buổi sáng, chờ Admin duyệt giảm suất",
                    RequestedBy = gvChoi.Id,
                    RequestedByName = gvChoi.FullName,
                    RequestedAt = VnAt(today, 7, 5)
                });
            }
        }
    }

    private static async Task<string> ComputeSnapshotTokenAsync(MealTraceDbContext db, Guid mealDayId, CancellationToken ct)
    {
        var settlements = await db.PortionSettlements.AsNoTracking()
            .Where(s => s.MealDayId == mealDayId && s.ClassId != null)
            .Select(s => new { ClassId = s.ClassId!.Value, s.Id, s.Version })
            .ToListAsync(ct);

        var latestIds = settlements
            .GroupBy(s => s.ClassId)
            .OrderBy(g => g.Key)
            .Select(g => g.OrderByDescending(x => x.Version).First().Id.ToString("N"));

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{mealDayId:N}:{string.Join(":", latestIds)}")));
    }

    private static async Task EnsureKitchenAcknowledgementAsync(
        MealTraceDbContext db,
        MealDay day,
        ApplicationUser kitchen,
        DateTimeOffset acknowledgedAt,
        string note,
        CancellationToken ct)
    {
        var settlements = await db.PortionSettlements.AsNoTracking()
            .Where(s => s.MealDayId == day.Id && s.ClassId != null)
            .Select(s => new { ClassId = s.ClassId!.Value, s.Id, s.Version, s.Count })
            .ToListAsync(ct);

        var latestPerClass = settlements
            .GroupBy(s => s.ClassId)
            .OrderBy(g => g.Key)
            .Select(g => g.OrderByDescending(x => x.Version).First())
            .ToList();

        var token = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes($"{day.Id:N}:{string.Join(":", latestPerClass.Select(x => x.Id.ToString("N")))}")));

        var ackBy = kitchen.Id.ToString();
        if (await db.SettlementAcknowledgements.AnyAsync(a => a.MealDayId == day.Id && a.AcknowledgedBy == ackBy && a.SnapshotToken == token, ct))
            return;

        db.SettlementAcknowledgements.Add(new SettlementAcknowledgement
        {
            MealDayId = day.Id,
            AcknowledgedAt = acknowledgedAt,
            AcknowledgedBy = ackBy,
            AcknowledgedByName = kitchen.FullName,
            PortionsCount = latestPerClass.Sum(x => x.Count),
            SnapshotToken = token,
            Note = note
        });
    }

    private static async Task EnsureLa1ServingAsync(
        MealTraceDbContext db,
        MealDay day,
        Guid menuVersionId,
        Guid la1ClassId,
        string snapshotToken,
        DateTimeOffset recordedAt,
        string responsibleStaffId,
        int cookedPortions,
        int mealServedPortions,
        string? varianceReason,
        (Guid RecipeVersionId, int ServedPortions, int DishCookedPortions, (Guid IngredientId, Guid NutrientVersionId, Guid SourceVersionId, decimal Grams)[] Uses)[] dishes,
        CancellationToken ct)
    {
        if (await db.Servings.AnyAsync(s => s.MealDayId == day.Id && s.ClassId == la1ClassId, ct))
            return;

        var settlement = await db.PortionSettlements.AsNoTracking()
            .Where(s => s.MealDayId == day.Id && s.ClassId == la1ClassId)
            .OrderByDescending(s => s.Version)
            .FirstAsync(ct);

        var serving = new Serving
        {
            MealDayId = day.Id,
            ClassId = la1ClassId,
            CreatedAt = recordedAt
        };
        var version = new ServingVersion
        {
            Serving = serving,
            Version = 1,
            MenuVersionId = menuVersionId,
            SettlementId = settlement.Id,
            SnapshotToken = snapshotToken,
            RecordedAt = recordedAt,
            ResponsibleStaffId = responsibleStaffId,
            CookedPortions = cookedPortions,
            MealServedPortions = mealServedPortions,
            VarianceReason = varianceReason
        };

        foreach (var dishSpec in dishes)
        {
            var dish = new ServedDish
            {
                ServingVersion = version,
                PlannedRecipeVersionId = dishSpec.RecipeVersionId,
                ActualRecipeVersionId = dishSpec.RecipeVersionId,
                ServedPortions = dishSpec.ServedPortions,
                DishCookedPortions = dishSpec.DishCookedPortions
            };

            foreach (var (ingredientId, nutrientVerId, sourceVerId, grams) in dishSpec.Uses)
            {
                var use = new IngredientUse
                {
                    ServedDish = dish,
                    IngredientId = ingredientId,
                    NutrientVersionId = nutrientVerId,
                    Quantity = grams,
                    Unit = "g",
                    WeightBasis = "gross"
                };
                use.Allocations.Add(new SourceAllocation
                {
                    IngredientUse = use,
                    SourceEntryVersionId = sourceVerId,
                    Quantity = grams,
                    Unit = "g"
                });
                dish.IngredientUses.Add(use);
            }

            version.Dishes.Add(dish);
        }

        serving.Versions.Add(version);
        db.Servings.Add(serving);
    }

    private static async Task EnsureTodayAttendanceAsync(
        MealTraceDbContext db,
        SchoolClass mam1,
        SchoolClass choi1,
        SchoolClass la1,
        Dictionary<string, Student> students,
        DateOnly today,
        ApplicationUser gvMam,
        ApplicationUser gvChoi,
        ApplicationUser gvLa,
        CancellationToken ct)
    {
        var markedAt = VnAt(today, 7, 30);

        await EnsureClassAttendanceAsync(db, mam1.Id, today, gvMam.Id, markedAt, Mam1Roster.Select(spec =>
        {
            var student = students[spec.Code];
            return spec.Code switch
            {
                "HM-201" => (student.Id, "PRESENT", (string?)"Phụ huynh đưa trẻ đi học lại buổi sáng"),
                "HM-202" => (student.Id, "ABSENT", (string?)"Gia đình nhắn cô lúc 6h30"),
                "HM-203" => (student.Id, "ABSENT", (string?)"Nghỉ phép đã báo trước"),
                "HM-204" => (student.Id, "ABSENT", (string?)"Vắng không phép sáng nay"),
                "HM-206" => (student.Id, "LATE", (string?)"Trẻ đến lớp muộn 10 phút"),
                _ => (student.Id, "PRESENT", (string?)null)
            };
        }), ct);

        await EnsureClassAttendanceAsync(db, choi1.Id, today, gvChoi.Id, markedAt, Choi1Roster.Select(spec =>
        {
            var student = students[spec.Code];
            return spec.Code switch
            {
                "HD-202" or "HD-203" or "HD-207" or "HD-204" => (student.Id, "ABSENT", (string?)"Nghỉ học có báo cô"),
                "HD-205" => (student.Id, "ABSENT", (string?)"Xin nghỉ nửa buổi, đã gửi phiếu đề xuất giảm suất"),
                _ => (student.Id, "PRESENT", (string?)null)
            };
        }), ct);

        await EnsureClassAttendanceAsync(db, la1.Id, today, gvLa.Id, markedAt, La1Roster.Select(spec =>
        {
            var student = students[spec.Code];
            return spec.Code == "SC-202"
                ? (student.Id, "ABSENT", (string?)"Phụ huynh báo nghỉ đúng hạn")
                : (student.Id, "PRESENT", (string?)null);
        }), ct);
    }

    private static async Task EnsureClassAttendanceAsync(
        MealTraceDbContext db,
        Guid classId,
        DateOnly date,
        Guid teacherId,
        DateTimeOffset markedAt,
        IEnumerable<(Guid StudentId, string Status, string? Note)> records,
        CancellationToken ct)
    {
        var existingStudentIds = (await db.StudentAttendanceRecords.AsNoTracking()
            .Where(r => r.ClassId == classId && r.AttendanceDate == date)
            .Select(r => r.StudentId)
            .ToListAsync(ct))
            .ToHashSet();

        foreach (var (studentId, status, note) in records)
        {
            if (existingStudentIds.Contains(studentId))
                continue;

            db.StudentAttendanceRecords.Add(new StudentAttendanceRecord
            {
                ClassId = classId,
                StudentId = studentId,
                AttendanceDate = date,
                Status = status,
                Note = note,
                MarkedByUserId = teacherId,
                MarkedAt = markedAt
            });
        }
    }

    private static async Task EnsureApprovedYesterdayReportAsync(
        MealTraceDbContext db,
        IMonthlyReportRepository monthlyReports,
        DateOnly yesterday,
        Guid la1ClassId,
        Guid adminId,
        CancellationToken ct)
    {
        var scope = ReportDraftService.NormalizeScope(new ReportDraftRequest(yesterday, yesterday, [la1ClassId], ["Lunch"]));
        var scopeHash = MonthlyReportCalculator.Hash(MonthlyReportCalculator.CanonicalJson(scope));
        if (await db.MonthlyReports.AsNoTracking().AnyAsync(r => r.ScopeHash == scopeHash && r.State == "APPROVED", ct))
            return;

        var actor = adminId.ToString();
        var draft = await monthlyReports.CreateAsync(
            new MonthlyReportCreateRequest(yesterday, yesterday, [la1ClassId], ["Lunch"], Guid.NewGuid()),
            actor,
            ct);

        await monthlyReports.ApproveAsync(
            draft.Id,
            new MonthlyReportApproveRequest(draft.Version, draft.InputsHash, "Duyệt báo cáo bữa trưa lớp Lá 1 ngày hôm qua (dữ liệu mẫu khóa kỳ WF-03/04)"),
            actor,
            ct);
    }

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException($"Không thể {operation}: {string.Join("; ", result.Errors.Select(x => x.Description))}");
    }
}
