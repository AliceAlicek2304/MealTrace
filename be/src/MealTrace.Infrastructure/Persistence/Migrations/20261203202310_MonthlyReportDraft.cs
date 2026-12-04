using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MonthlyReportDraft : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MonthlyReports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    ScopeJson = table.Column<string>(type: "text", nullable: false),
                    ScopeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CurrentVersion = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyReports", x => x.Id);
                    table.CheckConstraint("CK_MonthlyReports_CurrentVersion", "\"CurrentVersion\" >= 1");
                });

            migrationBuilder.CreateTable(
                name: "MonthlyReportDraftEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MonthlyReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ActorUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyReportDraftEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonthlyReportDraftEvents_MonthlyReports_MonthlyReportId",
                        column: x => x.MonthlyReportId,
                        principalTable: "MonthlyReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MonthlyReportDraftVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MonthlyReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    PriorVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CanonicalPayloadJson = table.Column<string>(type: "text", nullable: false),
                    PayloadHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    InputsHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    NutritionStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    CompletenessStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyReportDraftVersions", x => x.Id);
                    table.CheckConstraint("CK_MonthlyReportDraftVersions_Version", "\"Version\" >= 1");
                    table.ForeignKey(
                        name: "FK_MonthlyReportDraftVersions_MonthlyReportDraftVersions_Prior~",
                        column: x => x.PriorVersionId,
                        principalTable: "MonthlyReportDraftVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonthlyReportDraftVersions_MonthlyReports_MonthlyReportId",
                        column: x => x.MonthlyReportId,
                        principalTable: "MonthlyReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportDraftEvents_MonthlyReportId_Version_Kind",
                table: "MonthlyReportDraftEvents",
                columns: new[] { "MonthlyReportId", "Version", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportDraftVersions_MonthlyReportId_Version",
                table: "MonthlyReportDraftVersions",
                columns: new[] { "MonthlyReportId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportDraftVersions_PriorVersionId",
                table: "MonthlyReportDraftVersions",
                column: "PriorVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReports_ClientRequestId",
                table: "MonthlyReports",
                column: "ClientRequestId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MonthlyReportDraftEvents");

            migrationBuilder.DropTable(
                name: "MonthlyReportDraftVersions");

            migrationBuilder.DropTable(
                name: "MonthlyReports");
        }
    }
}
