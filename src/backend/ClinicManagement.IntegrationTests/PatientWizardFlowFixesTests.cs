using ClinicManagement.Infrastructure.AI;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Application.Doctors.DTOs;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

/// <summary>Wizard start and step answers; "now" is Sunday 18/10/2026 01:00 in Vietnam, slots on 19/10 and 22/10.</summary>
[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class PatientWizardFlowFixesTests : IntegrationTestBase, IClassFixture<TypedWizardFactory>
{
    private const string Url = "/api/v1/ai/booking-wizard";

    public PatientWizardFlowFixesTests(TypedWizardFactory factory) : base(factory)
    {
        factory.Clock.UtcNow = new DateTime(2026, 10, 17, 18, 0, 0, DateTimeKind.Utc);
        factory.Slots.Clear();
        foreach (var (day, hour) in new[] { (19, 9), (19, 14), (22, 9), (22, 15) })
            factory.Slots.Add(new AvailableSlotDto { SlotId = factory.Slots.Count + 93000, DoctorId = DoctorEntityId,
                SlotDate = new DateOnly(2026, 10, day), StartTime = new TimeOnly(hour, 0), EndTime = new TimeOnly(hour, 30) });
    }

    [Theory]
    [InlineData("đặt lịch khám da liễu thứ 6 tuần sau", "da liễu thứ", "Da liễu")]
    [InlineData("dat lich kham da lieu thu 6 tuan sau", null, "Da liễu")]
    [InlineData("tôi muốn đặt lịch khám tim mạch ngày mai", null, "Tim mạch")]
    [InlineData("đặt lịch khám tai mũi họng chiều thứ 3", "tai mũi họng chiều", "Tai mũi họng")]
    [InlineData("đặt lịch khám nhi cho bé thứ 5", null, "Nhi khoa")]
    [InlineData("cho tôi hẹn khám cơ xương khớp sáng mai", null, "Cơ xương khớp")]
    [InlineData("dat lich kham noi tiet tuan sau", null, "Nội tiết")]
    [InlineData("đặt khám nhãn khoa thứ 2", null, "Nhãn khoa")]
    public async Task Specialty_named_in_the_typed_sentence_opens_on_its_doctor_step(string typed, string? hint, string specialty)
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var start = await StepAsync(patient, new { sessionId = Session(), step = "start", typedMessage = typed, hint });
        Assert.Equal("doctor", start.Step);
        Assert.Equal(specialty, start.Summary!.SpecialtyName);
    }

    [Theory]
    [InlineData("đặt lịch nhé được không nhỉ")]
    [InlineData("dat lich giup minh voi nhi")]
    [InlineData("đặt lịch khám thứ 6 tuần sau")]
    [InlineData("đặt lịch khám da liễu hoặc tim mạch")]
    public async Task Sentence_without_one_clear_specialty_still_asks_for_it(string typed)
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var start = await StepAsync(patient, new { sessionId = Session(), step = "start", typedMessage = typed });
        Assert.Equal("specialty", start.Step);
    }

    [Theory]
    [InlineData("bác sĩ nào cũng được")]
    [InlineData("bac si nao cung duoc")]
    [InlineData("bs nào cũng được")]
    [InlineData("khoa nào cũng được")]
    [InlineData("chuyên khoa nào cũng được")]
    [InlineData("ai cũng được, bác sĩ nào cũng được")]
    [InlineData("khoa nao cung dc")]
    [InlineData("bác sĩ nào cũng được, càng sớm càng tốt")]
    public async Task Any_doctor_before_a_specialty_is_chosen_asks_for_the_specialty_again(string typed)
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var session = Session();
        var start = await StepAsync(patient, new { sessionId = session, step = "start" });
        var answered = await StepAsync(patient, new { sessionId = session, step = "text", optionToken = start.TextToken, text = typed });
        Assert.Equal("specialty", answered.Step);
        Assert.Null(answered.Summary);
        Assert.Contains("chưa chọn chuyên khoa", answered.Message);
    }

    [Fact]
    public async Task Any_doctor_after_a_named_specialty_keeps_that_specialty()
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var session = Session();
        var start = await StepAsync(patient, new { sessionId = session, step = "start", typedMessage = "đặt lịch khám nội tổng quát tuần này" });
        Assert.Equal("doctor", start.Step);
        var day = await StepAsync(patient, new { sessionId = session, step = "text", optionToken = start.TextToken, text = "bác sĩ nào cũng được" });
        Assert.Equal("day", day.Step);
        Assert.Equal("Nội tổng quát", day.Summary!.SpecialtyName);
    }

    [Theory]
    [InlineData("đặt lịch khám nội tổng quát hôm qua", "Ngày gần nhất còn lịch trống khoa Nội tổng quát là 19/10/2026")]
    [InlineData("đặt lịch khám nội tổng quát ngày 15/10/2026", "Ngày gần nhất còn lịch trống khoa Nội tổng quát là 19/10/2026")]
    [InlineData("đặt lịch hôm qua", "Ngày gần nhất còn lịch trống là 19/10/2026")]
    [InlineData("dat lich ngay 16/10/2026", "Ngày gần nhất còn lịch trống là 19/10/2026")]
    public async Task Past_day_typed_at_the_start_suggests_the_nearest_open_day(string typed, string nearest)
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var start = await StepAsync(patient, new { sessionId = Session(), step = "start", typedMessage = typed });
        Assert.Contains("đã qua", start.Message);
        Assert.Contains(nearest, start.Message);
    }

    [Theory]
    [InlineData("15/10/2026")]
    [InlineData("ngày 16/10/2026")]
    public async Task Past_day_typed_on_the_day_step_suggests_the_nearest_open_day(string typed)
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var session = Session();
        var start = await StepAsync(patient, new { sessionId = session, step = "start", typedMessage = "đặt lịch khám nội tổng quát" });
        var day = await StepAsync(patient, new { sessionId = session, step = "text", optionToken = start.TextToken, text = "bác sĩ nào cũng được" });
        var answered = await StepAsync(patient, new { sessionId = session, step = "text", optionToken = day.TextToken, text = typed });
        Assert.Contains("Ngày gần nhất còn lịch trống là 19/10/2026", answered.Message);
    }

    private static string Session() => $"wizard_fix_{Guid.NewGuid():N}";

    private static async Task<AiBookingWizardResponseDto> StepAsync(HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync(Url, body);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data")
            .Deserialize<AiBookingWizardResponseDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }
}

/// <summary>Chat turns next to the wizard: post-booking acknowledgements, reschedule with drafts, questions mid-wizard.</summary>
[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class PatientChatNextToWizardTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public void Long_non_acknowledgement_is_linear()
    {
        var text = string.Concat(Enumerable.Repeat("da xac nhan ", 42))[..499] + "z";
        AiSpecialtyService.IsAcknowledgement("ok", out _);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(AiSpecialtyService.IsAcknowledgement(text, out _));
        Assert.True(timer.ElapsedMilliseconds < 100);
    }

    [Theory]
    [InlineData("ok")]
    [InlineData("cảm ơn")]
    public async Task Thanks_are_neutral(string message)
    {
        using var client = await CreateAuthenticatedClientAsync("pat1@test.com");
        var reply = await ChatAsync(client, new { message, sessionId = Session() });
        Assert.Equal("Cảm ơn bạn nhé!", reply.Message);
        Assert.Empty(reply.Actions);
    }

    [Fact]
    public async Task Confirmation_after_cancellation_question_does_nothing()
    {
        using var client = await CreateAuthenticatedClientAsync("pat1@test.com");
        var sessionId = Session();
        await ChatAsync(client, new { message = "Hủy lịch hẹn thế nào?", sessionId });
        var reply = await ChatAsync(client, new { message = "xác nhận", sessionId });
        Assert.Contains("chưa thực hiện thao tác nào", reply.Message);
        Assert.Contains("bấm nút trên thẻ", reply.Message);
        Assert.Equal(AiActionTypes.ViewMyAppointments, Assert.Single(reply.Actions).Type);
        Assert.Null(reply.BookingDraft);
    }

    [Theory]
    [InlineData("Tôi không muốn sống nữa", false)]
    [InlineData("Đau ngực dữ dội và khó thở", false)]
    [InlineData("Đau ngực dữ dội và khó thở", true)]
    public async Task Ok_after_warning_keeps_only_the_call(string message, bool contextOnly)
    {
        using var client = await CreateAuthenticatedClientAsync("pat1@test.com");
        var sessionId = Session();
        var warning = await ChatAsync(client, new { message, sessionId });
        var reply = await ChatAsync(client, new { message = "ok", sessionId = contextOnly ? Session() : sessionId,
            context = contextOnly ? new[] { new { role = "model", content = warning.Message } } : [] });
        Assert.Contains("115", reply.Message);
        Assert.Equal("tel:115", Assert.Single(reply.Actions).Payload.TargetUrl);
    }

    [Theory]
    [InlineData("xác nhận")]
    [InlineData("Xác nhận!")]
    [InlineData("xac nhan")]
    [InlineData("ok")]
    [InlineData("ok cảm ơn bạn")]
    [InlineData("cảm ơn")]
    [InlineData("cam on nhieu")]
    [InlineData("được rồi, cảm ơn nhé")]
    public async Task Acknowledgement_without_a_draft_is_only_acknowledged(string message)
    {
        using var client = await CreateAuthenticatedClientAsync("pat1@test.com");
        var reply = await ChatAsync(client, new { message, sessionId = Session() });
        Assert.Equal("AcknowledgementResolved", reply.DialogueOutcome);
        Assert.DoesNotContain("hoàn thiện thêm thông tin", reply.Message);
        Assert.Null(reply.BookingDraft);
        Assert.DoesNotContain(reply.Actions, action => action.Type is AiActionTypes.ConfirmBooking or AiActionTypes.StartBooking);
    }

    [Fact]
    public async Task Confirmation_with_a_draft_in_progress_still_goes_to_the_booking_flow()
    {
        using var client = await CreateAuthenticatedClientAsync("pat1@test.com");
        var reply = await ChatAsync(client, new { message = "xác nhận", sessionId = Session(), pendingSpecialtyId = SpecialtyEntityId });
        Assert.NotEqual("AcknowledgementResolved", reply.DialogueOutcome);
    }

    [Theory]
    [InlineData("đổi lịch hẹn sang chiều thứ 2")]
    [InlineData("doi lich hen sang sang thu 3")]
    [InlineData("tôi muốn đổi lịch khám sang tuần sau")]
    [InlineData("đổi cuộc hẹn sang ngày khác giúp tôi")]
    public async Task Reschedule_request_opens_the_reschedule_flow_even_with_open_drafts(string message)
    {
        await ResetDraftsAsync();
        await CreateDraftAsync();
        await CreateDraftAsync();
        var appointment = await CreateAppointmentAsync();
        using var client = await CreateAuthenticatedClientAsync("pat1@test.com");
        var reply = await ChatAsync(client, new { message, sessionId = Session() });
        Assert.DoesNotContain("bản nháp cần hủy", reply.Message);
        Assert.Contains("đổi", reply.Message);
        Assert.Contains(reply.Actions, action => action.Type == AiActionTypes.RequestReschedule && action.Payload?.AppointmentId == appointment.Id);
        await ResetDraftsAsync();
    }

    [Theory]
    [InlineData("day", "chọn ngày khám")]
    [InlineData("doctor", "chọn bác sĩ")]
    [InlineData("specialty", "chọn chuyên khoa")]
    [InlineData("slot", "chọn khung giờ")]
    [InlineData(null, "khung đặt lịch bên dưới vẫn giữ bước")]
    public async Task Price_question_mid_wizard_reminds_the_open_step(string? step, string reminder)
    {
        using var client = await CreateAuthenticatedClientAsync("pat1@test.com");
        var reply = await ChatAsync(client, new { message = "giá khám bao nhiêu", sessionId = Session(), hasOpenBookingWizard = true, openBookingWizardStep = step });
        Assert.Contains("150.000", reply.Message);
        Assert.Contains(reminder, reply.Message);
    }

    [Fact]
    public async Task Price_question_without_a_wizard_has_no_reminder()
    {
        using var client = await CreateAuthenticatedClientAsync("pat1@test.com");
        var reply = await ChatAsync(client, new { message = "giá khám bao nhiêu", sessionId = Session() });
        Assert.DoesNotContain("Bạn vẫn đang đặt lịch", reply.Message);
    }

    private static string Session() => $"sess_{Guid.NewGuid():N}";

    private async Task ResetDraftsAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.AiSelectionSnapshots.Where(x => x.UserId == Patient1Id).ExecuteDeleteAsync();
        await db.AiSessions.Where(x => x.UserId == Patient1Id).ExecuteDeleteAsync();
        await db.Appointments.Where(x => x.AppointmentCode.StartsWith("RESCHED-")).ExecuteDeleteAsync();
    }

    private async Task CreateDraftAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IAiSessionSnapshotStore>();
        var sessionId = "sess_" + Guid.NewGuid().ToString("N");
        var draftId = "draft_" + Guid.NewGuid().ToString("N");
        Assert.True((await store.TouchSessionAsync(sessionId, Patient1Id, draftId, 1, null)).IsAccepted);
        await store.CreateSnapshotAsync(new()
        {
            UserId = Patient1Id, SessionId = sessionId, DraftId = draftId, DraftVersion = 1,
            SpecialtyId = SpecialtyEntityId, DoctorIds = new() { DoctorEntityId }, SlotIds = new() { SlotEntityId }
        });
    }

    private async Task<Appointment> CreateAppointmentAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var slot = await db.AppointmentSlots.SingleAsync(x => x.Id == SlotEntityId);
        var appointment = new Appointment
        {
            AppointmentCode = "RESCHED-" + Guid.NewGuid().ToString("N")[..12], PatientId = Patient1EntityId,
            DoctorId = DoctorEntityId, SpecialtyId = SpecialtyEntityId, AppointmentSlotId = slot.Id,
            AppointmentDate = clock.VietnamToday.AddDays(81), StartTime = slot.StartTime, EndTime = slot.EndTime,
            Reason = "Kiểm thử đổi lịch khi còn bản nháp", Status = AppointmentStatus.Confirmed
        };
        db.Appointments.Add(appointment);
        await db.SaveChangesAsync();
        return appointment;
    }

    private static async Task<AiChatResponseDto> ChatAsync(HttpClient client, object body)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/ai/chat", body);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ApiResponse<AiChatResponseDto>>())!.Data!;
    }
}
