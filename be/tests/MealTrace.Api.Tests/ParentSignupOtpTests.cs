using System.Net;
using System.Net.Http.Json;
using MealTrace.Application.Abstractions.Notifications;
using MealTrace.Application.Dtos.Auth;
using MealTrace.Application.Features.Auth;
using MealTrace.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MealTrace.Api.Tests.AuthenticationTests;
using static MealTrace.Api.Tests.ParentSignupTests;

namespace MealTrace.Api.Tests;

public sealed class ParentSignupOtpTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task MissingOtpCannotCreateParent()
    {
        using var factory = new AuthTestFactory();
        await factory.SeedUsersAsync();
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register", new { fullName = "Phụ huynh", phoneNumber = "0901234567", password = $"Aa1!{Guid.NewGuid():N}" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<MealTraceDbContext>().Users.CountAsync());
    }

    [Fact]
    public async Task ResendInvalidatesOldCodeAndVerifiedSignupConsumesNewCode()
    {
        var clock = new Clock(); var sender = new RecordingOtpSender();
        using var factory = new AuthTestFactory(clock: clock, otpSender: sender);
        await factory.SeedUsersAsync(); using var client = factory.CreateClient();
        var old = await SignupInputAsync(client, factory);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/auth/register/otp", new { old.PhoneNumber })).StatusCode);
        clock.Now += TimeSpan.FromSeconds(61);
        var fresh = await SignupInputAsync(client, factory);
        Assert.NotEqual(old.ChallengeId, fresh.ChallengeId);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register", old)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/register", fresh)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/auth/register", fresh)).StatusCode);
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
        var otp = await db.ParentSignupOtps.SingleAsync();
        Assert.True(otp.Used); Assert.Empty(otp.CodeHash);
        Assert.True((await db.Users.SingleAsync(x => x.PhoneNumber == old.PhoneNumber)).PhoneNumberConfirmed);
    }

    [Fact]
    public async Task DevelopmentMockOtpAllowsAnyValidPhoneAndSixDigitCodeWithoutSending()
    {
        var sender = new RecordingOtpSender();
        using var factory = new AuthTestFactory(otpSender: sender, mockOtp: true);
        await factory.SeedUsersAsync();
        using var client = factory.CreateClient();

        var otpResponse = await client.PostAsJsonAsync("/api/auth/register/otp", new { phoneNumber = "0905555555" });
        Assert.Equal(HttpStatusCode.OK, otpResponse.StatusCode);
        var challenge = await otpResponse.Content.ReadFromJsonAsync<ParentOtpResponse>();
        Assert.NotNull(challenge);
        Assert.Contains("giả lập", challenge.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, sender.Calls);

        var password = $"Aa1!{Guid.NewGuid():N}";
        var registration = new RegisterParentRequest("Phụ huynh demo", "0905555555", password, challenge.ChallengeId, "000000");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/register", registration)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/auth/register", registration)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/login", new { identifier = registration.PhoneNumber, password })).StatusCode);
        Assert.Equal(0, sender.Calls);

        using var scope = factory.Services.CreateScope();
        var account = await scope.ServiceProvider.GetRequiredService<MealTraceDbContext>().Users.SingleAsync(x => x.PhoneNumber == registration.PhoneNumber);
        Assert.False(account.PhoneNumberConfirmed);
        var savedChallenge = await scope.ServiceProvider.GetRequiredService<MealTraceDbContext>().ParentSignupOtps.SingleAsync();
        Assert.True(savedChallenge.Used);
        Assert.Empty(savedChallenge.CodeHash);
    }

    [Fact]
    public async Task DevelopmentMockOtpStillEnforcesChallengeExpiry()
    {
        var clock = new Clock();
        var sender = new RecordingOtpSender();
        using var factory = new AuthTestFactory(clock: clock, otpSender: sender, mockOtp: true);
        await factory.SeedUsersAsync();
        using var client = factory.CreateClient();

        var challengeResponse = await client.PostAsJsonAsync("/api/auth/register/otp", new { phoneNumber = "0905555555" });
        var challenge = await challengeResponse.Content.ReadFromJsonAsync<ParentOtpResponse>();
        Assert.NotNull(challenge);
        clock.Now += TimeSpan.FromMinutes(5);

        var registration = new RegisterParentRequest("Phụ huynh demo", "0905555555", $"Aa1!{Guid.NewGuid():N}", challenge.ChallengeId, "000000");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register", registration)).StatusCode);
        Assert.Equal(0, sender.Calls);
        using var scope = factory.Services.CreateScope();
        Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<MealTraceDbContext>().Users.CountAsync());
    }

    [Fact]
    public async Task DevelopmentMockOtpStillEnforcesHourlyPhoneLimit()
    {
        var clock = new Clock();
        var sender = new RecordingOtpSender();
        using var factory = new AuthTestFactory(clock: clock, otpSender: sender, mockOtp: true);
        await factory.SeedUsersAsync();

        for (var attempt = 0; attempt < 6; attempt++)
        {
            using var scope = factory.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<ParentSignupOtpService>();
            var result = await service.RequestAsync(new("0905555555"));
            Assert.Equal(attempt < 5, result.IsSuccess);
            clock.Now += TimeSpan.FromSeconds(61);
        }

        Assert.Equal(0, sender.Calls);
    }

    [Fact]
    public async Task DevelopmentMockOtpStillEnforcesRequestRateLimit()
    {
        var sender = new RecordingOtpSender();
        using var factory = new AuthTestFactory(otpSender: sender, mockOtp: true);
        await factory.SeedUsersAsync();
        using var client = factory.CreateClient();

        for (var attempt = 0; attempt < 6; attempt++)
        {
            var phone = $"09055555{attempt:D2}";
            var response = await client.PostAsJsonAsync("/api/auth/register/otp", new { phoneNumber = phone });
            Assert.Equal(attempt < 5 ? HttpStatusCode.OK : HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        Assert.Equal(0, sender.Calls);
    }

    [Fact]
    public async Task MockOtpModeIsIgnoredOutsideDevelopment()
    {
        var sender = new RecordingOtpSender();
        using var factory = new AuthTestFactory(otpSender: sender, mockOtp: true, environment: "Production");
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register/otp", new { phoneNumber = "0905555555" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, sender.Calls);
    }

    [Fact]
    public async Task ExpiredOrDifferentPhoneCannotUseTheCode()
    {
        var clock = new Clock();
        using var factory = new AuthTestFactory(clock: clock, otpSender: new RecordingOtpSender());
        await factory.SeedUsersAsync(); using var client = factory.CreateClient();
        var input = await SignupInputAsync(client, factory);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register", input with { PhoneNumber = "0905555555" })).StatusCode);
        clock.Now += TimeSpan.FromMinutes(5);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register", input)).StatusCode);
        using var scope = factory.Services.CreateScope();
        Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<MealTraceDbContext>().Users.CountAsync());
    }

    [Fact]
    public async Task FiveWrongAttemptsLockTheChallengePersistently()
    {
        using var factory = new AuthTestFactory(otpSender: new RecordingOtpSender());
        await factory.SeedUsersAsync(); using var client = factory.CreateClient();
        var input = await SignupInputAsync(client, factory);
        using (var scope = factory.Services.CreateScope())
        {
            var otp = await scope.ServiceProvider.GetRequiredService<MealTraceDbContext>().ParentSignupOtps.SingleAsync();
            Assert.NotEqual(input.OtpCode, otp.CodeHash);
            Assert.Equal(64, otp.CodeHash.Length);
        }
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register", input with { OtpCode = input.OtpCode == "000000" ? "111111" : "000000" })).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MealTraceDbContext>();
            Assert.Equal(5, (await db.ParentSignupOtps.SingleAsync()).FailedAttempts);
            Assert.False((await scope.ServiceProvider.GetRequiredService<AuthService>().RegisterParentAsync(input)).IsSuccess);
            Assert.Equal(2, await db.Users.CountAsync());
        }
    }

    [Theory]
    [InlineData(NotificationOutcome.Failed, HttpStatusCode.BadRequest)]
    [InlineData(NotificationOutcome.Unknown, HttpStatusCode.OK)]
    [InlineData(NotificationOutcome.Disabled, HttpStatusCode.BadRequest)]
    public async Task SendFailureNeverCreatesAccountAndUnknownDoesNotResend(NotificationOutcome outcome, HttpStatusCode expected)
    {
        var sender = new RecordingOtpSender { Outcome = outcome };
        using var factory = new AuthTestFactory(otpSender: sender);
        await factory.SeedUsersAsync(); using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register/otp", new { phoneNumber = "0901234567" });
        Assert.Equal(expected, response.StatusCode);
        var publicBody = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(sender.LastCode!, publicBody);
        Assert.DoesNotContain("sandbox", publicBody);
        Assert.DoesNotContain("tester", publicBody);
        Assert.Equal(1, sender.Calls);
        using var scope = factory.Services.CreateScope();
        Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<MealTraceDbContext>().Users.CountAsync());
    }

    [Fact]
    public async Task UnavailableNumberStillCannotSendOtpAndDoesNotExposeSetupDetails()
    {
        var sender = new RecordingOtpSender();
        using var factory = new AuthTestFactory(otpSender: sender);
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register/otp", new { phoneNumber = "0907654321" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("sandbox", body);
        Assert.DoesNotContain("tester", body);
        Assert.DoesNotContain("Twilio", body);
        Assert.DoesNotContain("Vonage", body);
        Assert.Equal(0, sender.Calls);
    }

    [Fact]
    public async Task HourlyPhoneLimitSurvivesNewRequestsAndScopes()
    {
        var clock = new Clock(); var sender = new RecordingOtpSender();
        using var factory = new AuthTestFactory(clock: clock, otpSender: sender);
        await factory.SeedUsersAsync();
        for (var i = 0; i < 6; i++)
        {
            using var scope = factory.Services.CreateScope();
            var result = await scope.ServiceProvider.GetRequiredService<ParentSignupOtpService>().RequestAsync(new("0901234567"));
            Assert.Equal(i < 5, result.IsSuccess);
            clock.Now += TimeSpan.FromSeconds(61);
        }
        Assert.Equal(5, sender.Calls);
    }
}
