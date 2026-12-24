using MealTrace.Application.Dtos.Meals;
using MealTrace.Domain.Entities;

namespace MealTrace.Application.Abstractions.Repositories;

public interface IFoodSampleRepository
{
    Task<string> StaffName(Guid id, CancellationToken ct);
    Task<List<SampleDish>> Dishes(Guid version, CancellationToken ct);
    Task<SamplePage> Search(SampleFilter filter, CancellationToken ct);
    Task<SampleDetail?> Detail(Guid id, CancellationToken ct);
    Task<SampleImage?> Image(Guid id, Guid photoId, CancellationToken ct);
    Task<FoodSample?> Find(Guid id, CancellationToken ct);
    Task<bool> IsReplay(Guid id, Guid photoId, Guid actorId, string hash, DateTimeOffset capturedAt, CancellationToken ct);
    Task<bool> Save(FoodSample sample, bool create, CancellationToken ct);
}
