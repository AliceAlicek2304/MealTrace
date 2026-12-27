using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using MealTrace.Application.Abstractions;
namespace MealTrace.Infrastructure.Persistence;
public sealed class EfUnitOfWork(MealTraceDbContext db) : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => PersistenceErrors.ExecuteAsync(() => db.SaveChangesAsync(ct));
    public Task<IDataTransaction> BeginTransactionAsync(CancellationToken ct = default) => db.BeginTransactionAsync(ct);
    public Task<IDataTransaction> BeginTransactionAsync(IsolationLevel isolation, CancellationToken ct = default) => db.BeginTransactionAsync(isolation, ct);

    public async Task<bool> KitchenSnapshotIsCurrentAsync(Guid dayId, Guid? classId, CancellationToken ct)
    {
        if (!db.Database.IsNpgsql()) return true;

        // The caller holds MealDay FOR UPDATE. All these rows are append-only
        // under that lock. Compare keys, including day-wide token inputs, not counts.
        // Keep the pending set separate from the other keys even on a GUID collision.
        Task<List<Guid>> Pending(MealTraceDbContext ctx) => ctx.PortionAmendments
            .Where(a => a.Resolution == null && a.BaseSettlement.MealDayId == dayId &&
                (classId == null || a.BaseSettlement.ClassId == classId))
            .Select(a => a.Id).ToListAsync(ct);

        Task<List<Guid>> Keys(MealTraceDbContext ctx) => ctx.PortionSettlements
            .Where(s => s.MealDayId == dayId).Select(s => s.Id)
            .Concat(ctx.SettlementAcknowledgements.Where(a => a.MealDayId == dayId).Select(a => a.Id))
            .Concat(ctx.KitchenPreparationLocks.Where(l => l.MealDayId == dayId &&
                (l.ClassId == null || l.ClassId == classId)).Select(l => l.Id))
            .Concat(ctx.Servings.Where(s => s.MealDayId == dayId && s.ClassId == classId).Select(s => s.Id))
            .Concat(ctx.CookingPreparations.Where(p => p.MealDayId == dayId && p.ClassId == classId).Select(p => p.Id))
            .OrderBy(id => id).ToListAsync(ct);

        var keys = await Keys(db);
        var pending = await Pending(db);
        // A second SELECT in the same Serializable transaction would still see
        // the pre-wait snapshot. The independent reader never locks or writes.
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await using var probe = connection.CloneWith(new NpgsqlConnectionStringBuilder(connection.ConnectionString)
            { Pooling = false, Enlist = false }.ConnectionString);
        await probe.OpenAsync(ct);
        await using var current = new MealTraceDbContext(new DbContextOptionsBuilder<MealTraceDbContext>()
            .UseNpgsql(probe).Options);
        return keys.SequenceEqual(await Keys(current)) &&
            pending.ToHashSet().SetEquals(await Pending(current));
    }
}
