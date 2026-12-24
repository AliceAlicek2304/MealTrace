using MealTrace.Infrastructure.Identity;
using MealTrace.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using MealTrace.Domain.Time;
namespace MealTrace.Infrastructure.Persistence;

public sealed partial class MealTraceDbContext(DbContextOptions<MealTraceDbContext> options, TimeProvider? clock = null)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    public DbSet<StudentImportBatch> StudentImportBatches => Set<StudentImportBatch>();
    public DbSet<ParentLinkRequest> ParentLinkRequests => Set<ParentLinkRequest>();
    public DbSet<ParentSignupOtp> ParentSignupOtps => Set<ParentSignupOtp>();
    public DbSet<AccountPasswordResetAudit> AccountPasswordResetAudits => Set<AccountPasswordResetAudit>();
    public DbSet<TeacherAssignment> TeacherAssignments => Set<TeacherAssignment>();
    public DbSet<ParentStudent> ParentStudents => Set<ParentStudent>();
    public DbSet<InspectorGrant> InspectorGrants => Set<InspectorGrant>();
    public DbSet<SchoolClass> Classes => Set<SchoolClass>();
    public DbSet<AcademicYear> AcademicYears => Set<AcademicYear>();
    public DbSet<MealSchedule> MealSchedules => Set<MealSchedule>();
    public DbSet<MealCalendarException> MealCalendarExceptions => Set<MealCalendarException>();
    public DbSet<MealCalendarAudit> MealCalendarAudits => Set<MealCalendarAudit>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<StudentAttendanceRecord> StudentAttendanceRecords => Set<StudentAttendanceRecord>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<Ingredient> Ingredients => Set<Ingredient>();
    public DbSet<IngredientVersion> IngredientVersions => Set<IngredientVersion>();
    public DbSet<Recipe> Recipes => Set<Recipe>();
    public DbSet<RecipeVersion> RecipeVersions => Set<RecipeVersion>();
    public DbSet<RecipeIngredient> RecipeIngredients => Set<RecipeIngredient>();
    public DbSet<NutrientReferenceRange> NutrientReferenceRanges => Set<NutrientReferenceRange>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<SupplierRevision> SupplierRevisions => Set<SupplierRevision>();
    public DbSet<IngredientSourceEntry> IngredientSourceEntries => Set<IngredientSourceEntry>();
    public DbSet<IngredientSourceEntryVersion> IngredientSourceEntryVersions => Set<IngredientSourceEntryVersion>();
    public DbSet<Menu> Menus => Set<Menu>();
    public DbSet<MenuVersion> MenuVersions => Set<MenuVersion>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<MenuTransition> MenuTransitions => Set<MenuTransition>();
    public DbSet<MenuNutritionSnapshot> MenuNutritionSnapshots => Set<MenuNutritionSnapshot>();
    public DbSet<IngredientEstimate> IngredientEstimates => Set<IngredientEstimate>();
    public DbSet<MealDay> MealDays => Set<MealDay>();
    public DbSet<MenuDish> MenuDishes => Set<MenuDish>();
    public DbSet<MealRegistration> MealRegistrations => Set<MealRegistration>();
    public DbSet<MealAbsence> MealAbsences => Set<MealAbsence>();
    public DbSet<PortionSettlement> PortionSettlements => Set<PortionSettlement>();
    public DbSet<SettlementStudent> SettlementStudents => Set<SettlementStudent>();
    public DbSet<SettlementDecision> SettlementDecisions => Set<SettlementDecision>();
    public DbSet<PortionAmendment> PortionAmendments => Set<PortionAmendment>();
    public DbSet<PortionAmendmentResolution> PortionAmendmentResolutions => Set<PortionAmendmentResolution>();
    public DbSet<SettlementAcknowledgement> SettlementAcknowledgements => Set<SettlementAcknowledgement>();
    public DbSet<CookingPreparation> CookingPreparations => Set<CookingPreparation>();
    public DbSet<KitchenPreparationLock> KitchenPreparationLocks => Set<KitchenPreparationLock>();
    public DbSet<MealEvidence> MealEvidence => Set<MealEvidence>();
    public DbSet<ReportSnapshot> ReportSnapshots => Set<ReportSnapshot>();
    public DbSet<MonthlyReport> MonthlyReports => Set<MonthlyReport>();
    public DbSet<MonthlyReportApproval> MonthlyReportApprovals => Set<MonthlyReportApproval>();
    public DbSet<MonthlyReportRecomputation> MonthlyReportRecomputations => Set<MonthlyReportRecomputation>();
    public DbSet<MonthlyReportInspectorScope> MonthlyReportInspectorScopes => Set<MonthlyReportInspectorScope>();
    public DbSet<MonthlyReportDraftVersion> MonthlyReportDraftVersions => Set<MonthlyReportDraftVersion>();
    public DbSet<MonthlyReportDraftEvent> MonthlyReportDraftEvents => Set<MonthlyReportDraftEvent>();
    public DbSet<Serving> Servings => Set<Serving>();
    public DbSet<ServingVersion> ServingVersions => Set<ServingVersion>();
    public DbSet<ServedDish> ServedDishes => Set<ServedDish>();
    public DbSet<FoodSample> FoodSamples => Set<FoodSample>();
    public DbSet<FoodSamplePhoto> FoodSamplePhotos => Set<FoodSamplePhoto>();
    public DbSet<IngredientUse> IngredientUses => Set<IngredientUse>();
    public DbSet<SourceAllocation> SourceAllocations => Set<SourceAllocation>();
    public DbSet<ServingPhoto> ServingPhotos => Set<ServingPhoto>();
    public DbSet<ServingPhotoReview> ServingPhotoReviews => Set<ServingPhotoReview>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.ApplyConfiguration(new Configurations.StudentImportBatchConfiguration());
        model.ApplyConfiguration(new Configurations.StudentImportBatchItemConfiguration());
        model.ApplyConfiguration(new Configurations.ParentLinkRequestConfiguration());
        model.Entity<ParentSignupOtp>(entity =>
        {
            entity.HasKey(x => x.PhoneNumber);
            entity.Property(x => x.PhoneNumber).HasMaxLength(10);
            entity.Property(x => x.CodeHash).HasMaxLength(64);
            entity.HasIndex(x => x.ChallengeId).IsUnique();
        });
        model.ApplyConfiguration(new Configurations.MealScheduleConfiguration());
        model.ApplyConfiguration(new Configurations.MealCalendarExceptionConfiguration());
        model.ApplyConfiguration(new Configurations.MealCalendarAuditConfiguration());
        model.ApplyConfiguration(new Configurations.MealDayConfiguration());
        model.ApplyConfiguration(new Configurations.AcademicYearConfiguration());
        model.ApplyConfiguration(new Configurations.MealAbsenceConfiguration());
        model.ApplyConfiguration(new Configurations.StudentConfiguration());
        model.ApplyConfiguration(new Configurations.StudentAttendanceRecordConfiguration());
        model.ApplyConfiguration(new Configurations.EnrollmentConfiguration());
        model.ApplyConfiguration(new Configurations.AccountPasswordResetAuditConfiguration());
        model.ApplyConfiguration(new Configurations.ApplicationUserConfiguration());
        model.ApplyConfiguration(new Configurations.TeacherAssignmentConfiguration());
        model.ApplyConfiguration(new Configurations.ParentStudentConfiguration());
        model.ApplyConfiguration(new Configurations.InspectorGrantConfiguration());
        model.ApplyConfiguration(new Configurations.SchoolClassConfiguration());
        model.ApplyConfiguration(new Configurations.IngredientVersionConfiguration());
        model.ApplyConfiguration(new Configurations.RecipeVersionConfiguration());
        model.ApplyConfiguration(new Configurations.MealRegistrationConfiguration());
        model.ApplyConfiguration(new Configurations.PortionSettlementConfiguration());
        model.ApplyConfiguration(new Configurations.SettlementDecisionConfiguration());
        model.ApplyConfiguration(new Configurations.PortionAmendmentConfiguration());
        model.ApplyConfiguration(new Configurations.PortionAmendmentResolutionConfiguration());
        model.ApplyConfiguration(new Configurations.SettlementStudentConfiguration());
        model.ApplyConfiguration(new Configurations.RecipeIngredientConfiguration());
        model.ApplyConfiguration(new Configurations.NutrientReferenceRangeConfiguration());
        model.ApplyConfiguration(new Configurations.SupplierConfiguration());
        model.ApplyConfiguration(new Configurations.SupplierRevisionConfiguration());
        model.ApplyConfiguration(new Configurations.IngredientSourceEntryConfiguration());
        model.ApplyConfiguration(new Configurations.IngredientSourceEntryVersionConfiguration());
        model.ApplyConfiguration(new Configurations.MenuConfiguration());
        model.ApplyConfiguration(new Configurations.MenuVersionConfiguration());
        model.ApplyConfiguration(new Configurations.MenuItemConfiguration());
        model.ApplyConfiguration(new Configurations.MenuTransitionConfiguration());
        model.ApplyConfiguration(new Configurations.MenuNutritionSnapshotConfiguration());
        model.ApplyConfiguration(new Configurations.IngredientEstimateConfiguration());
        model.ApplyConfiguration(new Configurations.ReportSnapshotConfiguration());
        model.ApplyConfiguration(new Configurations.MonthlyReportConfiguration());
        model.ApplyConfiguration(new Configurations.MonthlyReportApprovalConfiguration());
        model.ApplyConfiguration(new Configurations.MonthlyReportRecomputationConfiguration());
        model.ApplyConfiguration(new Configurations.MonthlyReportInspectorScopeConfiguration());
        model.ApplyConfiguration(new Configurations.MonthlyReportDraftVersionConfiguration());
        model.ApplyConfiguration(new Configurations.MonthlyReportDraftEventConfiguration());
        model.ApplyConfiguration(new Configurations.SettlementAcknowledgementConfiguration());
        model.ApplyConfiguration(new Configurations.CookingPreparationConfiguration());
        model.ApplyConfiguration(new Configurations.KitchenPreparationLockConfiguration());
        model.ApplyConfiguration(new Configurations.ServingConfiguration());
        model.ApplyConfiguration(new Configurations.ServingVersionConfiguration());
        model.ApplyConfiguration(new Configurations.ServedDishConfiguration());
        model.ApplyConfiguration(new Configurations.IngredientUseConfiguration());
        model.ApplyConfiguration(new Configurations.SourceAllocationConfiguration());
        model.ApplyConfiguration(new Configurations.ServingPhotoConfiguration());
        model.Entity<FoodSample>(sample =>
        {
            sample.HasIndex(x => x.Code).IsUnique();
            sample.Property(x => x.Revision).IsConcurrencyToken();
            sample.HasOne(x => x.Dish).WithMany().HasForeignKey(x => x.ServedDishId).OnDelete(DeleteBehavior.Restrict);
            sample.HasMany(x => x.Photos).WithOne().HasForeignKey(x => x.FoodSampleId).OnDelete(DeleteBehavior.Restrict);
        });
        model.ApplyConfiguration(new Configurations.ServingPhotoReviewConfiguration());
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PrepareEnrollments();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        PrepareEnrollments();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void PrepareEnrollments()
    {
        if (ChangeTracker.Entries().Any(x => (x.State is EntityState.Modified or EntityState.Deleted) &&
            (x.Entity is StudentImportBatch or StudentImportBatchItem)))
            throw new InvalidOperationException("Import history is append-only.");
        if (ChangeTracker.Entries().Any(x => (x.State is EntityState.Modified or EntityState.Deleted) &&
            (x.Entity is PortionSettlement or SettlementStudent or SettlementDecision or PortionAmendment or PortionAmendmentStudent or PortionAmendmentResolution or SettlementAcknowledgement or KitchenPreparationLock)))
            throw new InvalidOperationException("Settlement snapshots and amendments are append-only.");
        if (ChangeTracker.Entries().Any(x => (x.State is EntityState.Modified or EntityState.Deleted) &&
            (x.Entity is IngredientVersion or RecipeVersion or RecipeIngredient or NutrientReferenceRange
                or Supplier or SupplierRevision or IngredientSourceEntry or IngredientSourceEntryVersion
                or Menu or MenuVersion or MenuItem or MenuTransition or MenuNutritionSnapshot or IngredientEstimate)))
            throw new InvalidOperationException("Nutrient data and recipe versions are append-only; record a new version instead.");
        if (ChangeTracker.Entries().Any(x => (x.State is EntityState.Modified or EntityState.Deleted) && (x.Entity is CookingPreparation or ServingVersion or ServedDish or IngredientUse or SourceAllocation)))
            throw new InvalidOperationException("Serving history is append-only; record a new version instead.");
        if (ChangeTracker.Entries<MealCalendarAudit>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Calendar audit records are append-only.");
        if (ChangeTracker.Entries<MealRegistration>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Meal exceptions are append-only; record a new event instead.");
        if (ChangeTracker.Entries<ServingPhotoReview>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Serving photo review history is append-only.");
        if (ChangeTracker.Entries().Any(x => (x.State is EntityState.Modified or EntityState.Deleted) &&
            (x.Entity is MonthlyReportDraftVersion or MonthlyReportDraftEvent or MonthlyReportApproval or MonthlyReportRecomputation)))
            throw new InvalidOperationException("Monthly report draft history is append-only.");
        if (ChangeTracker.Entries<ServingPhoto>().Any(x => x.State == EntityState.Deleted))
            throw new InvalidOperationException("Serving photos cannot be deleted.");
        if (ChangeTracker.Entries<ServingPhoto>().Any(x => x.State == EntityState.Modified &&
            string.Equals(x.OriginalValues.GetValue<string>(nameof(ServingPhoto.ReviewState)), "APPROVED", StringComparison.Ordinal)))
            throw new InvalidOperationException("Approved serving photos are immutable.");
        // Also covers seed/test creation through the DbContext, not just the HTTP endpoint.
        var added = ChangeTracker.Entries<Student>().Where(x => x.State == EntityState.Added).Select(x => x.Entity).ToList();
        var now = _clock.GetUtcNow();
        foreach (var student in added.Where(x => x.IsActive && x.Enrollments.Count == 0))
            Enrollments.Add(new Enrollment
            {
                Student = student,
                ClassId = student.ClassId == Guid.Empty ? student.Class.Id : student.ClassId,
                StartDate = SchoolTime.Today(now),
                RecordedAt = now
            });
    }
}
