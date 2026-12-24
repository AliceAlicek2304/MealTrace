using MealTrace.Application.Dtos.Meals;
using System.Text.Json;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Features.Kitchen;
using MealTrace.Application.Features.Meals;
using MealTrace.Domain.Security;
using Microsoft.AspNetCore.Http.Features;

namespace MealTrace.Api.Features;

internal static class FoodSampleEndpoints
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static void MapFoodSampleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/kitchen/food-samples")
            .WithTags("Kitchen - Food samples")
            .RequireAuthorization(p => p.RequireRole(RoleNames.Admin, RoleNames.KitchenStaff))
            .AddEndpointFilter<KitchenProblemFilter>()
            .AddEndpointFilter(async (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store, private";
                return await next(context);
            });
        group.MapGet("/dishes", (Guid servingVersionId, IFoodSampleRepository repo, CancellationToken ct) =>
            repo.Dishes(servingVersionId, ct));
        group.MapGet("", (string? code, DateOnly? date, string? mealType, string? dish, string? classroom, bool? disposed,
            Guid? servingVersionId, int? page, IFoodSampleRepository repo, CancellationToken ct) =>
            repo.Search(new(code, date, mealType, dish, classroom, disposed, servingVersionId, page ?? 1), ct));
        group.MapGet("/{id:guid}", async (Guid id, IFoodSampleRepository repo, CancellationToken ct) =>
            await repo.Detail(id, ct) is { } result ? Results.Ok(result) : Results.NotFound())
            .Produces<SampleDetail>().Produces(404);
        group.MapGet("/{id:guid}/photos/{photoId:guid}/content", async (Guid id, Guid photoId, FoodSampleService service, CancellationToken ct) =>
        {
            var image = await service.Content(id, photoId, ct);
            return Results.Bytes(image.Bytes, image.Type);
        }).Produces<Stream>(StatusCodes.Status200OK, "image/jpeg", "image/png");

        var writes = group.MapGroup("").RequireAuthorization(p => p.RequireRole(RoleNames.KitchenStaff)
            .RequireAssertion(c => !c.User.IsInRole(RoleNames.Admin)));
        writes.MapPost("", (HttpRequest request, FoodSampleService service, CancellationToken ct) => Upload(null, request, service, ct))
            .Produces<SampleUploadResult>(201).Produces<SampleUploadResult>(200);
        writes.MapPost("/{id:guid}/photos", (Guid id, HttpRequest request, FoodSampleService service, CancellationToken ct) =>
            Upload(id, request, service, ct))
            .Produces<SampleUploadResult>(201).Produces<SampleUploadResult>(200);
        writes.MapPost("/{id:guid}/disposal", async (Guid id, SampleDisposal input, FoodSampleService service, CancellationToken ct) =>
        {
            await service.DisposeSample(id, input, ct);
            return Results.Ok(new SampleDisposalResult(id));
        }).Produces<SampleDisposalResult>();
    }

    private static async Task<IResult> Upload(Guid? id, HttpRequest request, FoodSampleService service, CancellationToken ct)
    {
        const int max = PhotoMediaSanitizer.MaxPhotoBytes;
        if (!request.HasFormContentType) return Results.BadRequest();
        if (request.ContentLength > max + 65536) return Results.StatusCode(413);
        request.HttpContext.Features.Set<IFormFeature>(new FormFeature(request, new FormOptions
        {
            MultipartBodyLengthLimit = max, ValueLengthLimit = 16384, ValueCountLimit = 3
        }));
        try
        {
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1 || form.Files["file"] is not { Length: > 0 } file ||
                form["metadata"].Count != 1 || form["metadata"].ToString().Length > 16384) return Results.BadRequest();
            if (file.Length > max) return Results.StatusCode(413);
            var input = JsonSerializer.Deserialize<SampleUpload>(form["metadata"].ToString(), Options);
            if (input == null) return Results.BadRequest();
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream, ct);
            var result = await service.Upload(id, input, stream.ToArray(), file.ContentType, ct);
            return Results.Json(new SampleUploadResult(result.Id, input.ClientPhotoId), statusCode: result.Created ? 201 : 200);
        }
        catch (JsonException) { return Results.BadRequest(); }
        catch (InvalidDataException) { return Results.BadRequest(); }
    }
}
