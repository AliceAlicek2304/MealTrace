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
            migrationBuilder.AddUniqueConstraint(
                name: "AK_ServingVersions_ServingId_Id",
                table: "ServingVersions",
                columns: new[] { "ServingId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_SourceAllocations_IngredientUseId_SourceEntryVersionId",
                table: "SourceAllocations",
                columns: new[] { "IngredientUseId", "SourceEntryVersionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SourceAllocations_SourceEntryVersionId",
                table: "SourceAllocations",
                column: "SourceEntryVersionId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SourceAllocations_Quantity_Positive",
                table: "SourceAllocations",
                sql: "\"Quantity\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ServingVersions_MenuVersionId",
                table: "ServingVersions",
                column: "MenuVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ServingVersions_ServingId_PriorVersionId",
                table: "ServingVersions",
                columns: new[] { "ServingId", "PriorVersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_ServingVersions_SettlementId",
                table: "ServingVersions",
                column: "SettlementId");

            migrationBuilder.CreateIndex(
                name: "IX_ServedDishes_ActualRecipeVersionId",
                table: "ServedDishes",
                column: "ActualRecipeVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ServedDishes_PlannedRecipeVersionId",
                table: "ServedDishes",
                column: "PlannedRecipeVersionId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServedDishes_ServedPortions_Positive",
                table: "ServedDishes",
                sql: "\"ServedPortions\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientUses_IngredientId",
                table: "IngredientUses",
                column: "IngredientId");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientUses_NutrientVersionId",
                table: "IngredientUses",
                column: "NutrientVersionId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_IngredientUses_MissingQuantity_Nonnegative",
                table: "IngredientUses",
                sql: "\"MissingQuantity\" IS NULL OR \"MissingQuantity\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_IngredientUses_Quantity_Positive",
                table: "IngredientUses",
                sql: "\"Quantity\" > 0");

            migrationBuilder.AddForeignKey(
                name: "FK_IngredientUses_IngredientVersions_NutrientVersionId",
                table: "IngredientUses",
                column: "NutrientVersionId",
                principalTable: "IngredientVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_IngredientUses_Ingredients_IngredientId",
                table: "IngredientUses",
                column: "IngredientId",
                principalTable: "Ingredients",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ServedDishes_RecipeVersions_ActualRecipeVersionId",
                table: "ServedDishes",
                column: "ActualRecipeVersionId",
                principalTable: "RecipeVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ServedDishes_RecipeVersions_PlannedRecipeVersionId",
                table: "ServedDishes",
                column: "PlannedRecipeVersionId",
                principalTable: "RecipeVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ServingVersions_MenuVersions_MenuVersionId",
                table: "ServingVersions",
                column: "MenuVersionId",
                principalTable: "MenuVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ServingVersions_PortionSettlements_SettlementId",
                table: "ServingVersions",
                column: "SettlementId",
                principalTable: "PortionSettlements",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ServingVersions_ServingVersions_ServingId_PriorVersionId",
                table: "ServingVersions",
                columns: new[] { "ServingId", "PriorVersionId" },
                principalTable: "ServingVersions",
                principalColumns: new[] { "ServingId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SourceAllocations_IngredientSourceEntryVersions_SourceEntry~",
                table: "SourceAllocations",
                column: "SourceEntryVersionId",
                principalTable: "IngredientSourceEntryVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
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
