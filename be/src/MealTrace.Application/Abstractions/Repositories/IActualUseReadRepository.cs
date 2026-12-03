using MealTrace.Application.Features.Reports.Draft;

namespace MealTrace.Application.Abstractions.Repositories;

public interface IActualUseReadRepository
{
    Task<ActualUseReadData?> ReadAsync(Guid servingVersionId, CancellationToken ct);
}
