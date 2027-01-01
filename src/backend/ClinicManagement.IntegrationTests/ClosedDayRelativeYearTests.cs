using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

public sealed class ClosedDayRelativeYearTests
{
    [Theory]
    [InlineData("30/4 năm nay có mở không", 2026)]
    [InlineData("30/4 nam nay co mo khong", 2026)]
    [InlineData("30/4 năm sau có mở không", 2027)]
    [InlineData("30/4 nam sau co mo khong", 2027)]
    [InlineData("30/4 năm tới có mở không", 2027)]
    [InlineData("30/4 nam toi co mo khong", 2027)]
    public async Task Relative_year_overrides_upcoming_date(string text, int year)
    {
        var now = new DateTime(2026, 12, 28, 2, 0, 0, DateTimeKind.Utc);
        using var factory = new FixedSeedWebApplicationFactory(now);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var admin = await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local");
        foreach (var y in new[] { 2026, 2027 })
            db.ClinicClosedDays.Add(new ClinicClosedDay
            {
                ClosedDate = new(y, 4, 30), Reason = "Ngày lễ", CreatedByUserId = admin.Id, CreatedAtUtc = now
            });
        await db.SaveChangesAsync();
        using var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { emailOrPhone = "patient@cliniccare.local", password = "Demo@12345" });
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("accessToken");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.GetString());
        var response = await client.PostAsJsonAsync("/api/v1/ai/chat", new { message = text, sessionId = "relative_year" });
        var data = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal($"Phòng khám nghỉ ngày 30/04/{year} (Ngày lễ).", data.GetProperty("message").GetString());
    }
}
