using System.Data;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Application.Features.Kitchen;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Time;
using Microsoft.EntityFrameworkCore;

namespace MealTrace.Infrastructure.Persistence.Repositories;

internal sealed class ReportDraftReadRepository(MealTraceDbContext db) : IReportDraftReadRepository
{
    public async Task<DraftReadData> ReadTemporalAsync(ReportDraftRequest request,
        DateTimeOffset validAt, DateTimeOffset knownAt, CancellationToken ct)
    {
        var postgres = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        var ownsTransaction = db.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction ? await db.Database.BeginTransactionAsync(
            postgres ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct) : null;
        if (postgres && ownsTransaction)
            await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);

        var data = await ReadAsync(request, ct);
        var valid = validAt.ToUniversalTime();
        var known = knownAt.ToUniversalTime();
        var validSchoolDate = SchoolTime.Today(valid);
        var dayDateById = data.Days.ToDictionary(x => x.Id, x => x.Date);
        foreach (var serving in data.Servings)
        {
            serving.Versions.RemoveAll(v => v.RecordedAt > known);
            var latest = serving.Versions.OrderByDescending(v => v.Version).FirstOrDefault();
            serving.Versions.RemoveAll(v => v.Id != latest?.Id);
        }
        var settlements = data.Settlements.Where(x => x.SettledAt <= known).ToArray();
        var mealUses = data.Servings
            .SelectMany(s => s.Versions.SelectMany(v => v.Dishes).SelectMany(d => d.IngredientUses)
                .Select(u => (MealDate: dayDateById[s.MealDayId], Use: u)))
            .ToArray();
        var ingredientIds = mealUses.Select(x => x.Use.IngredientId).Distinct().ToArray();
        var histories = await db.IngredientVersions.AsNoTracking()
            .Where(x => ingredientIds.Contains(x.IngredientId) && x.RecordedAt <= known)
            .ToListAsync(ct);
        var historiesByIngredient = histories.GroupBy(x => x.IngredientId)
            .ToDictionary(g => g.Key, g => g.ToArray());
        var chosenNutrientsById = new Dictionary<Guid, IngredientVersion>();
        foreach (var (mealDate, use) in mealUses)
        {
            if (use.NutrientVersionId is null)
                throw new MonthlyReportIncompleteException("HISTORICAL_NUTRIENT_PIN_MISSING");
            if (!historiesByIngredient.TryGetValue(use.IngredientId, out var history))
                throw new MonthlyReportIncompleteException("HISTORICAL_NUTRIENT_UNAVAILABLE");
            var mealValidAt = EffectiveTimeForMealDay(mealDate, valid);
            var picked = IngredientTimeline.PickEffective(history, mealValidAt, known);
            if (picked is null)
                throw new MonthlyReportIncompleteException("HISTORICAL_NUTRIENT_UNAVAILABLE");
            use.NutrientVersionId = picked.Id;
            chosenNutrientsById[picked.Id] = picked;
        }

        var mealAllocations = mealUses
            .SelectMany(x => x.Use.Allocations.Select(a => (x.MealDate, Allocation: a)))
            .ToArray();
        var originalIds = mealAllocations.Select(x => x.Allocation.SourceEntryVersionId).Distinct().ToArray();
        var original = await db.IngredientSourceEntryVersions.AsNoTracking()
            .Where(x => originalIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        if (original.Count != originalIds.Length)
            throw new MonthlyReportIncompleteException("HISTORICAL_SOURCE_UNAVAILABLE");
        var entryIds = original.Values.Select(x => x.SourceEntryId).Distinct().ToArray();
        var sourceVersions = await db.IngredientSourceEntryVersions.AsNoTracking()
            .Where(x => entryIds.Contains(x.SourceEntryId) && x.RecordedAt <= known)
            .ToListAsync(ct);
        var sourceHistory = sourceVersions.GroupBy(x => x.SourceEntryId).ToDictionary(g => g.Key,
            g => g.OrderByDescending(x => x.Version).ThenByDescending(x => x.RecordedAt).ToArray());
        var knownSourcesById = sourceVersions.ToDictionary(x => x.Id);
        var supplierRevisionIds = sourceVersions.Select(x => x.SupplierRevisionId).Distinct().ToArray();
        var sourceSuppliers = await db.SupplierRevisions.AsNoTracking()
            .Where(x => supplierRevisionIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        if (sourceSuppliers.Count != supplierRevisionIds.Length)
            throw new MonthlyReportIncompleteException("HISTORICAL_SUPPLIER_UNAVAILABLE");
        var supplierIds = sourceSuppliers.Values.Select(x => x.SupplierId).Distinct().ToArray();
        var supplierHistory = await db.SupplierRevisions.AsNoTracking()
            .Where(x => supplierIds.Contains(x.SupplierId) && x.RecordedAt <= known).ToListAsync(ct);
        var chosenSuppliers = supplierHistory.GroupBy(x => x.SupplierId).ToDictionary(g => g.Key,
            g => g.OrderByDescending(x => x.Version).ThenByDescending(x => x.RecordedAt).First());
        var knownSuppliersById = supplierHistory.ToDictionary(x => x.Id);
        var sourceEntries = await db.IngredientSourceEntries.AsNoTracking()
            .Where(x => entryIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var sourceMap = new Dictionary<Guid, DraftSource>();
        foreach (var (mealDate, allocation) in mealAllocations)
        {
            var entryId = original[allocation.SourceEntryVersionId].SourceEntryId;
            var effectiveSourceCutoffDate = validSchoolDate < mealDate ? validSchoolDate : mealDate;
            if (!sourceHistory.TryGetValue(entryId, out var revisions))
                throw new MonthlyReportIncompleteException("HISTORICAL_SOURCE_UNAVAILABLE");
            var source = revisions.FirstOrDefault(x => x.ReferenceDate <= effectiveSourceCutoffDate);
            if (source is null)
                throw new MonthlyReportIncompleteException("HISTORICAL_SOURCE_NOT_VALID_AT");
            if (!sourceSuppliers.TryGetValue(source.SupplierRevisionId, out var originalSupplier) ||
                !chosenSuppliers.TryGetValue(originalSupplier.SupplierId, out var supplier) ||
                !sourceEntries.TryGetValue(entryId, out var entry))
                throw new MonthlyReportIncompleteException("HISTORICAL_SOURCE_UNAVAILABLE");
            var cursor = source;
            var visited = new HashSet<Guid>();
            while (cursor.Id != allocation.SourceEntryVersionId)
            {
                if (!visited.Add(cursor.Id) || cursor.PriorVersionId is not { } prior ||
                    !knownSourcesById.TryGetValue(prior, out cursor!))
                    throw new MonthlyReportIncompleteException("HISTORICAL_SOURCE_LINEAGE_UNAVAILABLE");
            }
            var supplierCursor = supplier;
            visited.Clear();
            while (supplierCursor.Id != source.SupplierRevisionId)
            {
                if (!visited.Add(supplierCursor.Id) || supplierCursor.PriorVersionId is not { } prior ||
                    !knownSuppliersById.TryGetValue(prior, out supplierCursor!))
                    throw new MonthlyReportIncompleteException("HISTORICAL_SUPPLIER_LINEAGE_UNAVAILABLE");
            }
            allocation.SourceEntryVersionId = source.Id;
            sourceMap[source.Id] = new DraftSource(source.Id, entryId, source.Version,
                entry.IngredientId, supplier.Id, supplier.Name, supplier.Reference,
                source.ReferenceDate, source.DeliveryRef, source.LotRef, source.Quantity,
                source.Unit, source.Reason, source.PriorVersionId, source.RecordedAt,
                supplier.SupplierId, supplier.Version, null, supplier.Reason,
                supplier.PriorVersionId, supplier.RecordedAt);
        }
        if (tx is not null) await tx.CommitAsync(ct);
        return new DraftReadData(data.Classes, data.Days, settlements, data.Servings,
            sourceMap, chosenNutrientsById, data.IngredientNames);
    }

    internal static DateTimeOffset EffectiveTimeForMealDay(DateOnly mealDate, DateTimeOffset validUtc)
    {
        var mealDayEndUtc = new DateTimeOffset(
            mealDate.AddDays(1).ToDateTime(TimeOnly.MinValue), SchoolTime.Offset)
            .AddTicks(-1)
            .ToUniversalTime();
        return validUtc < mealDayEndUtc ? validUtc : mealDayEndUtc;
    }

    public async Task<DraftReadData> ReadAsync(ReportDraftRequest request, CancellationToken ct)
    {
        // One transaction and one DbContext: all split and subsequent queries see the same MVCC snapshot.
        var postgres = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        var ownsTransaction = db.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction ? await db.Database.BeginTransactionAsync(
            postgres ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct) : null;
        if (postgres && ownsTransaction)
            await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);

        var classes = await db.Classes.AsNoTracking().Where(x => request.ClassIds.Contains(x.Id))
            .OrderBy(x => x.Id).ToListAsync(ct);
        var days = await db.MealDays.AsNoTracking()
            .Where(x => x.Date >= request.PeriodStart && x.Date <= request.PeriodEnd &&
                request.MealTypes.Contains(x.MealType) && !x.IsCancelled &&
                (x.SchoolYear == null || classes.Select(c => c.SchoolYear).Contains(x.SchoolYear)))
            .OrderBy(x => x.Date).ThenBy(x => x.MealType).ThenBy(x => x.Id).ToListAsync(ct);
        var dayIds = days.Select(x => x.Id).ToArray();
        var settlements = await db.PortionSettlements.AsNoTracking()
            .Where(x => dayIds.Contains(x.MealDayId) && (x.ClassId == null || request.ClassIds.Contains(x.ClassId.Value)))
            .ToListAsync(ct);
        var servings = await db.Servings.AsNoTracking()
            .Where(x => dayIds.Contains(x.MealDayId) && request.ClassIds.Contains(x.ClassId))
            .Include(x => x.Versions).ThenInclude(x => x.Dishes)
                .ThenInclude(x => x.IngredientUses).ThenInclude(x => x.Allocations)
            .AsSplitQuery().ToListAsync(ct);
        var sourceIds = servings.SelectMany(s => s.Versions).SelectMany(v => v.Dishes)
            .SelectMany(d => d.IngredientUses).SelectMany(u => u.Allocations)
            .Select(a => a.SourceEntryVersionId).Distinct().ToArray();
        var sourceRows = await (
            from version in db.IngredientSourceEntryVersions.AsNoTracking()
            join entry in db.IngredientSourceEntries.AsNoTracking() on version.SourceEntryId equals entry.Id
            join supplier in db.SupplierRevisions.AsNoTracking() on version.SupplierRevisionId equals supplier.Id
            where sourceIds.Contains(version.Id)
            select new DraftSource(version.Id, version.SourceEntryId, version.Version, entry.IngredientId,
                supplier.Id, supplier.Name, supplier.Reference, version.ReferenceDate,
                version.DeliveryRef, version.LotRef, version.Quantity, version.Unit,
                version.Reason, version.PriorVersionId, version.RecordedAt,
                supplier.SupplierId, supplier.Version, supplier.Contact, supplier.Reason,
                supplier.PriorVersionId, supplier.RecordedAt)
        ).ToListAsync(ct);
        var pinIds = servings.SelectMany(s => s.Versions).SelectMany(v => v.Dishes)
            .SelectMany(d => d.IngredientUses).Where(u => u.NutrientVersionId.HasValue)
            .Select(u => u.NutrientVersionId!.Value).Distinct().ToArray();
        var pins = await db.IngredientVersions.AsNoTracking().Where(v => pinIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, ct);
        var ingredientIds = servings.SelectMany(s => s.Versions).SelectMany(v => v.Dishes)
            .SelectMany(d => d.IngredientUses).Select(u => u.IngredientId).Distinct().ToArray();
        var ingredientNames = await db.Ingredients.AsNoTracking().Where(x => ingredientIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return new(classes, days, settlements, servings, sourceRows.ToDictionary(x => x.SourceEntryVersionId), pins,
            ingredientNames);
    }
}
