using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Knowledge;
using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.AI.Unanswered;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Schedules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class AiFollowUpContextTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Patient_specialty_follow_up_reuses_the_fee_topic()
    {
        var chat = await PatientChat.StartAsync(this);
        await chat.SendAsync("Khám nội tổng quát hết bao nhiêu tiền vậy?");
        var reply = await chat.SendAsync("Còn khoa da liễu thì sao?");

        Assert.Equal("PricingInquiryResolved", reply.GetProperty("dialogueOutcome").GetString());
        Assert.Contains("Chi phí khám chuyên khoa **Da liễu**", Message(reply));
        Assert.Contains("200.000", Message(reply));
    }

    [Fact]
    public async Task Patient_khoa_do_refers_to_the_single_suggested_specialty()
    {
        var chat = await PatientChat.StartAsync(this);
        var suggestion = await chat.SendAsync("Da tay tôi nổi mẩn đỏ và ngứa mấy hôm nay");
        var specialty = Assert.Single(suggestion.GetProperty("specialtySuggestions").EnumerateArray()).GetProperty("specialtyName").GetString();
        var reply = await chat.SendAsync("Khoa đó phí khám bao nhiêu?");

        Assert.Contains($"Chi phí khám chuyên khoa **{specialty}**", Message(reply));
    }

    [Fact]
    public async Task Patient_follow_up_does_not_stick_after_a_topic_change()
    {
        var chat = await PatientChat.StartAsync(this);
        await chat.SendAsync("Phí khám nhi khoa là bao nhiêu?");
        await chat.SendAsync("Phòng khám làm việc tới mấy giờ?");
        var reply = await chat.SendAsync("Còn khoa da liễu thì sao?");

        Assert.DoesNotContain("Chi phí khám chuyên khoa", Message(reply));
    }

    [Fact]
    public async Task Patient_follow_up_is_forgotten_when_the_conversation_is_cleared()
    {
        var chat = await PatientChat.StartAsync(this);
        await chat.SendAsync("Khám tai mũi họng giá bao nhiêu?");
        chat.ClearHistory();
        var reply = await chat.SendAsync("Còn khoa da liễu thì sao?");

        Assert.DoesNotContain("Chi phí khám chuyên khoa", Message(reply));
    }

    [Fact]
    public async Task Emergency_in_the_middle_of_a_conversation_wins_and_resets_the_topic()
    {
        var chat = await PatientChat.StartAsync(this);
        await chat.SendAsync("Khám nội tổng quát bao nhiêu tiền?");
        var emergency = await chat.SendAsync("Còn tôi đang đau thắt ngực dữ dội, khó thở thì sao?");
        Assert.Equal("EMERGENCY", emergency.GetProperty("urgency").GetString());
        Assert.DoesNotContain("Chi phí khám", Message(emergency));

        var after = await chat.SendAsync("Còn khoa da liễu thì sao?");
        Assert.DoesNotContain("Chi phí khám chuyên khoa", Message(after));
    }

    [Fact]
    public async Task Patient_appointment_follow_up_names_the_doctor_of_the_earliest_listed_appointment()
    {
        await SeedUpcomingAppointmentsAsync();
        var chat = await PatientChat.StartAsync(this);
        var list = await chat.SendAsync("Cho tôi xem các lịch khám sắp tới của tôi");
        var items = list.GetProperty("toolResults").EnumerateArray()
            .Single(r => r.GetProperty("resultType").GetString() == "appointments")
            .GetProperty("data").GetProperty("items").EnumerateArray().ToList();
        Assert.NotEmpty(items);
        foreach (var field in new[] { "appointmentDate", "startTime", "specialtyName", "doctorName", "status", "appointmentCode" })
            Assert.True(items[0].TryGetProperty(field, out _), field);

        var reply = await chat.SendAsync("Lịch đó do bác sĩ nào khám vậy?");
        Assert.Equal("FollowUpAppointmentResolved", reply.GetProperty("dialogueOutcome").GetString());
        Assert.Contains($"**{items[0].GetProperty("appointmentCode").GetString()}**", Message(reply));
        Assert.Contains($"bác sĩ **{items[0].GetProperty("doctorName").GetString()}** khám", Message(reply));
        Assert.Contains(reply.GetProperty("actions").EnumerateArray(), a => a.GetProperty("type").GetString() == "OpenAppointmentDetail");
    }

    [Fact]
    public async Task Out_of_scope_question_lists_what_the_assistant_can_do_and_is_logged_as_unsupported()
    {
        var chat = await PatientChat.StartAsync(this);
        var reply = await chat.SendAsync("Thời tiết cuối tuần này ở Thủ Đức ra sao?");

        Assert.Contains("ngoài phạm vi hỗ trợ", Message(reply));
        Assert.Contains("Đặt, đổi hoặc hủy lịch khám", Message(reply));
        var actions = reply.GetProperty("actions").EnumerateArray().Select(a => a.GetProperty("type").GetString()).ToList();
        Assert.Contains("StartBooking", actions);
        Assert.Contains("ViewMyAppointments", actions);

        using var scope = Factory.Services.CreateScope();
        var row = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AiUnansweredQuestions.AsNoTracking()
            .SingleAsync(r => r.MaskedQuestion == "Thời tiết cuối tuần này ở Thủ Đức ra sao?");
        Assert.Equal(AiUnansweredOutcomes.Unsupported, row.Outcome);
        Assert.Equal("Không hỗ trợ", AiUnansweredOutcomes.Label(row.Outcome));
    }

    [Theory]
    [InlineData("Phòng khám mở cửa từ mấy giờ đến mấy giờ?")]
    [InlineData("Bên mình làm việc tới mấy giờ vậy?")]
    [InlineData("Phòng khám có nghỉ trưa không?")]
    public async Task Opening_hours_in_chat_match_the_public_location_hours_including_the_lunch_break(string question)
    {
        string expected;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var code = await db.Facilities.AsNoTracking().Where(f => f.IsActive).OrderBy(f => f.Id).Select(f => f.Code).FirstAsync();
            var stored = await db.ClinicLocations.AsNoTracking().Where(l => l.IsActive && l.Code == code).Select(l => l.OpeningHours).FirstOrDefaultAsync();
            expected = ClinicOpeningHoursText.For(stored, db.OperatingHours);
        }
        var chat = await PatientChat.StartAsync(this);
        var reply = await chat.SendAsync(question);

        Assert.Contains(expected, Message(reply));
    }

    [Fact]
    public void Shift_text_shows_each_shift_so_the_lunch_break_is_visible()
    {
        var text = ClinicOpeningHoursText.Shifts(new TwoShiftPolicy());
        Assert.Equal("Thứ 2 – Thứ 6: 08:00–11:30, 13:30–17:00 · Thứ 7: 08:00–11:30 · Chủ nhật nghỉ", text);
        Assert.Equal("Mở cửa riêng", ClinicOpeningHoursText.For("Mở cửa riêng", new TwoShiftPolicy()));
    }

    [Fact]
    public async Task Missing_information_answers_are_reported_as_their_own_type()
    {
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().UtcNow;
            db.AiUnansweredQuestions.AddRange(
                Unanswered("Có chỗ gửi xe đạp điện nubecula không?", now, AiUnansweredOutcomes.MissingInfo),
                Unanswered("có chỗ gửi xe đạp điện nubecula không", now.AddMinutes(-3), AiUnansweredOutcomes.MissingInfo));
            await db.SaveChangesAsync();
        }
        var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var report = JsonDocument.Parse(await admin.GetStringAsync("/api/v1/admin/ai-unanswered?outcome=MissingInfo")).RootElement.GetProperty("data");
        Assert.True(report.GetProperty("missingInfo").GetInt32() >= 2);
        var group = report.GetProperty("groups").EnumerateArray().Single(g => g.GetProperty("question").GetString()!.Contains("nubecula"));
        Assert.Equal(["MissingInfo"], group.GetProperty("outcomes").EnumerateArray().Select(o => o.GetString()));

        var csv = await admin.GetStringAsync("/api/v1/admin/ai-unanswered/export?outcome=MissingInfo");
        Assert.Contains("Có chỗ gửi xe đạp điện nubecula không?,2,Thiếu thông tin,Bệnh nhân,", csv);

        var copilot = await CopilotTurnAsync(admin, $"sess_{Guid.NewGuid():N}", "Tuần này bot không trả lời được những câu nào?");
        Assert.Contains("Thiếu thông tin", Message(copilot));
    }

    [Theory]
    [InlineData("Tài liệu hiện không đề cập đến việc mang thú cưng vào khu khám.", true)]
    [InlineData("Hệ thống chưa có thông tin về dịch vụ này, bạn vui lòng liên hệ lễ tân.", true)]
    [InlineData("Bạn nên đến trước giờ hẹn 15 phút để làm thủ tục tiếp đón.", false)]
    public async Task Knowledge_answers_that_say_there_is_no_information_are_marked_missing_info(string answer, bool missing)
    {
        using var scope = Factory.Services.CreateScope();
        var service = ActivatorUtilities.CreateInstance<AiSpecialtyService>(scope.ServiceProvider, (IClinicKnowledgeAnswerer)new FixedAnswerer(answer));

        var response = await service.ChatAsync(new AiChatRequestDto { Message = "Cần chuẩn bị gì trước khi đến khám lần đầu?" });

        Assert.StartsWith("Knowledge", response.DialogueOutcome);
        Assert.Equal(missing ? AiUnansweredOutcomes.MissingInfo : null, AiUnansweredClassifier.ForPatient(response));
    }

    private sealed class FixedAnswerer(string text) : IClinicKnowledgeAnswerer
    {
        public Task<KnowledgeAnswer?> AnswerAsync(string question, CancellationToken ct = default) =>
            Task.FromResult<KnowledgeAnswer?>(new KnowledgeAnswer(text, [], true, true));
    }

    private sealed class TwoShiftPolicy : IClinicOperatingHoursPolicy
    {
        public bool IsTwentyFourSeven => false;
        public string DisplayText => "Giờ hành chính";
        public IReadOnlyList<(TimeOnly Start, TimeOnly End)> GetSeedShifts(DateOnly date) => date.DayOfWeek switch
        {
            DayOfWeek.Sunday => [],
            DayOfWeek.Saturday => [(new(8, 0), new(11, 30))],
            _ => [(new(8, 0), new(11, 30)), (new(13, 30), new(17, 0))]
        };
        public bool IsOpen(DateOnly date) => date.DayOfWeek != DayOfWeek.Sunday;
    }

    private async Task SeedUpcomingAppointmentsAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().VietnamToday;
        var facility = await CopilotWaveBTestData.FacilityAsync(db);
        foreach (var (days, hour) in new[] { (9, 10), (12, 9) })
            await CopilotWaveBTestData.AppointmentAsync(db, facility, Patient1EntityId, today.AddDays(days), new TimeOnly(hour, 0),
                AppointmentStatus.Confirmed, DoctorEntityId, SpecialtyEntityId);
    }

    private static AiUnansweredQuestion Unanswered(string question, DateTime at, string outcome) => new()
    {
        OccurredAtUtc = at, Channel = AiUnansweredChannels.PatientChat, Role = "Patient", Outcome = outcome,
        IntentGroup = AiUnansweredClassifier.IntentGroup(question), MaskedQuestion = question, Fingerprint = AiUnansweredClassifier.Fingerprint(question)
    };

    internal static async Task<JsonElement> CopilotTurnAsync(HttpClient client, string sessionId, string message)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ai/copilot/chat", new { message, sessionId, isTypedInput = true });
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, raw);
        return JsonDocument.Parse(raw).RootElement.GetProperty("data").Clone();
    }

    private static string Message(JsonElement reply) => reply.GetProperty("message").GetString()!;

    private sealed class PatientChat
    {
        private readonly HttpClient _client;
        private readonly List<object> _context = [];
        private string _sessionId = $"sess_{Guid.NewGuid():N}";

        private PatientChat(HttpClient client) => _client = client;

        public static async Task<PatientChat> StartAsync(AiFollowUpContextTests test) =>
            new(await test.CreateAuthenticatedClientAsync("pat1@test.com"));

        public void ClearHistory() => _context.Clear();

        public async Task<JsonElement> SendAsync(string message)
        {
            var response = await _client.PostAsJsonAsync("/api/v1/ai/chat", new { message, sessionId = _sessionId, context = _context.TakeLast(8) });
            var raw = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, raw);
            var data = JsonDocument.Parse(raw).RootElement.GetProperty("data").Clone();
            if (data.TryGetProperty("sessionId", out var session) && session.GetString() is { Length: > 0 } id) _sessionId = id;
            _context.Add(new { role = "user", content = message });
            _context.Add(new { role = "model", content = Message(data) });
            return data;
        }
    }
}
