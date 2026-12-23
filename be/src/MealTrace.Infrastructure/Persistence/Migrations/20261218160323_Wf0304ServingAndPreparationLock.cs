using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Wf0304ServingAndPreparationLock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ServedDishes_ServedPortions_Positive",
                table: "ServedDishes");

            migrationBuilder.AddColumn<int>(
                name: "CookedPortions",
                table: "ServingVersions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MealServedPortions",
                table: "ServingVersions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VarianceReason",
                table: "ServingVersions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DishCookedPortions",
                table: "ServedDishes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Outcome",
                table: "PortionAmendmentResolutions",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "REJECTED");

            migrationBuilder.Sql("UPDATE \"PortionAmendmentResolutions\" SET \"Outcome\" = CASE WHEN \"Approved\" = TRUE THEN 'APPROVED' ELSE 'REJECTED' END;");

            migrationBuilder.CreateTable(
                name: "KitchenPreparationLocks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MealDayId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClassId = table.Column<Guid>(type: "uuid", nullable: true),
                    SettlementId = table.Column<Guid>(type: "uuid", nullable: true),
                    SnapshotToken = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LockedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LockedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LockedByName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KitchenPreparationLocks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_KitchenPreparationLocks_Classes_ClassId",
                        column: x => x.ClassId,
                        principalTable: "Classes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_KitchenPreparationLocks_MealDays_MealDayId",
                        column: x => x.MealDayId,
                        principalTable: "MealDays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_KitchenPreparationLocks_PortionSettlements_SettlementId",
                        column: x => x.SettlementId,
                        principalTable: "PortionSettlements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServingVersions_CookedPortions_Positive",
                table: "ServingVersions",
                sql: "\"CookedPortions\" IS NULL OR \"CookedPortions\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServingVersions_MealServedPortions_NonNegative",
                table: "ServingVersions",
                sql: "\"MealServedPortions\" IS NULL OR \"MealServedPortions\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServedDishes_DishCookedPortions_Positive",
                table: "ServedDishes",
                sql: "\"DishCookedPortions\" IS NULL OR \"DishCookedPortions\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServedDishes_ServedPortions_NonNegative",
                table: "ServedDishes",
                sql: "\"ServedPortions\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PortionAmendmentResolutions_Approved_Outcome_Consistent",
                table: "PortionAmendmentResolutions",
                sql: "(\"Approved\" = TRUE AND \"Outcome\" = 'APPROVED') OR (\"Approved\" = FALSE AND \"Outcome\" IN ('REJECTED', 'EXPIRED'))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PortionAmendmentResolutions_Outcome",
                table: "PortionAmendmentResolutions",
                sql: "\"Outcome\" IN ('APPROVED', 'REJECTED', 'EXPIRED')");

            migrationBuilder.CreateIndex(
                name: "IX_KitchenPreparationLocks_ClassId",
                table: "KitchenPreparationLocks",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "IX_KitchenPreparationLocks_MealDayId",
                table: "KitchenPreparationLocks",
                column: "MealDayId",
                unique: true,
                filter: "\"ClassId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_KitchenPreparationLocks_MealDayId_ClassId",
                table: "KitchenPreparationLocks",
                columns: new[] { "MealDayId", "ClassId" },
                unique: true,
                filter: "\"ClassId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_KitchenPreparationLocks_SettlementId",
                table: "KitchenPreparationLocks",
                column: "SettlementId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KitchenPreparationLocks");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ServingVersions_CookedPortions_Positive",
                table: "ServingVersions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ServingVersions_MealServedPortions_NonNegative",
                table: "ServingVersions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ServedDishes_DishCookedPortions_Positive",
                table: "ServedDishes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ServedDishes_ServedPortions_NonNegative",
                table: "ServedDishes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PortionAmendmentResolutions_Approved_Outcome_Consistent",
                table: "PortionAmendmentResolutions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PortionAmendmentResolutions_Outcome",
                table: "PortionAmendmentResolutions");

            migrationBuilder.DropColumn(
                name: "CookedPortions",
                table: "ServingVersions");

            migrationBuilder.DropColumn(
                name: "MealServedPortions",
                table: "ServingVersions");

            migrationBuilder.DropColumn(
                name: "VarianceReason",
                table: "ServingVersions");

            migrationBuilder.DropColumn(
                name: "DishCookedPortions",
                table: "ServedDishes");

            migrationBuilder.DropColumn(
                name: "Outcome",
                table: "PortionAmendmentResolutions");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServedDishes_ServedPortions_Positive",
                table: "ServedDishes",
                sql: "\"ServedPortions\" > 0");
        }
    }
}
