using System.Data;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Features.Reports.Draft;
using Microsoft.EntityFrameworkCore;

namespace MealTrace.Infrastructure.Persistence.Repositories;

internal sealed class ActualUseReadRepository(MealTraceDbContext db) : IActualUseReadRepository
{
    public async Task<ActualUseReadData?> ReadAsync(Guid servingVersionId, CancellationToken ct)
    {
        var postgres = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        await using var tx = await db.Database.BeginTransactionAsync(
            postgres ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
        if (postgres)
            await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);

        var version = await db.ServingVersions.AsNoTracking()
            .Where(v => v.Id == servingVersionId)
            .Include(v => v.Dishes).ThenInclude(d => d.IngredientUses)
            .AsSplitQuery().SingleOrDefaultAsync(ct);
        if (version is null)
            return null;

        var pinIds = version.Dishes.SelectMany(d => d.IngredientUses)
            .Where(u => u.NutrientVersionId.HasValue)
            .Select(u => u.NutrientVersionId!.Value).Distinct().ToArray();
        var pins = await db.IngredientVersions.AsNoTracking()
            .Where(v => pinIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        await tx.CommitAsync(ct);
        return new(version, pins);
    }
}
