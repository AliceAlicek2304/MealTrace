using System.Text.Json;
using System.Text.RegularExpressions;
using MealTrace.Application.Abstractions.Meals;
using MealTrace.Application.Dtos.Meals;
using MealTrace.Application.Features.Kitchen;
using MealTrace.Application.Features.Meals;
using MealTrace.Domain.Security;
using Microsoft.AspNetCore.Http.Features;

namespace MealTrace.Api.Features;

internal static partial class EvidenceEndpoints
{
    private static readonly JsonSerializerOptions MetadataJsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly HashSet<string> ForbiddenUrlFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "url",
        "photoUrl",
        "sourceUrl"
    };

    public static IEndpointRouteBuilder MapEvidenceEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api")
            .AddEndpointFilter<KitchenProblemFilter>();

        api.MapPost("/kitchen/servings/{id:guid}/photos", UploadServingPhotoAsync)
            .WithTags("Kitchen - Photo Evidence")
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.KitchenStaff)
                .RequireAssertion(context => !context.User.IsInRole(RoleNames.Admin)))
            .DisableAntiforgery()
            .Produces<PhotoUploadResponse>(StatusCodes.Status201Created)
            .Produces<PhotoUploadResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .WithName("UploadServingPhoto");

        api.MapGet("/kitchen/photos/{id:guid}", async (Guid id, IEvidenceService service, HttpContext context, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                var detail = await service.GetKitchenPhotoAsync(id, ct);
                return detail is not null ? Results.Ok(detail) : Results.NotFound();
            })
            .WithTags("Kitchen - Photo Evidence")
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.KitchenStaff, RoleNames.Admin))
            .Produces<PhotoDetailResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("GetKitchenPhoto");

        api.MapGet("/kitchen/photos/{id:guid}/content", async (Guid id, IEvidenceService service, HttpContext context, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store, private";
                context.Response.Headers.XContentTypeOptions = "nosniff";
                var content = await service.GetKitchenPhotoContentAsync(id, ct);
                return Results.Bytes(content.Bytes, content.ContentType);
            })
            .WithTags("Kitchen - Photo Evidence")
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.KitchenStaff, RoleNames.Admin))
            .Produces<Stream>(StatusCodes.Status200OK, "image/jpeg", "image/png")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("GetKitchenServingPhotoContent");

        api.MapGet("/admin/photos", async (int? page, int? pageSize, IEvidenceService service, HttpContext context, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store, private";
                return Results.Ok(await service.ListPendingPhotosAsync(page, pageSize, ct));
            })
            .WithTags("Admin - Photo Evidence")
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.Admin))
            .Produces<PendingPhotoPage>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("ListPendingServingPhotos");

        api.MapGet("/admin/photos/{id:guid}/content", async (Guid id, IEvidenceService service, HttpContext context, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store, private";
                context.Response.Headers.XContentTypeOptions = "nosniff";
                var content = await service.GetAdminPhotoContentAsync(id, ct);
                return Results.Bytes(content.Bytes, content.ContentType);
            })
            .WithTags("Admin - Photo Evidence")
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.Admin))
            .Produces<Stream>(StatusCodes.Status200OK, "image/jpeg", "image/png")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("GetAdminServingPhotoContent");

        api.MapPost("/admin/photos/{id:guid}/review", async (Guid id, ReviewPhotoRequest request, IEvidenceService service, HttpContext context, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                var reviewed = await service.ReviewPhotoAsync(id, request, ct);
                return Results.Ok(reviewed);
            })
            .WithTags("Admin - Photo Evidence")
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.Admin))
            .Produces<PhotoReviewResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("ReviewPhoto");

        var parentGroup = api.MapGroup("/parent/students/{studentId:guid}/photos")
            .WithTags("Parent - Photo Evidence")
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.Parent))
            .AddEndpointFilter(async (context, next) =>
            {
                var headers = context.HttpContext.Response.Headers;
                headers.CacheControl = "no-store, private";
                headers.Pragma = "no-cache";
                headers.XContentTypeOptions = "nosniff";
                return await next(context);
            });

        parentGroup.MapGet("", async (Guid studentId, DateOnly? from, DateOnly? to, IEvidenceService service, CancellationToken ct) =>
                Results.Ok(await service.ListParentStudentPhotosAsync(studentId, from, to, ct)))
            .Produces<ParentPhotoListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("ListParentStudentPhotos");

        parentGroup.MapGet("/{photoId:guid}/content", async (Guid studentId, Guid photoId, IEvidenceService service, HttpContext context, CancellationToken ct) =>
            {
                var content = await service.GetParentPhotoContentAsync(studentId, photoId, ct);
                context.Response.Headers.ContentDisposition = $"inline; filename=\"{content.FileName}\"";
                return Results.Bytes(content.Bytes, content.ContentType);
            })
            .Produces<Stream>(StatusCodes.Status200OK, "image/jpeg", "image/png")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("GetParentPhotoContent");

        return app;
    }

    private static async Task<IResult> UploadServingPhotoAsync(
        Guid id,
        HttpContext context,
        IEvidenceService service,
        CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";

        if (!context.Request.HasFormContentType)
        {
            throw new KitchenException(400, "INVALID_MULTIPART", "Yêu cầu phải sử dụng multipart/form-data.");
        }

        if (context.Request.ContentLength > PhotoMediaSanitizer.MaxPhotoBytes + 128 * 1024)
        {
            throw new KitchenException(413, "FILE_TOO_LARGE", "Dung lượng ảnh vượt quá giới hạn 10 MiB.");
        }

        context.Features.Set<IFormFeature>(new FormFeature(context.Request, new FormOptions
        {
            MultipartBodyLengthLimit = PhotoMediaSanitizer.MaxPhotoBytes + 128 * 1024,
            ValueLengthLimit = 16 * 1024,
            ValueCountLimit = 10,
            MultipartHeadersLengthLimit = 4096
        }));

        IFormCollection form;
        try
        {
            form = await context.Request.ReadFormAsync(ct);
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("length limit", StringComparison.OrdinalIgnoreCase))
        {
            throw new KitchenException(413, "FILE_TOO_LARGE", "Dung lượng ảnh vượt quá giới hạn 10 MiB.");
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            throw new KitchenException(413, "FILE_TOO_LARGE", "Dung lượng ảnh vượt quá giới hạn 10 MiB.");
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
        {
            throw new KitchenException(400, "INVALID_MULTIPART", "Dữ liệu multipart không hợp lệ.");
        }

        foreach (var key in form.Keys)
        {
            if (ForbiddenUrlFields.Contains(key))
            {
                throw new KitchenException(400, "URL_UPLOAD_NOT_ALLOWED", "Không chấp nhận tải ảnh từ URL; phải gửi byte ảnh trực tiếp.");
            }
        }

        if (form.Files.Count != 1 || !string.Equals(form.Files[0].Name, "file", StringComparison.Ordinal))
        {
            throw new KitchenException(400, "INVALID_MULTIPART", "Cần đúng một trường tệp có tên 'file'.");
        }

        if (!form.TryGetValue("metadata", out var rawMetadataValues) || rawMetadataValues.Count != 1 || string.IsNullOrWhiteSpace(rawMetadataValues[0]))
        {
            throw new KitchenException(400, "INVALID_METADATA", "Thiếu trường JSON 'metadata'.");
        }

        if (form.Keys.Any(k => !string.Equals(k, "metadata", StringComparison.Ordinal)))
        {
            throw new KitchenException(400, "INVALID_MULTIPART", "Multipart chỉ chấp nhận 'file' và 'metadata'.");
        }

        var file = form.Files[0];
        if (file.Length == 0)
        {
            throw new KitchenException(400, "INVALID_IMAGE_CONTENT", "Nội dung ảnh không được để trống.");
        }

        if (file.Length > PhotoMediaSanitizer.MaxPhotoBytes)
        {
            throw new KitchenException(413, "FILE_TOO_LARGE", "Dung lượng ảnh vượt quá giới hạn 10 MiB.");
        }

        byte[]? fileBytes;
        await using (var stream = file.OpenReadStream())
        {
            fileBytes = await ReadBoundedBytesAsync(stream, PhotoMediaSanitizer.MaxPhotoBytes, ct);
        }

        if (fileBytes is null)
        {
            throw new KitchenException(413, "FILE_TOO_LARGE", "Dung lượng ảnh vượt quá giới hạn 10 MiB.");
        }

        if (fileBytes.Length == 0)
        {
            throw new KitchenException(400, "INVALID_IMAGE_CONTENT", "Nội dung ảnh không được để trống.");
        }

        var metadata = ParseAndValidateMetadata(rawMetadataValues[0]!);
        var result = await service.UploadServingPhotoAsync(id, metadata, fileBytes, ct);
        return result.IsReplay
            ? Results.Ok(result.Response)
            : Results.Json(result.Response, statusCode: StatusCodes.Status201Created);
    }

    private static PhotoUploadMetadata ParseAndValidateMetadata(string rawJson)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawJson, new JsonDocumentOptions { MaxDepth = 8 });
        }
        catch (JsonException)
        {
            throw new KitchenException(400, "INVALID_METADATA", "Metadata JSON không hợp lệ.");
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new KitchenException(400, "INVALID_METADATA", "Metadata phải là JSON object.");
            }

            RejectUrlFields(doc.RootElement);

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (string.Equals(prop.Name, "capturedAt", StringComparison.OrdinalIgnoreCase)
                    && prop.Value.ValueKind == JsonValueKind.String)
                {
                    var capturedText = prop.Value.GetString();
                    if (string.IsNullOrWhiteSpace(capturedText) || !IsoInstant().IsMatch(capturedText))
                    {
                        throw new KitchenException(400, "INVALID_CAPTURED_AT", "CapturedAt phải có định dạng ISO-8601 kèm Z hoặc UTC offset.");
                    }
                }
            }

            PhotoUploadMetadata? metadata;
            try
            {
                metadata = JsonSerializer.Deserialize<PhotoUploadMetadata>(rawJson, MetadataJsonOptions);
            }
            catch (JsonException)
            {
                throw new KitchenException(400, "INVALID_METADATA", "Metadata JSON không đúng định dạng.");
            }

            return metadata ?? throw new KitchenException(400, "INVALID_METADATA", "Thiếu thông tin metadata.");
        }
    }

    private static void RejectUrlFields(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                if (ForbiddenUrlFields.Contains(prop.Name))
                {
                    throw new KitchenException(400, "URL_UPLOAD_NOT_ALLOWED", "Không chấp nhận tải ảnh từ URL; phải gửi byte ảnh trực tiếp.");
                }

                if (prop.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                {
                    RejectUrlFields(prop.Value);
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (item.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                {
                    RejectUrlFields(item);
                }
            }
        }
    }

    private static async Task<byte[]?> ReadBoundedBytesAsync(Stream stream, int maxBytes, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        var totalRead = 0;

        while (true)
        {
            var remainingAllowed = maxBytes - totalRead + 1;
            var toRead = Math.Min(buffer.Length, remainingAllowed);
            var read = await stream.ReadAsync(buffer.AsMemory(0, toRead), ct);
            if (read == 0)
            {
                return ms.ToArray();
            }

            totalRead += read;
            if (totalRead > maxBytes)
            {
                return null;
            }

            ms.Write(buffer, 0, read);
        }
    }

    [GeneratedRegex(@"\A\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|[+-]\d{2}:\d{2})\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IsoInstant();
}
