using MealTrace.Domain.Entities;
using MealTrace.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MealTrace.Infrastructure.Persistence.Configurations;

internal sealed class StudentAttendanceRecordConfiguration : IEntityTypeConfiguration<StudentAttendanceRecord>
{
    public void Configure(EntityTypeBuilder<StudentAttendanceRecord> builder)
    {
        builder.Property(x => x.Status).HasMaxLength(16);
        builder.Property(x => x.Note).HasMaxLength(500);
        builder.HasIndex(x => new { x.ClassId, x.AttendanceDate, x.StudentId }).IsUnique();
        builder.HasOne(x => x.Class).WithMany().HasForeignKey(x => x.ClassId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.MarkedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_StudentAttendanceRecords_Status",
            "\"Status\" IN ('PRESENT', 'LATE', 'ABSENT')"));
    }
}
