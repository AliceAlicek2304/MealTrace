using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MonthlyReportApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "State",
                table: "MonthlyReports",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "DRAFT");

            migrationBuilder.CreateTable(
                name: "MonthlyReportApprovals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MonthlyReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    DraftVersion = table.Column<int>(type: "integer", nullable: false),
                    DraftVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    InputsHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AlgorithmVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RoundingVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CanonicalPayloadJson = table.Column<string>(type: "text", nullable: false),
                    ApprovedHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ApprovedByUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyReportApprovals", x => x.Id);
                    table.CheckConstraint("CK_MonthlyReportApprovals_DraftVersion", "\"DraftVersion\" >= 1");
                    table.ForeignKey(
                        name: "FK_MonthlyReportApprovals_MonthlyReportDraftVersions_DraftVers~",
                        column: x => x.DraftVersionId,
                        principalTable: "MonthlyReportDraftVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonthlyReportApprovals_MonthlyReports_MonthlyReportId",
                        column: x => x.MonthlyReportId,
                        principalTable: "MonthlyReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_MonthlyReports_State",
                table: "MonthlyReports",
                sql: "\"State\" IN ('DRAFT', 'APPROVED')");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportApprovals_DraftVersionId",
                table: "MonthlyReportApprovals",
                column: "DraftVersionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportApprovals_MonthlyReportId",
                table: "MonthlyReportApprovals",
                column: "MonthlyReportId",
                unique: true);

            migrationBuilder.Sql("""
                CREATE FUNCTION mealtrace_approval_immutable() RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'Approved monthly report data is immutable' USING ERRCODE = '23514';
                END;
                $$ LANGUAGE plpgsql;
                CREATE TRIGGER monthly_report_approval_immutable
                    BEFORE UPDATE OR DELETE ON "MonthlyReportApprovals"
                    FOR EACH ROW EXECUTE FUNCTION mealtrace_approval_immutable();
                CREATE FUNCTION mealtrace_approved_report_immutable() RETURNS trigger AS $$
                BEGIN
                    IF OLD."State" = 'APPROVED' THEN
                        RAISE EXCEPTION 'Approved monthly report state is immutable' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;
                CREATE TRIGGER monthly_report_state_immutable
                    BEFORE UPDATE OR DELETE ON "MonthlyReports"
                    FOR EACH ROW EXECUTE FUNCTION mealtrace_approved_report_immutable();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER monthly_report_state_immutable ON "MonthlyReports";
                DROP FUNCTION mealtrace_approved_report_immutable();
                DROP TRIGGER monthly_report_approval_immutable ON "MonthlyReportApprovals";
                DROP FUNCTION mealtrace_approval_immutable();
                """);
            migrationBuilder.DropTable(
                name: "MonthlyReportApprovals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MonthlyReports_State",
                table: "MonthlyReports");

            migrationBuilder.DropColumn(
                name: "State",
                table: "MonthlyReports");
        }
    }
}
