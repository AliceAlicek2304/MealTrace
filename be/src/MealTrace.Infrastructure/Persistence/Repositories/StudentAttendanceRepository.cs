using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Models.Persistence;
using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MealTrace.Infrastructure.Persistence.Repositories;

internal sealed class StudentAttendanceRepository(MealTraceDbContext db) : IStudentAttendanceRepository
{
    public Task<string?> FindAssignedClassNameAsync(Guid classId, Guid teacherId, CancellationToken cancellationToken) =>
        PersistenceErrors.ExecuteAsync(() => db.TeacherAssignments.AsNoTracking()
            .Where(x => x.ClassId == classId && x.UserId == teacherId)
            .Select(x => x.Class.Name)
            .SingleOrDefaultAsync(cancellationToken));

    public Task<AttendanceClassInfoRow?> FindClassInfoAsync(Guid classId, CancellationToken cancellationToken) =>
        PersistenceErrors.ExecuteAsync(() => db.Classes.AsNoTracking()
            .Where(x => x.Id == classId)
            .Select(x => new AttendanceClassInfoRow(x.Id, x.Name, x.SchoolYear))
            .SingleOrDefaultAsync(cancellationToken));

    public Task<AttendanceClassInfoRow?> FindAssignedClassInfoAsync(Guid classId, Guid teacherId, CancellationToken cancellationToken) =>
        PersistenceErrors.ExecuteAsync(() => db.TeacherAssignments.AsNoTracking()
            .Where(x => x.ClassId == classId && x.UserId == teacherId)
            .Select(x => new AttendanceClassInfoRow(x.Class.Id, x.Class.Name, x.Class.SchoolYear))
            .SingleOrDefaultAsync(cancellationToken));

    public Task<AcademicYear?> FindAcademicYearAsync(string schoolYear, CancellationToken cancellationToken) =>
        PersistenceErrors.ExecuteAsync(() => db.AcademicYears.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Code == schoolYear, cancellationToken));

    public Task<List<AttendanceRosterStudentRow>> ListEnrolledStudentsAsync(Guid classId, DateOnly date, CancellationToken cancellationToken) =>
        PersistenceErrors.ExecuteAsync(() => EnrollmentQueries.OnDate(db, date)
            .Where(x => x.ClassId == classId)
            .OrderBy(x => x.Student.FullName).ThenBy(x => x.StudentId)
            .Select(x => new AttendanceRosterStudentRow(x.StudentId, x.Student.StudentCode, x.Student.FullName))
            .ToListAsync(cancellationToken));

    public Task<List<StudentAttendanceRecord>> ListAttendanceForDateAsync(Guid classId, DateOnly date, CancellationToken cancellationToken) =>
        PersistenceErrors.ExecuteAsync(() => db.StudentAttendanceRecords.AsNoTracking()
            .Where(x => x.ClassId == classId && x.AttendanceDate == date)
            .ToListAsync(cancellationToken));

    public Task<List<StudentAttendanceRecord>> ListAttendanceForUpdateAsync(Guid classId, DateOnly date, CancellationToken cancellationToken) =>
        PersistenceErrors.ExecuteAsync(() => db.StudentAttendanceRecords
            .Where(x => x.ClassId == classId && x.AttendanceDate == date)
            .ToListAsync(cancellationToken));

    public Task<List<MealDay>> ListMealDaysForClassDateAsync(DateOnly date, string schoolYear, CancellationToken cancellationToken) =>
        PersistenceErrors.ExecuteAsync(() => db.MealDays.AsNoTracking()
            .Where(x => !x.IsCancelled && x.Date == date && (x.SchoolYear == null || x.SchoolYear == schoolYear))
            .OrderBy(x => x.CutoffAt)
            .ThenBy(x => x.MealType)
            .ToListAsync(cancellationToken));

    public async Task<List<AttendanceSettlementRow>> ListLatestSettlementsForClassDaysAsync(Guid classId, Guid[] mealDayIds, CancellationToken cancellationToken)
    {
        if (mealDayIds.Length == 0) return [];
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var candidates = await db.PortionSettlements.AsNoTracking()
                .Where(x => mealDayIds.Contains(x.MealDayId) && (x.ClassId == classId || x.ClassId == null))
                .Select(x => new { x.Id, x.MealDayId, x.ClassId, x.Version, x.Count, x.KitchenAdjustment })
                .ToListAsync(cancellationToken);
            if (candidates.Count == 0) return new List<AttendanceSettlementRow>();

            var selected = candidates
                .GroupBy(x => x.MealDayId)
                .Select(g => g.Where(x => x.ClassId == classId).OrderByDescending(x => x.Version).FirstOrDefault()
                    ?? g.OrderByDescending(x => x.Version).First())
                .ToList();

            var selectedIds = selected.Select(x => x.Id).ToArray();
            var studentRows = await db.SettlementStudents.AsNoTracking()
                .Where(x => selectedIds.Contains(x.PortionSettlementId))
                .Select(x => new { x.PortionSettlementId, x.StudentId })
                .ToListAsync(cancellationToken);
            var studentsBySettlement = studentRows
                .GroupBy(x => x.PortionSettlementId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.StudentId).ToHashSet());

            return selected.Select(x => new AttendanceSettlementRow(
                x.Id,
                x.MealDayId,
                x.ClassId,
                x.Version,
                x.Count,
                x.KitchenAdjustment,
                studentsBySettlement.GetValueOrDefault(x.Id) ?? []))
                .ToList();
        });
    }

    public async Task<HashSet<Guid>> ListLockedMealDayIdsAsync(Guid classId, Guid[] mealDayIds, CancellationToken cancellationToken)
    {
        if (mealDayIds.Length == 0) return [];
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var ids = await db.KitchenPreparationLocks.AsNoTracking()
                .Where(x => mealDayIds.Contains(x.MealDayId) && (x.ClassId == null || x.ClassId == classId))
                .Select(x => x.MealDayId)
                .Distinct()
                .ToListAsync(cancellationToken);
            return ids.ToHashSet();
        });
    }

    public async Task<HashSet<Guid>> ListServingMealDayIdsAsync(Guid classId, Guid[] mealDayIds, CancellationToken cancellationToken)
    {
        if (mealDayIds.Length == 0) return [];
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var ids = await db.Servings.AsNoTracking()
                .Where(x => mealDayIds.Contains(x.MealDayId) && x.ClassId == classId && x.Versions.Any())
                .Select(x => x.MealDayId)
                .Distinct()
                .ToListAsync(cancellationToken);
            return ids.ToHashSet();
        });
    }

    public Task<List<MealAbsence>> ListAbsencesForStudentsOnDateAsync(Guid[] studentIds, DateOnly date, CancellationToken cancellationToken) =>
        studentIds.Length == 0
            ? Task.FromResult(new List<MealAbsence>())
            : PersistenceErrors.ExecuteAsync(() => db.MealAbsences.AsNoTracking()
                .Where(x => studentIds.Contains(x.StudentId) && x.FromDate <= date && x.ToDate >= date)
                .OrderByDescending(x => x.ReportedAt)
                .ThenByDescending(x => x.Id)
                .ToListAsync(cancellationToken));

    public Task<List<MealRegistration>> ListRegistrationsForClassDaysAsync(Guid[] mealDayIds, Guid[] studentIds, CancellationToken cancellationToken) =>
        mealDayIds.Length == 0 || studentIds.Length == 0
            ? Task.FromResult(new List<MealRegistration>())
            : PersistenceErrors.ExecuteAsync(() => db.MealRegistrations.AsNoTracking()
                .Where(x => mealDayIds.Contains(x.MealDayId) && studentIds.Contains(x.StudentId))
                .ToListAsync(cancellationToken));

    public void AddAttendanceRecords(IEnumerable<StudentAttendanceRecord> records) => db.StudentAttendanceRecords.AddRange(records);

    public void RemoveAttendanceRecords(IEnumerable<StudentAttendanceRecord> records) => db.StudentAttendanceRecords.RemoveRange(records);
}
