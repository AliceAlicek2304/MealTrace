using MealTrace.Application.Abstractions.Kitchen;
using MealTrace.Application.Dtos.Kitchen;

namespace MealTrace.Api.Features;

internal static class ServingEndpoints
{
    public static void MapServingEndpoints(this IEndpointRouteBuilder kitchen)
    {
        var group = kitchen.MapGroup("/servings").WithTags("Kitchen - Servings");

        group.MapGet("/preparation", async (Guid mealDayId, Guid classId, IServingService service, CancellationToken ct) =>
        {
            var detail = await service.GetPreparationAsync(mealDayId, classId, ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        }).Produces<PreparationDetail>().Produces(StatusCodes.Status404NotFound);

        group.MapPost("/preparation", async (SavePreparationRequest request, IServingService service, CancellationToken ct) =>
            Results.Ok(new SavePreparationResult(await service.SavePreparationAsync(request, ct)))).Produces<SavePreparationResult>();

        group.MapGet("/preparation/ingredients", async (Guid recipeVersionId, IServingService service, CancellationToken ct) =>
            Results.Ok(await service.GetCookingTemplateAsync(recipeVersionId, ct))).Produces<List<CookingIngredient>>();

        group.MapPost("", async (CreateServingRequest request, IServingService service, CancellationToken ct) =>
        {
            var write = await service.RecordServingWithStatusAsync(request, ct);
            return write.IsReplay
                ? Results.Ok(write.Response)
                : Results.Json(write.Response, statusCode: StatusCodes.Status201Created);
        }).Produces<ServingResponse>(StatusCodes.Status201Created).Produces<ServingResponse>(StatusCodes.Status200OK);

        group.MapGet("/lookup", async (Guid mealDayId, Guid classId, IServingService service, CancellationToken ct) =>
        {
            var result = await service.FindServingAsync(mealDayId, classId, ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).Produces<ServingLookup>().Produces(StatusCodes.Status404NotFound);

        group.MapGet("/{id:guid}", async (Guid id, IServingService service, CancellationToken ct) =>
        {
            var result = await service.GetServingAsync(id, ct);
            return result is not null ? Results.Ok(result) : Results.NotFound();
        }).Produces<ServingDetailResponse>(StatusCodes.Status200OK).Produces(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/versions", async (Guid id, CreateServingVersionRequest request, IServingService service, CancellationToken ct) =>
        {
            var result = await service.AddServingVersionAsync(id, request, ct);
            return Results.Json(result, statusCode: StatusCodes.Status201Created);
        }).Produces<ServingResponse>(StatusCodes.Status201Created);

        group.MapGet("/{id:guid}/history", async (Guid id, IServingService service, CancellationToken ct) =>
        {
            var result = await service.GetServingHistoryAsync(id, ct);
            return Results.Ok(result);
        }).Produces<List<ServingHistoryItem>>(StatusCodes.Status200OK);
    }
}
