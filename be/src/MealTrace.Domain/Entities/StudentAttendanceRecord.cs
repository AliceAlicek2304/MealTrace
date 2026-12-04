namespace MealTrace.Domain.Entities;

/// <summary>Actual classroom attendance for one enrolled child on one school date.</summary>
public sealed class StudentAttendanceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClassId { get; set; }
    public SchoolClass Class { get; set; } = null!;
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;
    public DateOnly AttendanceDate { get; set; }
    public required string Status { get; set; }
    public string? Note { get; set; }
    public Guid MarkedByUserId { get; set; }
    public DateTimeOffset MarkedAt { get; set; }
}
