using System.Data;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Features.Reports.Draft;
using Microsoft.EntityFrameworkCore;

namespace MealTrace.Infrastructure.Persistence.Repositories;

internal sealed class ReportDraftReadRepository(MealTraceDbContext db) : IReportDraftReadRepository
{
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
        if (tx is not null) await tx.CommitAsync(ct);
        return new(classes, days, settlements, servings, sourceRows.ToDictionary(x => x.SourceEntryVersionId), pins);
    }
}
