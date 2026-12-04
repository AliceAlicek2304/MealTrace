using System.Data;
using MealTrace.Application.Abstractions;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Dtos.Attendance;
using MealTrace.Application.Exceptions;
using MealTrace.Application.Models.Persistence;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;
using MealTrace.Domain.Time;

namespace MealTrace.Application.Features.Attendance;

public sealed class TeacherAttendanceService(
    IStudentAttendanceRepository repository,
    ICurrentActor currentActor,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    private static readonly HashSet<string> AllowedStatuses = ["PRESENT", "LATE", "ABSENT"];
    private sealed record AttendanceValue(string? Status, string? Note);

    public async Task<Result<TeacherAttendanceResponse>> GetAsync(Guid classId, DateOnly? date, CancellationToken cancellationToken)
    {
        if (!currentActor.IsInRole(RoleNames.Teacher) || currentActor.UserId is null)
            return Result.Forbidden();
        if (classId == Guid.Empty)
            return Result.Invalid("Cần chọn lớp để xem điểm danh.");

        var attendanceDate = date ?? SchoolTime.Today(clock.GetUtcNow());
        if (attendanceDate > SchoolTime.Today(clock.GetUtcNow()))
            return Result.Invalid("Chỉ xem điểm danh cho ngày hiện tại hoặc ngày đã qua.");

        var className = await repository.FindAssignedClassNameAsync(classId, currentActor.UserId.Value, cancellationToken);
        if (className is null)
            return Result.Forbidden();

        var roster = await repository.ListEnrolledStudentsAsync(classId, attendanceDate, cancellationToken);
        var records = await repository.ListAttendanceForDateAsync(classId, attendanceDate, cancellationToken);
        var byStudent = records.ToDictionary(x => x.StudentId);
        return Result.Success(new TeacherAttendanceResponse(
            classId,
            className,
            attendanceDate,
            roster.Select(student => byStudent.TryGetValue(student.StudentId, out var record)
                ? new TeacherAttendanceStudent(student.StudentId, student.StudentCode, student.FullName, record.Status, record.Note, record.MarkedAt)
                : new TeacherAttendanceStudent(student.StudentId, student.StudentCode, student.FullName, null, null, null)).ToArray()));
    }

    public async Task<Result<Unit>> SaveAsync(SaveTeacherAttendanceRequest input, CancellationToken cancellationToken)
    {
        if (!currentActor.IsInRole(RoleNames.Teacher) || currentActor.UserId is null)
            return Result.Forbidden();

        var normalizedResult = NormalizeRecords(input, SchoolTime.Today(clock.GetUtcNow()));
        if (!normalizedResult.IsSuccess)
            return normalizedResult.Error!;

        await using var transaction = await unitOfWork.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var teacherId = currentActor.UserId.Value;
        if (!await IsAssignedTeacherAsync(input.ClassId, teacherId, cancellationToken))
            return Result.Forbidden();

        var roster = await repository.ListEnrolledStudentsAsync(input.ClassId, input.Date, cancellationToken);
        var rosterFailure = ValidateRoster(roster, normalizedResult.Value!.Keys);
        if (rosterFailure is not null)
            return rosterFailure;

        var existing = await repository.ListAttendanceForUpdateAsync(input.ClassId, input.Date, cancellationToken);
        var changes = BuildChanges(input, normalizedResult.Value, existing, teacherId, clock.GetUtcNow());
        if (changes.Additions.Count > 0) repository.AddAttendanceRecords(changes.Additions);
        if (changes.Removals.Count > 0) repository.RemoveAttendanceRecords(changes.Removals);

        var persistFailure = await PersistChangesAsync(transaction, cancellationToken);
        if (persistFailure is not null)
            return persistFailure;

        return Result.Success(Unit.Value);
    }

    private static Result<Dictionary<Guid, AttendanceValue>> NormalizeRecords(SaveTeacherAttendanceRequest input, DateOnly today)
    {
        if (input.ClassId == Guid.Empty || input.Records is null || input.Records.Count > 500)
            return Result.Invalid("Danh sách điểm danh không hợp lệ.");
        if (input.Date > today)
            return Result.Invalid("Không thể điểm danh cho ngày trong tương lai.");
        if (input.Records.Any(x => x is null || x.StudentId == Guid.Empty))
            return Result.Invalid("Danh sách có trẻ không hợp lệ.");

        var normalized = new Dictionary<Guid, AttendanceValue>();
        foreach (var item in input.Records)
        {
            var failure = NormalizeRecord(item, normalized);
            if (failure is not null)
                return failure;
        }

        return Result.Success(normalized);
    }

    private static Failure? NormalizeRecord(SaveTeacherAttendanceStudent item, IDictionary<Guid, AttendanceValue> normalized)
    {
        var status = NormalizeStatus(item.Status);
        if (status is not null && !AllowedStatuses.Contains(status))
            return Result.Invalid("Trạng thái điểm danh chỉ nhận PRESENT, LATE hoặc ABSENT.");

        var note = NormalizeNote(item.Note);
        if (note?.Length > 500)
            return Result.Invalid("Ghi chú tối đa 500 ký tự.");
        if (status is null && note is not null)
            return Result.Invalid("Chỉ ghi chú khi đã chọn tình trạng điểm danh.");
        if (!normalized.TryAdd(item.StudentId, new AttendanceValue(status, note)))
            return Result.Invalid("Danh sách có trẻ bị lặp.");
        return null;
    }

    private static string? NormalizeStatus(string? status) =>
        string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToUpperInvariant();

    private static string? NormalizeNote(string? note) =>
        string.IsNullOrWhiteSpace(note) ? null : note.Trim();

    private async Task<bool> IsAssignedTeacherAsync(Guid classId, Guid teacherId, CancellationToken cancellationToken) =>
        await repository.FindAssignedClassNameAsync(classId, teacherId, cancellationToken) is not null;

    private static Failure? ValidateRoster(IReadOnlyCollection<AttendanceRosterStudentRow> roster, IEnumerable<Guid> studentIds)
    {
        if (roster.Count == 0)
            return Result.Invalid("Lớp không có trẻ ghi danh vào ngày đã chọn.");
        if (!studentIds.ToHashSet().SetEquals(roster.Select(x => x.StudentId)))
            return Result.Invalid("Danh sách gửi lên phải khớp với toàn bộ trẻ đang ghi danh trong lớp ở ngày đã chọn.");
        return null;
    }

    private static (List<StudentAttendanceRecord> Additions, List<StudentAttendanceRecord> Removals) BuildChanges(
        SaveTeacherAttendanceRequest input,
        IReadOnlyDictionary<Guid, AttendanceValue> normalized,
        IReadOnlyCollection<StudentAttendanceRecord> existing,
        Guid teacherId,
        DateTimeOffset markedAt)
    {
        var existingByStudent = existing.ToDictionary(x => x.StudentId);
        var additions = new List<StudentAttendanceRecord>();
        var removals = new List<StudentAttendanceRecord>();

        foreach (var (studentId, value) in normalized)
        {
            if (value.Status is null)
            {
                if (existingByStudent.TryGetValue(studentId, out var previous)) removals.Add(previous);
                continue;
            }

            if (existingByStudent.TryGetValue(studentId, out var current))
            {
                current.Status = value.Status;
                current.Note = value.Note;
                current.MarkedByUserId = teacherId;
                current.MarkedAt = markedAt;
                continue;
            }

            additions.Add(new StudentAttendanceRecord
            {
                ClassId = input.ClassId,
                StudentId = studentId,
                AttendanceDate = input.Date,
                Status = value.Status,
                Note = value.Note,
                MarkedByUserId = teacherId,
                MarkedAt = markedAt
            });
        }

        return (additions, removals);
    }

    private async Task<Failure?> PersistChangesAsync(IDataTransaction transaction, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }
        catch (Exception ex) when (ex is PersistenceConflictException { Kind: PersistenceConflictKind.DuplicateKey or PersistenceConflictKind.ConcurrentTransaction or PersistenceConflictKind.StaleWrite })
        {
            return Result.Conflict("Điểm danh vừa được cập nhật ở nơi khác. Hãy tải lại danh sách rồi thử lại.");
        }
    }
}
