using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ServingGraphIntegrityConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            ServingGraphIntegrityReconciliationSql.Apply(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_IngredientUses_IngredientVersions_NutrientVersionId",
                table: "IngredientUses");

            migrationBuilder.DropForeignKey(
                name: "FK_IngredientUses_Ingredients_IngredientId",
                table: "IngredientUses");

            migrationBuilder.DropForeignKey(
                name: "FK_ServedDishes_RecipeVersions_ActualRecipeVersionId",
                table: "ServedDishes");

            migrationBuilder.DropForeignKey(
                name: "FK_ServedDishes_RecipeVersions_PlannedRecipeVersionId",
                table: "ServedDishes");

            migrationBuilder.DropForeignKey(
                name: "FK_ServingVersions_MenuVersions_MenuVersionId",
                table: "ServingVersions");

            migrationBuilder.DropForeignKey(
                name: "FK_ServingVersions_PortionSettlements_SettlementId",
                table: "ServingVersions");

            migrationBuilder.DropForeignKey(
                name: "FK_ServingVersions_ServingVersions_ServingId_PriorVersionId",
                table: "ServingVersions");

            migrationBuilder.DropForeignKey(
                name: "FK_SourceAllocations_IngredientSourceEntryVersions_SourceEntry~",
                table: "SourceAllocations");

            migrationBuilder.DropIndex(
                name: "IX_SourceAllocations_IngredientUseId_SourceEntryVersionId",
                table: "SourceAllocations");

            migrationBuilder.DropIndex(
                name: "IX_SourceAllocations_SourceEntryVersionId",
                table: "SourceAllocations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SourceAllocations_Quantity_Positive",
                table: "SourceAllocations");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ServingVersions_ServingId_Id",
                table: "ServingVersions");

            migrationBuilder.DropIndex(
                name: "IX_ServingVersions_MenuVersionId",
                table: "ServingVersions");

            migrationBuilder.DropIndex(
                name: "IX_ServingVersions_ServingId_PriorVersionId",
                table: "ServingVersions");

            migrationBuilder.DropIndex(
                name: "IX_ServingVersions_SettlementId",
                table: "ServingVersions");

            migrationBuilder.DropIndex(
                name: "IX_ServedDishes_ActualRecipeVersionId",
                table: "ServedDishes");

            migrationBuilder.DropIndex(
                name: "IX_ServedDishes_PlannedRecipeVersionId",
                table: "ServedDishes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ServedDishes_ServedPortions_Positive",
                table: "ServedDishes");

            migrationBuilder.DropIndex(
                name: "IX_IngredientUses_IngredientId",
                table: "IngredientUses");

            migrationBuilder.DropIndex(
                name: "IX_IngredientUses_NutrientVersionId",
                table: "IngredientUses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_IngredientUses_MissingQuantity_Nonnegative",
                table: "IngredientUses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_IngredientUses_Quantity_Positive",
                table: "IngredientUses");
        }
    }
}
