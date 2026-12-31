using MealTrace.Application;
using MealTrace.Infrastructure;
using MealTrace.Infrastructure.Persistence;
using MealTrace.Infrastructure.Identity;
using MealTrace.Api.Features;

using Microsoft.OpenApi.Models;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
MonthlyReportPdfExport.EnsureFontResolver();
if (builder.Environment.IsDevelopment())
{
    var configuredConnectionString = builder.Configuration.GetConnectionString("MealTrace");
    var configuredSeedEnabled = builder.Configuration["Seed:Enabled"];
    builder.Configuration.AddJsonFile("appsettings.Development.local.json", optional: true, reloadOnChange: false);
    // Keep per-machine database selection and the migration guard ahead of the
    // ignored local file, so an old localhost setting cannot shadow User Secrets.
    var protectedDevelopmentSettings = new Dictionary<string, string?>();
    if (configuredConnectionString is not null)
        protectedDevelopmentSettings["ConnectionStrings:MealTrace"] = configuredConnectionString;
    if (configuredSeedEnabled is not null)
        protectedDevelopmentSettings["Seed:Enabled"] = configuredSeedEnabled;
    builder.Configuration.AddInMemoryCollection(protectedDevelopmentSettings);
    builder.Configuration.AddEnvironmentVariables();
    builder.Configuration.AddCommandLine(args);
}
var connectionString = builder.Configuration.GetConnectionString("MealTrace")
    ?? throw new InvalidOperationException("ConnectionStrings:MealTrace is required.");
var jwtKeyText = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Jwt:Key is required in User Secrets or environment variables.");
byte[] jwtKey;
try { jwtKey = Convert.FromBase64String(jwtKeyText); }
catch (FormatException) { throw new InvalidOperationException("Jwt:Key must be a Base64-encoded random key."); }
if (jwtKey.Length < 32) throw new InvalidOperationException("Jwt:Key must contain at least 32 random bytes.");
var useMockParentSignupOtp = builder.Environment.IsDevelopment() &&
    string.Equals(builder.Configuration["Authentication:ParentRegistration:OtpMode"], "Mock", StringComparison.OrdinalIgnoreCase);
builder.Services.AddApplication(useMockParentSignupOtp);
builder.Services.AddScoped<MealTrace.Application.Abstractions.ICurrentActor, MealTrace.Api.Authentication.HttpCurrentActor>();
builder.Services.AddInfrastructure(connectionString, builder.Environment.IsDevelopment());
builder.Services.AddPhotoStorage(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddNotifications(builder.Configuration);
builder.Services.AddMealTraceAuthentication(builder.Configuration, jwtKey);
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("registrationOtp", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
    options.AddPolicy("parentLinks", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
    options.AddPolicy("register", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 12,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.OperationFilter<AuditOpenApiFilter>();
    options.OperationFilter<EvidenceOpenApiFilter>();
    options.OperationFilter<MonthlyReportOpenApiFilter>();
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "MealTrace API",
        Version = "v1"
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Dán access token từ POST /api/auth/login.",

    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [new OpenApiSecurityScheme
        {
            Reference = new OpenApiReference
            {
                Type = ReferenceType.SecurityScheme,
                Id = "Bearer"
            }
        }] = [],
    });
});
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy => policy
    .WithOrigins(builder.Configuration["Frontend:Origin"] ?? "http://localhost:5173")
    .AllowAnyHeader().AllowAnyMethod()));

builder.Services.AddHostedService<MealTrace.Api.Workers.MealSettlementWorker>();

var app = builder.Build();
if (app.Environment.IsDevelopment())
{
    if (args.Contains("--seed-wf0304-demo") || args.Contains("--seed-demo"))
    {
        await Wf0304DemoSeeder.SeedAsync(app.Services);
        return;
    }
    if (app.Configuration.GetValue("Seed:Enabled", true))
        await DevelopmentSeeder.SeedAsync(app.Services);
    if (args.Contains("--seed-only")) return;
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseRouting();
app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuditErrors();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/api/health", () => Results.Ok(new MealTrace.Application.Dtos.Common.HealthResponse("ok", "MealTrace API"))).Produces<MealTrace.Application.Dtos.Common.HealthResponse>();
app.MapAuthEndpoints();
app.MapAccountEndpoints();
app.MapNotificationEndpoints();
app.MapMealEndpoints();
app.MapReportDraftEndpoints();
app.MapMonthlyReportDiscoveryEndpoints();
app.MapMonthlyReportReadEndpoints();
app.MapWorkflowEndpoints();
app.MapTeacherAttendanceEndpoints();
app.MapMealExceptionEndpoints();
app.MapMealCalendarEndpoints();
app.MapPortionAmendmentEndpoints();
app.MapStudentAdministrationEndpoints();
app.MapParentLinkEndpoints();
app.MapStudentImportEndpoints();
app.MapKitchenEndpoints();
app.MapEvidenceEndpoints();
app.MapFoodSampleEndpoints();
app.MapAuditEndpoints();
app.Run();

public partial class Program;
