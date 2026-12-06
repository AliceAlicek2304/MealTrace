namespace MealTrace.Application.Dtos.Attendance;

public sealed record TeacherAttendanceStudent(
    Guid StudentId,
    string StudentCode,
    string FullName,
    string? Status,
    string? Note,
    DateTimeOffset? MarkedAt);

public sealed record TeacherAttendanceResponse(
    Guid ClassId,
    string ClassName,
    DateOnly Date,
    IReadOnlyList<TeacherAttendanceStudent> Students);
