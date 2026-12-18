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
        var isAdmin = currentActor.IsInRole(RoleNames.Admin);
        var isTeacher = currentActor.IsInRole(RoleNames.Teacher);
        if ((!isAdmin && !isTeacher) || currentActor.UserId is null)
            return Result.Forbidden();
        if (classId == Guid.Empty)
            return Result.Invalid("Cần chọn lớp để xem điểm danh.");

        var attendanceDate = date ?? SchoolTime.Today(clock.GetUtcNow());
        if (attendanceDate > SchoolTime.Today(clock.GetUtcNow()))
            return Result.Invalid("Chỉ xem điểm danh cho ngày hiện tại hoặc ngày đã qua.");

        var classInfo = isAdmin
            ? await repository.FindClassInfoAsync(classId, cancellationToken)
            : await repository.FindAssignedClassInfoAsync(classId, currentActor.UserId.Value, cancellationToken);
        if (classInfo is null)
            return isAdmin ? Result.NotFound("Không tìm thấy lớp học.") : Result.Forbidden();

        var roster = await repository.ListEnrolledStudentsAsync(classId, attendanceDate, cancellationToken);
        var records = await repository.ListAttendanceForDateAsync(classId, attendanceDate, cancellationToken);
        var byStudent = records.ToDictionary(x => x.StudentId);

        var mealDays = await repository.ListMealDaysForClassDateAsync(attendanceDate, classInfo.SchoolYear, cancellationToken);
        var students = await BuildAttendanceStudentsAsync(classInfo, attendanceDate, roster, byStudent, mealDays, cancellationToken);
        return Result.Success(new TeacherAttendanceResponse(classId, classInfo.ClassName, attendanceDate, students));
    }

    private async Task<TeacherAttendanceStudent[]> BuildAttendanceStudentsAsync(
        AttendanceClassInfoRow classInfo,
        DateOnly attendanceDate,
        List<AttendanceRosterStudentRow> roster,
        Dictionary<Guid, StudentAttendanceRecord> byStudent,
        List<MealDay> mealDays,
        CancellationToken cancellationToken)
    {
        if (roster.Count == 0)
            return [];

        if (mealDays.Count == 0)
            return roster.Select(student => byStudent.TryGetValue(student.StudentId, out var record)
                ? new TeacherAttendanceStudent(student.StudentId, student.StudentCode, student.FullName, record.Status, record.Note, record.MarkedAt)
                : new TeacherAttendanceStudent(student.StudentId, student.StudentCode, student.FullName, null, null, null)).ToArray();

        var mealDayIds = mealDays.Select(x => x.Id).ToArray();
        var studentIds = roster.Select(x => x.StudentId).ToArray();
        var academicYear = await repository.FindAcademicYearAsync(classInfo.SchoolYear, cancellationToken);
        var settlements = (await repository.ListLatestSettlementsForClassDaysAsync(classInfo.ClassId, mealDayIds, cancellationToken))
            .ToDictionary(x => x.MealDayId);
        var lockedDayIds = await repository.ListLockedMealDayIdsAsync(classInfo.ClassId, mealDayIds, cancellationToken);
        var servingDayIds = await repository.ListServingMealDayIdsAsync(classInfo.ClassId, mealDayIds, cancellationToken);
        var absencesByStudent = (await repository.ListAbsencesForStudentsOnDateAsync(studentIds, attendanceDate, cancellationToken))
            .Where(a => AbsenceAppliesToClassYear(a, classInfo.SchoolYear, academicYear, attendanceDate))
            .GroupBy(x => x.StudentId)
            .ToDictionary(g => g.Key, g => g.ToList());
        var registrations = (await repository.ListRegistrationsForClassDaysAsync(mealDayIds, studentIds, cancellationToken))
            .GroupBy(x => (x.MealDayId, x.StudentId))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Sequence).ToList());

        return roster.Select(student =>
        {
            byStudent.TryGetValue(student.StudentId, out var record);
            absencesByStudent.TryGetValue(student.StudentId, out var studentAbsences);
            var sessions = mealDays.Select(day => BuildSessionStatus(
                day,
                student.StudentId,
                record?.Status,
                settlements.GetValueOrDefault(day.Id),
                lockedDayIds.Contains(day.Id),
                servingDayIds.Contains(day.Id),
                studentAbsences,
                registrations.GetValueOrDefault((day.Id, student.StudentId)))).ToArray();

            return new TeacherAttendanceStudent(
                student.StudentId,
                student.StudentCode,
                student.FullName,
                record?.Status,
                record?.Note,
                record?.MarkedAt)
            {
                DayAbsenceSummary = SummarizeDayAbsence(sessions),
                Sessions = sessions
            };
        }).ToArray();
    }

    private static TeacherAttendanceSessionStatus BuildSessionStatus(
        MealDay day,
        Guid studentId,
        string? attendanceStatus,
        AttendanceSettlementRow? settlement,
        bool isPreparationLocked,
        bool hasServing,
        List<MealAbsence>? studentAbsences,
        List<MealRegistration>? dayRegistrations)
    {
        var (parentAbsenceStatus, parentAbsenceReportedAt) = ResolveParentAbsence(day, studentAbsences);
        var isSettled = day.SettledAt is not null;
        bool willEat;
        if (isSettled && settlement is not null && settlement.Count - settlement.KitchenAdjustment == settlement.StudentIds.Count)
        {
            willEat = settlement.StudentIds.Contains(studentId);
        }
        else
        {
            var latestValidReg = dayRegistrations?.FirstOrDefault(r => r.RecordedAt < day.CutoffAt);
            var hasTimelyAbsence = studentAbsences is not null && studentAbsences.Any(a =>
                a.ReportedAt <= day.CutoffAt && (a.CancelledAt is null || a.CancelledAt >= day.CutoffAt));
            willEat = latestValidReg?.WillEat ?? !hasTimelyAbsence;
        }

        var discrepancy = attendanceStatus switch
        {
            "ABSENT" => willEat
                ? (parentAbsenceStatus == "LATE" ? "ABSENT_LATE_REPORT_HAS_PORTION" : "ABSENT_UNREPORTED_HAS_PORTION")
                : "NONE",
            "PRESENT" or "LATE" => !willEat ? "PRESENT_WITHOUT_PORTION" : "NONE",
            _ => "NONE"
        };

        return new TeacherAttendanceSessionStatus(
            day.Id,
            day.MealType,
            day.CutoffAt,
            isSettled,
            isPreparationLocked,
            hasServing,
            willEat,
            parentAbsenceStatus,
            parentAbsenceReportedAt,
            discrepancy);
    }

    private static (string Status, DateTimeOffset? ReportedAt) ResolveParentAbsence(MealDay day, List<MealAbsence>? studentAbsences)
    {
        if (studentAbsences is null || studentAbsences.Count == 0)
            return ("NONE", null);

        var active = studentAbsences.FirstOrDefault(a => a.CancelledAt is null);
        if (active is not null)
            return (active.ReportedAt <= day.CutoffAt ? "TIMELY" : "LATE", active.ReportedAt);

        var cancelledLate = studentAbsences
            .Where(a => a.CancelledAt is not null && a.CancelledAt > day.CutoffAt)
            .OrderByDescending(a => a.CancelledAt)
            .ThenByDescending(a => a.ReportedAt)
            .ThenByDescending(a => a.Id)
            .FirstOrDefault();
        return cancelledLate is not null
            ? ("CANCELLED_LATE", cancelledLate.ReportedAt)
            : ("NONE", null);
    }

    private static string SummarizeDayAbsence(IReadOnlyList<TeacherAttendanceSessionStatus> sessions)
    {
        if (sessions.Count == 0)
            return "NONE";
        if (sessions.Any(s => s.ParentAbsenceStatus == "LATE"))
            return sessions.All(s => s.ParentAbsenceStatus == "LATE") ? "ALL_LATE" : "PARTIAL_LATE";
        return sessions.Any(s => s.ParentAbsenceStatus == "TIMELY") ? "ALL_TIMELY" : "NONE";
    }

    private static bool AbsenceAppliesToClassYear(MealAbsence absence, string classSchoolYear, AcademicYear? academicYear, DateOnly targetDate)
    {
        if (absence.SchoolYear is not null)
            return absence.SchoolYear == classSchoolYear;
        if (academicYear is { } year)
            return targetDate >= year.StartDate && targetDate <= year.EndDate
                && absence.FromDate >= year.StartDate && absence.FromDate <= year.EndDate;
        return true;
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
