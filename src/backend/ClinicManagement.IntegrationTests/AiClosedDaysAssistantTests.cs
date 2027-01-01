using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

public class AiClosedDaysAssistantTests
{
    // Fixed clock: 2026-12-28 09:00 VN (Monday) -> 01/01/2027 is 4 days away!
    private static readonly DateTime FixedUtc = new(2026, 12, 28, 2, 0, 0, DateTimeKind.Utc);

    private static async Task<HttpClient> PatientClientAsync(FixedSeedWebApplicationFactory factory)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = "patient@cliniccare.local", password = "Demo@12345" });
        login.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var token = doc.RootElement.GetProperty("data").GetProperty("accessToken").GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<JsonElement> AskChatAsync(HttpClient client, string message, string sessionId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ai/chat", new { message, sessionId });
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Chat failed: {response.StatusCode} {raw}");
        return JsonDocument.Parse(raw).RootElement.GetProperty("data").Clone();
    }

    [Theory]
    [InlineData("mùng 1 tháng 1 có làm việc không")]
    [InlineData("mung 1 thang 1 co lam viec khong")]
    [InlineData("01/01 phòng khám có mở cửa không")]
    [InlineData("1/1 phong kham mo khong")]
    [InlineData("Tết Dương lịch phòng khám có làm việc không")]
    [InlineData("tet duong lich co mo cua khong")]
    public async Task Assistant_ConfiguredClosedDay_AnswersFromRealDatabaseWithoutCallingLlm(string prompt)
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var adminId = (await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local")).Id;
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = new DateOnly(2027, 1, 1),
            Reason = "Tết Dương lịch",
            CreatedByUserId = adminId,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        using var patient = await PatientClientAsync(factory);
        var data = await AskChatAsync(patient, prompt, $"sess_closed_q_{Guid.NewGuid():N}"[..24]);

        var reply = data.GetProperty("message").GetString() ?? "";
        Assert.Contains("01/01/2027", reply);
        Assert.Contains("Tết Dương lịch", reply);
        Assert.False(data.GetProperty("providerWasCalled").GetBoolean());
    }

    [Theory]
    [InlineData("30/4 phòng khám mở không")]
    [InlineData("30/4 phong kham mo khong")]
    [InlineData("ngày 30 tháng 4 có làm việc không")]
    public async Task Assistant_UnconfiguredHoliday_StatesRegularHoursAndAdvisesCallingClinic(string prompt)
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var facilityPhone = (await db.Facilities.AsNoTracking().Where(f => f.IsActive).OrderBy(f => f.Id).FirstAsync()).Phone!;

        using var patient = await PatientClientAsync(factory);
        var data = await AskChatAsync(patient, prompt, $"sess_unconf_{Guid.NewGuid():N}"[..24]);

        var reply = data.GetProperty("message").GetString() ?? "";
        Assert.Contains("30/04/2027", reply);
        Assert.Contains("08:00", reply);
        Assert.Contains(facilityPhone, reply);
        Assert.False(data.GetProperty("providerWasCalled").GetBoolean());
    }

    [Theory]
    [InlineData("mùng 1 Tết phòng khám có mở không")]
    [InlineData("mung 1 tet phong kham co lam viec khong")]
    [InlineData("Tết Nguyên đán có khám không")]
    [InlineData("gio to hung vuong phong kham co nghi khong")]
    public async Task Assistant_LunarHoliday_DoesNotConvertDate_ListsEnteredClosedDaysAndAdvisesCalling(string prompt)
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var adminId = (await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local")).Id;
        var facilityPhone = (await db.Facilities.AsNoTracking().Where(f => f.IsActive).OrderBy(f => f.Id).FirstAsync()).Phone!;
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = new DateOnly(2027, 1, 1),
            Reason = "Tết Dương lịch",
            CreatedByUserId = adminId,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        using var patient = await PatientClientAsync(factory);
        var data = await AskChatAsync(patient, prompt, $"sess_lunar_{Guid.NewGuid():N}"[..24]);

        var reply = data.GetProperty("message").GetString() ?? "";
        Assert.Contains("lịch âm", reply);
        Assert.Contains("01/01/2027", reply);
        Assert.Contains("Tết Dương lịch", reply);
        Assert.Contains(facilityPhone, reply);
        Assert.False(data.GetProperty("providerWasCalled").GetBoolean());
    }

    [Fact]
    public async Task Assistant_EmergencyMentioningHoliday_StillTriggersSafetyGateFirst()
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);

        using var patient = await PatientClientAsync(factory);
        var data = await AskChatAsync(patient, "Mùng 1 tháng 1 tôi bị đau ngực dữ dội khó thở phòng khám có mở không", "sess_emerg_holiday_01");

        Assert.Equal("EMERGENCY", data.GetProperty("urgency").GetString());
        var reply = data.GetProperty("message").GetString() ?? "";
        Assert.Contains("115", reply);
    }

    [Fact]
    public async Task ChatBooking_TypingClosedDay_ShowsClosedReasonInsteadOfNoSlots()
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var adminId = (await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local")).Id;
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = new DateOnly(2027, 1, 1),
            Reason = "Tết Dương lịch",
            CreatedByUserId = adminId,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        using var patient = await PatientClientAsync(factory);
        var data = await AskChatAsync(patient, "Đặt lịch khám ngày 01/01/2027", "sess_chat_book_closed_01");

        var reply = data.GetProperty("message").GetString() ?? "";
        Assert.Contains("01/01/2027", reply);
        Assert.Contains("Tết Dương lịch", reply);
        Assert.DoesNotContain("không còn chỗ", reply);
        Assert.DoesNotContain("không còn lịch trống", reply);
    }
}
