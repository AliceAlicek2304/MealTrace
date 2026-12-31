using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MealTrace.Application.Abstractions;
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
    public const string InspectorEmail = "thanhtra@demo.mealtrace.local";

    private static readonly JsonSerializerOptions MenuSnapshotJsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    private static readonly string[] LocalHosts = ["localhost", "127.0.0.1", "::1"];

    private sealed record DemoAccountSpec(string? Role, string Email, string FullName, string PhoneNumber);
    private sealed record StudentSeedSpec(string Code, string FullName, DateOnly DateOfBirth, string Gender);

    private static readonly DemoAccountSpec[] AccountSpecs =
    [
        new(RoleNames.Admin, "admin.wf0304@demo.mealtrace.local", "Nguyễn Minh Quân", "0911000001"),
        new(RoleNames.Teacher, "gv.mam@demo.mealtrace.local", "Trần Thị Thu Hà", "0911000002"),
        new(RoleNames.Teacher, "gv.choi@demo.mealtrace.local", "Lê Thị Ngọc Lan", "0911000003"),
        new(RoleNames.Teacher, "gv.la@demo.mealtrace.local", "Phạm Thị Thanh Tâm", "0911000004"),
        new(RoleNames.KitchenStaff, "bep.wf0304@demo.mealtrace.local", "Vũ Thị Hồng Hạnh", "0911000005"),
        new(null, InspectorEmail, "Đoàn Thanh Tra Sở GD", "0911000006"),
        new(RoleNames.Parent, "ph.an@demo.mealtrace.local", "Nguyễn Văn Hùng", "0911000011"),
        new(RoleNames.Parent, "ph.linh@demo.mealtrace.local", "Lê Thị Mai Anh", "0911000012"),
        new(RoleNames.Parent, "ph.khang@demo.mealtrace.local", "Phạm Quốc Dũng", "0911000013"),
        new(RoleNames.Parent, "ph.chi@demo.mealtrace.local", "Hoàng Thị Thanh Vân", "0911000014"),
        new(RoleNames.Parent, "ph.moi@demo.mealtrace.local", "Trần Văn Bình", "0911000015"),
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

    internal sealed record DemoPhotoSlotStatus(
        string SlotKey,
        string Source,
        string? FilePath,
        string ContentType,
        string ServedSha256,
        bool IsFallback1x1);

    internal sealed record DemoPhotosSeedReport(
        string? ConfiguredDirectory,
        bool DirectoryExists,
        bool PresentationReady,
        bool UsedExistingFallbackInDb,
        IReadOnlyList<DemoPhotoSlotStatus> Slots,
        IReadOnlyList<string> MissingSlots);

    internal sealed record DemoSeedResult(
        string SchoolYear,
        DateOnly Today,
        Guid Mam1Id,
        Guid Choi1Id,
        Guid La1Id,
        Guid TodayBreakfastId,
        Guid TodayLunchId,
        Guid TodaySnackId,
        IReadOnlyList<string> SampleCodes,
        Guid La1ApprovedReportId,
        Guid La1RecomputedArtifactId,
        Guid Choi1IncompleteDraftId,
        DemoPhotosSeedReport Photos);

    private sealed record DemoPhotoSlotSpec(
        string SlotKey,
        string EntityLabel,
        string Subdirectory,
        byte FallbackR,
        byte FallbackG,
        byte FallbackB);

    private sealed record ResolvedDemoPhotoInput(
        DemoPhotoSlotSpec Spec,
        SanitizedPhotoMedia Media,
        bool FromConfiguredFile,
        string? ResolvedFilePath);

    private static readonly DemoPhotoSlotSpec[] PhotoSlotSpecs =
    [
        new("sample-active", "FoodSamplePhoto DEMO0001 (active, Lá 1)", "food-samples", 0x22, 0x8B, 0x22),
        new("sample-disposed", "FoodSamplePhoto DEMO0002 (disposed, Mầm 1)", "food-samples", 0xDC, 0x50, 0x20),
        new("serving-tray", "ServingPhoto APPROVED (khay mẫu Lá 1)", "serving-photos", 0x1E, 0x64, 0xC8),
    ];

    private static readonly Lazy<HashSet<string>> FallbackServedHashes = new(() =>
    {
        var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var spec in PhotoSlotSpecs)
        {
            var sanitized = PhotoMediaSanitizer.SanitizeAndValidate(
                BuildMinimalValidPng(spec.FallbackR, spec.FallbackG, spec.FallbackB),
                "image/png");
            hashes.Add(sanitized.ServedSha256);
        }
        return hashes;
    });

    public static async Task SeedAsync(IServiceProvider services, CancellationToken ct = default) =>
        _ = await SeedInternalAsync(services, requireDemoOrLocalDatabase: true, applyMigrations: true, emitSummary: true, ct);

    internal static async Task SeedForIntegrationTestAsync(
        IServiceProvider services,
        bool applyMigrations = false,
        CancellationToken ct = default) =>
        _ = await SeedInternalAsync(services, requireDemoOrLocalDatabase: false, applyMigrations: applyMigrations, emitSummary: false, ct);

    internal static Task<DemoSeedResult> SeedForIntegrationTestWithResultAsync(
        IServiceProvider services,
        bool applyMigrations = false,
        bool emitSummary = false,
        CancellationToken ct = default) =>
        SeedInternalAsync(services, requireDemoOrLocalDatabase: false, applyMigrations: applyMigrations, emitSummary: emitSummary, ct);

    private static async Task<DemoSeedResult> SeedInternalAsync(
        IServiceProvider services,
        bool requireDemoOrLocalDatabase,
        bool applyMigrations,
        bool emitSummary,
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
        var photoStorage = sp.GetRequiredService<IPhotoStorage>();

        var today = SchoolTime.Today(clock.GetUtcNow());
        var yesterday = today.AddDays(-1);
        var monthStart = today.AddDays(-30);
        var choiDraftStart = today.AddDays(-7);
        var demoPhotosDir = configuration["Seed:DemoPhotosDir"]?.Trim();

        await EnsureSameDayOrFreshDemoAsync(db, today, ct);
        var resolvedPhotoBundle = ResolveDemoPhotoInputs(demoPhotosDir);

        var accounts = await EnsureAccountsAsync(db, users, roles, demoPassword, today, ct);
        var admin = accounts["admin.wf0304@demo.mealtrace.local"];
        var gvMam = accounts["gv.mam@demo.mealtrace.local"];
        var gvChoi = accounts["gv.choi@demo.mealtrace.local"];
        var gvLa = accounts["gv.la@demo.mealtrace.local"];
        var kitchen = accounts["bep.wf0304@demo.mealtrace.local"];
        var inspector = accounts[InspectorEmail];
        var phAn = accounts["ph.an@demo.mealtrace.local"];
        var phLinh = accounts["ph.linh@demo.mealtrace.local"];
        var phKhang = accounts["ph.khang@demo.mealtrace.local"];
        var phChi = accounts["ph.chi@demo.mealtrace.local"];
        var phMoi = accounts["ph.moi@demo.mealtrace.local"];

        var year = await EnsureAcademicStructureAsync(db, today, admin.Id, ct);
        var yearStartUtc = VnAt(year.StartDate, 8, 0);

        var classes = await EnsureClassesAndTeachersAsync(db, gvMam, gvChoi, gvLa, ct);
        var mam1 = classes["Mầm 1 - Hoa Mai"];
        var choi1 = classes["Chồi 1 - Hướng Dương"];
        var la1 = classes["Lá 1 - Sơn Ca"];

        var students = await EnsureStudentsAndParentsAsync(
            db, mam1, choi1, la1, year.StartDate, yearStartUtc, admin.Id, phAn, phLinh, phKhang, phChi, phMoi, yesterday, ct);
        await db.SaveChangesAsync(ct);

        var masterData = await EnsureKitchenMasterDataV1Async(db, yearStartUtc, today, admin.Id, kitchen.Id, ct);
        await db.SaveChangesAsync(ct);

        var photoReport = await EnsureHistoricalMonthAsync(
            db, mealDecisions, nutrition, photoStorage, masterData, mam1, choi1, la1, students,
            monthStart, yesterday, today, admin, kitchen, demoPhotosDir, resolvedPhotoBundle, ct);
        await db.SaveChangesAsync(ct);

        db.ChangeTracker.Clear();
        var reportResult = await EnsureMonthlyReportsAndV2UpgradesAsync(
            db, monthlyReports, masterData, clock, yearStartUtc, monthStart, choiDraftStart, yesterday,
            la1.Id, choi1.Id, admin.Id, inspector.Id, ct);

        // Reload latest master data (includes Gạo tẻ thơm v2, HTX Minh Tâm v2, and Recipe v2s) for Today & future
        var latestMaster = await ResolveLatestMasterDataAsync(db, masterData, ct);

        var todayAndFutureDays = await EnsureTodayAndFutureMenusAsync(
            db, nutrition, latestMaster, today, admin.Id, ct);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        await EnsureTodayAbsencesAndExceptionsAsync(
            db, students, todayAndFutureDays.TodayLunch, todayAndFutureDays.TodaySnack,
            yesterday, today, admin.Id, gvMam, phAn, phLinh, phChi, ct);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        await EnsureTodaySessionsAndAttendanceAsync(
            db, mealDecisions, latestMaster, todayAndFutureDays, mam1, choi1, la1, students,
            yesterday, today, admin, gvMam, gvChoi, gvLa, kitchen, ct);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        string[] sampleCodes =
        [
            $"MT-{yesterday:yyMMdd}-DEMO0001",
            $"MT-{yesterday:yyMMdd}-DEMO0002"
        ];

        var result = new DemoSeedResult(
            DemoSchoolYear,
            today,
            mam1.Id,
            choi1.Id,
            la1.Id,
            todayAndFutureDays.TodayBreakfast.Id,
            todayAndFutureDays.TodayLunch.Id,
            todayAndFutureDays.TodaySnack.Id,
            sampleCodes,
            reportResult.La1ApprovedReportId,
            reportResult.La1RecomputedArtifactId,
            reportResult.Choi1IncompleteDraftId,
            photoReport);

        if (emitSummary)
        {
            EmitDemoPhotoNoticeIfNotReady(photoReport);

            var summary = new
            {
                schoolYear = result.SchoolYear,
                today = result.Today.ToString("yyyy-MM-dd"),
                classes = new { mam1Id = result.Mam1Id, choi1Id = result.Choi1Id, la1Id = result.La1Id },
                todayMealDays = new
                {
                    breakfastId = result.TodayBreakfastId,
                    lunchId = result.TodayLunchId,
                    snackId = result.TodaySnackId
                },
                sampleCodes = result.SampleCodes,
                reports = new
                {
                    la1ApprovedReportId = result.La1ApprovedReportId,
                    la1RecomputedArtifactId = result.La1RecomputedArtifactId,
                    choi1IncompleteDraftId = result.Choi1IncompleteDraftId
                },
                photos = new
                {
                    presentationReady = photoReport.PresentationReady,
                    directory = photoReport.ConfiguredDirectory,
                    directoryExists = photoReport.DirectoryExists,
                    usedExistingFallbackInDb = photoReport.UsedExistingFallbackInDb,
                    missingSlots = photoReport.MissingSlots,
                    slots = photoReport.Slots.Select(s => new
                    {
                        slot = s.SlotKey,
                        source = s.Source,
                        contentType = s.ContentType,
                        servedSha256 = s.ServedSha256,
                        isFallback1x1 = s.IsFallback1x1,
                        filePath = s.FilePath
                    })
                }
            };
            Console.WriteLine($"WF0304_DEMO_SUMMARY={JsonSerializer.Serialize(summary, MenuSnapshotJsonOptions)}");
        }

        return result;
    }

    private static DateTimeOffset VnAt(DateOnly date, int hour, int minute) =>
        new DateTimeOffset(date.ToDateTime(new TimeOnly(hour, minute)), SchoolTime.Offset).ToUniversalTime();

    private static async Task<Dictionary<string, ApplicationUser>> EnsureAccountsAsync(
        MealTraceDbContext db,
        UserManager<ApplicationUser> users,
        RoleManager<IdentityRole<Guid>> roles,
        string demoPassword,
        DateOnly today,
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

            if (spec.Role is not null && !await users.IsInRoleAsync(user, spec.Role))
                EnsureSucceeded(await users.AddToRoleAsync(user, spec.Role), $"assign role {spec.Role} to {spec.Email}");

            result[spec.Email] = user;
        }

        var admin = result["admin.wf0304@demo.mealtrace.local"];
        var inspector = result[InspectorEmail];
        var desiredExpiry = today.AddDays(30);
        var grant = await db.InspectorGrants.FirstOrDefaultAsync(g => g.UserId == inspector.Id, ct);
        if (grant is null)
        {
            db.InspectorGrants.Add(new InspectorGrant
            {
                UserId = inspector.Id,
                ExpiresOn = desiredExpiry,
                GrantedById = admin.Id,
                GrantedAt = VnAt(today.AddDays(-1), 9, 0)
            });
            await db.SaveChangesAsync(ct);
        }
        else if (grant.ExpiresOn < desiredExpiry)
        {
            grant.ExpiresOn = desiredExpiry;
            await db.SaveChangesAsync(ct);
        }

        return result;
    }

    private static async Task<AcademicYear> EnsureAcademicStructureAsync(
        MealTraceDbContext db,
        DateOnly today,
        Guid adminId,
        CancellationToken ct)
    {
        var desiredStart = today.AddDays(-90);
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
                WeekdayMask = 127,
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
        ApplicationUser phMoi,
        DateOnly yesterday,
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

        // WF-01 ParentLinkRequests: 1 historical APPROVED (ph.an -> HM-201) + 2 PENDING (ph.moi -> HM-205, HD-208)
        var hm201 = result["HM-201"];
        if (!await db.ParentLinkRequests.AsNoTracking().AnyAsync(
                r => r.ParentId == phAn.Id && r.StudentId == hm201.Id && r.Status == "APPROVED", ct))
        {
            db.ParentLinkRequests.Add(new ParentLinkRequest
            {
                ParentId = phAn.Id,
                StudentId = hm201.Id,
                StudentCode = hm201.StudentCode,
                StudentName = hm201.FullName,
                Relationship = "FATHER",
                Note = "Đăng ký liên kết tài khoản phụ huynh đầu năm học 2026-2027",
                Status = "APPROVED",
                RequestedAt = yearStartUtc.AddMinutes(30),
                ReviewedAt = yearStartUtc.AddHours(1),
                ReviewedByUserId = adminId,
                ReviewReason = "Đã đối chiếu hồ sơ nhập học bản cứng tại văn phòng trường",
                Revision = 1
            });
        }

        var hm205 = result["HM-205"];
        if (!await db.ParentLinkRequests.AsNoTracking().AnyAsync(
                r => r.ParentId == phMoi.Id && r.StudentId == hm205.Id && r.Status == "PENDING", ct))
        {
            db.ParentLinkRequests.Add(new ParentLinkRequest
            {
                ParentId = phMoi.Id,
                StudentId = hm205.Id,
                StudentCode = hm205.StudentCode,
                StudentName = hm205.FullName,
                Relationship = "FATHER",
                Note = "Phụ huynh bé Phạm Ngọc Diệp xin liên kết tài khoản theo dõi bữa ăn",
                Status = "PENDING",
                RequestedAt = VnAt(yesterday, 14, 0),
                Revision = 0
            });
        }

        var hd208 = result["HD-208"];
        if (!await db.ParentLinkRequests.AsNoTracking().AnyAsync(
                r => r.ParentId == phMoi.Id && r.StudentId == hd208.Id && r.Status == "PENDING", ct))
        {
            db.ParentLinkRequests.Add(new ParentLinkRequest
            {
                ParentId = phMoi.Id,
                StudentId = hd208.Id,
                StudentCode = hd208.StudentCode,
                StudentName = hd208.FullName,
                Relationship = "GUARDIAN",
                Note = "Người giám hộ bé Hoàng Diệu Linh xin liên kết theo dõi thực đơn bán trú",
                Status = "PENDING",
                RequestedAt = VnAt(yesterday, 14, 15),
                Revision = 0
            });
        }

        return result;
    }

    private sealed record RecipeLineSpec(
        Ingredient Ingredient,
        IngredientVersion Version,
        decimal Quantity,
        string Unit = "g");

    private sealed record KitchenMasterData(
        Ingredient Pork,
        IngredientVersion PorkV1,
        Ingredient Rice,
        IngredientVersion RiceV1,
        IngredientVersion RiceLatest,
        Ingredient Chicken,
        IngredientVersion ChickenV1,
        Ingredient Egg,
        IngredientVersion EggV1,
        Ingredient RauNgot,
        IngredientVersion RauNgotV1,
        Ingredient Pumpkin,
        IngredientVersion PumpkinV1,
        Ingredient Carrot,
        IngredientVersion CarrotV1,
        Ingredient Milk,
        IngredientVersion MilkV1,
        SupplierRevision MinhTamV1,
        SupplierRevision AnPhuV1,
        SupplierRevision DongNaiV1,
        IngredientSourceEntryVersion PorkMinhTamSource,
        IngredientSourceEntryVersion PorkAnPhuLot1Source,
        IngredientSourceEntryVersion PorkAnPhuLot2Source,
        IngredientSourceEntryVersion RiceLot1Source,
        IngredientSourceEntryVersion RiceLot2Source,
        IngredientSourceEntryVersion ChickenSource,
        IngredientSourceEntryVersion EggSource,
        IngredientSourceEntryVersion RauNgotSource,
        IngredientSourceEntryVersion PumpkinSource,
        IngredientSourceEntryVersion CarrotSource,
        IngredientSourceEntryVersion MilkSource,
        RecipeVersion ChaoRecipe,
        RecipeVersion ComThitRecipe,
        RecipeVersion CanhRauNgotRecipe,
        RecipeVersion ComGaRecipe,
        RecipeVersion CanhBiDoRecipe,
        RecipeVersion AltThitRimRecipe,
        RecipeVersion SuaTuoiRecipe);

    private static async Task<KitchenMasterData> EnsureKitchenMasterDataV1Async(
        MealTraceDbContext db,
        DateTimeOffset yearStartUtc,
        DateOnly today,
        Guid adminId,
        Guid kitchenId,
        CancellationToken ct)
    {
        var (pork, porkV1) = await EnsureIngredientV1Async(
            db, "Thịt nạc thăn", "g", 143m, 21m, 6m, 0m, 1m, 145000m, null, yearStartUtc, adminId, ct);
        var (rice, riceV1) = await EnsureIngredientV1Async(
            db, "Gạo tẻ thơm", "g", 345m, 7.9m, 1m, 76m, 1m, 24000m, null, yearStartUtc, adminId, ct);
        var (chicken, chickenV1) = await EnsureIngredientV1Async(
            db, "Thịt ức gà ta", "g", 165m, 23m, 7m, 0m, 1m, 125000m, null, yearStartUtc, adminId, ct);
        var (egg, eggV1) = await EnsureIngredientV1Async(
            db, "Trứng gà ta", "g", 155m, 13m, 11m, 1.1m, 0.88m, 55000m, null, yearStartUtc, adminId, ct);
        var (rauNgot, rauNgotV1) = await EnsureIngredientV1Async(
            db, "Rau ngót tươi", "g", 35m, 5.3m, 0.1m, 3.4m, 0.72m, 32000m, null, yearStartUtc, adminId, ct);
        var (pumpkin, pumpkinV1) = await EnsureIngredientV1Async(
            db, "Bí đỏ hồ lô", "g", 26m, 1m, 0.1m, 6.5m, 0.80m, 22000m, null, yearStartUtc, adminId, ct);
        var (carrot, carrotV1) = await EnsureIngredientV1Async(
            db, "Cà rốt Đà Lạt", "g", 41m, 0.9m, 0.2m, 9.6m, 0.85m, 28000m, null, yearStartUtc, adminId, ct);
        var (milk, milkV1) = await EnsureIngredientV1Async(
            db, "Sữa tươi tiệt trùng không đường", "ml", 61m, 3.2m, 3.3m, 4.8m, 1m, 34000m, 1.03m, yearStartUtc, adminId, ct);

        await EnsureNutrientReferenceRangesAsync(db, yearStartUtc, adminId, ct);

        var minhTamV1 = await EnsureSupplierV1Async(
            db, "HTX Thực phẩm Xanh Minh Tâm", "02838123456", "VSATTP-2026-089", yearStartUtc, adminId, ct);
        var anPhuV1 = await EnsureSupplierV1Async(
            db, "Công ty Thực phẩm Sạch An Phú", "02838234567", "VSATTP-2026-114", yearStartUtc, adminId, ct);
        var dongNaiV1 = await EnsureSupplierV1Async(
            db, "Trang trại Nông sản Sạch Đồng Nai", "02513890123", "VIETGAP-2026-205", yearStartUtc, adminId, ct);

        var histSourceDate = today.AddDays(-35);
        var recentSourceDate = today.AddDays(-2);

        var porkMinhTam = await EnsureSourceEntryAsync(
            db, pork.Id, minhTamV1.Id, histSourceDate, 500000m, "g", "PNK-THIT-MINHTAM-01", "LOT-THIT-2026A", yearStartUtc, kitchenId, ct);
        var porkAnPhu1 = await EnsureSourceEntryAsync(
            db, pork.Id, anPhuV1.Id, histSourceDate, 400000m, "g", "PNK-THIT-ANPHU-01", "LOT-THIT-2026B", yearStartUtc, kitchenId, ct);
        var porkAnPhu2 = await EnsureSourceEntryAsync(
            db, pork.Id, anPhuV1.Id, recentSourceDate, 300000m, "g", "PNK-THIT-ANPHU-02", "LOT-THIT-2026C", yearStartUtc, kitchenId, ct);

        var riceLot1 = await EnsureSourceEntryAsync(
            db, rice.Id, minhTamV1.Id, histSourceDate, 500000m, "g", "PNK-GAO-01", "LOT-GAO-2026A", yearStartUtc, kitchenId, ct);
        var riceLot2 = await EnsureSourceEntryAsync(
            db, rice.Id, dongNaiV1.Id, histSourceDate, 400000m, "g", "PNK-GAO-02", "LOT-GAO-2026B", yearStartUtc, kitchenId, ct);

        var chickenSrc = await EnsureSourceEntryAsync(
            db, chicken.Id, anPhuV1.Id, histSourceDate, 500000m, "g", "PNK-GA-01", "LOT-GA-2026A", yearStartUtc, kitchenId, ct);
        var eggSrc = await EnsureSourceEntryAsync(
            db, egg.Id, anPhuV1.Id, histSourceDate, 300000m, "g", "PNK-TRUNG-01", "LOT-TRUNG-2026A", yearStartUtc, kitchenId, ct);
        var rauNgotSrc = await EnsureSourceEntryAsync(
            db, rauNgot.Id, dongNaiV1.Id, histSourceDate, 300000m, "g", "PNK-RAUNGOT-01", "LOT-RAUNGOT-2026A", yearStartUtc, kitchenId, ct);
        var pumpkinSrc = await EnsureSourceEntryAsync(
            db, pumpkin.Id, dongNaiV1.Id, histSourceDate, 300000m, "g", "PNK-BIDO-01", "LOT-BIDO-2026A", yearStartUtc, kitchenId, ct);
        var carrotSrc = await EnsureSourceEntryAsync(
            db, carrot.Id, dongNaiV1.Id, histSourceDate, 300000m, "g", "PNK-CAROT-01", "LOT-CAROT-2026A", yearStartUtc, kitchenId, ct);
        var milkSrc = await EnsureSourceEntryAsync(
            db, milk.Id, anPhuV1.Id, histSourceDate, 300000m, "ml", "PNK-SUA-01", "LOT-SUA-2026A", yearStartUtc, kitchenId, ct);

        var chaoV1 = await EnsureRecipeV1Async(
            db, "Cháo thịt bằm rau củ", yearStartUtc, adminId,
            [new(pork, porkV1, 35m), new(rice, riceV1, 45m), new(carrot, carrotV1, 20m)], ct);
        var comThitV1 = await EnsureRecipeV1Async(
            db, "Cơm thịt kho trứng", yearStartUtc, adminId,
            [new(pork, porkV1, 65m), new(rice, riceV1, 80m), new(egg, eggV1, 25m)], ct);
        var canhRauNgotV1 = await EnsureRecipeV1Async(
            db, "Canh rau ngót thịt bằm", yearStartUtc, adminId,
            [new(pork, porkV1, 25m), new(rauNgot, rauNgotV1, 40m)], ct);
        var comGaV1 = await EnsureRecipeV1Async(
            db, "Cơm gà xé phay", yearStartUtc, adminId,
            [new(chicken, chickenV1, 65m), new(rice, riceV1, 80m)], ct);
        var canhBiDoV1 = await EnsureRecipeV1Async(
            db, "Canh bí đỏ thịt bằm", yearStartUtc, adminId,
            [new(pork, porkV1, 25m), new(pumpkin, pumpkinV1, 45m)], ct);
        var altThitRimV1 = await EnsureRecipeV1Async(
            db, "Thịt rim mặn ngọt", yearStartUtc, adminId,
            [new(pork, porkV1, 65m)], ct);
        var suaTuoiV1 = await EnsureRecipeV1Async(
            db, "Sữa tươi buổi xế", yearStartUtc, adminId,
            [new(milk, milkV1, 180m, "ml")], ct);

        return new KitchenMasterData(
            pork, porkV1, rice, riceV1, riceV1,
            chicken, chickenV1, egg, eggV1, rauNgot, rauNgotV1, pumpkin, pumpkinV1, carrot, carrotV1, milk, milkV1,
            minhTamV1, anPhuV1, dongNaiV1,
            porkMinhTam, porkAnPhu1, porkAnPhu2, riceLot1, riceLot2,
            chickenSrc, eggSrc, rauNgotSrc, pumpkinSrc, carrotSrc, milkSrc,
            chaoV1, comThitV1, canhRauNgotV1, comGaV1, canhBiDoV1, altThitRimV1, suaTuoiV1);
    }

    private static async Task<(Ingredient Ingredient, IngredientVersion Version)> EnsureIngredientV1Async(
        MealTraceDbContext db,
        string name,
        string unit,
        decimal kcal,
        decimal protein,
        decimal fat,
        decimal carb,
        decimal edible,
        decimal pricePerKg,
        decimal? gramsPerMl,
        DateTimeOffset effectiveFrom,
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
                GramsPerMl = gramsPerMl,
                EdibleFraction = edible,
                PricePerKg = pricePerKg,
                EffectiveFrom = effectiveFrom,
                RecordedAt = effectiveFrom,
                RecordedByUserId = recordedBy,
                Source = "Bảng thành phần dinh dưỡng Việt Nam (VDD)",
                SourceRef = "VDD-2026-V1"
            };
            db.Ingredients.Add(ingredient);
            db.IngredientVersions.Add(version);
            return (ingredient, version);
        }

        var v1 = ingredient.Versions.OrderBy(v => v.Version).FirstOrDefault();
        if (v1 is null)
        {
            v1 = new IngredientVersion
            {
                IngredientId = ingredient.Id,
                Version = 1,
                EnergyKcalPer100G = kcal,
                ProteinGPer100G = protein,
                FatGPer100G = fat,
                CarbGPer100G = carb,
                GramsPerMl = gramsPerMl,
                EdibleFraction = edible,
                PricePerKg = pricePerKg,
                EffectiveFrom = effectiveFrom,
                RecordedAt = effectiveFrom,
                RecordedByUserId = recordedBy,
                Source = "Bảng thành phần dinh dưỡng Việt Nam (VDD)",
                SourceRef = "VDD-2026-V1"
            };
            db.IngredientVersions.Add(v1);
        }

        return (ingredient, v1);
    }

    private static async Task EnsureNutrientReferenceRangesAsync(
        MealTraceDbContext db,
        DateTimeOffset effectiveFrom,
        Guid adminId,
        CancellationToken ct)
    {
        var specs = new (string AgeGroup, string Nutrient, string Basis, string? MealType, decimal Min, decimal Max)[]
        {
            ("3-5 tuổi", "kcal", ReferenceBasis.PerMeal, "Lunch", 420m, 520m),
            ("3-5 tuổi", "proteinG", ReferenceBasis.PerMeal, "Lunch", 14m, 22m),
            ("3-5 tuổi", "fatG", ReferenceBasis.PerMeal, "Lunch", 10m, 18m),
            ("3-5 tuổi", "carbG", ReferenceBasis.PerMeal, "Lunch", 55m, 80m),
            ("3-5 tuổi", "kcal", ReferenceBasis.Daily, null, 1230m, 1320m),
            ("3-5 tuổi", "proteinG", ReferenceBasis.Daily, null, 38m, 55m),
            ("3-5 tuổi", "fatG", ReferenceBasis.Daily, null, 34m, 48m),
            ("3-5 tuổi", "carbG", ReferenceBasis.Daily, null, 165m, 210m),
            ("1-3 tuổi", "kcal", ReferenceBasis.PerMeal, "Lunch", 330m, 420m),
            ("1-3 tuổi", "proteinG", ReferenceBasis.PerMeal, "Lunch", 11m, 18m),
            ("1-3 tuổi", "fatG", ReferenceBasis.PerMeal, "Lunch", 8m, 15m),
            ("1-3 tuổi", "carbG", ReferenceBasis.PerMeal, "Lunch", 45m, 65m),
            ("1-3 tuổi", "kcal", ReferenceBasis.Daily, null, 930m, 1000m),
            ("1-3 tuổi", "proteinG", ReferenceBasis.Daily, null, 28m, 42m),
            ("1-3 tuổi", "fatG", ReferenceBasis.Daily, null, 26m, 38m),
            ("1-3 tuổi", "carbG", ReferenceBasis.Daily, null, 125m, 165m),
        };

        var existing = await db.NutrientReferenceRanges.AsNoTracking()
            .Select(r => new { r.AgeGroup, r.Nutrient, r.Basis, r.MealType })
            .ToListAsync(ct);

        foreach (var spec in specs)
        {
            if (existing.Any(x => x.AgeGroup == spec.AgeGroup && x.Nutrient == spec.Nutrient &&
                                  x.Basis == spec.Basis && x.MealType == spec.MealType))
                continue;

            db.NutrientReferenceRanges.Add(new NutrientReferenceRange
            {
                AgeGroup = spec.AgeGroup,
                Nutrient = spec.Nutrient,
                Basis = spec.Basis,
                MealType = spec.MealType,
                MinValue = spec.Min,
                MaxValue = spec.Max,
                Source = "Nhu cầu dinh dưỡng khuyến nghị cho người Việt Nam (VDD 2016)",
                SourceRef = "BYT-VDD-2016",
                EffectiveFrom = effectiveFrom,
                RecordedAt = effectiveFrom,
                RecordedByUserId = adminId,
                Reason = "Khởi tạo định mức tham chiếu theo độ tuổi",
                Version = 1
            });
        }
    }

    private static async Task<SupplierRevision> EnsureSupplierV1Async(
        MealTraceDbContext db,
        string name,
        string contact,
        string reference,
        DateTimeOffset recordedAt,
        Guid adminId,
        CancellationToken ct)
    {
        var existing = await db.SupplierRevisions.AsNoTracking()
            .Where(s => s.Name == name && s.Version == 1)
            .FirstOrDefaultAsync(ct);
        if (existing is not null)
            return existing;

        var supplier = new Supplier { CreatedAt = recordedAt, CreatedByUserId = adminId };
        var revision = new SupplierRevision
        {
            SupplierId = supplier.Id,
            Version = 1,
            Name = name,
            Contact = contact,
            Reference = reference,
            RecordedAt = recordedAt,
            RecordedByUserId = adminId
        };
        db.Suppliers.Add(supplier);
        db.SupplierRevisions.Add(revision);
        return revision;
    }

    private static async Task<IngredientSourceEntryVersion> EnsureSourceEntryAsync(
        MealTraceDbContext db,
        Guid ingredientId,
        Guid supplierRevisionId,
        DateOnly referenceDate,
        decimal quantity,
        string unit,
        string deliveryRef,
        string lotRef,
        DateTimeOffset recordedAt,
        Guid recordedBy,
        CancellationToken ct)
    {
        var existing = await db.IngredientSourceEntryVersions.AsNoTracking()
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
            Unit = unit,
            DeliveryRef = deliveryRef,
            LotRef = lotRef,
            RecordedAt = recordedAt,
            RecordedByUserId = recordedBy
        };
        db.IngredientSourceEntries.Add(entry);
        db.IngredientSourceEntryVersions.Add(version);
        return version;
    }

    private static async Task<RecipeVersion> EnsureRecipeV1Async(
        MealTraceDbContext db,
        string name,
        DateTimeOffset recordedAt,
        Guid recordedBy,
        RecipeLineSpec[] lines,
        CancellationToken ct)
    {
        var recipe = await db.Recipes
            .Include(r => r.Versions)
            .FirstOrDefaultAsync(r => r.Name == name, ct);
        if (recipe is not null && recipe.Versions.Count > 0)
            return recipe.Versions.OrderBy(v => v.Version).First();

        if (recipe is null)
        {
            recipe = new Recipe { Name = name };
            db.Recipes.Add(recipe);
        }

        return StageRecipeVersion(db, recipe.Id, 1, recordedAt, recordedBy, null, lines);
    }

    private static RecipeVersion StageRecipeVersion(
        MealTraceDbContext db,
        Guid recipeId,
        int versionNumber,
        DateTimeOffset recordedAt,
        Guid recordedBy,
        string? reason,
        RecipeLineSpec[] lines)
    {
        var version = new RecipeVersion
        {
            RecipeId = recipeId,
            Version = versionNumber,
            RecordedAt = recordedAt,
            RecordedByUserId = recordedBy,
            ServingBasis = 1,
            RoundingKcalDecimals = 0,
            RoundingMacroDecimals = 1,
            Reason = reason
        };
        db.RecipeVersions.Add(version);
        foreach (var line in lines)
        {
            var grams = line.Unit == "ml"
                ? Math.Round(line.Quantity * (line.Version.GramsPerMl ?? 1m), 3, MidpointRounding.AwayFromZero)
                : line.Quantity;

            db.RecipeIngredients.Add(new RecipeIngredient
            {
                RecipeVersionId = version.Id,
                IngredientVersionId = line.Version.Id,
                GramsPerPortion = grams,
                Quantity = line.Quantity,
                Unit = line.Unit,
                WeightBasis = "gross"
            });
        }
        return version;
    }

    private static async Task<DemoPhotosSeedReport> EnsureHistoricalMonthAsync(
        MealTraceDbContext db,
        MealDecisionService mealDecisions,
        INutritionService nutrition,
        IPhotoStorage photoStorage,
        KitchenMasterData master,
        SchoolClass mam1,
        SchoolClass choi1,
        SchoolClass la1,
        Dictionary<string, Student> students,
        DateOnly monthStart,
        DateOnly yesterday,
        DateOnly today,
        ApplicationUser admin,
        ApplicationUser kitchen,
        string? demoPhotosDir,
        (bool DirectoryExists, Dictionary<string, ResolvedDemoPhotoInput> Inputs) resolvedPhotoBundle,
        CancellationToken ct)
    {
        // Historical absences strictly scoped to yesterday / today-2 so Today portions stay exact.
        var histAbsences = new (Student Student, DateOnly Date, string Reason)[]
        {
            (students["SC-202"], yesterday, "Bé đi khám sức khỏe định kỳ"),
            (students["HM-207"], yesterday, "Bé nghỉ ốm có xin phép cô"),
            (students["HM-208"], yesterday, "Gia đình có việc riêng"),
            (students["HD-209"], today.AddDays(-2), "Bé nghỉ ốm"),
            (students["HD-210"], today.AddDays(-2), "Gia đình xin phép nghỉ"),
            (students["HD-211"], today.AddDays(-2), "Bé đi tiêm ngừa"),
            (students["HD-212"], today.AddDays(-2), "Gia đình về quê"),
        };

        var histStudentIds = histAbsences.Select(x => x.Student.Id).Distinct().ToArray();
        var existingHistAbsences = await db.MealAbsences.AsNoTracking()
            .Where(a => histStudentIds.Contains(a.StudentId) && a.ToDate < today && a.CancelledAt == null)
            .Select(a => new { a.StudentId, a.FromDate, a.ToDate })
            .ToListAsync(ct);

        foreach (var (student, date, reason) in histAbsences)
        {
            if (!existingHistAbsences.Any(a => a.StudentId == student.Id && a.FromDate <= date && a.ToDate >= date))
            {
                db.MealAbsences.Add(new MealAbsence
                {
                    StudentId = student.Id,
                    ReportedByUserId = admin.Id,
                    SchoolYear = DemoSchoolYear,
                    FromDate = date,
                    ToDate = date,
                    Reason = reason,
                    ReportedAt = VnAt(date.AddDays(-1), 19, 0)
                });
            }
        }
        await db.SaveChangesAsync(ct);

        var recipeLookup = BuildRecipeLookup(master);
        var nutritionCache = await ComputePinnedNutritionCacheAsync(nutrition, recipeLookup, ct);

        // Yesterday Breakfast (PUBLISHED & settled + acknowledged so worker never touches it)
        var yestBreakfast = await EnsureMealDayAsync(
            db, yesterday, "Breakfast", VnAt(yesterday.AddDays(-1), 21, 5), VnAt(yesterday.AddDays(-2), 16, 0), ct);
        await db.SaveChangesAsync(ct);
        await EnsurePublishedMenuAsync(
            db, yestBreakfast, [master.ChaoRecipe.Id], 67, VnAt(yesterday.AddDays(-2), 16, 0),
            admin.Id, recipeLookup, nutritionCache, ct);
        await db.SaveChangesAsync(ct);
        await EnsureInitialSettlementsAsync(db, mealDecisions, yestBreakfast, VnAt(yesterday.AddDays(-1), 21, 5), admin.Id.ToString(), ct);
        await db.SaveChangesAsync(ct);
        await EnsureKitchenAcknowledgementForLatestAsync(
            db, yestBreakfast, kitchen, VnAt(yesterday, 6, 15), "Bếp đã tiếp nhận bữa sáng hôm qua.", ct);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        // 30 historical Lunch days [today - 30 .. today - 1]
        var sourceGapDate = today.AddDays(-2);
        var kitchenIdStr = kitchen.Id.ToString();
        var ackByStr = kitchen.Id.ToString();

        for (var d = monthStart; d <= yesterday; d = d.AddDays(1))
        {
            var existingDay = await db.MealDays.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Date == d && x.MealType == "Lunch", ct);
            if (existingDay is not null &&
                existingDay.SettledAt.HasValue &&
                existingDay.PublishedAt.HasValue &&
                await db.Menus.AsNoTracking().AnyAsync(m => m.MealDayId == existingDay.Id, ct) &&
                await db.SettlementAcknowledgements.AsNoTracking().AnyAsync(a => a.MealDayId == existingDay.Id && a.AcknowledgedBy == ackByStr, ct) &&
                await db.CookingPreparations.AsNoTracking().CountAsync(p => p.MealDayId == existingDay.Id, ct) >= 3 &&
                await db.Servings.AsNoTracking().CountAsync(s => s.MealDayId == existingDay.Id, ct) >= 3)
            {
                continue;
            }

            var publishedAt = VnAt(d.AddDays(-2), 16, 0);
            var settledAt = VnAt(d, 7, 5);
            var day = await EnsureMealDayAsync(db, d, "Lunch", settledAt, publishedAt, ct);
            await db.SaveChangesAsync(ct);

            var menuVersion = await EnsurePublishedMenuAsync(
                db, day, [master.ComThitRecipe.Id, master.CanhRauNgotRecipe.Id], 65, publishedAt,
                admin.Id, recipeLookup, nutritionCache, ct);
            await db.SaveChangesAsync(ct);

            await EnsureInitialSettlementsAsync(db, mealDecisions, day, settledAt, admin.Id.ToString(), ct);
            await db.SaveChangesAsync(ct);

            await EnsureKitchenAcknowledgementForLatestAsync(
                db, day, kitchen, VnAt(d, 7, 15), $"Bếp đã tiếp nhận đủ khẩu phần trưa ngày {d:dd/MM}.", ct);
            await db.SaveChangesAsync(ct);

            var token = await ComputeLatestSnapshotTokenAsync(db, day.Id, ct);
            var settlementsByClass = await db.PortionSettlements.AsNoTracking()
                .Where(s => s.MealDayId == day.Id && s.ClassId != null)
                .GroupBy(s => s.ClassId!.Value)
                .Select(g => g.OrderByDescending(x => x.Version).First())
                .ToDictionaryAsync(x => x.ClassId!.Value, ct);

            foreach (var cls in new[] { mam1, choi1, la1 })
            {
                var settlement = settlementsByClass[cls.Id];
                var count = settlement.Count;
                var prepAt = VnAt(d, 10, 30);
                var servedAt = VnAt(d, 11, 30);

                var preparedDishes = BuildHistoricalDishes(
                    master, d, yesterday, sourceGapDate, cls.Id, la1.Id, mam1.Id, choi1.Id, count);

                if (!await db.CookingPreparations.AsNoTracking()
                        .AnyAsync(p => p.MealDayId == day.Id && p.ClassId == cls.Id, ct))
                {
                    db.CookingPreparations.Add(new CookingPreparation
                    {
                        MealDayId = day.Id,
                        ClassId = cls.Id,
                        MenuVersionId = menuVersion.Id,
                        SettlementId = settlement.Id,
                        Revision = 1,
                        DishesJson = JsonSerializer.Serialize(preparedDishes),
                        RecordedByUserId = kitchen.Id,
                        RecordedAt = prepAt
                    });
                }

                await EnsureClassServingAsync(
                    db, day, menuVersion.Id, cls.Id, settlement.Id, token, servedAt, kitchenIdStr,
                    cookedPortions: count, mealServedPortions: count, varianceReason: null,
                    dishes: preparedDishes.Select(p => p.ToServing(count)).ToList(), ct);
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        // Seed Active & Disposed FoodSamples + Approved ServingPhoto on Yesterday Lunch
        return await EnsureYesterdaySamplesAndPhotoAsync(
            db, photoStorage, yesterday, la1.Id, mam1.Id, admin, kitchen, demoPhotosDir, resolvedPhotoBundle, ct);
    }

    private static List<PreparedDishInput> BuildHistoricalDishes(
        KitchenMasterData master,
        DateOnly d,
        DateOnly yesterday,
        DateOnly sourceGapDate,
        Guid classId,
        Guid la1Id,
        Guid mam1Id,
        Guid choi1Id,
        int count)
    {
        if (d == yesterday && classId == la1Id)
        {
            // Yesterday · Lunch · Lá 1: Split 2 suppliers/lots on Thịt nạc thăn + Recipe Substitution A->B on Canh
            var porkTotal = 65m * count;
            var porkFirst = Math.Round(porkTotal * 0.6m, 0);
            var porkSecond = porkTotal - porkFirst;
            return
            [
                new PreparedDishInput(
                    master.ComThitRecipe.Id,
                    master.ComThitRecipe.Id,
                    null,
                    [
                        new IngredientUseInput(
                            master.Pork.Id, master.PorkV1.Id, porkTotal, "g", "gross",
                            [
                                new SourceAllocationInput(master.PorkMinhTamSource.Id, porkFirst, "g"),
                                new SourceAllocationInput(master.PorkAnPhuLot1Source.Id, porkSecond, "g")
                            ],
                            null),
                        new IngredientUseInput(
                            master.Rice.Id, master.RiceV1.Id, 80m * count, "g", "gross",
                            [new SourceAllocationInput(master.RiceLot1Source.Id, 80m * count, "g")],
                            null),
                        new IngredientUseInput(
                            master.Egg.Id, master.EggV1.Id, 25m * count, "g", "gross",
                            [new SourceAllocationInput(master.EggSource.Id, 25m * count, "g")],
                            null)
                    ],
                    count),
                new PreparedDishInput(
                    master.CanhRauNgotRecipe.Id,
                    master.CanhBiDoRecipe.Id,
                    "Rau ngót đầu giờ nhập về bị dập lá, bếp chuyển sang nấu canh bí đỏ thịt bằm đảm bảo dinh dưỡng",
                    [
                        new IngredientUseInput(
                            master.Pork.Id, master.PorkV1.Id, 25m * count, "g", "gross",
                            [new SourceAllocationInput(master.PorkAnPhuLot1Source.Id, 25m * count, "g")],
                            null),
                        new IngredientUseInput(
                            master.Pumpkin.Id, master.PumpkinV1.Id, 45m * count, "g", "gross",
                            [new SourceAllocationInput(master.PumpkinSource.Id, 45m * count, "g")],
                            null)
                    ],
                    count)
            ];
        }

        if (d == yesterday && classId == mam1Id)
        {
            // Yesterday · Lunch · Mầm 1: Multi-lot same ingredient (Gạo tẻ thơm across PNK-GAO-01 & PNK-GAO-02)
            var riceTotal = 80m * count;
            var riceLot1 = 900m;
            var riceLot2 = riceTotal - riceLot1;
            return
            [
                new PreparedDishInput(
                    master.ComThitRecipe.Id,
                    master.ComThitRecipe.Id,
                    null,
                    [
                        new IngredientUseInput(
                            master.Pork.Id, master.PorkV1.Id, 65m * count, "g", "gross",
                            [new SourceAllocationInput(master.PorkMinhTamSource.Id, 65m * count, "g")],
                            null),
                        new IngredientUseInput(
                            master.Rice.Id, master.RiceV1.Id, riceTotal, "g", "gross",
                            [
                                new SourceAllocationInput(master.RiceLot1Source.Id, riceLot1, "g"),
                                new SourceAllocationInput(master.RiceLot2Source.Id, riceLot2, "g")
                            ],
                            null),
                        new IngredientUseInput(
                            master.Egg.Id, master.EggV1.Id, 25m * count, "g", "gross",
                            [new SourceAllocationInput(master.EggSource.Id, 25m * count, "g")],
                            null)
                    ],
                    count),
                new PreparedDishInput(
                    master.CanhRauNgotRecipe.Id,
                    master.CanhRauNgotRecipe.Id,
                    null,
                    [
                        new IngredientUseInput(
                            master.Pork.Id, master.PorkV1.Id, 25m * count, "g", "gross",
                            [new SourceAllocationInput(master.PorkMinhTamSource.Id, 25m * count, "g")],
                            null),
                        new IngredientUseInput(
                            master.RauNgot.Id, master.RauNgotV1.Id, 40m * count, "g", "gross",
                            [new SourceAllocationInput(master.RauNgotSource.Id, 40m * count, "g")],
                            null)
                    ],
                    count)
            ];
        }

        if (d == sourceGapDate && classId == choi1Id)
        {
            // today - 2 · Lunch · Chồi 1: Explicit source gap MissingQuantity = 300g on Thịt nạc thăn
            var porkTotal = 65m * count;
            var allocated = porkTotal - 300m;
            return
            [
                new PreparedDishInput(
                    master.ComThitRecipe.Id,
                    master.ComThitRecipe.Id,
                    null,
                    [
                        new IngredientUseInput(
                            master.Pork.Id, master.PorkV1.Id, porkTotal, "g", "gross",
                            [new SourceAllocationInput(master.PorkMinhTamSource.Id, allocated, "g")],
                            new SourceGapInput(300m, "g", "Thiếu phiếu nhập bổ sung 300g thịt nạc thăn từ kho dự phòng ngày mưa")),
                        new IngredientUseInput(
                            master.Rice.Id, master.RiceV1.Id, 80m * count, "g", "gross",
                            [new SourceAllocationInput(master.RiceLot1Source.Id, 80m * count, "g")],
                            null),
                        new IngredientUseInput(
                            master.Egg.Id, master.EggV1.Id, 25m * count, "g", "gross",
                            [new SourceAllocationInput(master.EggSource.Id, 25m * count, "g")],
                            null)
                    ],
                    count),
                new PreparedDishInput(
                    master.CanhRauNgotRecipe.Id,
                    master.CanhRauNgotRecipe.Id,
                    null,
                    [
                        new IngredientUseInput(
                            master.Pork.Id, master.PorkV1.Id, 25m * count, "g", "gross",
                            [new SourceAllocationInput(master.PorkMinhTamSource.Id, 25m * count, "g")],
                            null),
                        new IngredientUseInput(
                            master.RauNgot.Id, master.RauNgotV1.Id, 40m * count, "g", "gross",
                            [new SourceAllocationInput(master.RauNgotSource.Id, 40m * count, "g")],
                            null)
                    ],
                    count)
            ];
        }

        // Standard complete lunch preparation & serving
        return
        [
            new PreparedDishInput(
                master.ComThitRecipe.Id,
                master.ComThitRecipe.Id,
                null,
                [
                    new IngredientUseInput(
                        master.Pork.Id, master.PorkV1.Id, 65m * count, "g", "gross",
                        [new SourceAllocationInput(master.PorkMinhTamSource.Id, 65m * count, "g")],
                        null),
                    new IngredientUseInput(
                        master.Rice.Id, master.RiceV1.Id, 80m * count, "g", "gross",
                        [new SourceAllocationInput(master.RiceLot1Source.Id, 80m * count, "g")],
                        null),
                    new IngredientUseInput(
                        master.Egg.Id, master.EggV1.Id, 25m * count, "g", "gross",
                        [new SourceAllocationInput(master.EggSource.Id, 25m * count, "g")],
                        null)
                ],
                count),
            new PreparedDishInput(
                master.CanhRauNgotRecipe.Id,
                master.CanhRauNgotRecipe.Id,
                null,
                [
                    new IngredientUseInput(
                        master.Pork.Id, master.PorkV1.Id, 25m * count, "g", "gross",
                        [new SourceAllocationInput(master.PorkMinhTamSource.Id, 25m * count, "g")],
                        null),
                    new IngredientUseInput(
                        master.RauNgot.Id, master.RauNgotV1.Id, 40m * count, "g", "gross",
                        [new SourceAllocationInput(master.RauNgotSource.Id, 40m * count, "g")],
                        null)
                ],
                count)
        ];
    }

    private static async Task<DemoPhotosSeedReport> EnsureYesterdaySamplesAndPhotoAsync(
        MealTraceDbContext db,
        IPhotoStorage photoStorage,
        DateOnly yesterday,
        Guid la1Id,
        Guid mam1Id,
        ApplicationUser admin,
        ApplicationUser kitchen,
        string? demoPhotosDir,
        (bool DirectoryExists, Dictionary<string, ResolvedDemoPhotoInput> Inputs) resolvedPhotoBundle,
        CancellationToken ct)
    {
        var yestLunch = await db.MealDays.AsNoTracking()
            .SingleAsync(d => d.Date == yesterday && d.MealType == "Lunch", ct);

        var la1Serving = await db.Servings.AsNoTracking()
            .Include(s => s.Versions)
            .ThenInclude(v => v.Dishes)
            .AsSplitQuery()
            .SingleAsync(s => s.MealDayId == yestLunch.Id && s.ClassId == la1Id, ct);
        var la1Ver = la1Serving.Versions.OrderByDescending(v => v.Version).First();
        var la1Dish1 = la1Ver.Dishes.OrderBy(d => d.Id).First();

        var mam1Serving = await db.Servings.AsNoTracking()
            .Include(s => s.Versions)
            .ThenInclude(v => v.Dishes)
            .AsSplitQuery()
            .SingleAsync(s => s.MealDayId == yestLunch.Id && s.ClassId == mam1Id, ct);
        var mam1Ver = mam1Serving.Versions.OrderByDescending(v => v.Version).First();
        var mam1Dish1 = mam1Ver.Dishes.OrderBy(d => d.Id).First();

        var (dirExists, resolvedInputs) = resolvedPhotoBundle;
        var activeInput = resolvedInputs["sample-active"];
        var disposedInput = resolvedInputs["sample-disposed"];
        var trayInput = resolvedInputs["serving-tray"];

        var slotStatuses = new List<DemoPhotoSlotStatus>(3);
        var usedExistingFallback = false;

        var activeCode = $"MT-{yesterday:yyMMdd}-DEMO0001";
        var existingActive = await db.FoodSamples.AsNoTracking()
            .Include(s => s.Photos)
            .FirstOrDefaultAsync(s => s.Code == activeCode, ct);
        if (existingActive is null)
        {
            var media = activeInput.Media;
            var sampleId = Guid.NewGuid();
            var photoId = Guid.NewGuid();
            var objectKey = $"{sampleId:N}/{photoId:N}.{media.Extension}";
            await photoStorage.WriteAtomicVerifiedAsync(objectKey, media.ServedBytes, media.ServedSha256, ct);

            var sample = new FoodSample
            {
                Id = sampleId,
                Code = activeCode,
                ServedDishId = la1Dish1.Id,
                DishName = "Cơm thịt kho trứng",
                ClassName = "Lá 1 - Sơn Ca",
                TakenById = kitchen.Id,
                TakenBy = kitchen.FullName,
                TakenAt = VnAt(yesterday, 11, 25),
                ReceivedAt = VnAt(yesterday, 11, 30),
                Quantity = 150m,
                Unit = "g",
                Location = "Tủ lưu mẫu ngăn A1 (0–4°C)",
                Note = "Mẫu lưu 24h bữa trưa lớp Lá 1 - Sơn Ca",
                Revision = 1
            };
            sample.Photos.Add(new FoodSamplePhoto
            {
                Id = photoId,
                FoodSampleId = sampleId,
                UploadedById = kitchen.Id,
                CapturedAt = VnAt(yesterday, 11, 26),
                ReceivedAt = VnAt(yesterday, 11, 30),
                OriginalHash = media.OriginalSha256,
                ServedHash = media.ServedSha256,
                ContentType = media.ContentType,
                ObjectKey = objectKey
            });
            db.FoodSamples.Add(sample);
            slotStatuses.Add(new DemoPhotoSlotStatus(
                activeInput.Spec.SlotKey,
                activeInput.FromConfiguredFile ? "file" : "fallback-1x1",
                activeInput.ResolvedFilePath,
                media.ContentType,
                media.ServedSha256,
                !activeInput.FromConfiguredFile));
        }
        else
        {
            var photo = existingActive.Photos.OrderByDescending(p => p.ReceivedAt).FirstOrDefault();
            var servedHash = photo?.ServedHash ?? string.Empty;
            var isFallback = string.IsNullOrEmpty(servedHash) || FallbackServedHashes.Value.Contains(servedHash);
            if (isFallback)
                usedExistingFallback = true;
            slotStatuses.Add(new DemoPhotoSlotStatus(
                activeInput.Spec.SlotKey,
                isFallback ? "existing-fallback-1x1" : "existing-file",
                isFallback ? activeInput.ResolvedFilePath : activeInput.ResolvedFilePath ?? photo?.ObjectKey,
                photo?.ContentType ?? "image/png",
                servedHash,
                isFallback));
        }

        var disposedCode = $"MT-{yesterday:yyMMdd}-DEMO0002";
        var existingDisposed = await db.FoodSamples.AsNoTracking()
            .Include(s => s.Photos)
            .FirstOrDefaultAsync(s => s.Code == disposedCode, ct);
        if (existingDisposed is null)
        {
            var media = disposedInput.Media;
            var sampleId = Guid.NewGuid();
            var photoId = Guid.NewGuid();
            var objectKey = $"{sampleId:N}/{photoId:N}.{media.Extension}";
            await photoStorage.WriteAtomicVerifiedAsync(objectKey, media.ServedBytes, media.ServedSha256, ct);

            var sample = new FoodSample
            {
                Id = sampleId,
                Code = disposedCode,
                ServedDishId = mam1Dish1.Id,
                DishName = "Cơm thịt kho trứng",
                ClassName = "Mầm 1 - Hoa Mai",
                TakenById = kitchen.Id,
                TakenBy = kitchen.FullName,
                TakenAt = VnAt(yesterday, 11, 25),
                ReceivedAt = VnAt(yesterday, 11, 30),
                Quantity = 150m,
                Unit = "g",
                Location = "Tủ lưu mẫu ngăn A2 (0–4°C)",
                Note = "Mẫu lưu 24h bữa trưa lớp Mầm 1 - Hoa Mai",
                DisposedAt = VnAt(yesterday.AddDays(1), 7, 10),
                DisposedById = kitchen.Id,
                DisposedBy = kitchen.FullName,
                DisposalReason = "Hết thời hạn lưu mẫu 24 giờ theo quy trình VSATTP, mẫu đạt chuẩn",
                Revision = 2
            };
            sample.Photos.Add(new FoodSamplePhoto
            {
                Id = photoId,
                FoodSampleId = sampleId,
                UploadedById = kitchen.Id,
                CapturedAt = VnAt(yesterday, 11, 26),
                ReceivedAt = VnAt(yesterday, 11, 30),
                OriginalHash = media.OriginalSha256,
                ServedHash = media.ServedSha256,
                ContentType = media.ContentType,
                ObjectKey = objectKey
            });
            db.FoodSamples.Add(sample);
            slotStatuses.Add(new DemoPhotoSlotStatus(
                disposedInput.Spec.SlotKey,
                disposedInput.FromConfiguredFile ? "file" : "fallback-1x1",
                disposedInput.ResolvedFilePath,
                media.ContentType,
                media.ServedSha256,
                !disposedInput.FromConfiguredFile));
        }
        else
        {
            var photo = existingDisposed.Photos.OrderByDescending(p => p.ReceivedAt).FirstOrDefault();
            var servedHash = photo?.ServedHash ?? string.Empty;
            var isFallback = string.IsNullOrEmpty(servedHash) || FallbackServedHashes.Value.Contains(servedHash);
            if (isFallback)
                usedExistingFallback = true;
            slotStatuses.Add(new DemoPhotoSlotStatus(
                disposedInput.Spec.SlotKey,
                isFallback ? "existing-fallback-1x1" : "existing-file",
                isFallback ? disposedInput.ResolvedFilePath : disposedInput.ResolvedFilePath ?? photo?.ObjectKey,
                photo?.ContentType ?? "image/png",
                servedHash,
                isFallback));
        }

        var existingServingPhoto = await db.ServingPhotos.AsNoTracking()
            .OrderByDescending(p => p.ReceivedAt)
            .FirstOrDefaultAsync(p => p.ServingId == la1Serving.Id, ct);
        if (existingServingPhoto is null)
        {
            var media = trayInput.Media;
            var photoId = Guid.NewGuid();
            var objectKey = $"{la1Serving.Id:N}/{photoId:N}.{media.Extension}";
            await photoStorage.WriteAtomicVerifiedAsync(objectKey, media.ServedBytes, media.ServedSha256, ct);

            var reviewTime = VnAt(yesterday, 12, 0);
            const string reviewReason = "Ảnh khay mẫu chia suất lớp Lá 1 đạt chuẩn định lượng và vệ sinh";
            var servingPhoto = new ServingPhoto
            {
                Id = photoId,
                ServingId = la1Serving.Id,
                ServingVersionId = la1Ver.Id,
                ClientPhotoId = Guid.NewGuid(),
                UploadedByUserId = kitchen.Id,
                OriginalSha256 = media.OriginalSha256,
                ServedSha256 = media.ServedSha256,
                ContentType = media.ContentType,
                OriginalSizeBytes = media.OriginalSizeBytes,
                ServedSizeBytes = media.ServedSizeBytes,
                ExifStripped = media.ExifStripped,
                ObjectKey = objectKey,
                StorageState = "FINALIZED",
                SyncState = "SYNCED",
                CapturedAt = VnAt(yesterday, 11, 32),
                CapturedAtOffsetMinutes = 420,
                ReceivedAt = VnAt(yesterday, 11, 33),
                ClockSkewFlagged = false,
                ReviewState = "APPROVED",
                ReviewVersion = 2,
                ReviewReason = reviewReason,
                ReviewedAt = reviewTime,
                ReviewedByUserId = admin.Id
            };
            servingPhoto.Reviews.Add(new ServingPhotoReview
            {
                ServingPhotoId = photoId,
                ReviewVersion = 2,
                Decision = "APPROVED",
                Reason = reviewReason,
                ReviewedByUserId = admin.Id,
                ReviewedAt = reviewTime
            });
            db.ServingPhotos.Add(servingPhoto);
            slotStatuses.Add(new DemoPhotoSlotStatus(
                trayInput.Spec.SlotKey,
                trayInput.FromConfiguredFile ? "file" : "fallback-1x1",
                trayInput.ResolvedFilePath,
                media.ContentType,
                media.ServedSha256,
                !trayInput.FromConfiguredFile));
        }
        else
        {
            var servedHash = existingServingPhoto.ServedSha256;
            var isFallback = string.IsNullOrEmpty(servedHash) || FallbackServedHashes.Value.Contains(servedHash);
            if (isFallback)
                usedExistingFallback = true;
            slotStatuses.Add(new DemoPhotoSlotStatus(
                trayInput.Spec.SlotKey,
                isFallback ? "existing-fallback-1x1" : "existing-file",
                isFallback ? trayInput.ResolvedFilePath : trayInput.ResolvedFilePath ?? existingServingPhoto.ObjectKey,
                existingServingPhoto.ContentType,
                servedHash,
                isFallback));
        }

        var missingSlots = slotStatuses
            .Where(s => s.IsFallback1x1)
            .Select(s => s.SlotKey)
            .ToArray();

        var hasConfiguredDir = !string.IsNullOrWhiteSpace(demoPhotosDir);
        var presentationReady = missingSlots.Length == 0 && (!hasConfiguredDir || dirExists);

        return new DemoPhotosSeedReport(
            demoPhotosDir,
            dirExists,
            presentationReady,
            usedExistingFallback,
            slotStatuses,
            missingSlots);
    }

    private sealed record SeededReportsSummary(
        Guid La1ApprovedReportId,
        Guid La1RecomputedArtifactId,
        Guid Choi1IncompleteDraftId);

    private static async Task<SeededReportsSummary> EnsureMonthlyReportsAndV2UpgradesAsync(
        MealTraceDbContext db,
        IMonthlyReportRepository monthlyReports,
        KitchenMasterData master,
        TimeProvider clock,
        DateTimeOffset yearStartUtc,
        DateOnly monthStart,
        DateOnly choiDraftStart,
        DateOnly yesterday,
        Guid la1ClassId,
        Guid choi1ClassId,
        Guid adminId,
        Guid inspectorId,
        CancellationToken ct)
    {
        var actor = adminId.ToString();

        // 1. Lá 1 30-day Lunch report [today-30 .. today-1]: Create & Approve while Gạo tẻ thơm v1 & HTX Minh Tâm v1 are active
        var la1Scope = ReportDraftService.NormalizeScope(new ReportDraftRequest(monthStart, yesterday, [la1ClassId], ["Lunch"]));
        var la1ScopeHash = MonthlyReportCalculator.Hash(MonthlyReportCalculator.CanonicalJson(la1Scope));

        var existingApproved = await db.MonthlyReports.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ScopeHash == la1ScopeHash && r.State == "APPROVED", ct);

        Guid la1ReportId;
        if (existingApproved is null)
        {
            var draft = await monthlyReports.CreateAsync(
                new MonthlyReportCreateRequest(monthStart, yesterday, [la1ClassId], ["Lunch"], Guid.NewGuid()),
                actor,
                ct);
            await monthlyReports.ApproveAsync(
                draft.Id,
                new MonthlyReportApproveRequest(
                    draft.Version,
                    draft.InputsHash,
                    "Duyệt báo cáo bữa trưa 30 ngày lớp Lá 1 - Sơn Ca (sử dụng định mức dinh dưỡng v1 & nhà cung cấp v1)"),
                actor,
                ct);
            la1ReportId = draft.Id;
        }
        else
        {
            la1ReportId = existingApproved.Id;
        }

        // Grant MonthlyReportInspectorScope to thanhtra
        if (!await db.MonthlyReportInspectorScopes.AsNoTracking().AnyAsync(
                s => s.UserId == inspectorId && s.MonthlyReportId == la1ReportId && s.ClassId == la1ClassId && s.RevokedAt == null, ct))
        {
            db.MonthlyReportInspectorScopes.Add(new MonthlyReportInspectorScope
            {
                UserId = inspectorId,
                MonthlyReportId = la1ReportId,
                ClassId = la1ClassId,
                FromDate = monthStart,
                ThroughDate = yesterday,
                GrantedById = adminId
            });
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        // 2. Record Gạo tẻ thơm v2 & HTX Minh Tâm v2 + Recipe v2s AFTER Lá 1 report approval
        var realNow = DateTimeOffset.UtcNow;
        var clockNow = clock.GetUtcNow().ToUniversalTime();
        var v2RecordedAt = clockNow <= realNow ? clockNow : realNow;

        var riceV2 = await db.IngredientVersions.AsNoTracking()
            .FirstOrDefaultAsync(v => v.IngredientId == master.Rice.Id && v.Version == 2, ct);
        if (riceV2 is null)
        {
            riceV2 = new IngredientVersion
            {
                IngredientId = master.Rice.Id,
                Version = 2,
                EnergyKcalPer100G = 360m,
                ProteinGPer100G = 8.4m,
                FatGPer100G = 1.2m,
                CarbGPer100G = 78.5m,
                EdibleFraction = 1m,
                PricePerKg = 26000m,
                EffectiveFrom = yearStartUtc,
                RecordedAt = v2RecordedAt,
                RecordedByUserId = adminId,
                SupersedesId = master.RiceV1.Id,
                Source = "Bảng thành phần dinh dưỡng Việt Nam (VDD - cập nhật định mức gạo mới)",
                SourceRef = "VDD-2026-R2"
            };
            db.IngredientVersions.Add(riceV2);
        }

        var supplier1V2 = await db.SupplierRevisions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.SupplierId == master.MinhTamV1.SupplierId && s.Version == 2, ct);
        if (supplier1V2 is null)
        {
            supplier1V2 = new SupplierRevision
            {
                SupplierId = master.MinhTamV1.SupplierId,
                Version = 2,
                Name = "HTX Thực phẩm Xanh Minh Tâm (VietGAP 2026)",
                Contact = master.MinhTamV1.Contact,
                Reference = "VSATTP-2026-089-R2",
                Reason = "Cập nhật chứng nhận VietGAP mở rộng 2026",
                PriorVersionId = master.MinhTamV1.Id,
                RecordedAt = v2RecordedAt,
                RecordedByUserId = adminId
            };
            db.SupplierRevisions.Add(supplier1V2);
        }

        await EnsureRecipeV2Async(
            db, master.ChaoRecipe.RecipeId, v2RecordedAt, adminId,
            [new(master.Pork, master.PorkV1, 35m), new(master.Rice, riceV2, 45m), new(master.Carrot, master.CarrotV1, 20m)], ct);
        await EnsureRecipeV2Async(
            db, master.ComThitRecipe.RecipeId, v2RecordedAt, adminId,
            [new(master.Pork, master.PorkV1, 65m), new(master.Rice, riceV2, 80m), new(master.Egg, master.EggV1, 25m)], ct);
        await EnsureRecipeV2Async(
            db, master.ComGaRecipe.RecipeId, v2RecordedAt, adminId,
            [new(master.Chicken, master.ChickenV1, 65m), new(master.Rice, riceV2, 80m)], ct);

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        // 3. Recompute Lá 1 report -> stores MonthlyReportRecomputation diff while AS_APPROVED remains immutable
        var existingRecomp = await db.MonthlyReportRecomputations.AsNoTracking()
            .Where(r => r.MonthlyReportId == la1ReportId)
            .OrderByDescending(r => r.RecomputedAt)
            .FirstOrDefaultAsync(ct);

        Guid recomputedArtifactId;
        if (existingRecomp is null)
        {
            var approvedView = await monthlyReports.ReadApprovedAsync(la1ReportId, ct)
                ?? throw new InvalidOperationException("Approved monthly report missing before recomputation.");
            var nowCheck = DateTimeOffset.UtcNow;
            var recomputeAt = clockNow <= nowCheck ? clockNow : nowCheck;
            if (recomputeAt < v2RecordedAt) recomputeAt = nowCheck;

            var recomputed = await monthlyReports.RecomputeAsync(
                la1ReportId,
                new MonthlyReportRecomputeRequest(
                    ExpectedVersion: approvedView.Document.Version,
                    ApprovedHash: approvedView.ApprovedHash,
                    ValidAt: recomputeAt,
                    KnownAt: recomputeAt,
                    Reason: "Đối chiếu lại báo cáo tháng sau khi cập nhật định mức dinh dưỡng Gạo tẻ thơm v2 và HTX Minh Tâm v2"),
                actor,
                ct);
            recomputedArtifactId = recomputed.Document.ArtifactId;
        }
        else
        {
            recomputedArtifactId = existingRecomp.Id;
        }

        // 4. Chồi 1 7-day Lunch DRAFT report [today-7 .. today-1]: INCOMPLETE due to today-2 source gap
        var choiScope = ReportDraftService.NormalizeScope(new ReportDraftRequest(choiDraftStart, yesterday, [choi1ClassId], ["Lunch"]));
        var choiScopeHash = MonthlyReportCalculator.Hash(MonthlyReportCalculator.CanonicalJson(choiScope));
        var existingChoiDraft = await db.MonthlyReports.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ScopeHash == choiScopeHash, ct);

        Guid choiDraftId;
        if (existingChoiDraft is null)
        {
            var choiDraft = await monthlyReports.CreateAsync(
                new MonthlyReportCreateRequest(choiDraftStart, yesterday, [choi1ClassId], ["Lunch"], Guid.NewGuid()),
                actor,
                ct);
            choiDraftId = choiDraft.Id;
        }
        else
        {
            choiDraftId = existingChoiDraft.Id;
        }

        return new SeededReportsSummary(la1ReportId, recomputedArtifactId, choiDraftId);
    }

    private static async Task EnsureRecipeV2Async(
        MealTraceDbContext db,
        Guid recipeId,
        DateTimeOffset recordedAt,
        Guid adminId,
        RecipeLineSpec[] lines,
        CancellationToken ct)
    {
        if (await db.RecipeVersions.AsNoTracking().AnyAsync(v => v.RecipeId == recipeId && v.Version == 2, ct))
            return;

        StageRecipeVersion(
            db, recipeId, 2, recordedAt, adminId,
            "Cập nhật phiên bản công thức theo Gạo tẻ thơm v2",
            lines);
    }

    private static async Task<KitchenMasterData> ResolveLatestMasterDataAsync(
        MealTraceDbContext db,
        KitchenMasterData baseline,
        CancellationToken ct)
    {
        var riceLatest = await db.IngredientVersions.AsNoTracking()
            .Where(v => v.IngredientId == baseline.Rice.Id)
            .OrderByDescending(v => v.Version)
            .FirstAsync(ct);

        var chaoLatest = await db.RecipeVersions.AsNoTracking()
            .Where(v => v.RecipeId == baseline.ChaoRecipe.RecipeId)
            .OrderByDescending(v => v.Version)
            .FirstAsync(ct);
        var comThitLatest = await db.RecipeVersions.AsNoTracking()
            .Where(v => v.RecipeId == baseline.ComThitRecipe.RecipeId)
            .OrderByDescending(v => v.Version)
            .FirstAsync(ct);
        var comGaLatest = await db.RecipeVersions.AsNoTracking()
            .Where(v => v.RecipeId == baseline.ComGaRecipe.RecipeId)
            .OrderByDescending(v => v.Version)
            .FirstAsync(ct);

        return baseline with
        {
            RiceLatest = riceLatest,
            ChaoRecipe = chaoLatest,
            ComThitRecipe = comThitLatest,
            ComGaRecipe = comGaLatest
        };
    }

    private sealed record SeededTodayAndFutureDays(
        MealDay TodayBreakfast,
        MealDay TodayLunch,
        MealDay TodaySnack,
        MenuVersion TodayBreakfastMenuVersion,
        MenuVersion TodayLunchMenuVersion,
        MenuVersion TodaySnackMenuVersion);

    private static async Task<SeededTodayAndFutureDays> EnsureTodayAndFutureMenusAsync(
        MealTraceDbContext db,
        INutritionService nutrition,
        KitchenMasterData master,
        DateOnly today,
        Guid adminId,
        CancellationToken ct)
    {
        var publishedAtToday = VnAt(today.AddDays(-2), 16, 0);
        var publishedAtFuture = VnAt(today.AddDays(-1), 16, 0);

        var todayBreakfast = await EnsureMealDayAsync(db, today, "Breakfast", VnAt(today.AddDays(-1), 21, 5), publishedAtToday, ct);
        var todayLunch = await EnsureMealDayAsync(db, today, "Lunch", VnAt(today, 7, 5), publishedAtToday, ct);
        var todaySnack = await EnsureMealDayAsync(db, today, "Snack", VnAt(today, 7, 5), publishedAtToday, ct);

        var plus1 = today.AddDays(1);
        var plus1Breakfast = await EnsureMealDayAsync(db, plus1, "Breakfast", null, publishedAtFuture, ct);
        var plus1Lunch = await EnsureMealDayAsync(db, plus1, "Lunch", null, publishedAtFuture, ct);
        var plus1Snack = await EnsureMealDayAsync(db, plus1, "Snack", null, publishedAtFuture, ct);

        var plus2 = today.AddDays(2);
        var plus2Breakfast = await EnsureMealDayAsync(db, plus2, "Breakfast", null, publishedAtFuture, ct);
        var plus2Lunch = await EnsureMealDayAsync(db, plus2, "Lunch", null, publishedAtFuture, ct);
        var plus2Snack = await EnsureMealDayAsync(db, plus2, "Snack", null, publishedAtFuture, ct);

        var plus3 = today.AddDays(3);
        var plus3Breakfast = await EnsureMealDayAsync(db, plus3, "Breakfast", null, publishedAtFuture, ct);
        var plus3Lunch = await EnsureMealDayAsync(db, plus3, "Lunch", null, null, ct); // APPROVED, not yet published
        var plus3Snack = await EnsureMealDayAsync(db, plus3, "Snack", null, publishedAtFuture, ct);

        var plus4 = today.AddDays(4);
        var plus4Lunch = await EnsureMealDayAsync(db, plus4, "Lunch", null, null, ct); // DRAFT

        await db.SaveChangesAsync(ct);

        var recipeLookup = BuildRecipeLookup(master);
        var nutritionCache = await ComputePinnedNutritionCacheAsync(nutrition, recipeLookup, ct);

        var todayBreakfastMenu = await EnsurePublishedMenuAsync(
            db, todayBreakfast, [master.ChaoRecipe.Id], 65, publishedAtToday, adminId, recipeLookup, nutritionCache, ct);
        var todayLunchMenu = await EnsurePublishedMenuAsync(
            db, todayLunch, [master.ComThitRecipe.Id, master.CanhRauNgotRecipe.Id], 60, publishedAtToday, adminId, recipeLookup, nutritionCache, ct);
        var todaySnackMenu = await EnsurePublishedMenuAsync(
            db, todaySnack, [master.SuaTuoiRecipe.Id], 60, publishedAtToday, adminId, recipeLookup, nutritionCache, ct);

        await EnsurePublishedMenuAsync(db, plus1Breakfast, [master.ChaoRecipe.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);
        await EnsurePublishedMenuAsync(db, plus1Lunch, [master.ComThitRecipe.Id, master.CanhRauNgotRecipe.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);
        await EnsurePublishedMenuAsync(db, plus1Snack, [master.SuaTuoiRecipe.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);

        await EnsurePublishedMenuAsync(db, plus2Breakfast, [master.ChaoRecipe.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);
        await EnsurePublishedMenuAsync(db, plus2Lunch, [master.ComGaRecipe.Id, master.CanhBiDoRecipe.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);
        await EnsurePublishedMenuAsync(db, plus2Snack, [master.SuaTuoiRecipe.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);

        await EnsurePublishedMenuAsync(db, plus3Breakfast, [master.ChaoRecipe.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);
        await EnsureMenuWithStateAsync(
            db, plus3Lunch, [master.ComThitRecipe.Id, master.CanhRauNgotRecipe.Id], 65, publishedAtFuture, adminId,
            [MenuStates.Draft, MenuStates.Submitted, MenuStates.Approved], ct);
        await EnsurePublishedMenuAsync(db, plus3Snack, [master.SuaTuoiRecipe.Id], 65, publishedAtFuture, adminId, recipeLookup, nutritionCache, ct);

        await EnsureMenuWithStateAsync(
            db, plus4Lunch, [master.ComGaRecipe.Id, master.CanhBiDoRecipe.Id], 65, publishedAtFuture, adminId,
            [MenuStates.Draft], ct);

        return new SeededTodayAndFutureDays(
            todayBreakfast, todayLunch, todaySnack,
            todayBreakfastMenu, todayLunchMenu, todaySnackMenu);
    }

    private static Dictionary<Guid, (Guid RecipeId, string Name, int Version)> BuildRecipeLookup(KitchenMasterData master) =>
        new()
        {
            [master.ChaoRecipe.Id] = (master.ChaoRecipe.RecipeId, "Cháo thịt bằm rau củ", master.ChaoRecipe.Version),
            [master.ComThitRecipe.Id] = (master.ComThitRecipe.RecipeId, "Cơm thịt kho trứng", master.ComThitRecipe.Version),
            [master.CanhRauNgotRecipe.Id] = (master.CanhRauNgotRecipe.RecipeId, "Canh rau ngót thịt bằm", master.CanhRauNgotRecipe.Version),
            [master.ComGaRecipe.Id] = (master.ComGaRecipe.RecipeId, "Cơm gà xé phay", master.ComGaRecipe.Version),
            [master.CanhBiDoRecipe.Id] = (master.CanhBiDoRecipe.RecipeId, "Canh bí đỏ thịt bằm", master.CanhBiDoRecipe.Version),
            [master.AltThitRimRecipe.Id] = (master.AltThitRimRecipe.RecipeId, "Thịt rim mặn ngọt", master.AltThitRimRecipe.Version),
            [master.SuaTuoiRecipe.Id] = (master.SuaTuoiRecipe.RecipeId, "Sữa tươi buổi xế", master.SuaTuoiRecipe.Version),
        };

    private static async Task<Dictionary<Guid, NutritionResponse>> ComputePinnedNutritionCacheAsync(
        INutritionService nutrition,
        Dictionary<Guid, (Guid RecipeId, string Name, int Version)> recipeLookup,
        CancellationToken ct)
    {
        var cache = new Dictionary<Guid, NutritionResponse>();
        foreach (var (rvId, info) in recipeLookup)
            cache[rvId] = await nutrition.CalculateAsync(info.RecipeId, info.Version, new NutritionQuery("pinned"), ct);
        return cache;
    }

    private static async Task<MealDay> EnsureMealDayAsync(
        MealTraceDbContext db,
        DateOnly date,
        string mealType,
        DateTimeOffset? settledAt,
        DateTimeOffset? publishedAt,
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
            if (publishedAt.HasValue && day.PublishedAt is null) day.PublishedAt = publishedAt;
        }
        return day;
    }

    private static async Task<MenuVersion> EnsureMenuWithStateAsync(
        MealTraceDbContext db,
        MealDay day,
        Guid[] recipeVersionIds,
        int plannedPortions,
        DateTimeOffset at,
        Guid actorId,
        string[] states,
        CancellationToken ct)
    {
        var existingMenu = await db.Menus.AsNoTracking().FirstOrDefaultAsync(m => m.MealDayId == day.Id, ct);
        if (existingMenu is not null)
        {
            return await db.MenuVersions.AsNoTracking()
                .Where(mv => mv.MenuId == existingMenu.Id)
                .OrderByDescending(mv => mv.Version)
                .FirstAsync(ct);
        }

        var menu = new Menu { MealDayId = day.Id, CreatedAt = at, CreatedByUserId = actorId };
        var menuVersion = new MenuVersion { MenuId = menu.Id, Version = 1, RecordedAt = at, RecordedByUserId = actorId };
        db.Menus.Add(menu);
        db.MenuVersions.Add(menuVersion);

        for (var i = 0; i < recipeVersionIds.Length; i++)
        {
            db.MenuItems.Add(new MenuItem
            {
                MenuVersionId = menuVersion.Id,
                RecipeVersionId = recipeVersionIds[i],
                PlannedPortions = plannedPortions,
                SortOrder = i + 1
            });
        }

        for (var seq = 0; seq < states.Length; seq++)
        {
            db.MenuTransitions.Add(new MenuTransition
            {
                MenuVersionId = menuVersion.Id,
                Sequence = seq + 1,
                State = states[seq],
                ActorUserId = actorId,
                At = at.AddMinutes(seq)
            });
        }

        return menuVersion;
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
            return await db.MenuVersions.AsNoTracking()
                .Where(mv => mv.MenuId == existingMenu.Id)
                .OrderByDescending(mv => mv.Version)
                .FirstAsync(ct);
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

        string? ageGroup = day.MealType == "Lunch" ? "3-5 tuổi" : null;
        string ageStatus = "not_requested";
        AgeGroupComparison? comparison = null;
        if (ageGroup is not null)
        {
            var ranges = await db.NutrientReferenceRanges.AsNoTracking()
                .Where(r => r.AgeGroup == ageGroup && r.Basis == ReferenceBasis.PerMeal &&
                            (r.MealType == null || r.MealType == day.MealType) && r.RecordedAt <= at)
                .ToListAsync(ct);
            var effectiveRanges = ReferenceTimeline.Effective(ranges, at, at)
                .OrderBy(r => r.Nutrient, StringComparer.Ordinal)
                .ToList();
            if (effectiveRanges.Count > 0)
            {
                var items = effectiveRanges.Select(r =>
                {
                    decimal? val = r.Nutrient switch
                    {
                        "kcal" => totals.Kcal,
                        "proteinG" => totals.ProteinG,
                        "fatG" => totals.FatG,
                        "carbG" => totals.CarbG,
                        _ => null
                    };
                    var st = val is not { } v ? "unknown"
                        : r.MinValue is { } lo && v < lo ? "below"
                        : r.MaxValue is { } hi && v > hi ? "above"
                        : "within";
                    return new AgeGroupComparisonItem(
                        r.Nutrient, val, r.MinValue, r.MaxValue, st, r.Id, r.Source, r.SourceRef, r.Version, r.Basis, r.MealType);
                }).ToList();
                comparison = new AgeGroupComparison(ageGroup, items);
                ageStatus = "compared";
            }
        }

        var refIds = comparison?.Items.Select(i => i.ReferenceId).Distinct().ToList() ?? [];
        var payload = new MenuNutritionPayload(
            MenuService.AlgorithmVersion, rounding, dishPayloads, totals, ageGroup, ageStatus, comparison, refIds);
        var json = JsonSerializer.Serialize(payload, MenuSnapshotJsonOptions);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();

        db.MenuNutritionSnapshots.Add(new MenuNutritionSnapshot
        {
            MenuVersionId = menuVersion.Id,
            AlgorithmVersion = MenuService.AlgorithmVersion,
            AgeGroup = ageGroup,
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

    private static async Task EnsureTodayAbsencesAndExceptionsAsync(
        MealTraceDbContext db,
        Dictionary<string, Student> students,
        MealDay todayLunch,
        MealDay todaySnack,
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
            // Today - Mầm 1: HM-201 timely (yesterday 19:30), HM-202 late Breakfast / timely Lunch & Snack (today 06:30), HM-203 timely multi-day
            (students["HM-201"], phAn.Id, today, today, VnAt(yesterday, 19, 30), "Bé ho nhẹ, gia đình xin nghỉ ăn sáng"),
            (students["HM-202"], phLinh.Id, today, today, VnAt(today, 6, 30), "Gia đình nhắn cô lúc 6h30 bé nghỉ học hôm nay"),
            (students["HM-203"], phChi.Id, today, today.AddDays(3), VnAt(yesterday, 18, 0), "Gia đình về quê thăm ông bà 4 ngày"),
            // Today - Chồi 1: 3 timely for Breakfast (24 - 3 = 21) + 1 reported at 06:40 (late Breakfast -> amended, timely Lunch & Snack -> 24 - 4 = 20)
            (students["HD-202"], adminId, today, today, VnAt(yesterday, 18, 30), "Bé nghỉ ốm có xin phép cô"),
            (students["HD-203"], adminId, today, today, VnAt(yesterday, 18, 30), "Bé nghỉ việc gia đình"),
            (students["HD-207"], adminId, today, today, VnAt(yesterday, 18, 30), "Bé đi khám nha khoa buổi sáng"),
            (students["HD-204"], adminId, today, today, VnAt(today, 6, 40), "Phụ huynh báo bé sốt nhẹ lúc 06h40"),
            // Today - Lá 1: 1 timely (21 - 1 = 20)
            (students["SC-202"], adminId, today, today, VnAt(yesterday, 18, 45), "Phụ huynh báo nghỉ đúng hạn"),
        };

        var studentIds = specs.Select(s => s.Student.Id).Distinct().ToArray();
        var existingAbsences = await db.MealAbsences.AsNoTracking()
            .Where(a => studentIds.Contains(a.StudentId) && a.CancelledAt == null && a.ToDate >= today)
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

        // Cancelled absence audit trail on SC-203 (cancelled before cutoff so SC-203 keeps portion)
        var sc203 = students["SC-203"];
        if (!await db.MealAbsences.AsNoTracking().AnyAsync(
                a => a.StudentId == sc203.Id && a.FromDate == today && a.ToDate == today && a.CancelledAt != null, ct))
        {
            db.MealAbsences.Add(new MealAbsence
            {
                StudentId = sc203.Id,
                ReportedByUserId = adminId,
                SchoolYear = DemoSchoolYear,
                FromDate = today,
                ToDate = today,
                Reason = "Dự kiến đi khám răng nhưng đổi lịch sang tuần sau",
                ReportedAt = VnAt(yesterday, 17, 0),
                CancelledAt = VnAt(yesterday, 18, 0)
            });
        }

        // HM-201 came to school in the morning: restore Lunch & Snack portions before 07:00 cutoff so Mầm 1 stays 20/20/20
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
        if (!await db.MealRegistrations.AnyAsync(r => r.MealDayId == todaySnack.Id && r.StudentId == hm201.Id && r.Sequence == 1, ct))
        {
            db.MealRegistrations.Add(new MealRegistration
            {
                MealDayId = todaySnack.Id,
                StudentId = hm201.Id,
                Sequence = 1,
                WillEat = true,
                RecordedByUserId = gvMam.Id,
                RecordedByName = gvMam.FullName,
                RecordedAt = VnAt(today, 6, 52),
                Reason = "Phụ huynh đưa trẻ đi học lại trước giờ chốt bữa xế"
            });
        }
    }

    private static async Task EnsureTodaySessionsAndAttendanceAsync(
        MealTraceDbContext db,
        MealDecisionService mealDecisions,
        KitchenMasterData master,
        SeededTodayAndFutureDays days,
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
        // 1. Initial v1 settlements for Today Breakfast, Today Lunch, Today Snack
        await EnsureInitialSettlementsAsync(db, mealDecisions, days.TodayBreakfast, VnAt(yesterday, 21, 5), admin.Id.ToString(), ct);
        await EnsureInitialSettlementsAsync(db, mealDecisions, days.TodayLunch, VnAt(today, 7, 5), admin.Id.ToString(), ct);
        await EnsureInitialSettlementsAsync(db, mealDecisions, days.TodaySnack, VnAt(today, 7, 5), admin.Id.ToString(), ct);
        await db.SaveChangesAsync(ct);

        // 2. Today Breakfast full timeline:
        //    Ack T1 (06:10) -> Mầm 1 locked on T1 (06:15, REJECTED HM-205 & EXPIRED HM-202) ->
        //    Lá 1 prepared & served on T1 (06:18, 20/19, 0 FoodSamples, 0 ServingPhotos) ->
        //    Chồi 1 v2 approved (06:20, token advances to T2) + PENDING HD-205 (07:05) => "Cần xác nhận lại"
        var t1Token = await ComputeVersion1SnapshotTokenAsync(db, days.TodayBreakfast.Id, ct);
        await EnsureKitchenAcknowledgementWithTokenAsync(
            db, days.TodayBreakfast, kitchen, t1Token, 61, VnAt(today, 6, 10),
            "Bếp đã tiếp nhận bản chốt sáng v1 (trước khi Chồi 1 duyệt tăng/giảm sang v2).", ct);
        await db.SaveChangesAsync(ct);

        var mam1BreakfastV1 = await db.PortionSettlements.AsNoTracking()
            .Where(s => s.MealDayId == days.TodayBreakfast.Id && s.ClassId == mam1.Id && s.Version == 1)
            .SingleAsync(ct);
        if (!await db.KitchenPreparationLocks.AnyAsync(l => l.MealDayId == days.TodayBreakfast.Id && l.ClassId == mam1.Id, ct))
        {
            db.KitchenPreparationLocks.Add(new KitchenPreparationLock
            {
                MealDayId = days.TodayBreakfast.Id,
                ClassId = mam1.Id,
                SettlementId = mam1BreakfastV1.Id,
                SnapshotToken = t1Token,
                LockedAt = VnAt(today, 6, 15),
                LockedByUserId = kitchen.Id,
                LockedByName = kitchen.FullName,
                Note = "Bếp đã bắt đầu chế biến bữa sáng cho lớp Mầm 1 - Hoa Mai"
            });
        }

        var la1BreakfastV1 = await db.PortionSettlements.AsNoTracking()
            .Where(s => s.MealDayId == days.TodayBreakfast.Id && s.ClassId == la1.Id && s.Version == 1)
            .SingleAsync(ct);
        var chaoDishes = new List<PreparedDishInput>
        {
            new(
                master.ChaoRecipe.Id,
                master.ChaoRecipe.Id,
                null,
                [
                    new IngredientUseInput(
                        master.Pork.Id, master.PorkV1.Id, 700m, "g", "gross",
                        [new SourceAllocationInput(master.PorkMinhTamSource.Id, 700m, "g")], null),
                    new IngredientUseInput(
                        master.Rice.Id, master.RiceLatest.Id, 900m, "g", "gross",
                        [new SourceAllocationInput(master.RiceLot1Source.Id, 900m, "g")], null),
                    new IngredientUseInput(
                        master.Carrot.Id, master.CarrotV1.Id, 400m, "g", "gross",
                        [new SourceAllocationInput(master.CarrotSource.Id, 400m, "g")], null),
                ],
                DishCookedPortions: 20)
        };
        if (!await db.CookingPreparations.AsNoTracking()
                .AnyAsync(p => p.MealDayId == days.TodayBreakfast.Id && p.ClassId == la1.Id, ct))
        {
            db.CookingPreparations.Add(new CookingPreparation
            {
                MealDayId = days.TodayBreakfast.Id,
                ClassId = la1.Id,
                MenuVersionId = days.TodayBreakfastMenuVersion.Id,
                SettlementId = la1BreakfastV1.Id,
                Revision = 1,
                DishesJson = JsonSerializer.Serialize(chaoDishes),
                RecordedByUserId = kitchen.Id,
                RecordedAt = VnAt(today, 6, 16)
            });
        }
        await EnsureClassServingAsync(
            db, days.TodayBreakfast, days.TodayBreakfastMenuVersion.Id, la1.Id, la1BreakfastV1.Id, t1Token,
            VnAt(today, 6, 18), kitchen.Id.ToString(),
            cookedPortions: 20, mealServedPortions: 19,
            varianceReason: "1 trẻ về sớm sau khi chia khẩu phần",
            dishes: chaoDishes.Select(d => d.ToServing(19)).ToList(), ct);

        await EnsureTodayBreakfastAmendmentsAsync(
            db, days.TodayBreakfast, mam1, choi1, students, today, admin, gvMam, gvChoi, kitchen, ct);
        await db.SaveChangesAsync(ct);

        // 3. Today Lunch: Acknowledged, 0 locks, 0 preparations, 0 servings, 0 pending, 0 samples
        await EnsureKitchenAcknowledgementForLatestAsync(
            db, days.TodayLunch, kitchen, VnAt(today, 7, 15),
            "Bếp đã tiếp nhận đủ 60 suất trưa (20/20/20).", ct);

        // 4. Today Snack: Acknowledged, 0 locks, 0 preparations, 0 servings, exactly 2 PENDING amendments on Lá 1
        await EnsureKitchenAcknowledgementForLatestAsync(
            db, days.TodaySnack, kitchen, VnAt(today, 7, 20),
            "Bếp đã tiếp nhận đủ 60 suất xế (20/20/20).", ct);
        await EnsureTodaySnackPendingAmendmentsAsync(
            db, days.TodaySnack, la1, students, today, gvLa, ct);
        await db.SaveChangesAsync(ct);

        // 5. Teacher Attendance on Today across all 3 classes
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
                RequestedAt = VnAt(today, 6, 11)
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
                ReviewedAt = VnAt(today, 6, 12)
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
                RequestedAt = VnAt(today, 6, 13)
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
                ReviewedAt = VnAt(today, 6, 15)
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
                RequestedAt = VnAt(today, 6, 17)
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

    private static async Task EnsureTodaySnackPendingAmendmentsAsync(
        MealTraceDbContext db,
        MealDay todaySnack,
        SchoolClass la1,
        Dictionary<string, Student> students,
        DateOnly today,
        ApplicationUser gvLa,
        CancellationToken ct)
    {
        var la1SnackV1 = await db.PortionSettlements.AsNoTracking()
            .Include(s => s.Decisions)
            .SingleAsync(s => s.MealDayId == todaySnack.Id && s.ClassId == la1.Id && s.Version == 1, ct);

        var targets = new (string Code, int Minute, string Reason)[]
        {
            ("SC-204", 25, "Phụ huynh đón bé sớm sau ngủ trưa, đề xuất giảm 1 suất xế"),
            ("SC-205", 26, "Bé nghỉ đột xuất buổi chiều, đề xuất giảm 1 suất xế"),
        };

        foreach (var (code, minute, reason) in targets)
        {
            var student = students[code];
            if (await db.PortionAmendments.AnyAsync(
                    a => a.BaseSettlementId == la1SnackV1.Id && a.StudentId == student.Id, ct))
                continue;

            var enrollmentId = la1SnackV1.Decisions.FirstOrDefault(d => d.StudentId == student.Id)?.EnrollmentId;
            db.PortionAmendments.Add(new PortionAmendment
            {
                BaseSettlementId = la1SnackV1.Id,
                StudentId = student.Id,
                StudentName = student.FullName,
                StudentCode = student.StudentCode,
                EnrollmentId = enrollmentId,
                WasEating = true,
                WillEat = false,
                Quantity = 1,
                IsQuantityOnly = false,
                Students =
                [
                    new PortionAmendmentStudent
                    {
                        StudentId = student.Id,
                        StudentName = student.FullName,
                        StudentCode = student.StudentCode,
                        EnrollmentId = enrollmentId
                    }
                ],
                Reason = reason,
                RequestedBy = gvLa.Id,
                RequestedByName = gvLa.FullName,
                RequestedAt = VnAt(today, 7, minute)
            });
        }
    }

    private static async Task<string> ComputeVersion1SnapshotTokenAsync(MealTraceDbContext db, Guid mealDayId, CancellationToken ct)
    {
        var v1Ids = await db.PortionSettlements.AsNoTracking()
            .Where(s => s.MealDayId == mealDayId && s.ClassId != null && s.Version == 1)
            .OrderBy(s => s.ClassId!.Value)
            .Select(s => s.Id.ToString("N"))
            .ToListAsync(ct);

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{mealDayId:N}:{string.Join(":", v1Ids)}")));
    }

    private static async Task<string> ComputeLatestSnapshotTokenAsync(MealTraceDbContext db, Guid mealDayId, CancellationToken ct)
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

    private static async Task EnsureKitchenAcknowledgementWithTokenAsync(
        MealTraceDbContext db,
        MealDay day,
        ApplicationUser kitchen,
        string token,
        int portionsCount,
        DateTimeOffset acknowledgedAt,
        string note,
        CancellationToken ct)
    {
        var ackBy = kitchen.Id.ToString();
        if (await db.SettlementAcknowledgements.AnyAsync(
                a => a.MealDayId == day.Id && a.AcknowledgedBy == ackBy && a.SnapshotToken == token, ct))
            return;

        db.SettlementAcknowledgements.Add(new SettlementAcknowledgement
        {
            MealDayId = day.Id,
            AcknowledgedAt = acknowledgedAt,
            AcknowledgedBy = ackBy,
            AcknowledgedByName = kitchen.FullName,
            PortionsCount = portionsCount,
            SnapshotToken = token,
            Note = note
        });
    }

    private static async Task EnsureKitchenAcknowledgementForLatestAsync(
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

        await EnsureKitchenAcknowledgementWithTokenAsync(
            db, day, kitchen, token, latestPerClass.Sum(x => x.Count), acknowledgedAt, note, ct);
    }

    private static async Task EnsureClassServingAsync(
        MealTraceDbContext db,
        MealDay day,
        Guid menuVersionId,
        Guid classId,
        Guid settlementId,
        string snapshotToken,
        DateTimeOffset recordedAt,
        string responsibleStaffId,
        int cookedPortions,
        int mealServedPortions,
        string? varianceReason,
        List<ServedDishInput> dishes,
        CancellationToken ct)
    {
        if (await db.Servings.AnyAsync(s => s.MealDayId == day.Id && s.ClassId == classId, ct))
            return;

        var serving = new Serving
        {
            MealDayId = day.Id,
            ClassId = classId,
            CreatedAt = recordedAt
        };
        var version = new ServingVersion
        {
            Serving = serving,
            Version = 1,
            MenuVersionId = menuVersionId,
            SettlementId = settlementId,
            SnapshotToken = snapshotToken,
            RecordedAt = recordedAt,
            ResponsibleStaffId = responsibleStaffId,
            CookedPortions = cookedPortions,
            MealServedPortions = mealServedPortions,
            VarianceReason = varianceReason
        };

        foreach (var dishInput in dishes)
        {
            var dish = new ServedDish
            {
                ServingVersion = version,
                PlannedRecipeVersionId = dishInput.PlannedRecipeVersionId,
                ActualRecipeVersionId = dishInput.ActualRecipeVersionId,
                ServedPortions = dishInput.ServedPortions,
                DishCookedPortions = dishInput.DishCookedPortions,
                SubstitutionReason = dishInput.SubstitutionReason
            };

            foreach (var ingInput in dishInput.Ingredients)
            {
                var use = new IngredientUse
                {
                    ServedDish = dish,
                    IngredientId = ingInput.IngredientId,
                    NutrientVersionId = ingInput.NutrientVersionId,
                    Quantity = ingInput.Quantity,
                    Unit = ingInput.Unit,
                    WeightBasis = ingInput.WeightBasis,
                    MissingQuantity = ingInput.SourceGap?.MissingQuantity,
                    MissingReason = ingInput.SourceGap?.Reason
                };
                foreach (var alloc in ingInput.Allocations)
                {
                    use.Allocations.Add(new SourceAllocation
                    {
                        IngredientUse = use,
                        SourceEntryVersionId = alloc.SourceEntryVersionId,
                        Quantity = alloc.Quantity,
                        Unit = alloc.Unit
                    });
                }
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

    private static async Task EnsureSameDayOrFreshDemoAsync(
        MealTraceDbContext db,
        DateOnly today,
        CancellationToken ct)
    {
        var anchorDates = new List<DateOnly>();

        var demoYearExists = await db.AcademicYears.AsNoTracking()
            .AnyAsync(y => y.Code == DemoSchoolYear, ct);

        if (demoYearExists)
        {
            var minBreakfastDate = await db.MealDays.AsNoTracking()
                .Where(d => d.SchoolYear == DemoSchoolYear && d.MealType == "Breakfast")
                .OrderBy(d => d.Date)
                .Select(d => (DateOnly?)d.Date)
                .FirstOrDefaultAsync(ct);
            if (minBreakfastDate.HasValue)
                anchorDates.Add(minBreakfastDate.Value.AddDays(1));
        }

        var prevScopeThrough = await db.MonthlyReportInspectorScopes.AsNoTracking()
            .Join(
                db.Users.AsNoTracking().Where(u => u.Email == InspectorEmail),
                s => s.UserId,
                u => u.Id,
                (s, _) => (DateOnly?)s.ThroughDate)
            .OrderByDescending(d => d)
            .FirstOrDefaultAsync(ct);
        if (prevScopeThrough.HasValue)
            anchorDates.Add(prevScopeThrough.Value.AddDays(1));

        var sampleCodes = await db.FoodSamples.AsNoTracking()
            .Where(s => s.Code.StartsWith("MT-") && s.Code.EndsWith("-DEMO0001"))
            .Select(s => s.Code)
            .ToListAsync(ct);

        foreach (var code in sampleCodes)
        {
            var match = Regex.Match(code, @"^MT-(\d{6})-DEMO0001$");
            if (match.Success &&
                DateOnly.TryParseExact(
                    match.Groups[1].Value,
                    "yyMMdd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var sampleYesterday))
            {
                anchorDates.Add(sampleYesterday.AddDays(1));
            }
        }

        var mismatched = anchorDates.FirstOrDefault(d => d != today);
        if (mismatched != default)
        {
            throw new InvalidOperationException(
                $"Cơ sở dữ liệu demo hiện đang gắn với ngày anchor {mismatched:yyyy-MM-dd} (UTC+7), " +
                $"khác với ngày hiện tại {today:yyyy-MM-dd}. Không thể seed nối sang ngày mới khi chưa reset " +
                "vì sẽ phát sinh báo cáo MonthlyReport chồng lấn, nhân đôi mã mẫu lưu DEMO và làm sai trạng thái sạch " +
                "của các phiên hôm nay. Vui lòng chạy lại với -Reset (.\\be\\scripts\\wf0304-demo\\run-demo-seed.ps1 -Reset).");
        }
    }

    private static (bool DirectoryExists, Dictionary<string, ResolvedDemoPhotoInput> Inputs) ResolveDemoPhotoInputs(
        string? demoPhotosDir)
    {
        var hasDir = !string.IsNullOrWhiteSpace(demoPhotosDir);
        var dirExists = hasDir && Directory.Exists(demoPhotosDir);

        var result = new Dictionary<string, ResolvedDemoPhotoInput>(StringComparer.Ordinal);
        var seenOriginalHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var seenServedHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var spec in PhotoSlotSpecs)
        {
            var candidatePath = dirExists ? FindUniqueSlotPhotoPath(demoPhotosDir!, spec) : null;
            if (candidatePath is not null)
            {
                var fileBytes = File.ReadAllBytes(candidatePath);
                var contentType = GetPhotoContentType(candidatePath);
                SanitizedPhotoMedia media;
                try
                {
                    media = PhotoMediaSanitizer.SanitizeAndValidate(fileBytes, contentType);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(
                        $"Ảnh demo cho slot '{spec.SlotKey}' tại '{candidatePath}' không hợp lệ: {ex.Message}",
                        ex);
                }

                if (seenOriginalHashes.TryGetValue(media.OriginalSha256, out var duplicateOriginalSlot))
                {
                    throw new InvalidOperationException(
                        $"Ảnh demo cho slot '{spec.SlotKey}' bị trùng nội dung với slot '{duplicateOriginalSlot}' " +
                        $"(Original SHA-256 = {media.OriginalSha256}). Mỗi vai trò ảnh bắt buộc là ảnh riêng biệt.");
                }

                if (seenServedHashes.TryGetValue(media.ServedSha256, out var duplicateServedSlot))
                {
                    throw new InvalidOperationException(
                        $"Ảnh demo cho slot '{spec.SlotKey}' sau khi làm sạch EXIF bị trùng nội dung với slot '{duplicateServedSlot}' " +
                        $"(Served SHA-256 = {media.ServedSha256}). Mỗi vai trò ảnh bắt buộc là ảnh riêng biệt.");
                }

                seenOriginalHashes[media.OriginalSha256] = spec.SlotKey;
                seenServedHashes[media.ServedSha256] = spec.SlotKey;

                result[spec.SlotKey] = new ResolvedDemoPhotoInput(spec, media, FromConfiguredFile: true, candidatePath);
            }
            else
            {
                var fallbackBytes = BuildMinimalValidPng(spec.FallbackR, spec.FallbackG, spec.FallbackB);
                var fallbackMedia = PhotoMediaSanitizer.SanitizeAndValidate(fallbackBytes, "image/png");
                result[spec.SlotKey] = new ResolvedDemoPhotoInput(spec, fallbackMedia, FromConfiguredFile: false, null);
            }
        }

        return (dirExists, result);
    }

    private static string? FindUniqueSlotPhotoPath(string demoPhotosDir, DemoPhotoSlotSpec spec)
    {
        var searchDirectories = new[]
        {
            Path.Combine(demoPhotosDir, spec.Subdirectory),
            demoPhotosDir
        };

        var matches = new List<string>();
        foreach (var dir in searchDirectories)
        {
            if (!Directory.Exists(dir))
                continue;

            foreach (var file in Directory.GetFiles(dir))
            {
                var ext = Path.GetExtension(file);
                if (!IsSupportedPhotoExtension(ext))
                    continue;

                var stem = Path.GetFileNameWithoutExtension(file);
                if (string.Equals(stem, spec.SlotKey, StringComparison.OrdinalIgnoreCase))
                    matches.Add(Path.GetFullPath(file));
            }
        }

        var distinctMatches = matches.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (distinctMatches.Count > 1)
        {
            throw new InvalidOperationException(
                $"Phát hiện {distinctMatches.Count} file cho cùng slot '{spec.SlotKey}' trong '{demoPhotosDir}': " +
                $"{string.Join(", ", distinctMatches)}. Vui lòng chỉ giữ 1 file (.png/.jpg/.jpeg) cho mỗi slot.");
        }

        return distinctMatches.Count == 1 ? distinctMatches[0] : null;
    }

    private static bool IsSupportedPhotoExtension(string? ext) =>
        string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase);

    private static string GetPhotoContentType(string filePath)
    {
        var ext = Path.GetExtension(filePath);
        return string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";
    }

    private static void EmitDemoPhotoNoticeIfNotReady(DemoPhotosSeedReport photoReport)
    {
        if (photoReport.PresentationReady)
            return;

        Console.WriteLine("[CANH BAO ANH DEMO] Ảnh minh chứng hiện CHƯA đạt chuẩn trình diễn hội đồng (đang dùng/giữ placeholder PNG 1x1 tối giản).");
        if (string.IsNullOrWhiteSpace(photoReport.ConfiguredDirectory))
        {
            Console.WriteLine("[CANH BAO ANH DEMO] Chưa cấu hình Seed:DemoPhotosDir (hoặc -DemoPhotosDir).");
        }
        else if (!photoReport.DirectoryExists)
        {
            Console.WriteLine($"[CANH BAO ANH DEMO] Thư mục Seed:DemoPhotosDir không tồn tại: {photoReport.ConfiguredDirectory}");
        }

        if (photoReport.MissingSlots.Count > 0)
        {
            Console.WriteLine($"[CANH BAO ANH DEMO] Các slot đang dùng fallback 1x1: {string.Join(", ", photoReport.MissingSlots)}");
        }

        if (photoReport.UsedExistingFallbackInDb)
        {
            Console.WriteLine("[CANH BAO ANH DEMO] DB hiện đang giữ ảnh fallback 1x1 từ lần seed trước. Để nạp ảnh thật thay thế, hãy chạy lại với -Reset -DemoPhotosDir <thư-mục-ảnh>.");
        }

        Console.WriteLine("[CANH BAO ANH DEMO] Ảnh fallback 1x1 chỉ dùng để vượt qua kiểm tra kỹ thuật MIME/SHA-256 khi thiếu file, KHÔNG dùng trình diễn.");
        Console.WriteLine("[CANH BAO ANH DEMO] Đặt 3 ảnh thật khác nhau (.png/.jpg/.jpeg) theo tên: food-samples/sample-active.*, food-samples/sample-disposed.*, serving-photos/serving-tray.*");
    }

    private static byte[] BuildMinimalValidPng(byte red, byte green, byte blue)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WritePngChunk(ms, "IHDR"u8, [0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x02, 0x00, 0x00, 0x00]);

        byte[] compressedIdat;
        using (var idatStream = new MemoryStream())
        {
            using (var zlib = new ZLibStream(idatStream, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write([0x00, red, green, blue]);
            }
            compressedIdat = idatStream.ToArray();
        }

        WritePngChunk(ms, "IDAT"u8, compressedIdat);
        WritePngChunk(ms, "IEND"u8, []);
        return ms.ToArray();

        static void WritePngChunk(MemoryStream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
        {
            Span<byte> lenBytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(lenBytes, (uint)data.Length);
            stream.Write(lenBytes);

            var crcInput = new byte[4 + data.Length];
            type.CopyTo(crcInput);
            data.CopyTo(crcInput.AsSpan(4));
            stream.Write(crcInput);

            Span<byte> crcBytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(crcBytes, ComputePngCrc32(crcInput));
            stream.Write(crcBytes);
        }

        static uint ComputePngCrc32(ReadOnlySpan<byte> data)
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

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException($"Không thể {operation}: {string.Join("; ", result.Errors.Select(x => x.Description))}");
    }
}
