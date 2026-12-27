using MealTrace.Application.Dtos.Workflow;
using MealTrace.Application.Features.Kitchen;
using Microsoft.EntityFrameworkCore;

namespace MealTrace.Infrastructure.Persistence.Repositories;

internal static class PublishedMealMenuQuery
{
    // A newer draft or approved revision must not replace the published menu.
    internal static Task<PublishedMealMenu?> ReadPublishedMenuAsync(this MealTraceDbContext db, Guid mealDayId, CancellationToken ct) =>
        PersistenceErrors.ExecuteAsync(async () =>
        {
            var published = (from menu in db.Menus
                             join version in db.MenuVersions on menu.Id equals version.MenuId
                             where menu.MealDayId == mealDayId &&
                                 db.MenuTransitions.Where(t => t.MenuVersionId == version.Id)
                                     .OrderByDescending(t => t.Sequence).Select(t => t.State).FirstOrDefault() == MenuStates.Published
                             orderby version.Version descending
                             select new { version.Id, version.Version }).Take(1);
            var rows = await (from version in published
                              join item in db.MenuItems on version.Id equals item.MenuVersionId
                              join revision in db.RecipeVersions on item.RecipeVersionId equals revision.Id
                              join recipe in db.Recipes on revision.RecipeId equals recipe.Id
                              orderby item.SortOrder, item.Id
                              select new { version.Version, recipe.Name }).ToListAsync(ct);
            return rows.Count == 0 ? null : new PublishedMealMenu(rows[0].Version, rows.Select(row => row.Name).ToList());
        });
}
