using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Domain.Entities;

namespace MealTrace.Application.Features.Reports.Draft;

/// <summary>Internal, read-only projection of one explicitly selected historical ServingVersion.</summary>
public sealed class ActualUseProjectionService(IActualUseReadRepository reader)
{
    public async Task<ActualUseProjection> ReadAsync(Guid servingVersionId, CancellationToken ct = default)
    {
        if (servingVersionId == Guid.Empty)
            throw new ArgumentException("A ServingVersionId is required.", nameof(servingVersionId));

        var data = await reader.ReadAsync(servingVersionId, ct)
            ?? throw new KeyNotFoundException($"ServingVersion {servingVersionId} was not found.");
        var version = data.ServingVersion;
        var uses = version.Dishes.OrderBy(d => d.Id)
            .SelectMany(d => d.IngredientUses.OrderBy(u => u.Id).Select(u =>
                new ActualUseProjectionLine(d.Id, u.MissingQuantity, u.MissingReason,
                    ActualUseNutritionCalculator.Calculate(u, data.PinnedVersions))))
            .ToArray();
        return new(version.Id, version.ServingId, version.Version, uses);
    }
}

public sealed record ActualUseReadData(ServingVersion ServingVersion,
    IReadOnlyDictionary<Guid, IngredientVersion> PinnedVersions);

public sealed record ActualUseProjection(Guid ServingVersionId, Guid ServingId, int Version,
    IReadOnlyList<ActualUseProjectionLine> Uses);

public sealed record ActualUseProjectionLine(Guid ServedDishId, decimal? MissingQuantity,
    string? MissingReason, ActualUseNutritionResult Nutrition);
