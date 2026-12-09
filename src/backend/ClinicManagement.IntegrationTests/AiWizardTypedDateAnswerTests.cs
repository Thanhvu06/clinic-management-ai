using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.Doctors.DTOs;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

/// <summary>The widget starts the wizard with the typed sentence; "now" is Sunday 18/10/2026 01:00 in Vietnam.</summary>
[Collection(AiPhase12AcceptanceCollection.Name)]
public class AiWizardTypedDateAnswerTests : IntegrationTestBase, IClassFixture<TypedWizardFactory>
{
    private const string Url = "/api/v1/ai/booking-wizard";
    private readonly TypedWizardFactory _typed;
    private readonly string _session = $"typed_date_{Guid.NewGuid():N}";

    public AiWizardTypedDateAnswerTests(TypedWizardFactory factory) : base(factory)
    {
        _typed = factory;
        factory.Clock.UtcNow = new DateTime(2026, 10, 17, 18, 0, 0, DateTimeKind.Utc);
        factory.Slots.Clear();
        factory.MockAiProvider.Invocations.Clear();
        foreach (var (day, hour) in new[] { (19, 9), (19, 14), (22, 9), (22, 15) })
            factory.Slots.Add(new AvailableSlotDto { SlotId = factory.Slots.Count + 91000, DoctorId = DoctorEntityId,
                SlotDate = new DateOnly(2026, 10, day), StartTime = new TimeOnly(hour, 0), EndTime = new TimeOnly(hour, 30) });
    }

    [Theory]
    [InlineData("đặt lịch ngày 30/02", "30/02 không tồn tại")]
    [InlineData("đặt lịch hôm qua", "17/10/2026 đã qua")]
    [InlineData("đặt lịch ngày 20/11/2026", "14 ngày tới")]
    public async Task Typed_start_reports_invalid_past_and_far_days(string typed, string notice)
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var start = await StepAsync(patient, new { sessionId = _session, step = "start", typedMessage = typed });
        Assert.Equal("specialty", start.Step);
        Assert.Contains(notice, start.Message);
    }

    [Fact]
    public async Task Typed_weekday_is_preselected_on_the_day_step()
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var start = await StepAsync(patient, new { sessionId = _session, step = "start", typedMessage = "đặt lịch thứ 5" });
        var day = await ToDayStepAsync(patient, start);
        Assert.Contains("Đã chọn sẵn ngày 22/10/2026", day.Message);
    }

    [Fact]
    public async Task Part_of_day_on_the_specialty_step_is_kept_for_the_day_step()
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var start = await StepAsync(patient, new { sessionId = _session, step = "start" });
        var answered = await StepAsync(patient, new { sessionId = _session, step = "text", optionToken = start.TextToken, text = "buổi chiều" });
        Assert.Equal("specialty", answered.Step);
        Assert.False(answered.RouteToChat);
        Assert.Contains("buổi chiều", answered.Message);
        var day = await ToDayStepAsync(patient, answered);
        Assert.Contains("buổi chiều", day.Message);
    }

    [Fact]
    public async Task Any_doctor_on_the_doctor_step_opens_the_any_doctor_day_list()
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var start = await StepAsync(patient, new { sessionId = _session, step = "start" });
        var doctors = await StepAsync(patient, new { sessionId = _session, step = "pick", optionToken = await SpecialtyTokenAsync(start) });
        var day = await StepAsync(patient, new { sessionId = _session, step = "text", optionToken = doctors.TextToken, text = "bác sĩ nào cũng được" });
        Assert.Equal("day", day.Step);
        Assert.Contains(day.Options, option => option.Label == "19/10/2026");
    }

    [Fact]
    public async Task Any_specialty_on_the_specialty_step_picks_general_medicine()
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var start = await StepAsync(patient, new { sessionId = _session, step = "start" });
        var doctors = await StepAsync(patient, new { sessionId = _session, step = "text", optionToken = start.TextToken, text = "khoa nào cũng được" });
        Assert.Equal("doctor", doctors.Step);
        Assert.Equal("Nội tổng quát", doctors.Summary!.SpecialtyName);
    }

    private async Task<AiBookingWizardResponseDto> ToDayStepAsync(HttpClient patient, AiBookingWizardResponseDto start)
    {
        using var scope = Factory.Services.CreateScope();
        var doctor = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Where(user => user.Id == DoctorId).Select(user => user.FullName).SingleAsync();
        var doctors = await StepAsync(patient, new { sessionId = _session, step = "pick", optionToken = await SpecialtyTokenAsync(start) });
        var day = await StepAsync(patient, new { sessionId = _session, step = "pick", optionToken = doctors.Options.Single(option => option.Label == doctor).Token });
        Assert.Equal("day", day.Step);
        return day;
    }

    private async Task<string> SpecialtyTokenAsync(AiBookingWizardResponseDto start)
    {
        using var scope = Factory.Services.CreateScope();
        var specialty = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Specialties.FindAsync(SpecialtyEntityId))!.Name;
        return start.Options.Single(option => option.Label == specialty).Token;
    }

    private async Task<AiBookingWizardResponseDto> StepAsync(HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync(Url, body);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var result = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data")
            .Deserialize<AiBookingWizardResponseDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.False(result.ProviderWasCalled);
        return result;
    }
}
