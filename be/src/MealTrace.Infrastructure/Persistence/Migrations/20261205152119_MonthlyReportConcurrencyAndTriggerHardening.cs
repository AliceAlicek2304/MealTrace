using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MonthlyReportConcurrencyAndTriggerHardening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MonthlyReportInspectorScopes_UserId_MonthlyReportId_ClassId",
                table: "MonthlyReportInspectorScopes");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReports_ScopeHash_Approved",
                table: "MonthlyReports",
                column: "ScopeHash",
                unique: true,
                filter: "\"State\" = 'APPROVED'");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportInspectorScopes_Active_User_Report_Class",
                table: "MonthlyReportInspectorScopes",
                columns: new[] { "UserId", "MonthlyReportId", "ClassId" },
                unique: true,
                filter: "\"RevokedAt\" IS NULL");

            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION mealtrace_approved_report_immutable() RETURNS trigger AS $$
                BEGIN
                    IF OLD."State" = 'APPROVED' THEN
                        RAISE EXCEPTION 'Approved monthly report state is immutable' USING ERRCODE = '23514';
                    END IF;
                    IF TG_OP = 'DELETE' THEN
                        RETURN OLD;
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;

                CREATE FUNCTION mealtrace_draft_history_immutable() RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'Monthly report draft history is append-only' USING ERRCODE = '23514';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER monthly_report_draft_versions_immutable
                    BEFORE UPDATE OR DELETE ON "MonthlyReportDraftVersions"
                    FOR EACH ROW EXECUTE FUNCTION mealtrace_draft_history_immutable();

                CREATE TRIGGER monthly_report_draft_events_immutable
                    BEFORE UPDATE OR DELETE ON "MonthlyReportDraftEvents"
                    FOR EACH ROW EXECUTE FUNCTION mealtrace_draft_history_immutable();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER monthly_report_draft_events_immutable ON "MonthlyReportDraftEvents";
                DROP TRIGGER monthly_report_draft_versions_immutable ON "MonthlyReportDraftVersions";
                DROP FUNCTION mealtrace_draft_history_immutable();
                CREATE OR REPLACE FUNCTION mealtrace_approved_report_immutable() RETURNS trigger AS $$
                BEGIN
                    IF OLD."State" = 'APPROVED' THEN
                        RAISE EXCEPTION 'Approved monthly report state is immutable' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;
                """);

            migrationBuilder.DropIndex(
                name: "IX_MonthlyReports_ScopeHash_Approved",
                table: "MonthlyReports");

            migrationBuilder.DropIndex(
                name: "IX_MonthlyReportInspectorScopes_Active_User_Report_Class",
                table: "MonthlyReportInspectorScopes");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportInspectorScopes_UserId_MonthlyReportId_ClassId",
                table: "MonthlyReportInspectorScopes",
                columns: new[] { "UserId", "MonthlyReportId", "ClassId" });
        }
    }
}
