using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MonthlyReportRecomputedInspectorScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MonthlyReportInspectorScopes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    MonthlyReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClassId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ThroughDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    GrantedById = table.Column<Guid>(type: "uuid", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyReportInspectorScopes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonthlyReportInspectorScopes_Classes_ClassId",
                        column: x => x.ClassId,
                        principalTable: "Classes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonthlyReportInspectorScopes_InspectorGrants_UserId",
                        column: x => x.UserId,
                        principalTable: "InspectorGrants",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MonthlyReportInspectorScopes_MonthlyReports_MonthlyReportId",
                        column: x => x.MonthlyReportId,
                        principalTable: "MonthlyReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MonthlyReportRecomputations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MonthlyReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovalId = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ValidAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    KnownAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ActorUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RecomputedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CanonicalPayloadJson = table.Column<string>(type: "text", nullable: false),
                    PayloadHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyReportRecomputations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonthlyReportRecomputations_MonthlyReportApprovals_Approval~",
                        column: x => x.ApprovalId,
                        principalTable: "MonthlyReportApprovals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonthlyReportRecomputations_MonthlyReports_MonthlyReportId",
                        column: x => x.MonthlyReportId,
                        principalTable: "MonthlyReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportInspectorScopes_ClassId",
                table: "MonthlyReportInspectorScopes",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportInspectorScopes_MonthlyReportId",
                table: "MonthlyReportInspectorScopes",
                column: "MonthlyReportId");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportInspectorScopes_UserId_MonthlyReportId_ClassId",
                table: "MonthlyReportInspectorScopes",
                columns: new[] { "UserId", "MonthlyReportId", "ClassId" });

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportRecomputations_ApprovalId",
                table: "MonthlyReportRecomputations",
                column: "ApprovalId");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportRecomputations_MonthlyReportId",
                table: "MonthlyReportRecomputations",
                column: "MonthlyReportId");

            migrationBuilder.Sql("""
                CREATE FUNCTION mealtrace_recomputation_immutable() RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'Recomputed monthly report data is immutable' USING ERRCODE = '23514';
                END;
                $$ LANGUAGE plpgsql;
                CREATE TRIGGER monthly_report_recomputation_immutable
                    BEFORE UPDATE OR DELETE ON "MonthlyReportRecomputations"
                    FOR EACH ROW EXECUTE FUNCTION mealtrace_recomputation_immutable();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER monthly_report_recomputation_immutable ON "MonthlyReportRecomputations";
                DROP FUNCTION mealtrace_recomputation_immutable();
                """);
            migrationBuilder.DropTable(
                name: "MonthlyReportInspectorScopes");

            migrationBuilder.DropTable(
                name: "MonthlyReportRecomputations");
        }
    }
}
