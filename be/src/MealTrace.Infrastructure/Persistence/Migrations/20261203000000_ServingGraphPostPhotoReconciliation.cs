using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealTrace.Infrastructure.Persistence.Migrations;

public partial class ServingGraphPostPhotoReconciliation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ServingGraphIntegrityReconciliationSql.Apply(migrationBuilder);
    }

    // The same objects may have been installed by the original Graph migration or by
    // this bridge. Removing them here would corrupt databases with the original ID.
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Serving Graph reconciliation cannot be rolled back independently.");
}
