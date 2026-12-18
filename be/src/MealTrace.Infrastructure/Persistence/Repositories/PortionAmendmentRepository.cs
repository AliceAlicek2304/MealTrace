using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MealTrace.Application.Models.Persistence;
using MealTrace.Application.Features.Reports.Draft;
using MealTrace.Domain.Entities;
using MealTrace.Application.Dtos.Portions;
using Microsoft.EntityFrameworkCore;
using MealTrace.Infrastructure.Identity;
using MealTrace.Application.Abstractions.Repositories;

namespace MealTrace.Infrastructure.Persistence.Repositories;

internal sealed class PortionAmendmentRepository(MealTraceDbContext db) : IPortionAmendmentRepository
{
    public async Task<bool> HasTeacherAssignmentAsync(Guid classId, Guid userId)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            return await db.TeacherAssignments.AnyAsync(x => x.UserId == userId && x.ClassId == classId);
        });
    }
    public async Task<string> GetActorNameAsync(Guid userId)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            return await db.Users.Select(IdentityService.AccountProjection).Where(x => x.Id == userId).Select(x => x.FullName).SingleAsync();
        });
    }
    public async Task<PortionSettlement?> FindLatestSettlementAsync(Guid dayId, Guid classId)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            return await db.PortionSettlements.Where(x => x.MealDayId == dayId && x.ClassId == classId).OrderByDescending(x => x.Version).Include("Students").Include("Decisions").AsSplitQuery().FirstOrDefaultAsync();
        });
    }

    public async Task<MealDay?> FindMealDayAsync(Guid dayId)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            return await db.MealDays.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dayId);
        });
    }
    public async Task<PortionSettlement> GetOriginalSettlementAsync(Guid dayId, Guid classId)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            return await db.PortionSettlements.AsNoTracking().Where(x => x.MealDayId == dayId && x.ClassId == classId).OrderBy(x => x.Version).Include("Students").Include("Decisions").AsSplitQuery().FirstAsync();
        });
    }
    public async Task<int> CountAmendmentCandidatesAsync(MealDay day, Guid classId, PortionSettlement current, string? term)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var members = EnrollmentQueries.OnDate(db, day.Date).Where(x => x.ClassId == classId);
            var candidatesQuery = db.Students.AsNoTracking().Where(x => members.Any(e => e.StudentId == x.Id) || db.SettlementStudents.Any(s => s.PortionSettlementId == current.Id && s.StudentId == x.Id) || db.SettlementDecisions.Any(s => s.PortionSettlementId == current.Id && s.StudentId == x.Id));
            if (!string.IsNullOrEmpty(term))
                candidatesQuery = candidatesQuery.Where(x => x.FullName.ToLower().Contains(term.ToLower()) || x.StudentCode.ToLower().Contains(term.ToLower()));
            return await candidatesQuery.CountAsync();
        });
    }
    public async Task<List<AmendmentCandidateRow>> SearchAmendmentCandidatesAsync(MealDay day, Guid classId, PortionSettlement current, string? term, int candidateNumber)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var members = EnrollmentQueries.OnDate(db, day.Date).Where(x => x.ClassId == classId);
            var candidatesQuery = db.Students.AsNoTracking().Where(x => members.Any(e => e.StudentId == x.Id) || db.SettlementStudents.Any(s => s.PortionSettlementId == current.Id && s.StudentId == x.Id) || db.SettlementDecisions.Any(s => s.PortionSettlementId == current.Id && s.StudentId == x.Id));
            if (!string.IsNullOrEmpty(term))
                candidatesQuery = candidatesQuery.Where(x => x.FullName.ToLower().Contains(term.ToLower()) || x.StudentCode.ToLower().Contains(term.ToLower()));
            return await candidatesQuery.OrderBy(x => x.FullName).ThenBy(x => x.Id).Skip((candidateNumber - 1) * 25).Take(25).Select(x => new AmendmentCandidateRow
            {
                Id = x.Id,
                FullName = x.FullName,
                StudentCode = x.StudentCode
            }).ToListAsync();
        });
    }
    public async Task<int> CountAmendmentsAsync(Guid dayId, Guid classId)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var requests = db.PortionAmendments.AsNoTracking().Where(x => x.BaseSettlement.MealDayId == dayId && x.BaseSettlement.ClassId == classId);
            return await requests.CountAsync();
        });
    }
    public async Task<List<PortionAmendmentSummary>> ListAmendmentsAsync(Guid dayId, Guid classId, int number)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var requests = db.PortionAmendments.AsNoTracking().Where(x => x.BaseSettlement.MealDayId == dayId && x.BaseSettlement.ClassId == classId);
            return await requests.OrderByDescending(x => x.RequestedAt).ThenBy(x => x.Id).Skip((number - 1) * 25).Take(25).Select(x => new PortionAmendmentSummary
            {
                Id = x.Id,
                StudentId = x.StudentId,
                StudentName = x.StudentName,
                StudentCode = x.StudentCode,
                BaseSettlementId = x.BaseSettlementId,
                BaseVersion = x.BaseSettlement.Version,
                EnrollmentId = x.EnrollmentId,
                WasEating = x.WasEating,
                WillEat = x.WillEat,
                Quantity = x.Quantity,
                IsQuantityOnly = x.IsQuantityOnly,
                Students = x.Students.Select(s => new AmendmentStudentSummary(s.StudentId, s.StudentName, s.StudentCode)).ToList(),
                Reason = x.Reason,
                RequestedByName = x.RequestedByName,
                RequestedAt = x.RequestedAt,
                Status = x.Resolution == null ? "PENDING" : x.Resolution.Outcome,
                ReviewReason = x.Resolution == null ? null : x.Resolution.Reason,
                ReviewedByName = x.Resolution == null ? null : x.Resolution.ReviewedByName,
                ReviewedAt = x.Resolution == null ? (DateTimeOffset?)null : x.Resolution.ReviewedAt,
                AppliedSettlementId = x.Resolution == null ? null : x.Resolution.AppliedSettlementId
            }).ToListAsync();
        });
    }
    public async Task<bool> TeacherCanRequestAmendmentAsync(RequestInput input, Guid userId)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            return await db.TeacherAssignments.AnyAsync(x => x.UserId == userId && x.ClassId == input.ClassId);
        });
    }


    public Task<List<AmendmentCandidateRow>> FindStudentsAsync(Guid[] studentIds) =>
        PersistenceErrors.ExecuteAsync(() => db.Students.AsNoTracking().Where(x => studentIds.Contains(x.Id))
            .Select(x => new AmendmentCandidateRow { Id = x.Id, FullName = x.FullName, StudentCode = x.StudentCode }).ToListAsync());

    public Task<List<Enrollment>> FindCandidateEnrollmentsAsync(MealDay day, Guid classId, Guid[] studentIds) =>
        PersistenceErrors.ExecuteAsync(() => EnrollmentQueries.OnDate(db, day.Date).AsNoTracking()
            .Where(x => x.ClassId == classId && studentIds.Contains(x.StudentId)).Include(x => x.Student).ToListAsync());

    public Task<bool> HasPendingStudentsAsync(Guid settlementId, Guid[] studentIds) =>
        PersistenceErrors.ExecuteAsync(() => db.PortionAmendments.AnyAsync(x => x.BaseSettlementId == settlementId
            && x.Resolution == null && !x.IsQuantityOnly
            && (studentIds.Contains(x.StudentId) || x.Students.Any(s => studentIds.Contains(s.StudentId)))));

    public Task<bool> HasAnyPortionElsewhereAsync(Guid dayId, Guid classId, Guid[] studentIds) =>
        PersistenceErrors.ExecuteAsync(() => db.SettlementStudents.AnyAsync(x => studentIds.Contains(x.StudentId)
            && x.PortionSettlement.MealDayId == dayId && x.PortionSettlement.ClassId != null && x.PortionSettlement.ClassId != classId
            && !db.PortionSettlements.Any(newer => newer.MealDayId == dayId && newer.ClassId == x.PortionSettlement.ClassId
                && newer.Version > x.PortionSettlement.Version)));

    public async Task<PortionAmendment?> FindAmendmentDetailsAsync(Guid requestId, Guid dayId)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            return await db.PortionAmendments.AsNoTracking().Include("BaseSettlement.Students").Include("BaseSettlement.Decisions").Include("Resolution.AppliedSettlement.Students").Include("Resolution.AppliedSettlement.Decisions").AsSplitQuery().FirstOrDefaultAsync(x => x.Id == requestId && x.BaseSettlement.MealDayId == dayId);
        });
    }
    public async Task<PortionAmendment?> FindTrackedAmendmentAsync(Guid requestId, Guid dayId)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            return await db.PortionAmendments.Include("BaseSettlement").Include("Resolution").FirstOrDefaultAsync(x => x.Id == requestId && x.BaseSettlement.MealDayId == dayId);
        });
    }

    public async Task<bool> IsInApprovedMonthlyReportAsync(MealDay day, Guid classId, CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var approvedScopes = await db.MonthlyReports.AsNoTracking()
                .Where(r => r.State == "APPROVED")
                .Select(r => r.ScopeJson)
                .ToListAsync(ct);
            foreach (var scopeJson in approvedScopes)
            {
                var scope = JsonSerializer.Deserialize<ReportDraftRequest>(scopeJson);
                if (scope is not null
                    && scope.PeriodStart <= day.Date
                    && day.Date <= scope.PeriodEnd
                    && scope.ClassIds.Contains(classId)
                    && scope.MealTypes.Any(mt => string.Equals(mt, day.MealType, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
            return false;
        });
    }

    public Task<bool> HasServingForClassAsync(Guid dayId, Guid classId, CancellationToken ct = default) =>
        PersistenceErrors.ExecuteAsync(() => db.Servings.AsNoTracking()
            .AnyAsync(x => x.MealDayId == dayId && x.ClassId == classId && x.Versions.Any(), ct));

    public Task<bool> IsPreparationLockedForClassAsync(Guid dayId, Guid classId, CancellationToken ct = default) =>
        PersistenceErrors.ExecuteAsync(() => db.KitchenPreparationLocks.AsNoTracking()
            .AnyAsync(x => x.MealDayId == dayId && (x.ClassId == null || x.ClassId == classId), ct));

    public async Task<AmendmentKitchenStatus> GetClassAmendmentKitchenStatusAsync(MealDay day, Guid classId, CancellationToken ct = default)
    {
        return await PersistenceErrors.ExecuteAsync(async () =>
        {
            var isReportApproved = await IsInApprovedMonthlyReportAsync(day, classId, ct);

            var currentVersionRows = await db.PortionSettlements.AsNoTracking()
                .Where(s => s.MealDayId == day.Id && s.ClassId != null
                    && !db.PortionSettlements.Any(newer => newer.MealDayId == day.Id && newer.ClassId == s.ClassId && newer.Version > s.Version))
                .Select(s => new { ClassId = s.ClassId!.Value, s.Id })
                .ToListAsync(ct);
            var currentToken = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                $"{day.Id:N}:{string.Join(":", currentVersionRows.OrderBy(s => s.ClassId).Select(s => s.Id.ToString("N")))}")));

            var acks = await db.SettlementAcknowledgements.AsNoTracking()
                .Where(a => a.MealDayId == day.Id)
                .OrderByDescending(a => a.AcknowledgedAt)
                .ThenBy(a => a.Id)
                .Select(a => new { a.SnapshotToken, a.AcknowledgedAt, a.AcknowledgedByName })
                .ToListAsync(ct);
            var isCurrentAcknowledged = acks.Any(a => a.SnapshotToken == currentToken);
            var latestAck = acks.FirstOrDefault();

            var locks = await db.KitchenPreparationLocks.AsNoTracking()
                .Where(l => l.MealDayId == day.Id && (l.ClassId == null || l.ClassId == classId))
                .OrderBy(l => l.LockedAt)
                .Select(l => l.LockedAt)
                .ToListAsync(ct);
            var isPreparationLocked = locks.Count > 0;
            DateTimeOffset? preparationLockedAt = isPreparationLocked ? locks[0] : null;

            var servingVersion = await db.Servings.AsNoTracking()
                .Where(s => s.MealDayId == day.Id && s.ClassId == classId)
                .SelectMany(s => s.Versions)
                .OrderByDescending(v => v.Version)
                .Select(v => (int?)v.Version)
                .FirstOrDefaultAsync(ct);

            return new AmendmentKitchenStatus(
                isCurrentAcknowledged,
                latestAck?.AcknowledgedAt,
                latestAck?.AcknowledgedByName,
                isPreparationLocked,
                preparationLockedAt,
                servingVersion is not null,
                servingVersion,
                isReportApproved);
        });
    }

    public void AddPortionAmendmentResolution(PortionAmendmentResolution value) => db.PortionAmendmentResolutions.Add(value);
    public void AddPortionSettlement(PortionSettlement value) => db.PortionSettlements.Add(value);
    public void AddPortionAmendment(PortionAmendment value) => db.PortionAmendments.Add(value);
    public Task<MealDay?> LockMealDayAsync(Guid id, CancellationToken ct = default) => db.LockMealDayAsync(id, ct);
}
