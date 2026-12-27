using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Models.Persistence;
using MealTrace.Application.Dtos.Workflow;
using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using MealTrace.Domain.Time;

namespace MealTrace.Infrastructure.Persistence.Repositories;

public class KitchenSettlementRepository : IKitchenSettlementRepository
{
    public Task<PublishedMealMenu?> ReadPublishedMenuAsync(Guid mealDayId, CancellationToken ct) =>
        _db.ReadPublishedMenuAsync(mealDayId, ct);

    private readonly MealTraceDbContext _db;
    private readonly TimeProvider _clock;

    public KitchenSettlementRepository(MealTraceDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public Task<MealDay?> LockMealDayAsync(Guid id, CancellationToken ct) => _db.LockMealDayAsync(id, ct);

    public Task<int> CountSettledMealDaysAsync(DateOnly? date, CancellationToken ct) => PersistenceErrors.ExecuteAsync(() =>
        _db.MealDays.CountAsync(d => d.SettledAt != null && !d.IsCancelled && (!date.HasValue || d.Date == date.Value), ct));

    public async Task<List<MealDay>> ListSettledMealDaysAsync(DateOnly? date, int skip, int take, CancellationToken ct)
    {
        var query = _db.MealDays
            .Where(d => d.SettledAt != null && !d.IsCancelled);

        if (date.HasValue)
        {
            query = query.Where(d => d.Date == date.Value);
        }

        var today = SchoolTime.Today(_clock.GetUtcNow());
        return await query
            .OrderByDescending(d => d.Date == today)
            .ThenBy(d => d.Date)
            .ThenByDescending(d => d.CutoffAt)
            .ThenBy(d => d.Id)
            .Skip(skip).Take(take)
            .Include(d => d.Settlements)
                .ThenInclude(s => s.Students)
            .Include(d => d.Acknowledgements)
            .AsSplitQuery()
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task<MealDay?> FindSettledMealDayWithDetailsAsync(Guid mealDayId, CancellationToken ct)
    {
        return await _db.MealDays
            .Include(d => d.Settlements)
                .ThenInclude(s => s.Students)
            .Include(d => d.Acknowledgements)
            .AsSplitQuery()
            .FirstOrDefaultAsync(d => d.Id == mealDayId, ct);
    }

    public async Task<string> GetActorNameAsync(Guid userId, CancellationToken ct)
    {
        var user = await _db.Users
            .Where(u => u.Id == userId)
            .Select(u => new { u.FullName, u.Email, u.UserName })
            .FirstOrDefaultAsync(ct);

        return user?.FullName ?? user?.UserName ?? user?.Email ?? "Nhân viên bếp";
    }

    public void AddAcknowledgement(SettlementAcknowledgement acknowledgement)
    {
        _db.SettlementAcknowledgements.Add(acknowledgement);
    }

    public async Task<List<SettlementAcknowledgement>> ListAcknowledgementsAsync(Guid mealDayId, CancellationToken ct)
    {
        return await _db.SettlementAcknowledgements
            .Where(a => a.MealDayId == mealDayId)
            .OrderByDescending(a => a.AcknowledgedAt)
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task<KitchenMealDayVisibility> GetMealDayVisibilityAsync(Guid[] mealDayIds, CancellationToken ct)
    {
        if (mealDayIds.Length == 0)
            return new KitchenMealDayVisibility([], [], []);

        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var pendingCounts = await _db.PortionAmendments.AsNoTracking()
                .Where(a => a.Resolution == null && mealDayIds.Contains(a.BaseSettlement.MealDayId))
                .GroupBy(a => a.BaseSettlement.MealDayId)
                .Select(g => new { MealDayId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.MealDayId, x => x.Count, ct);

            var locks = await _db.KitchenPreparationLocks.AsNoTracking()
                .Where(l => mealDayIds.Contains(l.MealDayId))
                .Select(l => new KitchenPreparationLockRow(l.MealDayId, l.ClassId, l.LockedAt))
                .ToListAsync(ct);

            var servingKeys = await _db.Servings.AsNoTracking()
                .Where(s => mealDayIds.Contains(s.MealDayId) && s.Versions.Any())
                .Select(s => new KitchenServingClassKey(s.MealDayId, s.ClassId))
                .Distinct()
                .ToListAsync(ct);

            return new KitchenMealDayVisibility(pendingCounts, locks, servingKeys.ToHashSet());
        });
    }

    public Task<List<KitchenPreparationLock>> ListPreparationLocksAsync(Guid mealDayId, CancellationToken ct) =>
        PersistenceErrors.ExecuteAsync(() => _db.KitchenPreparationLocks.AsNoTracking()
            .Where(l => l.MealDayId == mealDayId)
            .OrderBy(l => l.LockedAt)
            .ThenBy(l => l.Id)
            .ToListAsync(ct));

    public Task<List<PortionAmendment>> ListPendingAmendmentsForUpdateAsync(Guid mealDayId, Guid? classId, CancellationToken ct) =>
        PersistenceErrors.ExecuteAsync(() => _db.PortionAmendments
            .Where(a => a.Resolution == null
                && a.BaseSettlement.MealDayId == mealDayId
                && (classId == null || a.BaseSettlement.ClassId == classId))
            .OrderBy(a => a.RequestedAt)
            .ThenBy(a => a.Id)
            .ToListAsync(ct));

    public void AddPreparationLock(KitchenPreparationLock preparationLock) =>
        _db.KitchenPreparationLocks.Add(preparationLock);

    public void AddAmendmentResolutions(IEnumerable<PortionAmendmentResolution> resolutions) =>
        _db.PortionAmendmentResolutions.AddRange(resolutions);
}
