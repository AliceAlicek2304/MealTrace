using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ServingPhotoEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ServingPhotos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ServingId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServingVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientPhotoId = table.Column<Guid>(type: "uuid", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginalSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ServedSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OriginalSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    ServedSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    ExifStripped = table.Column<bool>(type: "boolean", nullable: false),
                    ObjectKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    StorageState = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SyncState = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CapturedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CapturedAtOffsetMinutes = table.Column<short>(type: "smallint", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClockSkewFlagged = table.Column<bool>(type: "boolean", nullable: false),
                    ReviewState = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReviewVersion = table.Column<int>(type: "integer", nullable: false),
                    ReviewReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServingPhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServingPhotos_ServingVersions_ServingVersionId",
                        column: x => x.ServingVersionId,
                        principalTable: "ServingVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServingPhotos_Servings_ServingId",
                        column: x => x.ServingId,
                        principalTable: "Servings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServingPhotoReviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ServingPhotoId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewVersion = table.Column<int>(type: "integer", nullable: false),
                    Decision = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServingPhotoReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServingPhotoReviews_ServingPhotos_ServingPhotoId",
                        column: x => x.ServingPhotoId,
                        principalTable: "ServingPhotos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ServingPhotoReviews_ServingPhotoId_ReviewVersion",
                table: "ServingPhotoReviews",
                columns: new[] { "ServingPhotoId", "ReviewVersion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServingPhotos_ObjectKey",
                table: "ServingPhotos",
                column: "ObjectKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServingPhotos_ReviewState_StorageState",
                table: "ServingPhotos",
                columns: new[] { "ReviewState", "StorageState" });

            migrationBuilder.CreateIndex(
                name: "IX_ServingPhotos_ServingId_ClientPhotoId",
                table: "ServingPhotos",
                columns: new[] { "ServingId", "ClientPhotoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServingPhotos_ServingVersionId",
                table: "ServingPhotos",
                column: "ServingVersionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ServingPhotoReviews");

            migrationBuilder.DropTable(
                name: "ServingPhotos");
        }
    }
}
