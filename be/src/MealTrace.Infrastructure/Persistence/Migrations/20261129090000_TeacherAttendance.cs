using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealTrace.Infrastructure.Persistence.Migrations;

public partial class TeacherAttendance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "StudentAttendanceRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ClassId = table.Column<Guid>(type: "uuid", nullable: false),
                StudentId = table.Column<Guid>(type: "uuid", nullable: false),
                AttendanceDate = table.Column<DateOnly>(type: "date", nullable: false),
                Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                MarkedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                MarkedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StudentAttendanceRecords", x => x.Id);
                table.CheckConstraint("CK_StudentAttendanceRecords_Status", "\"Status\" IN ('PRESENT', 'LATE', 'ABSENT')");
                table.ForeignKey(
                    name: "FK_StudentAttendanceRecords_AspNetUsers_MarkedByUserId",
                    column: x => x.MarkedByUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_StudentAttendanceRecords_Classes_ClassId",
                    column: x => x.ClassId,
                    principalTable: "Classes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_StudentAttendanceRecords_Students_StudentId",
                    column: x => x.StudentId,
                    principalTable: "Students",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_StudentAttendanceRecords_ClassId_AttendanceDate_StudentId",
            table: "StudentAttendanceRecords",
            columns: new[] { "ClassId", "AttendanceDate", "StudentId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_StudentAttendanceRecords_MarkedByUserId",
            table: "StudentAttendanceRecords",
            column: "MarkedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_StudentAttendanceRecords_StudentId",
            table: "StudentAttendanceRecords",
            column: "StudentId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "StudentAttendanceRecords");
    }
}
