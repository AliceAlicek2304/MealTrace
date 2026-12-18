using MealTrace.Application.Models.Persistence;
using MealTrace.Domain.Entities;

namespace MealTrace.Application.Abstractions.Repositories;

public interface IStudentAttendanceRepository
{
    Task<string?> FindAssignedClassNameAsync(Guid classId, Guid teacherId, CancellationToken cancellationToken);
    Task<AttendanceClassInfoRow?> FindClassInfoAsync(Guid classId, CancellationToken cancellationToken);
    Task<AttendanceClassInfoRow?> FindAssignedClassInfoAsync(Guid classId, Guid teacherId, CancellationToken cancellationToken);
    Task<AcademicYear?> FindAcademicYearAsync(string schoolYear, CancellationToken cancellationToken);
    Task<List<AttendanceRosterStudentRow>> ListEnrolledStudentsAsync(Guid classId, DateOnly date, CancellationToken cancellationToken);
    Task<List<StudentAttendanceRecord>> ListAttendanceForDateAsync(Guid classId, DateOnly date, CancellationToken cancellationToken);
    Task<List<StudentAttendanceRecord>> ListAttendanceForUpdateAsync(Guid classId, DateOnly date, CancellationToken cancellationToken);
    Task<List<MealDay>> ListMealDaysForClassDateAsync(DateOnly date, string schoolYear, CancellationToken cancellationToken);
    Task<List<AttendanceSettlementRow>> ListLatestSettlementsForClassDaysAsync(Guid classId, Guid[] mealDayIds, CancellationToken cancellationToken);
    Task<HashSet<Guid>> ListLockedMealDayIdsAsync(Guid classId, Guid[] mealDayIds, CancellationToken cancellationToken);
    Task<HashSet<Guid>> ListServingMealDayIdsAsync(Guid classId, Guid[] mealDayIds, CancellationToken cancellationToken);
    Task<List<MealAbsence>> ListAbsencesForStudentsOnDateAsync(Guid[] studentIds, DateOnly date, CancellationToken cancellationToken);
    Task<List<MealRegistration>> ListRegistrationsForClassDaysAsync(Guid[] mealDayIds, Guid[] studentIds, CancellationToken cancellationToken);
    void AddAttendanceRecords(IEnumerable<StudentAttendanceRecord> records);
    void RemoveAttendanceRecords(IEnumerable<StudentAttendanceRecord> records);
}
