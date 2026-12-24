using MealTrace.Application.Features.Workflow;
using MealTrace.Application.Features.Attendance;
using MealTrace.Application.Features.Students;
using MealTrace.Application.Features.Portions;
using MealTrace.Application.Features.Meals;
using MealTrace.Application.Features.Calendar;
using MealTrace.Application.Features.Auth;
using MealTrace.Application.Features.Accounts;
using MealTrace.Application.Abstractions.Kitchen;
using MealTrace.Application.Abstractions.Meals;
using MealTrace.Application.Features.Kitchen;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MealTrace.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, bool useMockParentSignupOtp = false)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new Features.Auth.ParentSignupOtpOptions(useMockParentSignupOtp));
        services.AddScoped<Features.Audit.AuditService>();
        services.AddScoped<MealTrace.Application.Features.Students.StudentImportService>();
        services.AddScoped<IIngredientService, IngredientService>();
        services.AddScoped<IRecipeService, RecipeService>();
        services.AddScoped<INutritionService, NutritionService>();
        services.AddScoped<ISupplierService, SupplierService>();
        services.AddScoped<IIngredientSourceService, IngredientSourceService>();
        services.AddScoped<IMenuService, MenuService>();
        services.AddScoped<IIngredientEstimateService, IngredientEstimateService>();
        services.AddScoped<INutritionReferenceService, NutritionReferenceService>();
        services.AddScoped<IKitchenSettlementService, KitchenSettlementService>();
        services.AddScoped<IServingService, ServingService>();
        services.AddScoped<AuthService>();
        services.AddScoped<ParentSignupOtpService>();
        services.AddScoped<AccountService>();
        services.AddScoped<Features.Notifications.NotificationService>();
        services.AddScoped<Features.Notifications.ParentRegistrationNotificationService>();
        services.AddSingleton<Features.Notifications.NotificationSendGate>();
        services.AddScoped<WorkflowService>();
        services.AddScoped<TeacherAttendanceService>();
        services.AddScoped<StudentAdministrationService>();
        services.AddScoped<ParentLinkService>();
        services.AddScoped<MealCalendarService>();
        services.AddScoped<MealExceptionService>();
        services.AddScoped<PortionAmendmentService>();
        services.AddScoped<MealService>();
        services.AddScoped<IEvidenceService, EvidenceService>();
        services.AddScoped<FoodSampleService>();
        services.AddScoped<Features.Reports.Draft.ReportDraftService>();
        services.AddScoped<Features.Reports.Draft.ActualUseProjectionService>();
        services.AddScoped<MealDecisionService>();
        services.AddScoped<PortionService>();
        return services;
    }
}
