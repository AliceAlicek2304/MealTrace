using System.Data;
using System.Text.Json;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Dtos.Kitchen;
using MealTrace.Application.Exceptions;
using MealTrace.Domain.Entities;

namespace MealTrace.Application.Features.Kitchen;

public sealed partial class ServingService
{
    private ICookingRepository Cooking => cooking ?? throw new InvalidOperationException("Missing cooking repository.");

    private static KitchenException StalePreparation() =>
        new(409, "STALE_PREPARATION", "Bản chế biến đã thay đổi. Mở lại lớp để lấy bản mới nhất.");

    private static List<PreparedDishInput> ReadDishes(CookingPreparation row) =>
        JsonSerializer.Deserialize<List<PreparedDishInput>>(row.DishesJson)
        ?? throw new InvalidOperationException("Invalid preparation snapshot.");

    public Task<List<CookingIngredient>> GetCookingTemplateAsync(Guid recipeVersionId, CancellationToken ct) =>
        Cooking.TemplateAsync(recipeVersionId, ct);

    public async Task<PreparationDetail?> GetPreparationAsync(Guid mealDayId, Guid classId, CancellationToken ct)
    {
        var row = await Cooking.LatestAsync(mealDayId, classId, ct);
        if (row is null) return null;
        var dishes = ReadDishes(row);
        var ingredients = dishes.SelectMany(d => d.Ingredients).ToList();
        var sourceIds = ingredients.SelectMany(i => i.Allocations).Select(a => a.SourceEntryVersionId).Distinct().ToArray();
        return new(row.Revision, row.MenuVersionId, row.SettlementId, row.RecordedAt,
            await _repository.GetActorNameAsync(row.RecordedByUserId, ct), dishes,
            await _repository.FindIngredientNamesAsync(ingredients.Select(i => i.IngredientId).Distinct().ToArray(), ct),
            await Cooking.RecipeNamesAsync(dishes.Select(d => d.ActualRecipeVersionId).Distinct().ToArray(), ct),
            await Cooking.SourceLabelsAsync(sourceIds, ct));
    }

    public async Task<int> SavePreparationAsync(SavePreparationRequest request, CancellationToken ct)
    {
        EnsureKitchenWriter();
        var actor = _actor.UserId ?? throw new KitchenException(401, "ACTOR_NOT_RESOLVED", "Chưa xác định nhân viên bếp.");
        ValidatePreparation(request);
        var dishes = request.Dishes.Select(d => d.ToServing(0)).ToList();
        ValidateDishes(dishes);
        try
        {
            await using var transaction = await _unitOfWork.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            if (await _repository.LockMealDayAsync(request.MealDayId, ct) is null ||
                !await _repository.MealDayIsActiveAndMatchesClassAsync(request.MealDayId, request.ClassId, ct))
                throw new KitchenException(400, "INVALID_MEAL_DAY_OR_CLASS", "Phiên ăn hoặc lớp không hợp lệ.");
            if (await _repository.FindServingByClassAndMealDayAsync(request.MealDayId, request.ClassId, ct) is not null)
                throw new KitchenException(409, "ALREADY_SERVED", "Đã phục vụ. Hãy dùng điều chỉnh phục vụ.");
            ValidateSettlementStatusOrThrow(await _repository.ValidateSettlementAsync(
                request.SettlementId, request.MealDayId, request.ClassId, request.SnapshotToken, ct));
            if (!await Cooking.IsLockedAsync(request.MealDayId, request.ClassId, ct))
                throw new KitchenException(409, "PREPARATION_LOCK_REQUIRED", "Cần khóa chế biến cho lớp hoặc cả bữa trước.");
            var previous = await Cooking.LatestAsync(request.MealDayId, request.ClassId, ct);
            if (request.ExpectedRevision != (previous?.Revision ?? 0)) throw StalePreparation();
            await ValidateMenuVersionAsync(request.MenuVersionId, request.MealDayId,
                dishes.Select(d => d.PlannedRecipeVersionId).ToArray(), ct);
            await ValidateMasterDataAsync(request.MealDayId, dishes, ct);
            var row = new CookingPreparation
            {
                MealDayId = request.MealDayId, ClassId = request.ClassId, MenuVersionId = request.MenuVersionId,
                SettlementId = request.SettlementId, Revision = request.ExpectedRevision + 1,
                DishesJson = JsonSerializer.Serialize(request.Dishes), RecordedByUserId = actor, RecordedAt = _clock.GetUtcNow()
            };
            Cooking.Add(row);
            await _unitOfWork.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return row.Revision;
        }
        catch (PersistenceConflictException)
        {
            throw StalePreparation();
        }
    }

    private static void ValidatePreparation(SavePreparationRequest request)
    {
        if (request.Dishes is not { Count: > 0 } || string.IsNullOrWhiteSpace(request.SnapshotToken) ||
            request.Dishes.Any(d => d is null || d.Ingredients is not { Count: > 0 }) ||
            request.Dishes.DistinctBy(d => d.PlannedRecipeVersionId).Count() != request.Dishes.Count)
            throw new KitchenException(400, "INVALID_PREPARATION", "Chọn món và nguyên liệu thực dùng, không lặp món.");
        foreach (var dish in request.Dishes)
        {
            if (dish.SubstitutionReason?.Length > 500 || dish.Ingredients.Any(InvalidIngredient) ||
                dish.Ingredients.DistinctBy(i => i.IngredientId).Count() != dish.Ingredients.Count)
                throw new KitchenException(400, "INVALID_PREPARATION", "Mỗi nguyên liệu cần phiếu nguồn hoặc lý do thiếu nguồn.");
        }
    }

    private static bool InvalidIngredient(IngredientUseInput item)
    {
        if (item is null || item.Allocations is null || !ValidQuantity(item.Quantity, item.Unit)) return true;
        if (item.Allocations.Any(a => a is null || !ValidQuantity(a.Quantity, a.Unit))) return true;
        if (item.SourceGap is not { } gap) return item.Allocations.Count == 0;
        return !ValidQuantity(gap.MissingQuantity, gap.Unit) || gap.Reason?.Length > 500;
    }

    private static bool ValidQuantity(decimal amount, string unit) =>
        amount is > 0 and < 1_000_000_000m && unit is "g" or "kg" or "ml" or "l";

    private async Task<CreateServingRequest> ApplyPreparationAsync(CreateServingRequest request, CancellationToken ct)
    {
        var row = await Cooking.LatestAsync(request.MealDayId, request.ClassId, ct);
        if (row is null || row.Revision != request.PreparationRevision ||
            row.SettlementId != request.SettlementId || row.MenuVersionId != request.MenuVersionId)
            throw StalePreparation();
        var dishes = ReadDishes(row).ToDictionary(d => d.PlannedRecipeVersionId);
        var result = new List<ServedDishInput>();
        foreach (var input in request.Dishes)
        {
            if (input is null || !dishes.Remove(input.PlannedRecipeVersionId, out var prepared) ||
                prepared.ActualRecipeVersionId != input.ActualRecipeVersionId)
                throw StalePreparation();
            // Only the portions come from the serving screen. Sources are pinned to the saved revision.
            result.Add(prepared.ToServing(input.ServedPortions));
        }
        if (dishes.Count != 0) throw StalePreparation();
        return request with { Dishes = result };
    }
}
