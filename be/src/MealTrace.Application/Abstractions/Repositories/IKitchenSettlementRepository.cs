using MealTrace.Application.Models.Persistence;
using MealTrace.Application.Dtos.Workflow;
using MealTrace.Domain.Entities;

namespace MealTrace.Application.Abstractions.Repositories;

public interface IKitchenSettlementRepository
{
    Task<PublishedMealMenu?> ReadPublishedMenuAsync(Guid mealDayId, CancellationToken ct);
    Task<List<MealDay>> ListSettledMealDaysAsync(DateOnly? date, int skip, int take, CancellationToken ct);
    Task<int> CountSettledMealDaysAsync(DateOnly? date, CancellationToken ct);
    Task<MealDay?> LockMealDayAsync(Guid id, CancellationToken ct);
    Task<MealDay?> FindSettledMealDayWithDetailsAsync(Guid mealDayId, CancellationToken ct);
    Task<string> GetActorNameAsync(Guid userId, CancellationToken ct);
    void AddAcknowledgement(SettlementAcknowledgement acknowledgement);
    Task<List<SettlementAcknowledgement>> ListAcknowledgementsAsync(Guid mealDayId, CancellationToken ct);
    Task<KitchenMealDayVisibility> GetMealDayVisibilityAsync(Guid[] mealDayIds, CancellationToken ct);
    Task<List<KitchenPreparationLock>> ListPreparationLocksAsync(Guid mealDayId, CancellationToken ct);
    Task<List<PortionAmendment>> ListPendingAmendmentsForUpdateAsync(Guid mealDayId, Guid? classId, CancellationToken ct);
    void AddPreparationLock(KitchenPreparationLock preparationLock);
    void AddAmendmentResolutions(IEnumerable<PortionAmendmentResolution> resolutions);
}
