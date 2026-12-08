using MealTrace.Application.Models.Persistence;
using MealTrace.Domain.Entities;

namespace MealTrace.Application.Abstractions.Repositories;

public interface IStudentAttendanceRepository
{
    Task<string?> FindAssignedClassNameAsync(Guid classId, Guid teacherId, CancellationToken cancellationToken);
    Task<List<AttendanceRosterStudentRow>> ListEnrolledStudentsAsync(Guid classId, DateOnly date, CancellationToken cancellationToken);
    Task<List<StudentAttendanceRecord>> ListAttendanceForDateAsync(Guid classId, DateOnly date, CancellationToken cancellationToken);
    Task<List<StudentAttendanceRecord>> ListAttendanceForUpdateAsync(Guid classId, DateOnly date, CancellationToken cancellationToken);
    void AddAttendanceRecords(IEnumerable<StudentAttendanceRecord> records);
    void RemoveAttendanceRecords(IEnumerable<StudentAttendanceRecord> records);
}
