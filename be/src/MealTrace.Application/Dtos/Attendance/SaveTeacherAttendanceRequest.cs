namespace MealTrace.Application.Dtos.Attendance;

public sealed record SaveTeacherAttendanceRequest(
    Guid ClassId,
    DateOnly Date,
    IReadOnlyList<SaveTeacherAttendanceStudent>? Records);

public sealed record SaveTeacherAttendanceStudent(
    Guid StudentId,
    string? Status,
    string? Note);
