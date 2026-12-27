using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CookingPreparations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CookingPreparations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MealDayId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClassId = table.Column<Guid>(type: "uuid", nullable: false),
                    MenuVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlementId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    DishesJson = table.Column<string>(type: "text", nullable: false),
                    RecordedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CookingPreparations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CookingPreparations_Classes_ClassId",
                        column: x => x.ClassId,
                        principalTable: "Classes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CookingPreparations_MealDays_MealDayId",
                        column: x => x.MealDayId,
                        principalTable: "MealDays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CookingPreparations_MenuVersions_MenuVersionId",
                        column: x => x.MenuVersionId,
                        principalTable: "MenuVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CookingPreparations_PortionSettlements_SettlementId",
                        column: x => x.SettlementId,
                        principalTable: "PortionSettlements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CookingPreparations_ClassId",
                table: "CookingPreparations",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "IX_CookingPreparations_MealDayId_ClassId_Revision",
                table: "CookingPreparations",
                columns: new[] { "MealDayId", "ClassId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CookingPreparations_MenuVersionId",
                table: "CookingPreparations",
                column: "MenuVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_CookingPreparations_SettlementId",
                table: "CookingPreparations",
                column: "SettlementId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CookingPreparations");
        }
    }
}
