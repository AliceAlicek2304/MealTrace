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

    public void AddAttendanceRecords(IEnumerable<StudentAttendanceRecord> records) => db.StudentAttendanceRecords.AddRange(records);

    public void RemoveAttendanceRecords(IEnumerable<StudentAttendanceRecord> records) => db.StudentAttendanceRecords.RemoveRange(records);
}
