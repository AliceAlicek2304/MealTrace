using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
using MealTrace.Infrastructure.Identity;
using MealTrace.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MealTrace.Api.Tests.AuthenticationTests;
using static MealTrace.Api.Tests.KitchenSourceHttpScenario;

namespace MealTrace.Api.Tests;

/// <summary>
/// Isolated PostgreSQL HTTP integration tests closing BM04 W02-01 (menu draft/submit/review/publish/reject/resubmit
/// history retention) and W02-04 (ingredient estimate latest portions, published-menu requirement, CSV formula safety,
/// and stale settlement token rejection / immutability).
/// </summary>
public sealed class KitchenMenuAndEstimatePostgresTests
{
    [PostgresFact]
    public async Task MenuLifecycleDraftSubmitRejectResubmitPublishPreservesHistoryOnPostgreSql()
    {
        using var factory = new AuthTestFactory(postgres: true);
        using var adminClient = factory.CreateClient();
        using var kitchenClient = factory.CreateClient();
        var seed = await factory.SeedUsersAsync();
        var kitchenEmail = await CreateKitchenUserAsync(factory, seed.Password);

        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync(adminClient, seed.AdminEmail, seed.Password));
        kitchenClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync(kitchenClient, kitchenEmail, seed.Password));

        var ingredient = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/ingredients", new { name = "Rice W02-01", unit = "g" }), HttpStatusCode.Created);
        var ingredientId = ingredient.GetProperty("id").GetGuid();
        await Body(await kitchenClient.PostAsJsonAsync($"/api/kitchen/ingredients/{ingredientId}/ingredient-versions", new
        {
            validFrom = DateTimeOffset.UtcNow.AddDays(-30),
            ediblePercent = 100,
            energyKcal = 360,
            proteinG = 7,
            fatG = 1,
            carbG = 80,
            source = "SYNTHETIC TEST ONLY"
        }), HttpStatusCode.Created);

        var recipe = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/recipes", new
        {
            name = "Congee W02-01",
            servingBasis = 1,
            lines = new[] { new { ingredientId, quantity = 100, unit = "g" } }
        }), HttpStatusCode.Created);
        var recipeVersionId = recipe.GetProperty("versionId").GetGuid();

        Guid mealDayId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var day = new MealDay
            {
                Date = MealTrace.Domain.Time.SchoolTime.Today(TimeProvider.System.GetUtcNow()),
                SchoolYear = "2026-2027",
                MealType = "Lunch",
                CutoffAt = DateTimeOffset.UtcNow
            };
            db.MealDays.Add(day);
            await db.SaveChangesAsync();
            mealDayId = day.Id;
        }

        // Kitchen creates draft v1
        var v1 = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/menus", new
        {
            mealDayId,
            reason = "initial draft",
            dishes = new[] { new { recipeVersionId, plannedPortions = 20 } }
        }), HttpStatusCode.Created);
        var menuId = v1.GetProperty("id").GetGuid();
        var v1VersionId = v1.GetProperty("versionId").GetGuid();
        Assert.Equal(1, v1.GetProperty("version").GetInt32());
        Assert.Equal("draft", v1.GetProperty("state").GetString());

        // Kitchen cannot call Admin review/publish endpoints
        var kitchenReview = await kitchenClient.PostAsJsonAsync($"/api/admin/menus/{menuId}/review", new { expectedVersion = 1, decision = "approve" });
        Assert.Equal(HttpStatusCode.Forbidden, kitchenReview.StatusCode);
        var kitchenPublish = await kitchenClient.PostAsJsonAsync($"/api/admin/menus/{menuId}/publish", new { expectedVersion = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, kitchenPublish.StatusCode);

        // Admin cannot review before submit
        var earlyReview = await Body(await adminClient.PostAsJsonAsync($"/api/admin/menus/{menuId}/review", new { expectedVersion = 1, decision = "approve" }), HttpStatusCode.Conflict);
        Assert.Equal("MENU_STATE_INVALID", earlyReview.GetProperty("code").GetString());

        // Kitchen submits v1
        var submittedV1 = await Body(await kitchenClient.PostAsJsonAsync($"/api/kitchen/menus/{menuId}/submit", new { expectedVersion = 1 }), HttpStatusCode.OK);
        Assert.Equal("submitted", submittedV1.GetProperty("state").GetString());

        // Admin reject requires a reason
        var rejectNoReason = await adminClient.PostAsJsonAsync($"/api/admin/menus/{menuId}/review", new { expectedVersion = 1, decision = "reject" });
        Assert.Equal(HttpStatusCode.BadRequest, rejectNoReason.StatusCode);

        // Admin rejects v1 with reason
        var rejectedV1 = await Body(await adminClient.PostAsJsonAsync($"/api/admin/menus/{menuId}/review", new
        {
            expectedVersion = 1,
            decision = "reject",
            reason = "too much rice"
        }), HttpStatusCode.OK);
        Assert.Equal("rejected", rejectedV1.GetProperty("state").GetString());

        // Rejected version cannot be published
        var publishRejected = await Body(await adminClient.PostAsJsonAsync($"/api/admin/menus/{menuId}/publish", new { expectedVersion = 1 }), HttpStatusCode.Conflict);
        Assert.Equal("MENU_STATE_INVALID", publishRejected.GetProperty("code").GetString());

        // Kitchen creates v2 from rejected v1 and resubmits
        var v2 = await Body(await kitchenClient.PostAsJsonAsync($"/api/kitchen/menus/{menuId}/versions", new
        {
            expectedVersion = 1,
            reason = "less rice",
            dishes = new[] { new { recipeVersionId, plannedPortions = 25 } }
        }), HttpStatusCode.Created);
        Assert.Equal(2, v2.GetProperty("version").GetInt32());
        Assert.Equal(v1VersionId, v2.GetProperty("priorVersionId").GetGuid());
        Assert.Equal("draft", v2.GetProperty("state").GetString());

        // Submitting stale v1 conflicts
        var staleSubmit = await Body(await kitchenClient.PostAsJsonAsync($"/api/kitchen/menus/{menuId}/submit", new { expectedVersion = 1 }), HttpStatusCode.Conflict);
        Assert.Equal("MENU_VERSION_CONFLICT", staleSubmit.GetProperty("code").GetString());

        // Kitchen submits v2 -> Admin approves -> Admin publishes v2
        await Body(await kitchenClient.PostAsJsonAsync($"/api/kitchen/menus/{menuId}/submit", new { expectedVersion = 2 }), HttpStatusCode.OK);
        await Body(await adminClient.PostAsJsonAsync($"/api/admin/menus/{menuId}/review", new { expectedVersion = 2, decision = "approve" }), HttpStatusCode.OK);
        var publishedV2 = await Body(await adminClient.PostAsJsonAsync($"/api/admin/menus/{menuId}/publish", new { expectedVersion = 2 }), HttpStatusCode.OK);
        Assert.Equal("published", publishedV2.GetProperty("state").GetString());
        Assert.True(publishedV2.TryGetProperty("nutritionSnapshotId", out var snapshotProp) && snapshotProp.ValueKind == JsonValueKind.String);

        var publishedNutrition = await Body(await kitchenClient.GetAsync($"/api/kitchen/menus/{menuId}/nutrition"), HttpStatusCode.OK);

        // Post-publish v3 draft does not overwrite or unpublish v2
        var v3 = await Body(await kitchenClient.PostAsJsonAsync($"/api/kitchen/menus/{menuId}/versions", new
        {
            expectedVersion = 2,
            reason = "headcount revision",
            dishes = new[] { new { recipeVersionId, plannedPortions = 30 } }
        }), HttpStatusCode.Created);
        Assert.Equal(3, v3.GetProperty("version").GetInt32());
        Assert.Equal("draft", v3.GetProperty("state").GetString());

        var view = await Body(await kitchenClient.GetAsync($"/api/kitchen/menus/{menuId}"), HttpStatusCode.OK);
        Assert.Equal(3, view.GetProperty("latest").GetProperty("version").GetInt32());
        Assert.Equal("draft", view.GetProperty("latest").GetProperty("state").GetString());
        Assert.Equal(2, view.GetProperty("publishedVersion").GetInt32());

        var nutritionAfterV3 = await Body(await kitchenClient.GetAsync($"/api/kitchen/menus/{menuId}/nutrition"), HttpStatusCode.OK);
        Assert.Equal(publishedNutrition.GetRawText(), nutritionAfterV3.GetRawText());

        // History retains all 3 versions and rejection reason
        var history = await Body(await kitchenClient.GetAsync($"/api/kitchen/menus/{menuId}/history"), HttpStatusCode.OK);
        var items = history.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(new[] { "rejected", "published", "draft" }, items.Select(i => i.GetProperty("state").GetString()).ToArray());
        var v1Transitions = items[0].GetProperty("transitions").EnumerateArray().ToArray();
        Assert.Equal(new[] { "draft", "submitted", "rejected" }, v1Transitions.Select(t => t.GetProperty("state").GetString()).ToArray());
        Assert.Equal("too much rice", v1Transitions[2].GetProperty("reason").GetString());
        Assert.Equal(20, items[0].GetProperty("dishes")[0].GetProperty("plannedPortions").GetInt32());
        Assert.Equal(25, items[1].GetProperty("dishes")[0].GetProperty("plannedPortions").GetInt32());
        Assert.Equal(30, items[2].GetProperty("dishes")[0].GetProperty("plannedPortions").GetInt32());

        // Verify PostgreSQL persisted rows directly
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var dbVersions = await db.MenuVersions.Where(v => v.MenuId == menuId).OrderBy(v => v.Version).ToListAsync();
            Assert.Equal([1, 2, 3], dbVersions.Select(v => v.Version).ToArray());
            Assert.Equal(1, await db.MenuNutritionSnapshots.CountAsync(s => s.MenuVersionId == dbVersions[1].Id));
        }
    }

    [PostgresFact]
    public async Task IngredientEstimateUsesLatestPortionsRejectsUnpublishedAndStaleTokensAndSanitizesCsvOnPostgreSql()
    {
        using var factory = new AuthTestFactory(postgres: true);
        using var adminClient = factory.CreateClient();
        using var kitchenClient = factory.CreateClient();
        var seed = await factory.SeedUsersAsync();
        var kitchenEmail = await CreateKitchenUserAsync(factory, seed.Password);

        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync(adminClient, seed.AdminEmail, seed.Password));
        kitchenClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync(kitchenClient, kitchenEmail, seed.Password));

        // Seed two ingredients with CSV formula and special characters
        var formulaIngredient = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/ingredients", new { name = "=SUM(1+1)", unit = "g" }), HttpStatusCode.Created);
        var formulaIngredientId = formulaIngredient.GetProperty("id").GetGuid();
        await Body(await kitchenClient.PostAsJsonAsync($"/api/kitchen/ingredients/{formulaIngredientId}/ingredient-versions", new
        {
            validFrom = DateTimeOffset.UtcNow.AddDays(-30),
            ediblePercent = 100,
            energyKcal = 100,
            proteinG = 10,
            fatG = 5,
            carbG = 2,
            source = "SYNTHETIC TEST ONLY"
        }), HttpStatusCode.Created);

        var quotedIngredient = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/ingredients", new { name = "Pork, \"lean\"", unit = "g" }), HttpStatusCode.Created);
        var quotedIngredientId = quotedIngredient.GetProperty("id").GetGuid();
        await Body(await kitchenClient.PostAsJsonAsync($"/api/kitchen/ingredients/{quotedIngredientId}/ingredient-versions", new
        {
            validFrom = DateTimeOffset.UtcNow.AddDays(-30),
            ediblePercent = 100,
            energyKcal = 200,
            proteinG = 20,
            fatG = 10,
            carbG = 0,
            source = "SYNTHETIC TEST ONLY"
        }), HttpStatusCode.Created);

        var recipe = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/recipes", new
        {
            name = "Formula Safe Dish",
            servingBasis = 1,
            lines = new[]
            {
                new { ingredientId = formulaIngredientId, quantity = 100, unit = "g" },
                new { ingredientId = quotedIngredientId, quantity = 50, unit = "g" }
            }
        }), HttpStatusCode.Created);
        var recipeVersionId = recipe.GetProperty("versionId").GetGuid();

        Guid draftDayId;
        Guid publishedDayId;
        Guid classAId = seed.ClassId;
        Guid classBId;
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddHours(-1);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var classB = new SchoolClass { Name = "Lớp B W02-04", SchoolYear = "2026-2027" };
            db.Classes.Add(classB);
            classBId = classB.Id;

            var today = MealTrace.Domain.Time.SchoolTime.Today(TimeProvider.System.GetUtcNow());
            var draftDay = new MealDay { Date = today, SchoolYear = "2026-2027", MealType = "Breakfast", CutoffAt = cutoff, SettledAt = cutoff };
            var publishedDay = new MealDay { Date = today, SchoolYear = "2026-2027", MealType = "Lunch", CutoffAt = cutoff, SettledAt = cutoff };
            db.MealDays.AddRange(draftDay, publishedDay);

            db.PortionSettlements.Add(new PortionSettlement
            {
                MealDayId = draftDay.Id,
                ClassId = classAId,
                ClassName = "Lớp test",
                Version = 1,
                Count = 5,
                SettledBy = "system",
                CutoffAt = cutoff
            });
            db.PortionSettlements.AddRange(
                new PortionSettlement
                {
                    MealDayId = publishedDay.Id,
                    ClassId = classAId,
                    ClassName = "Lớp test",
                    Version = 1,
                    Count = 20,
                    SettledBy = "system",
                    CutoffAt = cutoff
                },
                new PortionSettlement
                {
                    MealDayId = publishedDay.Id,
                    ClassId = classBId,
                    ClassName = "Lớp B W02-04",
                    Version = 1,
                    Count = 10,
                    SettledBy = "system",
                    CutoffAt = cutoff
                });

            await db.SaveChangesAsync();
            draftDayId = draftDay.Id;
            publishedDayId = publishedDay.Id;
        }

        // Draft menu (unpublished)
        var draftMenu = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/menus", new
        {
            mealDayId = draftDayId,
            reason = "draft only",
            dishes = new[] { new { recipeVersionId, plannedPortions = 5 } }
        }), HttpStatusCode.Created);
        var draftMenuVersionId = draftMenu.GetProperty("versionId").GetGuid();

        // Published menu
        var publishedMenu = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/menus", new
        {
            mealDayId = publishedDayId,
            reason = "publishable",
            dishes = new[] { new { recipeVersionId, plannedPortions = 30 } }
        }), HttpStatusCode.Created);
        var publishedMenuId = publishedMenu.GetProperty("id").GetGuid();
        var publishedMenuVersionId = publishedMenu.GetProperty("versionId").GetGuid();
        await Body(await kitchenClient.PostAsJsonAsync($"/api/kitchen/menus/{publishedMenuId}/submit", new { expectedVersion = 1 }), HttpStatusCode.OK);
        await Body(await adminClient.PostAsJsonAsync($"/api/admin/menus/{publishedMenuId}/review", new { expectedVersion = 1, decision = "approve" }), HttpStatusCode.OK);
        await Body(await adminClient.PostAsJsonAsync($"/api/admin/menus/{publishedMenuId}/publish", new { expectedVersion = 1 }), HttpStatusCode.OK);

        // Fetch real snapshot tokens from settlement diff endpoints
        var draftDiff = await Body(await kitchenClient.GetAsync($"/api/kitchen/settlements/{draftDayId}/diff"), HttpStatusCode.OK);
        var draftToken = draftDiff.GetProperty("snapshotToken").GetString()!;
        var publishedDiff = await Body(await kitchenClient.GetAsync($"/api/kitchen/settlements/{publishedDayId}/diff"), HttpStatusCode.OK);
        var initialToken = publishedDiff.GetProperty("snapshotToken").GetString()!;

        // 1. Unpublished menu is rejected with 422 MENU_NOT_PUBLISHED
        var unpublishedResp = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/ingredient-estimates", new
        {
            menuVersionIds = new[] { draftMenuVersionId },
            mealDayIds = new[] { draftDayId },
            snapshotTokens = new Dictionary<Guid, string> { [draftDayId] = draftToken }
        }), HttpStatusCode.UnprocessableEntity);
        Assert.Equal("MENU_NOT_PUBLISHED", unpublishedResp.GetProperty("code").GetString());

        // 2. Stale settlement token is rejected with 409 STALE_SETTLEMENT
        var staleResp = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/ingredient-estimates", new
        {
            menuVersionIds = new[] { publishedMenuVersionId },
            mealDayIds = new[] { publishedDayId },
            snapshotTokens = new Dictionary<Guid, string> { [publishedDayId] = "stale-token" }
        }), HttpStatusCode.Conflict);
        Assert.Equal("STALE_SETTLEMENT", staleResp.GetProperty("code").GetString());

        // 3. Valid estimate computes 100g x 30 portions = 3000g and 50g x 30 = 1500g
        var estimate1 = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/ingredient-estimates", new
        {
            menuVersionIds = new[] { publishedMenuVersionId },
            mealDayIds = new[] { publishedDayId },
            snapshotTokens = new Dictionary<Guid, string> { [publishedDayId] = initialToken }
        }), HttpStatusCode.Created);
        var estimate1Id = estimate1.GetProperty("id").GetGuid();
        var estimate1Hash = estimate1.GetProperty("payloadHash").GetString()!;
        Assert.True(estimate1.GetProperty("isPlanningEstimate").GetBoolean());
        Assert.Equal(64, estimate1Hash.Length);

        var lines1 = estimate1.GetProperty("lines").EnumerateArray().ToArray();
        var formulaLine = lines1.Single(l => l.GetProperty("ingredientId").GetGuid() == formulaIngredientId);
        var quotedLine = lines1.Single(l => l.GetProperty("ingredientId").GetGuid() == quotedIngredientId);
        Assert.Equal(3000m, formulaLine.GetProperty("grossGrams").GetDecimal());
        Assert.Equal("g", formulaLine.GetProperty("unit").GetString());
        Assert.Equal(1500m, quotedLine.GetProperty("grossGrams").GetDecimal());

        // 4. CSV export neutralizes formula and quotes special characters safely
        var csvResp = await kitchenClient.GetAsync($"/api/kitchen/ingredient-estimates/{estimate1Id}/export?format=csv");
        Assert.Equal(HttpStatusCode.OK, csvResp.StatusCode);
        Assert.Equal("text/csv", csvResp.Content.Headers.ContentType?.MediaType);
        var csvBytes = await csvResp.Content.ReadAsByteArrayAsync();
        var csv = Encoding.UTF8.GetString(csvBytes).TrimStart('\uFEFF');
        Assert.StartsWith("ingredientId,ingredientName,unit,grossGrams,edibleGrams\r\n", csv);
        Assert.Contains(",'=SUM(1+1),g,3000,3000\r\n", csv);
        Assert.Contains(",\"Pork, \"\"lean\"\"\",g,1500,1500\r\n", csv);
        Assert.DoesNotContain(",=SUM", csv, StringComparison.Ordinal);

        // Unsupported export format returns 400
        var badFormat = await Body(await kitchenClient.GetAsync($"/api/kitchen/ingredient-estimates/{estimate1Id}/export?format=xlsx"), HttpStatusCode.BadRequest);
        Assert.Equal("UNSUPPORTED_FORMAT", badFormat.GetProperty("code").GetString());

        // 5. Settlement amendment invalidates old token; stored estimate remains unchanged; new token yields updated total
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            var originalClassA = await db.PortionSettlements.SingleAsync(s => s.MealDayId == publishedDayId && s.ClassId == classAId && s.Version == 1);
            db.PortionSettlements.Add(new PortionSettlement
            {
                MealDayId = publishedDayId,
                ClassId = classAId,
                ClassName = originalClassA.ClassName,
                Version = 2,
                SupersedesId = originalClassA.Id,
                Count = 25,
                KitchenAdjustment = 5,
                SettledBy = seed.AdminEmail,
                CutoffAt = cutoff
            });
            await db.SaveChangesAsync();
        }

        // Re-submitting with previous token now fails with 409 STALE_SETTLEMENT
        var staleAfterAmendment = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/ingredient-estimates", new
        {
            menuVersionIds = new[] { publishedMenuVersionId },
            mealDayIds = new[] { publishedDayId },
            snapshotTokens = new Dictionary<Guid, string> { [publishedDayId] = initialToken }
        }), HttpStatusCode.Conflict);
        Assert.Equal("STALE_SETTLEMENT", staleAfterAmendment.GetProperty("code").GetString());

        // Stored estimate 1 is immutable (still 3000g, same payloadHash)
        var reloaded1 = await Body(await kitchenClient.GetAsync($"/api/kitchen/ingredient-estimates/{estimate1Id}"), HttpStatusCode.OK);
        Assert.Equal(estimate1Hash, reloaded1.GetProperty("payloadHash").GetString());
        Assert.Equal(3000m, reloaded1.GetProperty("lines").EnumerateArray().Single(l => l.GetProperty("ingredientId").GetGuid() == formulaIngredientId).GetProperty("grossGrams").GetDecimal());

        // Fresh token produces new estimate with latest portions (25 + 10 = 35 -> 3500g)
        var updatedDiff = await Body(await kitchenClient.GetAsync($"/api/kitchen/settlements/{publishedDayId}/diff"), HttpStatusCode.OK);
        var updatedToken = updatedDiff.GetProperty("snapshotToken").GetString()!;
        Assert.NotEqual(initialToken, updatedToken);

        var estimate2 = await Body(await kitchenClient.PostAsJsonAsync("/api/kitchen/ingredient-estimates", new
        {
            menuVersionIds = new[] { publishedMenuVersionId },
            mealDayIds = new[] { publishedDayId },
            snapshotTokens = new Dictionary<Guid, string> { [publishedDayId] = updatedToken }
        }), HttpStatusCode.Created);
        Assert.NotEqual(estimate1Hash, estimate2.GetProperty("payloadHash").GetString());
        Assert.Equal(3500m, estimate2.GetProperty("lines").EnumerateArray().Single(l => l.GetProperty("ingredientId").GetGuid() == formulaIngredientId).GetProperty("grossGrams").GetDecimal());
    }

    private static async Task<string> CreateKitchenUserAsync(AuthTestFactory factory, string password)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"kitchen-{Guid.NewGuid():N}@test.local";
        var kitchen = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            FullName = "Bếp thử nghiệm",
            UserName = email,
            Email = email,
            EmailConfirmed = true
        };
        Assert.True((await users.CreateAsync(kitchen, password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(kitchen, RoleNames.KitchenStaff)).Succeeded);
        return email;
    }
}
