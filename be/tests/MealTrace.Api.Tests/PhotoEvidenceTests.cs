using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Application.Dtos.Meals;
using MealTrace.Application.Features.Kitchen;
using MealTrace.Application.Features.Meals;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
using MealTrace.Infrastructure.Identity;
using MealTrace.Infrastructure.Persistence;
using MealTrace.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static MealTrace.Api.Tests.AuthenticationTests;
using static MealTrace.Api.Tests.KitchenSettlementTests;
using static MealTrace.Api.Tests.MealExceptionTests;

namespace MealTrace.Api.Tests;

public sealed class PhotoEvidenceTests
{
    private sealed record PhotoHarness(
        AuthTestFactory Factory,
        HttpClient Client,
        TestClock Clock,
        Scenario Seed,
        string KitchenEmail,
        Guid ServingId,
        Guid ServingVersionId,
        Guid ParentId,
        string ParentEmail,
        Guid InspectorId,
        string InspectorEmail) : IDisposable
    {
        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }

    // ---- Media Sanitizer & Storage Unit Tests ----

    [Fact]
    public void Sanitizer_StripsJpegExifAndCom_PreservesStuffingRstTemFillBytes()
    {
        var jpegWithExif = BuildTestJpeg(includeApp1Exif: true, includeCom: true, includeScanSpecials: true);
        var originalSha = Sha256Hex(jpegWithExif);

        var result = PhotoMediaSanitizer.SanitizeAndValidate(jpegWithExif, "IMAGE/JPEG");

        Assert.Equal("image/jpeg", result.ContentType);
        Assert.Equal("jpg", result.Extension);
        Assert.Equal(originalSha, result.OriginalSha256);
        Assert.True(result.ExifStripped);
        Assert.NotEqual(result.OriginalSha256, result.ServedSha256);
        Assert.True(result.ServedSizeBytes < result.OriginalSizeBytes);
        AssertBytesHelper.DoesNotContainSequence("GPS_LAT", result.ServedBytes);
        AssertBytesHelper.DoesNotContainSequence("Exif", result.ServedBytes);
        AssertBytesHelper.DoesNotContainSequence("SecretComment", result.ServedBytes);

        // Stripped bytes remain valid JPEG with ExifStripped = false on re-parse.
        var reparsed = PhotoMediaSanitizer.SanitizeAndValidate(result.ServedBytes, "image/jpeg");
        Assert.False(reparsed.ExifStripped);
        Assert.Equal(result.ServedSha256, reparsed.ServedSha256);
    }

    [Fact]
    public void Sanitizer_StripsPngExifAndText_PreservesValidChunks()
    {
        var pngWithMeta = BuildTestPng(includeExif: true, includeText: true);
        var originalSha = Sha256Hex(pngWithMeta);

        var result = PhotoMediaSanitizer.SanitizeAndValidate(pngWithMeta, "image/png");

        Assert.Equal("image/png", result.ContentType);
        Assert.Equal("png", result.Extension);
        Assert.Equal(originalSha, result.OriginalSha256);
        Assert.True(result.ExifStripped);
        Assert.NotEqual(result.OriginalSha256, result.ServedSha256);
        AssertBytesHelper.DoesNotContainSequence("eXIf", result.ServedBytes);
        AssertBytesHelper.DoesNotContainSequence("tEXt", result.ServedBytes);
        AssertBytesHelper.DoesNotContainSequence("GPS_PNG", result.ServedBytes);

        var reparsed = PhotoMediaSanitizer.SanitizeAndValidate(result.ServedBytes, "image/png");
        Assert.False(reparsed.ExifStripped);
        Assert.Equal(result.ServedSha256, reparsed.ServedSha256);
    }

    [Fact]
    public void Sanitizer_RejectsSpoofedCorruptedOversizeAndUnsupportedMedia()
    {
        var validJpeg = BuildTestJpeg(includeApp1Exif: false);
        var validPng = BuildTestPng(includeExif: false);

        var emptyEx = Assert.Throws<KitchenException>(() => PhotoMediaSanitizer.SanitizeAndValidate([], "image/jpeg"));
        Assert.Equal(400, emptyEx.Status);
        Assert.Equal("INVALID_IMAGE_CONTENT", emptyEx.Code);

        var oversize = new byte[PhotoMediaSanitizer.MaxPhotoBytes + 1];
        var oversizeEx = Assert.Throws<KitchenException>(() => PhotoMediaSanitizer.SanitizeAndValidate(oversize, "image/jpeg"));
        Assert.Equal(413, oversizeEx.Status);
        Assert.Equal("FILE_TOO_LARGE", oversizeEx.Code);

        var badTypeEx = Assert.Throws<KitchenException>(() => PhotoMediaSanitizer.SanitizeAndValidate(validJpeg, "image/webp"));
        Assert.Equal(400, badTypeEx.Status);
        Assert.Equal("INVALID_CONTENT_TYPE", badTypeEx.Code);

        var pngAsJpeg = Assert.Throws<KitchenException>(() => PhotoMediaSanitizer.SanitizeAndValidate(validPng, "image/jpeg"));
        Assert.Equal(400, pngAsJpeg.Status);
        Assert.Equal("INVALID_IMAGE_CONTENT", pngAsJpeg.Code);

        var jpegAsPng = Assert.Throws<KitchenException>(() => PhotoMediaSanitizer.SanitizeAndValidate(validJpeg, "image/png"));
        Assert.Equal(400, jpegAsPng.Status);
        Assert.Equal("INVALID_IMAGE_CONTENT", jpegAsPng.Code);

        var htmlBytes = Encoding.UTF8.GetBytes("<html><body><script>alert(1)</script></body></html>");
        var htmlEx = Assert.Throws<KitchenException>(() => PhotoMediaSanitizer.SanitizeAndValidate(htmlBytes, "image/jpeg"));
        Assert.Equal(400, htmlEx.Status);
        Assert.Equal("INVALID_IMAGE_CONTENT", htmlEx.Code);

        var truncatedJpeg = validJpeg[..^2];
        var truncEx = Assert.Throws<KitchenException>(() => PhotoMediaSanitizer.SanitizeAndValidate(truncatedJpeg, "image/jpeg"));
        Assert.Equal(400, truncEx.Status);
        Assert.Equal("INVALID_IMAGE_CONTENT", truncEx.Code);

        var badCrcPng = (byte[])validPng.Clone();
        badCrcPng[18] ^= 0xFF; // corrupt IHDR CRC or payload
        var badPngEx = Assert.Throws<KitchenException>(() => PhotoMediaSanitizer.SanitizeAndValidate(badCrcPng, "image/png"));
        Assert.Equal(400, badPngEx.Status);
        Assert.Equal("INVALID_IMAGE_CONTENT", badPngEx.Code);

        var trailingPng = validPng.Concat(new byte[] { 0x01, 0x02 }).ToArray();
        Assert.Equal(400, Assert.Throws<KitchenException>(() => PhotoMediaSanitizer.SanitizeAndValidate(trailingPng, "image/png")).Status);
    }

    [Fact]
    public async Task LocalPhotoStorage_RejectsPathTraversalAndCleansUpOrphanTempFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), "mealtrace-storage-unit", Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new LocalPhotoStorage(new PhotoStorageOptions(root), NullLogger<LocalPhotoStorage>.Instance);
            var validKey = $"{Guid.NewGuid():N}/{Guid.NewGuid():N}.jpg";
            var payload = BuildTestJpeg(includeApp1Exif: false);
            var sha = Sha256Hex(payload);

            await storage.WriteAtomicVerifiedAsync(validKey, payload, sha);
            Assert.True(await storage.ExistsAsync(validKey));
            Assert.Equal(payload, await storage.ReadBytesAsync(validKey));

            foreach (var badKey in new[]
            {
                "",
                "../escape.jpg",
                "..\\escape.jpg",
                $"{Guid.NewGuid():N}/../../escape.jpg",
                $"{Guid.NewGuid():N}/{Guid.NewGuid():N}.gif",
                $"{Guid.NewGuid():D}/{Guid.NewGuid():N}.jpg"
            })
            {
                await Assert.ThrowsAsync<ArgumentException>(() => storage.ExistsAsync(badKey));
                await Assert.ThrowsAsync<ArgumentException>(() => storage.ReadBytesAsync(badKey));
                await Assert.ThrowsAsync<ArgumentException>(() => storage.WriteAtomicVerifiedAsync(badKey, payload, sha));
            }

            var staleTmp = Path.Combine(root, "stale.tmp");
            Directory.CreateDirectory(root);
            await File.WriteAllBytesAsync(staleTmp, [1, 2, 3]);
            File.SetLastWriteTimeUtc(staleTmp, DateTime.UtcNow.AddHours(-2));

            var cleaned = await storage.CleanupOrphanTempFilesAsync(TimeSpan.FromHours(1));
            Assert.Equal(1, cleaned);
            Assert.False(File.Exists(staleTmp));
            Assert.True(await storage.ExistsAsync(validKey));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    // ---- Acceptance 1: Upload, Offline Retry x3, Offset/Clock Skew, Orphan Recovery, Concurrent Race ----

    [Fact]
    public Task Acceptance1_UploadRetryOffsetClockSkewAndStagingRecovery_Sqlite() =>
        RunAcceptance1Async(postgres: false);

    [PostgresFact]
    public Task Acceptance1_UploadRetryOffsetClockSkewAndConcurrentRace_Postgres() =>
        RunAcceptance1Async(postgres: true);

    private static async Task RunAcceptance1Async(bool postgres)
    {
        using var h = await CreatePhotoHarnessAsync(postgres);
        await Authorize(h.Client, h.KitchenEmail, h.Seed.Password);

        var jpegBytes = BuildTestJpeg(includeApp1Exif: true, includeCom: true);
        var sha = Sha256Hex(jpegBytes);
        var clientPhotoId = Guid.NewGuid();
        var capturedAtVn = new DateTimeOffset(2026, 11, 25, 11, 5, 0, TimeSpan.FromHours(7));
        h.Clock.Set(new DateTimeOffset(2026, 11, 25, 4, 6, 12, TimeSpan.Zero));

        // First upload -> 201 Created
        using var firstRes = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, clientPhotoId, capturedAtVn, sha, "image/jpeg", jpegBytes);
        Assert.Equal(HttpStatusCode.Created, firstRes.StatusCode);
        Assert.Contains("no-store", firstRes.Headers.CacheControl!.ToString());
        var created = (await firstRes.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal(clientPhotoId, created.ClientPhotoId);
        Assert.Equal(h.ServingVersionId, created.ServingVersionId);
        Assert.Equal("SYNCED", created.SyncState);
        Assert.Equal("PENDING_REVIEW", created.ReviewState);
        Assert.Equal(TimeSpan.FromHours(7), created.CapturedAt.Offset);
        Assert.Equal(capturedAtVn, created.CapturedAt);
        Assert.Equal(h.Clock.GetUtcNow(), created.ReceivedAt);
        Assert.False(created.ClockSkewFlagged);

        // Offline retry x3 -> 200 OK with identical ID & timestamps
        for (var i = 0; i < 3; i++)
        {
            using var retryRes = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, clientPhotoId, capturedAtVn, sha, "image/jpeg", jpegBytes);
            Assert.Equal(HttpStatusCode.OK, retryRes.StatusCode);
            var replay = (await retryRes.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
            Assert.Equal(created.Id, replay.Id);
            Assert.Equal(created.ReceivedAt, replay.ReceivedAt);
            Assert.Equal(TimeSpan.FromHours(7), replay.CapturedAt.Offset);
            Assert.Equal("SYNCED", replay.SyncState);
        }

        // Verify 1 DB row, 1 stored file, 0 temp files
        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            Assert.Equal(1, await db.ServingPhotos.CountAsync(p => p.ServingId == h.ServingId && p.ClientPhotoId == clientPhotoId));
        }

        Assert.Single(Directory.GetFiles(h.Factory.PhotoStorageRoot, "*", SearchOption.AllDirectories),
            f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(Directory.GetFiles(h.Factory.PhotoStorageRoot, "*.tmp", SearchOption.AllDirectories));

        // Clock skew flagged when client capturedAt is > 5 minutes ahead of server receivedAt
        var skewedClientPhotoId = Guid.NewGuid();
        var futureCapturedAt = h.Clock.GetUtcNow().ToOffset(TimeSpan.FromHours(7)).AddMinutes(10);
        using var skewRes = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, skewedClientPhotoId, futureCapturedAt, sha, "image/jpeg", jpegBytes);
        Assert.Equal(HttpStatusCode.Created, skewRes.StatusCode);
        var skewed = (await skewRes.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
        Assert.True(skewed.ClockSkewFlagged);

        // STAGING orphan recovery on retry
        var orphanClientPhotoId = Guid.NewGuid();
        var orphanPhotoId = Guid.NewGuid();
        var sanitized = PhotoMediaSanitizer.SanitizeAndValidate(jpegBytes, "image/jpeg");
        var orphanKey = $"{h.ServingId:N}/{orphanPhotoId:N}.jpg";
        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var kitchenUser = await db.Users.SingleAsync(u => u.Email == h.KitchenEmail);
            db.ServingPhotos.Add(new ServingPhoto
            {
                Id = orphanPhotoId,
                ServingId = h.ServingId,
                ServingVersionId = h.ServingVersionId,
                ClientPhotoId = orphanClientPhotoId,
                UploadedByUserId = kitchenUser.Id,
                OriginalSha256 = sanitized.OriginalSha256,
                ServedSha256 = sanitized.ServedSha256,
                ContentType = sanitized.ContentType,
                OriginalSizeBytes = sanitized.OriginalSizeBytes,
                ServedSizeBytes = sanitized.ServedSizeBytes,
                ExifStripped = sanitized.ExifStripped,
                ObjectKey = orphanKey,
                StorageState = "STAGING",
                SyncState = "STAGING",
                CapturedAt = capturedAtVn.ToUniversalTime(),
                CapturedAtOffsetMinutes = 420,
                ReceivedAt = h.Clock.GetUtcNow(),
                ClockSkewFlagged = false,
                ReviewState = "PENDING_REVIEW",
                ReviewVersion = 1
            });
            await db.SaveChangesAsync();
        }

        // Before recovery: STAGING is hidden from kitchen detail GET
        Assert.Equal(HttpStatusCode.NotFound, (await h.Client.GetAsync($"/api/kitchen/photos/{orphanPhotoId}")).StatusCode);

        // Retry recovers STAGING orphan -> writes verified bytes & transitions to FINALIZED / SYNCED
        using var recoveredRes = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, orphanClientPhotoId, capturedAtVn, sha, "image/jpeg", jpegBytes);
        Assert.Equal(HttpStatusCode.OK, recoveredRes.StatusCode);
        var recovered = (await recoveredRes.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
        Assert.Equal(orphanPhotoId, recovered.Id);
        Assert.Equal("SYNCED", recovered.SyncState);

        var recoveredDetail = await h.Client.GetFromJsonAsync<PhotoDetailResponse>($"/api/kitchen/photos/{orphanPhotoId}");
        Assert.NotNull(recoveredDetail);
        Assert.Equal("SYNCED", recoveredDetail.SyncState);
        Assert.True(File.Exists(Path.Combine(h.Factory.PhotoStorageRoot, orphanKey.Replace('/', Path.DirectorySeparatorChar))));

        if (!postgres)
        {
            return;
        }

        // Concurrent 3x identical upload race on PostgreSQL -> 1 Created (201), 2 OK (200), 1 DB row, 1 file
        var raceClientPhotoId = Guid.NewGuid();
        using var c1 = h.Factory.CreateClient();
        using var c2 = h.Factory.CreateClient();
        using var c3 = h.Factory.CreateClient();
        await Authorize(c1, h.KitchenEmail, h.Seed.Password);
        await Authorize(c2, h.KitchenEmail, h.Seed.Password);
        await Authorize(c3, h.KitchenEmail, h.Seed.Password);

        var raceResponses = await Task.WhenAll(
            UploadPhotoAsync(c1, h.ServingId, h.ServingVersionId, raceClientPhotoId, capturedAtVn, sha, "image/jpeg", jpegBytes),
            UploadPhotoAsync(c2, h.ServingId, h.ServingVersionId, raceClientPhotoId, capturedAtVn, sha, "image/jpeg", jpegBytes),
            UploadPhotoAsync(c3, h.ServingId, h.ServingVersionId, raceClientPhotoId, capturedAtVn, sha, "image/jpeg", jpegBytes));

        Assert.Single(raceResponses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(2, raceResponses.Count(r => r.StatusCode == HttpStatusCode.OK));

        var p0 = (await raceResponses[0].Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
        var p1 = (await raceResponses[1].Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
        var p2 = (await raceResponses[2].Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
        Assert.Equal(p0.Id, p1.Id);
        Assert.Equal(p0.Id, p2.Id);

        foreach (var r in raceResponses)
        {
            r.Dispose();
        }

        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            Assert.Equal(1, await db.ServingPhotos.CountAsync(p => p.ServingId == h.ServingId && p.ClientPhotoId == raceClientPhotoId));
        }
        Assert.Empty(Directory.GetFiles(h.Factory.PhotoStorageRoot, "*.tmp", SearchOption.AllDirectories));
    }

    // ---- Acceptance 2: Review -> Linked Parent Private Retrieval -> Security & Authorization ----

    [Fact]
    public Task Acceptance2_ReviewAndPrivateGuardianRetrievalWithStrictAuthorization_Sqlite() =>
        RunAcceptance2Async(postgres: false);

    [PostgresFact]
    public Task Acceptance2_ReviewAndPrivateGuardianRetrievalWithStrictAuthorization_Postgres() =>
        RunAcceptance2Async(postgres: true);

    private static async Task RunAcceptance2Async(bool postgres)
    {
        using var h = await CreatePhotoHarnessAsync(postgres);
        var jpegBytes = BuildTestJpeg(includeApp1Exif: true, includeCom: true);
        var pngBytes = BuildTestPng(includeExif: true, includeText: true);
        var jpegSha = Sha256Hex(jpegBytes);
        var pngSha = Sha256Hex(pngBytes);
        var capturedAtVn = new DateTimeOffset(2026, 11, 25, 11, 5, 0, TimeSpan.FromHours(7));

        // Seed legacy MealEvidence with PhotoUrl and extra unlinked parent + foreign class parent
        string unlinkedParentEmail = "unlinked-parent@test.local";
        string foreignParentEmail = "foreign-parent@test.local";
        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            db.MealEvidence.Add(new MealEvidence
            {
                MealDayId = h.Seed.DayId,
                Kind = "LEGACY_PHOTO",
                Description = "Legacy public url must never leak to parent",
                PhotoUrl = "https://legacy-cdn.invalid/public-leak.jpg",
                CapturedAt = h.Clock.GetUtcNow()
            });

            var unlinked = new ApplicationUser { FullName = "Unlinked", UserName = unlinkedParentEmail, Email = unlinkedParentEmail, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(unlinked, h.Seed.Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(unlinked, RoleNames.Parent)).Succeeded);

            var foreignParent = new ApplicationUser { FullName = "Foreign Parent", UserName = foreignParentEmail, Email = foreignParentEmail, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(foreignParent, h.Seed.Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(foreignParent, RoleNames.Parent)).Succeeded);
            db.ParentStudents.Add(new ParentStudent { UserId = foreignParent.Id, StudentId = h.Seed.ForeignId });
            await db.SaveChangesAsync();
        }

        await Authorize(h.Client, h.KitchenEmail, h.Seed.Password);
        using var upJpeg = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn, jpegSha, "image/jpeg", jpegBytes);
        Assert.Equal(HttpStatusCode.Created, upJpeg.StatusCode);
        var jpegPhoto = (await upJpeg.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;

        using var upPng = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn.AddMinutes(1), pngSha, "image/png", pngBytes);
        Assert.Equal(HttpStatusCode.Created, upPng.StatusCode);
        var pngPhoto = (await upPng.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;

        var adminPreview = $"/api/admin/photos/{jpegPhoto.Id}/content";
        var kitchenDetail = await h.Client.GetFromJsonAsync<PhotoDetailResponse>($"/api/kitchen/photos/{jpegPhoto.Id}");
        Assert.Null(kitchenDetail!.ContentUrl);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync(adminPreview)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync("/api/admin/photos")).StatusCode);
        var lookup = await h.Client.GetFromJsonAsync<ServingLookup>(
            $"/api/kitchen/servings/lookup?mealDayId={h.Seed.DayId}&classId={h.Seed.ClassId}");
        Assert.Equal(h.ServingId, lookup!.Id);
        Assert.Equal(h.ServingVersionId, lookup.VersionId);

        // Parent CANNOT see PENDING_REVIEW photo or download bytes
        await Authorize(h.Client, h.ParentEmail, h.Seed.Password);
        var pendingList = await h.Client.GetFromJsonAsync<ParentPhotoListResponse>($"/api/parent/students/{h.Seed.PresentId}/photos");
        Assert.NotNull(pendingList);
        Assert.Empty(pendingList.Items);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos/{jpegPhoto.Id}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync(adminPreview)).StatusCode);

        // Anonymous -> 401 across all 5 endpoints
        h.Client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.GetAsync(adminPreview)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.GetAsync("/api/admin/photos")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn, jpegSha, "image/jpeg", jpegBytes)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.GetAsync($"/api/kitchen/photos/{jpegPhoto.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.PostAsJsonAsync($"/api/admin/photos/{jpegPhoto.Id}/review", new { decision = "approve", expectedVersion = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos/{jpegPhoto.Id}/content")).StatusCode);

        // Teacher -> 403 across all 5 endpoints
        await Authorize(h.Client, h.Seed.TeacherEmail, h.Seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn, jpegSha, "image/jpeg", jpegBytes)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/kitchen/photos/{jpegPhoto.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync($"/api/admin/photos/{jpegPhoto.Id}/review", new { decision = "approve", expectedVersion = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos/{jpegPhoto.Id}/content")).StatusCode);

        // Active InspectorGrant -> 403 on parent photos, content, upload, review
        await Authorize(h.Client, h.InspectorEmail, h.Seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos/{jpegPhoto.Id}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn, jpegSha, "image/jpeg", jpegBytes)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync($"/api/admin/photos/{jpegPhoto.Id}/review", new { decision = "approve", expectedVersion = 1 })).StatusCode);

        // Admin approves both JPEG and PNG
        await Authorize(h.Client, h.Seed.AdminEmail, h.Seed.Password);
        var adminDetail = await h.Client.GetFromJsonAsync<PhotoDetailResponse>($"/api/kitchen/photos/{jpegPhoto.Id}");
        Assert.Equal(adminPreview, adminDetail!.ContentUrl);
        var firstPage = await h.Client.GetFromJsonAsync<PendingPhotoPage>("/api/admin/photos?page=1&pageSize=1");
        var secondPage = await h.Client.GetFromJsonAsync<PendingPhotoPage>("/api/admin/photos?page=2&pageSize=1");
        Assert.Equal(2, firstPage!.Total);
        Assert.NotEqual(Assert.Single(firstPage.Items).Id, Assert.Single(secondPage!.Items).Id);
        using var preview = await h.Client.GetAsync(adminPreview);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.Equal("no-store, private", preview.Headers.CacheControl?.ToString());
        Assert.Equal("image/jpeg", preview.Content.Headers.ContentType?.MediaType);
        AssertBytesHelper.DoesNotContainSequence("Exif", await preview.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn, jpegSha, "image/jpeg", jpegBytes)).StatusCode);

        var approveJpegRes = await h.Client.PostAsJsonAsync($"/api/admin/photos/{jpegPhoto.Id}/review", new { decision = "approve", expectedVersion = 1, reason = "Rõ nét" });
        Assert.Equal(HttpStatusCode.OK, approveJpegRes.StatusCode);
        var approvedJpeg = (await approveJpegRes.Content.ReadFromJsonAsync<PhotoReviewResponse>())!;
        Assert.Equal("APPROVED", approvedJpeg.ReviewState);
        Assert.Equal(2, approvedJpeg.ReviewVersion);

        var approvePngRes = await h.Client.PostAsJsonAsync($"/api/admin/photos/{pngPhoto.Id}/review", new { decision = "approve", expectedVersion = 1 });
        Assert.Equal(HttpStatusCode.OK, approvePngRes.StatusCode);
        var afterReview = await h.Client.GetFromJsonAsync<PendingPhotoPage>("/api/admin/photos");
        Assert.Empty(afterReview!.Items);

        // Linked parent lists and downloads bytes (no-store, private, EXIF/GPS stripped)
        await Authorize(h.Client, h.ParentEmail, h.Seed.Password);
        var listRes = await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos");
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);
        Assert.Equal("no-store, private", listRes.Headers.CacheControl!.ToString());
        var parentList = (await listRes.Content.ReadFromJsonAsync<ParentPhotoListResponse>())!;
        Assert.Equal(2, parentList.Items.Count);
        Assert.DoesNotContain(parentList.Items, i => i.ContentUrl.Contains("legacy-cdn", StringComparison.OrdinalIgnoreCase));

        var jpegItem = Assert.Single(parentList.Items, i => i.Id == jpegPhoto.Id);
        Assert.Equal($"/api/parent/students/{h.Seed.PresentId}/photos/{jpegPhoto.Id}/content", jpegItem.ContentUrl);
        Assert.Equal(TimeSpan.FromHours(7), jpegItem.CapturedAt.Offset);

        using var jpegContentRes = await h.Client.GetAsync(jpegItem.ContentUrl);
        Assert.Equal(HttpStatusCode.OK, jpegContentRes.StatusCode);
        Assert.Equal("no-store, private", jpegContentRes.Headers.CacheControl!.ToString());
        Assert.Contains("no-cache", jpegContentRes.Headers.Pragma.ToString());
        Assert.Equal("nosniff", jpegContentRes.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("image/jpeg", jpegContentRes.Content.Headers.ContentType!.MediaType);
        Assert.Equal("inline", jpegContentRes.Content.Headers.ContentDisposition!.DispositionType);
        var servedJpegBytes = await jpegContentRes.Content.ReadAsByteArrayAsync();
        AssertBytesHelper.DoesNotContainSequence("GPS_LAT", servedJpegBytes);
        AssertBytesHelper.DoesNotContainSequence("Exif", servedJpegBytes);

        var pngItem = Assert.Single(parentList.Items, i => i.Id == pngPhoto.Id);
        using var pngContentRes = await h.Client.GetAsync(pngItem.ContentUrl);
        Assert.Equal(HttpStatusCode.OK, pngContentRes.StatusCode);
        Assert.Equal("image/png", pngContentRes.Content.Headers.ContentType!.MediaType);
        var servedPngBytes = await pngContentRes.Content.ReadAsByteArrayAsync();
        AssertBytesHelper.DoesNotContainSequence("eXIf", servedPngBytes);
        AssertBytesHelper.DoesNotContainSequence("GPS_PNG", servedPngBytes);

        // Date range filter (from > to -> 400, outside range -> empty, inside range -> 2)
        var mealDate = DateOnly.FromDateTime(h.Clock.GetUtcNow().ToOffset(TimeSpan.FromHours(7)).DateTime);
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos?from={mealDate.AddDays(1):yyyy-MM-dd}&to={mealDate:yyyy-MM-dd}")).StatusCode);
        var futureFiltered = await h.Client.GetFromJsonAsync<ParentPhotoListResponse>($"/api/parent/students/{h.Seed.PresentId}/photos?from={mealDate.AddDays(5):yyyy-MM-dd}");
        Assert.Empty(futureFiltered!.Items);
        var exactFiltered = await h.Client.GetFromJsonAsync<ParentPhotoListResponse>($"/api/parent/students/{h.Seed.PresentId}/photos?from={mealDate:yyyy-MM-dd}&to={mealDate:yyyy-MM-dd}");
        Assert.Equal(2, exactFiltered!.Items.Count);

        // Linked parent requesting missing photoId -> 404
        Assert.Equal(HttpStatusCode.NotFound, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos/{Guid.NewGuid()}/content")).StatusCode);

        // Raw App_Data static URL -> 404
        Assert.Equal(HttpStatusCode.NotFound, (await h.Client.GetAsync($"/App_Data/evidence-photos/{h.ServingId:N}/{jpegPhoto.Id:N}.jpg")).StatusCode);

        // Unlinked parent -> 403 on real AND fake photoId (never leaks existence)
        await Authorize(h.Client, unlinkedParentEmail, h.Seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos/{jpegPhoto.Id}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos/{Guid.NewGuid()}/content")).StatusCode);

        // Wrong-class child -> empty list & 403 on content
        await Authorize(h.Client, foreignParentEmail, h.Seed.Password);
        var foreignList = await h.Client.GetFromJsonAsync<ParentPhotoListResponse>($"/api/parent/students/{h.Seed.ForeignId}/photos");
        Assert.NotNull(foreignList);
        Assert.Empty(foreignList.Items);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.ForeignId}/photos/{jpegPhoto.Id}/content")).StatusCode);

        // Link revocation -> immediately 403
        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            await db.ParentStudents.Where(ps => ps.UserId == h.ParentId && ps.StudentId == h.Seed.PresentId).ExecuteDeleteAsync();
        }
        await Authorize(h.Client, h.ParentEmail, h.Seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos/{jpegPhoto.Id}/content")).StatusCode);

        // Dual-role Admin + KitchenStaff blocked from upload -> 403
        using (var scope = h.Factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var kitchenUser = (await users.FindByEmailAsync(h.KitchenEmail))!;
            Assert.True((await users.AddToRoleAsync(kitchenUser, RoleNames.Admin)).Succeeded);
        }
        await Authorize(h.Client, h.KitchenEmail, h.Seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn, jpegSha, "image/jpeg", jpegBytes)).StatusCode);
    }

    // ---- Acceptance 3: Conflicts, Validation Failures, Rejection History, Immutability, Concurrent Review Race ----

    [Fact]
    public Task Acceptance3_ValidationConflictsRejectionHistoryAndDbImmutability_Sqlite() =>
        RunAcceptance3Async(postgres: false);

    [PostgresFact]
    public Task Acceptance3_ValidationConflictsRejectionHistoryAndReviewRace_Postgres() =>
        RunAcceptance3Async(postgres: true);

    private static async Task RunAcceptance3Async(bool postgres)
    {
        using var h = await CreatePhotoHarnessAsync(postgres);
        await Authorize(h.Client, h.KitchenEmail, h.Seed.Password);

        var jpeg1 = BuildTestJpeg(includeApp1Exif: true);
        var jpeg2 = BuildTestJpeg(includeApp1Exif: false, includeCom: true);
        var sha1 = Sha256Hex(jpeg1);
        var sha2 = Sha256Hex(jpeg2);
        var capturedAtVn = new DateTimeOffset(2026, 11, 25, 11, 5, 0, TimeSpan.FromHours(7));
        var conflictClientPhotoId = Guid.NewGuid();

        using var initialUpload = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, conflictClientPhotoId, capturedAtVn, sha1, "image/jpeg", jpeg1);
        Assert.Equal(HttpStatusCode.Created, initialUpload.StatusCode);
        var photo1 = (await initialUpload.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;

        // Same clientPhotoId + different hash -> 409 Conflict, no extra file
        var filesBefore = Directory.GetFiles(h.Factory.PhotoStorageRoot, "*", SearchOption.AllDirectories).Length;
        using var conflictRes = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, conflictClientPhotoId, capturedAtVn, sha2, "image/jpeg", jpeg2);
        Assert.Equal(HttpStatusCode.Conflict, conflictRes.StatusCode);
        var conflictErr = await conflictRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PHOTO_IDEMPOTENCY_CONFLICT", conflictErr.GetProperty("code").GetString());
        Assert.Equal(filesBefore, Directory.GetFiles(h.Factory.PhotoStorageRoot, "*", SearchOption.AllDirectories).Length);

        // Checksum mismatch -> 400
        using var mismatchRes = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn, sha2, "image/jpeg", jpeg1);
        Assert.Equal(HttpStatusCode.BadRequest, mismatchRes.StatusCode);
        Assert.Equal("CHECKSUM_MISMATCH", (await mismatchRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // Spoofed media (PNG bytes claimed as image/jpeg, HTML bytes claimed as image/jpeg) -> 400
        var pngBytes = BuildTestPng(includeExif: false);
        using var spoofPngRes = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn, Sha256Hex(pngBytes), "image/jpeg", pngBytes);
        Assert.Equal(HttpStatusCode.BadRequest, spoofPngRes.StatusCode);
        Assert.Equal("INVALID_IMAGE_CONTENT", (await spoofPngRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var htmlBytes = Encoding.UTF8.GetBytes("<html>not-an-image</html>");
        using var spoofHtmlRes = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn, Sha256Hex(htmlBytes), "image/jpeg", htmlBytes);
        Assert.Equal(HttpStatusCode.BadRequest, spoofHtmlRes.StatusCode);

        // Oversize > 10 MiB -> 413 PayloadTooLarge, 0 orphan files
        var bigBytes = new byte[PhotoMediaSanitizer.MaxPhotoBytes + 1];
        using var bigRes = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn, Sha256Hex(bigBytes), "image/jpeg", bigBytes);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, bigRes.StatusCode);
        Assert.Empty(Directory.GetFiles(h.Factory.PhotoStorageRoot, "*.tmp", SearchOption.AllDirectories));
        Assert.Equal(filesBefore, Directory.GetFiles(h.Factory.PhotoStorageRoot, "*", SearchOption.AllDirectories).Length);

        // URL-in-metadata -> 400
        using var urlMetaContent = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(jpeg1);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        urlMetaContent.Add(fileContent, "file", "photo.jpg");
        urlMetaContent.Add(new StringContent(JsonSerializer.Serialize(new
        {
            clientPhotoId = Guid.NewGuid(),
            servingVersionId = h.ServingVersionId,
            capturedAt = capturedAtVn,
            sha256 = sha1,
            contentType = "image/jpeg",
            url = "https://attacker.invalid/ssrf.jpg"
        })), "metadata");
        using var urlRes = await h.Client.PostAsync($"/api/kitchen/servings/{h.ServingId}/photos", urlMetaContent);
        Assert.Equal(HttpStatusCode.BadRequest, urlRes.StatusCode);
        Assert.Equal("URL_UPLOAD_NOT_ALLOWED", (await urlRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // Upload a second valid photo for rejection workflow & a third for approval immutability
        using var rejectTargetRes = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn, sha1, "image/jpeg", jpeg1);
        Assert.Equal(HttpStatusCode.Created, rejectTargetRes.StatusCode);
        var rejectTarget = (await rejectTargetRes.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;

        await Authorize(h.Client, h.Seed.AdminEmail, h.Seed.Password);

        // Reject without reason -> 400
        var emptyReject = await h.Client.PostAsJsonAsync($"/api/admin/photos/{rejectTarget.Id}/review", new { decision = "reject", expectedVersion = 1, reason = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, emptyReject.StatusCode);
        Assert.Equal("REVIEW_REASON_REQUIRED", (await emptyReject.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // Stale expectedVersion -> 409
        var staleReview = await h.Client.PostAsJsonAsync($"/api/admin/photos/{rejectTarget.Id}/review", new { decision = "approve", expectedVersion = 99 });
        Assert.Equal(HttpStatusCode.Conflict, staleReview.StatusCode);
        Assert.Equal("REVIEW_VERSION_CONFLICT", (await staleReview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // Reject with reason -> 200 REJECTED, review history saved
        var validReject = await h.Client.PostAsJsonAsync($"/api/admin/photos/{rejectTarget.Id}/review", new { decision = "reject", expectedVersion = 1, reason = "Ảnh bị mờ, cần chụp lại khay ăn." });
        Assert.Equal(HttpStatusCode.OK, validReject.StatusCode);
        var rejected = (await validReject.Content.ReadFromJsonAsync<PhotoReviewResponse>())!;
        Assert.Equal("REJECTED", rejected.ReviewState);
        Assert.Equal(2, rejected.ReviewVersion);
        Assert.Equal("Ảnh bị mờ, cần chụp lại khay ăn.", rejected.ReviewReason);

        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var rev = await db.ServingPhotoReviews.SingleAsync(r => r.ServingPhotoId == rejectTarget.Id);
            Assert.Equal("REJECTED", rev.Decision);
            Assert.Equal(2, rev.ReviewVersion);
            Assert.Equal("Ảnh bị mờ, cần chụp lại khay ăn.", rev.Reason);
        }

        // Parent cannot access REJECTED photo
        await Authorize(h.Client, h.ParentEmail, h.Seed.Password);
        var parentListAfterReject = await h.Client.GetFromJsonAsync<ParentPhotoListResponse>($"/api/parent/students/{h.Seed.PresentId}/photos");
        Assert.Empty(parentListAfterReject!.Items);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync($"/api/parent/students/{h.Seed.PresentId}/photos/{rejectTarget.Id}/content")).StatusCode);

        // Approve photo1 and verify it CANNOT be overwritten (409 PHOTO_ALREADY_APPROVED regardless of version)
        await Authorize(h.Client, h.Seed.AdminEmail, h.Seed.Password);
        var approveRes = await h.Client.PostAsJsonAsync($"/api/admin/photos/{photo1.Id}/review", new { decision = "approve", expectedVersion = 1 });
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);

        var overwriteMatchingVer = await h.Client.PostAsJsonAsync($"/api/admin/photos/{photo1.Id}/review", new { decision = "reject", expectedVersion = 2, reason = "Thử ghi đè" });
        Assert.Equal(HttpStatusCode.Conflict, overwriteMatchingVer.StatusCode);
        Assert.Equal("PHOTO_ALREADY_APPROVED", (await overwriteMatchingVer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var overwriteStaleVer = await h.Client.PostAsJsonAsync($"/api/admin/photos/{photo1.Id}/review", new { decision = "reject", expectedVersion = 1, reason = "Thử ghi đè bản cũ" });
        Assert.Equal(HttpStatusCode.Conflict, overwriteStaleVer.StatusCode);
        Assert.Equal("PHOTO_ALREADY_APPROVED", (await overwriteStaleVer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // DbContext immutability guards block delete and approved-photo / review-row mutation
        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var approvedEntity = await db.ServingPhotos.SingleAsync(p => p.Id == photo1.Id);
            approvedEntity.ReviewReason = "Tamper";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var approvedEntity = await db.ServingPhotos.SingleAsync(p => p.Id == photo1.Id);
            db.ServingPhotos.Remove(approvedEntity);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var reviewEntity = await db.ServingPhotoReviews.SingleAsync(r => r.ServingPhotoId == photo1.Id);
            reviewEntity.Reason = "Tamper review";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        if (!postgres)
        {
            return;
        }

        // Concurrent review race on PostgreSQL -> 1 OK (200), 1 Conflict (409), 1 review row
        await Authorize(h.Client, h.KitchenEmail, h.Seed.Password);
        using var racePhotoRes = await UploadPhotoAsync(h.Client, h.ServingId, h.ServingVersionId, Guid.NewGuid(), capturedAtVn, sha1, "image/jpeg", jpeg1);
        Assert.Equal(HttpStatusCode.Created, racePhotoRes.StatusCode);
        var racePhoto = (await racePhotoRes.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;

        using var admin1 = h.Factory.CreateClient();
        using var admin2 = h.Factory.CreateClient();
        await Authorize(admin1, h.Seed.AdminEmail, h.Seed.Password);
        await Authorize(admin2, h.Seed.AdminEmail, h.Seed.Password);

        var reviewRace = await Task.WhenAll(
            admin1.PostAsJsonAsync($"/api/admin/photos/{racePhoto.Id}/review", new { decision = "approve", expectedVersion = 1, reason = "Admin 1" }),
            admin2.PostAsJsonAsync($"/api/admin/photos/{racePhoto.Id}/review", new { decision = "reject", expectedVersion = 1, reason = "Admin 2" }));

        Assert.Single(reviewRace, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(reviewRace, r => r.StatusCode == HttpStatusCode.Conflict);

        foreach (var r in reviewRace)
        {
            r.Dispose();
        }

        using (var scope = h.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            Assert.Equal(1, await db.ServingPhotoReviews.CountAsync(r => r.ServingPhotoId == racePhoto.Id));
        }
    }

    // ---- Test Setup & Binary Fixture Helpers ----

    [Fact]
    public Task FoodSampleLifecycle() => SampleFlow(false);

    [PostgresFact]
    public Task FoodSampleLifecyclePostgres() => SampleFlow(true);

    private static async Task SampleFlow(bool postgres)
    {
        using var h = await CreatePhotoHarnessAsync(postgres);
        var client = h.Client;
        const string path = "/api/kitchen/food-samples";
        var dishes = await client.GetFromJsonAsync<JsonElement>($"{path}/dishes?servingVersionId={h.ServingVersionId}");
        var dish = dishes[0].GetProperty("servedDishId").GetGuid();
        var id = Guid.NewGuid();
        var photo = Guid.NewGuid();
        var now = h.Clock.GetUtcNow();
        var meta = new { clientSampleId = id, clientPhotoId = photo, servingVersionId = h.ServingVersionId,
            servedDishId = dish, code = "MT-261224-ABCDE123", quantity = 150, unit = "g", location = "Tủ 1", takenAt = now, capturedAt = now };
        async Task<HttpStatusCode> Send(string route, object metadata)
        {
            using var form = new MultipartFormDataContent();
            form.Add(JsonContent.Create(metadata), "metadata");
            form.Add(new ByteArrayContent(BuildTestJpeg(true)) { Headers = { ContentType = new MediaTypeHeaderValue("image/jpeg") } }, "file", "sample.jpg");
            using var result = await client.PostAsync(route, form);
            return result.StatusCode;
        }
        Assert.Equal(HttpStatusCode.BadRequest, await Send(path, meta with { servingVersionId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.Created, await Send(path, meta));
        Assert.Equal(HttpStatusCode.OK, await Send(path, meta));
        Assert.Equal(HttpStatusCode.Conflict, await Send(path, meta with { quantity = 45 }));
        Assert.Equal(HttpStatusCode.Conflict, await Send(path, meta with { clientSampleId = Guid.NewGuid(), clientPhotoId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.Created, await Send($"{path}/{id}/photos", new { clientPhotoId = Guid.NewGuid(), capturedAt = now }));
        var url = $"{path}/{id}/photos/{photo}/content";
        var bytes = await client.GetByteArrayAsync(url);
        AssertBytesHelper.DoesNotContainSequence("GPS_LAT", bytes);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{path}/{Guid.NewGuid()}/photos/{photo}/content")).StatusCode);
        var disposal = new { reason = "Đã xử lý mẫu" };
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"{path}/{id}/disposal", disposal)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"{path}/{id}/disposal", disposal)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, await Send($"{path}/{id}/photos", new { clientPhotoId = Guid.NewGuid(), capturedAt = now }));
        await Authorize(client, h.Seed.AdminEmail, h.Seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, await Send(path, meta));
        var list = await client.GetFromJsonAsync<JsonElement>($"{path}?code=abcde&disposed=true");
        Assert.Equal(1, list.GetProperty("total").GetInt32());
        var detail = await client.GetFromJsonAsync<JsonElement>($"{path}/{id}");
        Assert.Equal(2, detail.GetProperty("photos").GetArrayLength());
        Assert.NotEmpty(detail.GetProperty("sources")[0].GetProperty("supplier").GetString()!);
        Assert.Equal(disposal.reason, detail.GetProperty("sample").GetProperty("disposalReason").GetString());
        Assert.Equal(bytes, await client.GetByteArrayAsync(url));
        await Authorize(client, h.ParentEmail, h.Seed.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
    }

    private static async Task<PhotoHarness> CreatePhotoHarnessAsync(bool postgres)
    {
        var clock = new TestClock();
        var factory = new AuthTestFactory(postgres: postgres, clock: clock);
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        var seed = await SeedScenario(factory, clock);

        Guid ingredientId;
        Guid ingredientVersionId;
        Guid recipeVersionId;
        Guid menuVersionId;
        Guid sourceEntryVersionId;
        Guid parentId;
        Guid inspectorId;
        const string inspectorEmail = "inspector@test.local";

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var parent = await db.Users.SingleAsync(u => u.Email == "parent@test.local");
            parentId = parent.Id;

            var inspector = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                FullName = "Thanh tra sở",
                UserName = inspectorEmail,
                Email = inspectorEmail,
                EmailConfirmed = true
            };
            Assert.True((await users.CreateAsync(inspector, seed.Password)).Succeeded);
            db.InspectorGrants.Add(new InspectorGrant
            {
                UserId = inspector.Id,
                ExpiresOn = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(7),
                GrantedById = (await db.Users.SingleAsync(u => u.Email == seed.AdminEmail)).Id,
                GrantedAt = clock.GetUtcNow()
            });
            inspectorId = inspector.Id;

            var ingredient = new Ingredient { Name = "Gạo tẻ", Unit = "g" };
            var ingVer = new IngredientVersion
            {
                Ingredient = ingredient,
                Version = 1,
                EnergyKcalPer100G = 345m,
                ProteinGPer100G = 7.9m,
                FatGPer100G = 1.0m,
                CarbGPer100G = 76.2m,
                PricePerKg = 22000m,
                EdibleFraction = 1m,
                EffectiveFrom = clock.GetUtcNow().AddDays(-1).ToUniversalTime(),
                RecordedAt = clock.GetUtcNow().ToUniversalTime(),
                Source = "VDD 2007"
            };
            var recipe = new Recipe { Name = "Cơm trắng" };
            var recipeVer = new RecipeVersion
            {
                Recipe = recipe,
                Version = 1,
                RecordedAt = clock.GetUtcNow().ToUniversalTime(),
                ServingBasis = 1,
                RoundingKcalDecimals = 0,
                RoundingMacroDecimals = 1
            };

            db.Ingredients.Add(ingredient);
            db.IngredientVersions.Add(ingVer);
            db.Recipes.Add(recipe);
            db.RecipeVersions.Add(recipeVer);

            var supplier = new Supplier { CreatedAt = clock.GetUtcNow().ToUniversalTime() };
            var supplierRev = new SupplierRevision
            {
                SupplierId = supplier.Id,
                Version = 1,
                Name = "HTX Lương Thực Sạch An Tâm",
                Contact = "0901234567",
                RecordedAt = clock.GetUtcNow().ToUniversalTime()
            };
            var sourceEntry = new IngredientSourceEntry
            {
                IngredientId = ingredient.Id,
                CreatedAt = clock.GetUtcNow().ToUniversalTime()
            };
            var refDate = DateOnly.FromDateTime(seed.Cutoff.UtcDateTime);
            var sourceVer = new IngredientSourceEntryVersion
            {
                SourceEntryId = sourceEntry.Id,
                Version = 1,
                SupplierRevisionId = supplierRev.Id,
                ReferenceDate = refDate,
                Quantity = 50000m,
                Unit = "g",
                DeliveryRef = "PNK-PHOTO-001",
                RecordedAt = clock.GetUtcNow().ToUniversalTime()
            };

            var menu = new Menu
            {
                MealDayId = seed.DayId,
                CreatedAt = clock.GetUtcNow().ToUniversalTime()
            };
            var menuVer = new MenuVersion
            {
                MenuId = menu.Id,
                Version = 1,
                RecordedAt = clock.GetUtcNow().ToUniversalTime()
            };
            var menuItem = new MenuItem
            {
                MenuVersionId = menuVer.Id,
                RecipeVersionId = recipeVer.Id,
                PlannedPortions = 30,
                SortOrder = 1
            };

            db.Suppliers.Add(supplier);
            db.SupplierRevisions.Add(supplierRev);
            db.IngredientSourceEntries.Add(sourceEntry);
            db.IngredientSourceEntryVersions.Add(sourceVer);
            db.Menus.Add(menu);
            db.MenuVersions.Add(menuVer);
            db.MenuItems.Add(menuItem);
            db.MenuTransitions.AddRange(
                new MenuTransition { MenuVersionId = menuVer.Id, Sequence = 1, State = "draft", At = clock.GetUtcNow().ToUniversalTime() },
                new MenuTransition { MenuVersionId = menuVer.Id, Sequence = 2, State = "submitted", At = clock.GetUtcNow().ToUniversalTime() },
                new MenuTransition { MenuVersionId = menuVer.Id, Sequence = 3, State = "approved", At = clock.GetUtcNow().ToUniversalTime() },
                new MenuTransition { MenuVersionId = menuVer.Id, Sequence = 4, State = "published", At = clock.GetUtcNow().ToUniversalTime() });

            await db.SaveChangesAsync();

            ingredientId = ingredient.Id;
            ingredientVersionId = ingVer.Id;
            recipeVersionId = recipeVer.Id;
            menuVersionId = menuVer.Id;
            sourceEntryVersionId = sourceVer.Id;
        }

        await Authorize(client, seed.AdminEmail, seed.Password);
        clock.Set(seed.Cutoff);
        (await client.PostAsync($"/api/meal-days/{seed.DayId}/settle", null)).EnsureSuccessStatusCode();

        var kitchen = await CreateKitchenUser(factory, seed);
        await Authorize(client, kitchen.Email!, seed.Password);

        var diff = await client.GetFromJsonAsync<JsonElement>($"/api/kitchen/settlements/{seed.DayId}/diff");
        var snapshotToken = diff.GetProperty("snapshotToken").GetString()!;
        var ack = await client.PostAsJsonAsync($"/api/kitchen/settlements/{seed.DayId}/acknowledge", new
        {
            snapshotToken,
            note = "Bếp xác nhận đủ suất"
        });
        Assert.Equal(HttpStatusCode.Created, ack.StatusCode);

        Guid settlementId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            settlementId = await db.PortionSettlements
                .Where(s => s.MealDayId == seed.DayId && s.ClassId == seed.ClassId)
                .OrderByDescending(s => s.Version)
                .Select(s => s.Id)
                .FirstAsync();
        }

        var servingReq = new CreateServingRequest(
            ClientRequestId: Guid.NewGuid(),
            MealDayId: seed.DayId,
            ClassId: seed.ClassId,
            MenuVersionId: menuVersionId,
            SettlementId: settlementId,
            SnapshotToken: snapshotToken,
            CookedPortions: 1,
            MealServedPortions: 1,
            Dishes:
            [
                new ServedDishInput(
                    PlannedRecipeVersionId: recipeVersionId,
                    ActualRecipeVersionId: recipeVersionId,
                    ServedPortions: 1,
                    SubstitutionReason: null,
                    Ingredients:
                    [
                        new IngredientUseInput(
                            IngredientId: ingredientId,
                            NutrientVersionId: ingredientVersionId,
                            Quantity: 100m,
                            Unit: "g",
                            WeightBasis: "gross",
                            Allocations: [new SourceAllocationInput(sourceEntryVersionId, 100m, "g")],
                            SourceGap: null)
                    ])
            ]);

        var servingRes = await client.PostAsJsonAsync("/api/kitchen/servings", servingReq);
        Assert.Equal(HttpStatusCode.Created, servingRes.StatusCode);
        var serving = (await servingRes.Content.ReadFromJsonAsync<ServingResponse>())!;

        return new PhotoHarness(
            factory,
            client,
            clock,
            seed,
            kitchen.Email!,
            serving.Id,
            serving.VersionId,
            parentId,
            "parent@test.local",
            inspectorId,
            inspectorEmail);
    }

    internal static Task<HttpResponseMessage> UploadPhotoAsync(
        HttpClient client,
        Guid servingId,
        Guid servingVersionId,
        Guid clientPhotoId,
        DateTimeOffset capturedAt,
        string sha256,
        string contentType,
        byte[] fileBytes)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(fileBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", contentType == "image/png" ? "meal.png" : "meal.jpg");
        var metadataJson = JsonSerializer.Serialize(new
        {
            clientPhotoId,
            servingVersionId,
            capturedAt,
            sha256,
            contentType
        });
        form.Add(new StringContent(metadataJson, Encoding.UTF8), "metadata");
        return client.PostAsync($"/api/kitchen/servings/{servingId}/photos", form);
    }

    private static string Sha256Hex(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static class AssertBytesHelper
    {
        public static void DoesNotContainSequence(string asciiNeedle, byte[] haystack)
        {
            var needle = Encoding.ASCII.GetBytes(asciiNeedle);
            Assert.True(haystack.AsSpan().IndexOf(needle) < 0, $"Unexpected byte sequence '{asciiNeedle}' found in sanitized payload.");
        }
    }

    internal static byte[] BuildTestJpeg(bool includeApp1Exif, bool includeCom = false, bool includeScanSpecials = false)
    {
        using var ms = new MemoryStream();
        // SOI
        ms.Write([0xFF, 0xD8]);

        // APP0 JFIF
        WriteSegment(ms, 0xE0, [0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00]);

        if (includeApp1Exif)
        {
            WriteSegment(ms, 0xE1, Encoding.ASCII.GetBytes("Exif\0\0GPS_LAT=10.762622,LON=106.660172"));
        }

        if (includeCom)
        {
            WriteSegment(ms, 0xFE, Encoding.ASCII.GetBytes("SecretComment"));
        }

        // DQT
        var dqt = new byte[65];
        dqt[0] = 0x00;
        Array.Fill(dqt, (byte)0x10, 1, 64);
        WriteSegment(ms, 0xDB, dqt);

        // SOF0: precision=8, height=1, width=1, components=1
        WriteSegment(ms, 0xC0, [0x08, 0x00, 0x01, 0x00, 0x01, 0x01, 0x01, 0x11, 0x00]);

        // DHT (minimal DC table 0)
        var dht = new byte[1 + 16 + 1];
        dht[0] = 0x00;
        dht[1] = 0x01;
        dht[17] = 0x00;
        WriteSegment(ms, 0xC4, dht);

        // SOS: Ns=1, comp 1 (0/0), Ss=0, Se=63, AhAl=0
        WriteSegment(ms, 0xDA, [0x01, 0x01, 0x00, 0x00, 0x3F, 0x00]);

        // Entropy scan data
        ms.Write([0x7F, 0x12]);
        if (includeScanSpecials)
        {
            ms.Write([0xFF, 0x00, 0xFF, 0xD0, 0xFF, 0x01, 0xFF, 0xFF, 0xD1, 0x34]);
        }

        // Fill byte before EOI
        ms.Write([0xFF, 0xFF, 0xD9]);
        return ms.ToArray();

        static void WriteSegment(MemoryStream stream, byte marker, byte[] payload)
        {
            stream.WriteByte(0xFF);
            stream.WriteByte(marker);
            Span<byte> len = stackalloc byte[2];
            BinaryPrimitives.WriteUInt16BigEndian(len, (ushort)(payload.Length + 2));
            stream.Write(len);
            stream.Write(payload);
        }
    }

    private static byte[] BuildTestPng(bool includeExif, bool includeText = false)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        // IHDR: 1x1, 8-bit RGB
        WriteChunk(ms, "IHDR"u8, [0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x02, 0x00, 0x00, 0x00]);

        if (includeExif)
        {
            WriteChunk(ms, "eXIf"u8, Encoding.ASCII.GetBytes("Exif\0\0GPS_PNG=10.77,106.69"));
        }

        if (includeText)
        {
            WriteChunk(ms, "tEXt"u8, Encoding.ASCII.GetBytes("Camera\0AndroidDevice"));
        }

        // IDAT
        WriteChunk(ms, "IDAT"u8, [0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00, 0x05, 0x00, 0x01]);

        // IEND
        WriteChunk(ms, "IEND"u8, []);
        return ms.ToArray();

        static void WriteChunk(MemoryStream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
        {
            Span<byte> lenBytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(lenBytes, (uint)data.Length);
            stream.Write(lenBytes);

            var crcInput = new byte[4 + data.Length];
            type.CopyTo(crcInput);
            data.CopyTo(crcInput.AsSpan(4));
            stream.Write(crcInput);

            Span<byte> crcBytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(crcBytes, ComputeCrc32(crcInput));
            stream.Write(crcBytes);
        }

        static uint ComputeCrc32(ReadOnlySpan<byte> data)
        {
            var crc = 0xFFFFFFFFu;
            foreach (var b in data)
            {
                crc ^= b;
                for (var i = 0; i < 8; i++)
                {
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
                }
            }
            return crc ^ 0xFFFFFFFFu;
        }
    }
}
