namespace MealTrace.Application.Dtos.Attendance;

public sealed record TeacherAttendanceSessionStatus(
    Guid MealDayId,
    string MealType,
    DateTimeOffset CutoffAt,
    bool IsSettled,
    bool IsPreparationLocked,
    bool HasServing,
    bool WillEat,
    string ParentAbsenceStatus,
    DateTimeOffset? ParentAbsenceReportedAt,
    string Discrepancy);

public sealed record TeacherAttendanceStudent(
    Guid StudentId,
    string StudentCode,
    string FullName,
    string? Status,
    string? Note,
    DateTimeOffset? MarkedAt)
{
    public string DayAbsenceSummary { get; init; } = "NONE";
    public IReadOnlyList<TeacherAttendanceSessionStatus> Sessions { get; init; } = [];
}

public sealed record TeacherAttendanceResponse(
    Guid ClassId,
    string ClassName,
    DateOnly Date,
    IReadOnlyList<TeacherAttendanceStudent> Students);
