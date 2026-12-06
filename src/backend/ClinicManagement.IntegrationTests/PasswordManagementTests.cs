using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using ClinicManagement.Api.Controllers;
using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Infrastructure.Identity;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

public class PasswordManagementTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string OldPassword = "Pass@123";
    private const string NewPassword = "NewPass@456";
    private const string ChangeUrl = "/api/v1/auth/change-password";

    [Theory]
    [InlineData(RoleNames.Patient)]
    [InlineData(RoleNames.Doctor)]
    [InlineData(RoleNames.Receptionist)]
    [InlineData(RoleNames.Admin)]
    [InlineData(RoleNames.Pharmacist)]
    [InlineData(RoleNames.LabSupervisor)]
    [InlineData(RoleNames.DiagnosticTechnician)]
    public async Task Every_role_can_change_password_and_other_sessions_are_revoked(string role)
    {
        var email = await CreateUserAsync(role);
        using var current = await LoginClientAsync(email, OldPassword);
        using var other = await LoginClientAsync(email, OldPassword);
        var since = DateTime.UtcNow.AddSeconds(-1);

        using var response = await current.PostAsJsonAsync(ChangeUrl, new { currentPassword = OldPassword, newPassword = NewPassword, confirmPassword = NewPassword });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var newToken = json.RootElement.GetProperty("data").GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(newToken));
        Assert.Equal(HttpStatusCode.Unauthorized, (await current.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.GetAsync("/api/v1/auth/me")).StatusCode);
        current.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newToken);
        Assert.Equal(HttpStatusCode.OK, (await current.GetAsync("/api/v1/auth/me")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, OldPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPassword)).StatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userId = (await db.Users.SingleAsync(u => u.Email == email)).Id;
        var audit = await db.SystemAuditLogs.AsNoTracking()
            .SingleAsync(l => l.Action == "ChangePassword" && l.EntityId == userId.ToString() && l.CreatedAt >= since);
        Assert.Equal(userId, audit.UserId);
        Assert.Equal("User", audit.EntityName);
        Assert.DoesNotContain(OldPassword, audit.Description);
        Assert.DoesNotContain(NewPassword, audit.Description);
    }

    [Fact]
    public async Task Wrong_current_password_is_rejected_with_code_and_keeps_the_session()
    {
        var email = await CreateUserAsync(RoleNames.Patient);
        using var client = await LoginClientAsync(email, OldPassword);

        using var response = await client.PostAsJsonAsync(ChangeUrl, new { currentPassword = "Wrong@999", newPassword = NewPassword, confirmPassword = NewPassword });

        await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, "INVALID_CURRENT_PASSWORD");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, OldPassword)).StatusCode);
    }

    [Theory]
    [InlineData("short1!", "short1!", "INVALID_NEW_PASSWORD")]
    [InlineData("alllowercase1!", "alllowercase1!", "INVALID_NEW_PASSWORD")]
    [InlineData("NoDigits!!", "NoDigits!!", "INVALID_NEW_PASSWORD")]
    [InlineData(OldPassword, OldPassword, "PASSWORD_UNCHANGED")]
    [InlineData(NewPassword, "Different@456", "PASSWORD_CONFIRMATION_MISMATCH")]
    public async Task New_password_must_follow_policy_differ_from_old_and_match_confirmation(string newPassword, string confirmPassword, string errorCode)
    {
        var email = await CreateUserAsync(RoleNames.Receptionist);
        using var client = await LoginClientAsync(email, OldPassword);

        using var response = await client.PostAsJsonAsync(ChangeUrl, new { currentPassword = OldPassword, newPassword, confirmPassword });

        await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, errorCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, OldPassword)).StatusCode);
    }

    [Fact]
    public async Task Change_password_requires_login_and_uses_auth_rate_limit()
    {
        using var anonymous = Factory.CreateClient();
        using var response = await anonymous.PostAsJsonAsync(ChangeUrl, new { currentPassword = OldPassword, newPassword = NewPassword, confirmPassword = NewPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var method = typeof(AuthController).GetMethod(nameof(AuthController.ChangePassword))!;
        Assert.Equal("AuthPolicy", method.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
    }

    [Fact]
    public async Task Admin_resets_password_revokes_target_sessions_and_writes_audit()
    {
        var email = await CreateUserAsync(RoleNames.Doctor);
        using var target = await LoginClientAsync(email, OldPassword);
        var targetId = await UserIdAsync(email);
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var since = DateTime.UtcNow.AddSeconds(-1);

        using var response = await admin.PostAsJsonAsync($"/api/v1/admin/users/{targetId}/reset-password", new { newPassword = NewPassword, confirmPassword = NewPassword });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await target.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, OldPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/auth/me")).StatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var audit = await db.SystemAuditLogs.AsNoTracking()
            .SingleAsync(l => l.Action == "AdminResetPassword" && l.EntityId == targetId.ToString() && l.CreatedAt >= since);
        Assert.Equal(AdminId, audit.UserId);
        Assert.Contains(email, audit.Description);
        Assert.DoesNotContain(NewPassword, audit.Description);
    }

    [Theory]
    [InlineData("rec@test.com")]
    [InlineData("doc@test.com")]
    [InlineData("pat1@test.com")]
    [InlineData("pharm@test.com")]
    public async Task Only_admin_can_reset_another_users_password(string actor)
    {
        var email = await CreateUserAsync(RoleNames.Patient);
        var targetId = await UserIdAsync(email);
        using var client = await CreateAuthenticatedClientAsync(actor);

        using var response = await client.PostAsJsonAsync($"/api/v1/admin/users/{targetId}/reset-password", new { newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, OldPassword)).StatusCode);
    }

    [Fact]
    public async Task Admin_cannot_reset_own_password_and_new_password_must_follow_policy()
    {
        var adminEmail = await CreateUserAsync(RoleNames.Admin);
        using var admin = await LoginClientAsync(adminEmail, OldPassword);
        var adminId = await UserIdAsync(adminEmail);

        using var self = await admin.PostAsJsonAsync($"/api/v1/admin/users/{adminId}/reset-password", new { newPassword = NewPassword });
        await AssertErrorAsync(self, HttpStatusCode.UnprocessableEntity, "CANNOT_RESET_OWN_PASSWORD");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/auth/me")).StatusCode);

        var targetEmail = await CreateUserAsync(RoleNames.Receptionist);
        var targetId = await UserIdAsync(targetEmail);
        using var weak = await admin.PostAsJsonAsync($"/api/v1/admin/users/{targetId}/reset-password", new { newPassword = "weakpass" });
        await AssertErrorAsync(weak, HttpStatusCode.UnprocessableEntity, "INVALID_NEW_PASSWORD");
        using var mismatch = await admin.PostAsJsonAsync($"/api/v1/admin/users/{targetId}/reset-password", new { newPassword = NewPassword, confirmPassword = "Other@456" });
        await AssertErrorAsync(mismatch, HttpStatusCode.UnprocessableEntity, "PASSWORD_CONFIRMATION_MISMATCH");
        using var missing = await admin.PostAsJsonAsync($"/api/v1/admin/users/{Guid.NewGuid()}/reset-password", new { newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(targetEmail, OldPassword)).StatusCode);
    }

    private async Task<string> CreateUserAsync(string role)
    {
        using var scope = Factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roleManager.RoleExistsAsync(role))
            await roleManager.CreateAsync(new IdentityRole<Guid>(role));
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var user = new ApplicationUser
        {
            UserName = $"pw-{suffix}@test.com", Email = $"pw-{suffix}@test.com", FullName = $"Người dùng {role}",
            PhoneNumber = "09" + Random.Shared.Next(10000000, 99999999), IsActive = true
        };
        var created = await userManager.CreateAsync(user, OldPassword);
        Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(e => e.Description)));
        Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
        return user.Email;
    }

    private async Task<Guid> UserIdAsync(string email)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.Users.SingleAsync(u => u.Email == email)).Id;
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        Factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = email, password });

    private async Task<HttpClient> LoginClientAsync(string email, string password)
    {
        using var login = await LoginAsync(email, password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var json = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", json.RootElement.GetProperty("data").GetProperty("accessToken").GetString());
        return client;
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.Equal(status, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal(errorCode, error?.ErrorCode);
        Assert.False(string.IsNullOrWhiteSpace(error?.Message));
    }
}
