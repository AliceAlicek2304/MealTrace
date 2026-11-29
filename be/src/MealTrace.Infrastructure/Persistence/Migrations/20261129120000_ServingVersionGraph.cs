using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ServingVersionGraph : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Servings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MealDayId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClassId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Servings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Servings_Classes_ClassId",
                        column: x => x.ClassId,
                        principalTable: "Classes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Servings_MealDays_MealDayId",
                        column: x => x.MealDayId,
                        principalTable: "MealDays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServingVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ServingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    PriorVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    MenuVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlementId = table.Column<Guid>(type: "uuid", nullable: false),
                    SnapshotToken = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResponsibleStaffId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CorrectionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ClientRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestPayloadHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServingVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServingVersions_ServingVersions_PriorVersionId",
                        column: x => x.PriorVersionId,
                        principalTable: "ServingVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServingVersions_Servings_ServingId",
                        column: x => x.ServingId,
                        principalTable: "Servings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServedDishes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ServingVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlannedRecipeVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActualRecipeVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServedPortions = table.Column<int>(type: "integer", nullable: false),
                    SubstitutionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServedDishes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServedDishes_ServingVersions_ServingVersionId",
                        column: x => x.ServingVersionId,
                        principalTable: "ServingVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IngredientUses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ServedDishId = table.Column<Guid>(type: "uuid", nullable: false),
                    IngredientId = table.Column<Guid>(type: "uuid", nullable: false),
                    NutrientVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    Unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    WeightBasis = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    MissingQuantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    MissingReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientUses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IngredientUses_ServedDishes_ServedDishId",
                        column: x => x.ServedDishId,
                        principalTable: "ServedDishes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SourceAllocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IngredientUseId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceEntryVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    Unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SourceAllocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SourceAllocations_IngredientUses_IngredientUseId",
                        column: x => x.IngredientUseId,
                        principalTable: "IngredientUses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IngredientUses_ServedDishId",
                table: "IngredientUses",
                column: "ServedDishId");

            migrationBuilder.CreateIndex(
                name: "IX_ServedDishes_ServingVersionId",
                table: "ServedDishes",
                column: "ServingVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_Servings_ClassId",
                table: "Servings",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "IX_Servings_MealDayId_ClassId",
                table: "Servings",
                columns: new[] { "MealDayId", "ClassId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServingVersions_ClientRequestId",
                table: "ServingVersions",
                column: "ClientRequestId",
                unique: true,
                filter: "\"ClientRequestId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ServingVersions_PriorVersionId",
                table: "ServingVersions",
                column: "PriorVersionId",
                unique: true,
                filter: "\"PriorVersionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ServingVersions_ServingId_Version",
                table: "ServingVersions",
                columns: new[] { "ServingId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SourceAllocations_IngredientUseId",
                table: "SourceAllocations",
                column: "IngredientUseId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SourceAllocations");

            migrationBuilder.DropTable(
                name: "IngredientUses");

            migrationBuilder.DropTable(
                name: "ServedDishes");

            migrationBuilder.DropTable(
                name: "ServingVersions");

            migrationBuilder.DropTable(
                name: "Servings");
        }
    }
}
