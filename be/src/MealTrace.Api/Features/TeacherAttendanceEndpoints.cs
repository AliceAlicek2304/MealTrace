using MealTrace.Application.Dtos.Attendance;
using MealTrace.Application.Features.Attendance;
using MealTrace.Domain.Security;

namespace MealTrace.Api.Features;

public static class TeacherAttendanceEndpoints
{
    public static IEndpointRouteBuilder MapTeacherAttendanceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/teacher/attendance")
            .WithTags("Teacher attendance");

        group.MapGet("", async (Guid classId, DateOnly? date, CancellationToken cancellationToken, HttpContext http, TeacherAttendanceService service) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await service.GetAsync(classId, date, cancellationToken)).ToHttpResult();
            })
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.Teacher, RoleNames.Admin))
            .Produces<TeacherAttendanceResponse>(StatusCodes.Status200OK)
            .WithName("GetTeacherAttendance");

        group.MapPut("", async (SaveTeacherAttendanceRequest input, CancellationToken cancellationToken, HttpContext http, TeacherAttendanceService service) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await service.SaveAsync(input, cancellationToken)).ToHttpResult();
            })
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.Teacher))
            .Produces(StatusCodes.Status204NoContent)
            .WithName("SaveTeacherAttendance");

        return app;
    }
}
