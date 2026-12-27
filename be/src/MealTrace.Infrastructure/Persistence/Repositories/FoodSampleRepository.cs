using MealTrace.Application.Dtos.Meals;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MealTrace.Infrastructure.Persistence.Repositories;

public sealed class FoodSampleRepository(MealTraceDbContext db) : IFoodSampleRepository
{
    public Task<string> StaffName(Guid id, CancellationToken ct) =>
        db.Users.Where(u => u.Id == id).Select(u => u.FullName).SingleAsync(ct);

    public Task<List<SampleDish>> Dishes(Guid version, CancellationToken ct) =>
        (from dish in db.ServedDishes
         join revision in db.RecipeVersions on dish.ActualRecipeVersionId equals revision.Id
         join recipe in db.Recipes on revision.RecipeId equals recipe.Id
         let v = dish.ServingVersion
         let day = v.Serving.MealDay
         where dish.ServingVersionId == version
         orderby recipe.Name, dish.Id
         select new SampleDish(dish.Id, version, v.ServingId, v.Version, recipe.Name, v.Serving.Class.Name, day.Date, day.MealType)).ToListAsync(ct);

    private static IQueryable<SampleRow> Rows(IQueryable<FoodSample> query) =>
        from s in query
        let v = s.Dish.ServingVersion
        let day = v.Serving.MealDay
        select new SampleRow(s.Id, s.Code, s.ServedDishId, v.Id, v.ServingId, v.Version, s.DishName, s.ClassName, day.Date, day.MealType,
            s.TakenAt, s.TakenBy, s.Quantity, s.Unit, s.Location, s.Note, s.DisposedAt, s.DisposedBy, s.DisposalReason, s.ReceivedAt);

    public async Task<SamplePage> Search(SampleFilter f, CancellationToken ct)
    {
        var query = db.FoodSamples.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(f.Code)) query = query.Where(x => x.Code.Contains(f.Code.Trim().ToUpperInvariant()));
        if (f.ServingVersionId is Guid v) query = query.Where(x => x.Dish.ServingVersionId == v);
        if (f.Date is DateOnly date) query = query.Where(x => x.Dish.ServingVersion.Serving.MealDay.Date == date);
        if (f.MealType == "Snack") query = query.Where(x => x.Dish.ServingVersion.Serving.MealDay.MealType == "Snack" ||
            x.Dish.ServingVersion.Serving.MealDay.MealType == "AfternoonSnack");
        else if (!string.IsNullOrWhiteSpace(f.MealType)) query = query.Where(x => x.Dish.ServingVersion.Serving.MealDay.MealType == f.MealType);
        if (!string.IsNullOrWhiteSpace(f.Dish)) query = query.Where(x => x.DishName.ToLower().Contains(f.Dish.Trim().ToLower()));
        if (!string.IsNullOrWhiteSpace(f.Classroom)) query = query.Where(x => x.ClassName.ToLower().Contains(f.Classroom.Trim().ToLower()));
        if (f.Disposed is bool disposed) query = query.Where(x => (x.DisposedAt != null) == disposed);
        var total = await query.CountAsync(ct);
        var page = query.OrderByDescending(x => x.Dish.ServingVersion.Serving.MealDay.Date).ThenBy(x => x.Code)
            .Skip((Math.Clamp(f.Page, 1, 1000000) - 1) * 20).Take(20);
        return new(await Rows(page).ToListAsync(ct), total);
    }

    public async Task<SampleDetail?> Detail(Guid id, CancellationToken ct)
    {
        var sample = await Rows(db.FoodSamples.Where(s => s.Id == id)).SingleOrDefaultAsync(ct);
        if (sample is null) return null;
        var photos = await db.FoodSamplePhotos.Where(p => p.FoodSampleId == id).OrderBy(p => p.Id)
            .Select(p => new SamplePicture(p.Id, p.CapturedAt, p.ReceivedAt)).ToListAsync(ct);
        var uses = from use in db.IngredientUses
                   join ingredient in db.Ingredients on use.IngredientId equals ingredient.Id
                   where use.ServedDishId == sample.ServedDishId
                   select new { use, ingredient.Name };
        var sources = await (from item in uses
                             join allocation in db.SourceAllocations on item.use.Id equals allocation.IngredientUseId
                             join entry in db.IngredientSourceEntryVersions on allocation.SourceEntryVersionId equals entry.Id
                             join supplier in db.SupplierRevisions on entry.SupplierRevisionId equals supplier.Id
                             select new SampleSource(item.Name, allocation.Quantity, allocation.Unit, supplier.Name,
                                 entry.DeliveryRef, entry.LotRef, null)).ToListAsync(ct);
        sources.AddRange(await uses.Where(x => x.use.MissingQuantity > 0).Select(x =>
            new SampleSource(x.Name, x.use.MissingQuantity!.Value, x.use.Unit, null, null, null, x.use.MissingReason)).ToListAsync(ct));
        return new(sample, photos, sources);
    }

    public Task<SampleImage?> Image(Guid id, Guid photoId, CancellationToken ct) =>
        db.FoodSamplePhotos.Where(p => p.Id == photoId && p.FoodSampleId == id)
            .Select(p => new SampleImage(p.ObjectKey, p.ServedHash, p.ContentType)).SingleOrDefaultAsync(ct);

    public Task<FoodSample?> Find(Guid id, CancellationToken ct) => db.FoodSamples.SingleOrDefaultAsync(s => s.Id == id, ct);

    public Task<bool> IsReplay(Guid id, Guid photoId, Guid actorId, string hash, DateTimeOffset capturedAt, CancellationToken ct) =>
        db.FoodSamplePhotos.AnyAsync(p => p.Id == photoId && p.FoodSampleId == id && p.UploadedById == actorId &&
            p.OriginalHash == hash && p.CapturedAt == capturedAt, ct);

    public async Task<bool> Save(FoodSample sample, bool create, CancellationToken ct)
    {
        if (create) db.FoodSamples.Add(sample);
        else
        {
            sample.Revision++;
            db.FoodSamplePhotos.AddRange(sample.Photos);
        }
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException ||
            ex.InnerException is Npgsql.PostgresException { SqlState: "23505" } ||
            ex.InnerException?.GetType().Name == "SqliteException" && ex.InnerException.Message.Contains("UNIQUE constraint failed"))
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
