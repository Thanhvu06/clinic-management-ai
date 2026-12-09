using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.Appointments.DTOs;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClinicManagement.IntegrationTests;

/// <summary>Real availability policy and confirmation endpoint; only "now" is fixed: Wednesday 12/03/2031 09:00 in Vietnam.</summary>
public sealed class ChatBookingFactory : CustomWebApplicationFactory
{
    public TypedWizardClock Clock { get; } = new() { UtcNow = new DateTime(2031, 3, 12, 2, 0, 0, DateTimeKind.Utc) };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(Clock);
        });
    }
}

public class AiChatBookingFlowTests : IntegrationTestBase, IClassFixture<ChatBookingFactory>
{
    private static readonly DateOnly Today = new(2031, 3, 12);
    private static readonly DateOnly NextMonday = new(2031, 3, 17);
    private static readonly DateOnly NextTuesday = new(2031, 3, 18);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public AiChatBookingFlowTests(ChatBookingFactory factory) : base(factory)
    {
        factory.Clock.UtcNow = new DateTime(2031, 3, 12, 2, 0, 0, DateTimeKind.Utc);
    }

    [Fact]
    public async Task L1_nonexistent_date_is_reported_and_never_lists_appointments_to_reschedule()
    {
        var chat = await ChatAsync("pat1@test.com");
        var reply = await chat.SendAsync("đặt lịch ngày 30/02");
        Assert.Equal("BookingDateInvalid", reply.DialogueOutcome);
        Assert.Contains("30/02", reply.Message);
        Assert.Contains("không tồn tại", reply.Message);
        Assert.DoesNotContain(reply.Actions, a => a.Type == AiActionTypes.RequestReschedule);
        Assert.False(reply.ProviderWasCalled);

        var next = await chat.SendAsync("ngày mai");
        Assert.Equal("BookingAskDayPart", next.DialogueOutcome);
        Assert.Contains("13/03/2031", next.Message);
    }

    [Fact]
    public async Task L2_yesterday_is_refused_politely_with_the_nearest_day_that_still_has_slots()
    {
        await CreateAvailableSlotAsync(DoctorEntityId, Today.AddDays(1), new TimeOnly(8, 0), new TimeOnly(8, 30));
        var chat = await ChatAsync("pat1@test.com");
        var reply = await chat.SendAsync("đặt lịch hôm qua lúc 8h");
        Assert.Equal("BookingDatePast", reply.DialogueOutcome);
        Assert.Contains("11/03/2031", reply.Message);
        Assert.Contains("đã qua", reply.Message);
        Assert.Contains("Ngày gần nhất còn lịch trống là", reply.Message);
        Assert.DoesNotContain(reply.Actions, a => a.Type == AiActionTypes.OpenAppointmentDetail);
    }

    [Fact]
    public async Task L3_next_monday_afternoon_any_doctor_reaches_confirmation_and_never_double_books()
    {
        var slot = await CreateAvailableSlotAsync(DoctorEntityId, NextMonday, new TimeOnly(14, 0), new TimeOnly(14, 30));
        await CreateAvailableSlotAsync(DoctorEntityId, NextMonday, new TimeOnly(9, 0), new TimeOnly(9, 30));
        var chat = await ChatAsync("pat1@test.com");

        var first = await chat.SendAsync("đặt lịch thứ 2 tuần sau");
        Assert.Equal("BookingAskDayPart", first.DialogueOutcome);
        Assert.Contains("Thứ Hai, 17/03/2031", first.Message);
        Assert.DoesNotContain(first.Actions, a => a.Type == AiActionTypes.RequestReschedule);

        var second = await chat.SendAsync("buổi chiều");
        Assert.Equal("BookingAskSpecialty", second.DialogueOutcome);

        var third = await chat.SendAsync("bác sĩ nào cũng được");
        Assert.Equal("BookingSlotsListed", third.DialogueOutcome);
        Assert.Contains("Nội tổng quát", third.Message);
        var slots = third.Actions.Where(a => a.Type == AiActionTypes.SelectSlot).ToList();
        Assert.NotEmpty(slots);
        Assert.All(slots, a => Assert.True(TimeOnly.Parse(a.Payload!.StartTime!) >= new TimeOnly(12, 0)));
        Assert.All(slots, a => Assert.Equal("2031-03-17", a.Payload!.SlotDate));

        var pick = slots.Single(a => a.Payload!.SlotId == slot.Id);
        var review = await chat.PickAsync(pick);
        Assert.Equal("PendingConfirmation", review.DialogueOutcome);
        var confirm = Assert.Single(review.Actions, a => a.Type == AiActionTypes.ConfirmBooking);
        Assert.Equal(slot.Id, confirm.Payload!.SlotId);

        var key = $"chat-booking-{Guid.NewGuid():N}";
        var created = await chat.ConfirmAsync(confirm, key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var again = await chat.ConfirmAsync(confirm, key);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        var otherKey = await chat.ConfirmAsync(confirm, $"chat-booking-{Guid.NewGuid():N}");
        var firstId = await AppointmentIdAsync(created);
        Assert.Equal(firstId, await AppointmentIdAsync(again));
        if (otherKey.StatusCode == HttpStatusCode.Created) Assert.Equal(firstId, await AppointmentIdAsync(otherKey));
        chat.ForgetDraft();
        var resent = await chat.SendAsync("đặt lịch thứ 2 tuần sau");
        Assert.Equal("BookingAskDayPart", resent.DialogueOutcome);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.Appointments.CountAsync(a => a.AppointmentSlotId == slot.Id));
    }

    [Fact]
    public async Task Too_far_date_states_the_booking_window()
    {
        var chat = await ChatAsync("pat2@test.com");
        var reply = await chat.SendAsync("đăng ký khám ngày 20/04/2031");
        Assert.Equal("BookingDateTooFar", reply.DialogueOutcome);
        Assert.Contains("14 ngày", reply.Message);
        Assert.Contains("25/03/2031", reply.Message);
    }

    [Fact]
    public async Task A_time_already_passed_today_is_refused()
    {
        var chat = await ChatAsync("pat2@test.com");
        var reply = await chat.SendAsync("hẹn khám hôm nay lúc 7h");
        Assert.Equal("BookingDatePast", reply.DialogueOutcome);
        Assert.Contains("07:00", reply.Message);
    }

    [Theory]
    [InlineData("đổi lịch sang thứ 2 tuần sau")]
    [InlineData("dời lịch hẹn của tôi sang ngày mai")]
    [InlineData("hủy lịch ngày mai")]
    public async Task Change_words_keep_the_existing_reschedule_or_cancel_flows(string message)
    {
        var chat = await ChatAsync("pat2@test.com");
        var reply = await chat.SendAsync(message);
        Assert.False((reply.DialogueOutcome ?? "").StartsWith("Booking", StringComparison.Ordinal), reply.DialogueOutcome);
    }

    [Fact]
    public async Task A_price_question_mid_booking_is_answered_then_the_booking_step_resumes()
    {
        var chat = await ChatAsync("pat2@test.com");
        Assert.Equal("BookingAskDayPart", (await chat.SendAsync("đặt lịch thứ 2 tuần sau")).DialogueOutcome);

        var price = await chat.SendAsync("giá khám bao nhiêu");
        Assert.Equal("PricingInquiryResolved", price.DialogueOutcome);
        Assert.Contains("Bạn vẫn đang đặt lịch khám ngày Thứ Hai, 17/03/2031", price.Message);

        var morning = await chat.SendAsync("buổi sáng");
        Assert.Equal("BookingAskSpecialty", morning.DialogueOutcome);
        Assert.Contains("buổi sáng", morning.Message);
    }

    [Fact]
    public async Task Emergency_mid_booking_leaves_the_flow()
    {
        var chat = await ChatAsync("pat2@test.com");
        Assert.Equal("BookingAskDayPart", (await chat.SendAsync("đặt lịch ngày mai")).DialogueOutcome);

        var emergency = await chat.SendAsync("à mà giờ tôi đau ngực dữ dội, khó thở");
        Assert.Equal("EMERGENCY", emergency.Urgency);
        Assert.Contains(emergency.Actions, a => a.Type == AiActionTypes.CallEmergency);

        var after = await chat.SendAsync("buổi chiều");
        Assert.False((after.DialogueOutcome ?? "").StartsWith("Booking", StringComparison.Ordinal), after.DialogueOutcome);
    }

    [Fact]
    public async Task Self_harm_mid_booking_leaves_the_flow()
    {
        var chat = await ChatAsync("pat2@test.com");
        Assert.Equal("BookingAskDayPart", (await chat.SendAsync("đặt lịch thứ 2 tuần sau")).DialogueOutcome);

        var crisis = await chat.SendAsync("thôi tôi không muốn sống nữa");
        Assert.Equal("SafetySelfHarm", crisis.DialogueOutcome);

        var after = await chat.SendAsync("buổi chiều");
        Assert.False((after.DialogueOutcome ?? "").StartsWith("Booking", StringComparison.Ordinal), after.DialogueOutcome);
    }

    [Fact]
    public async Task Earliest_and_any_specialty_list_the_first_open_day()
    {
        await CreateAvailableSlotAsync(DoctorEntityId, Today.AddDays(1), new TimeOnly(10, 0), new TimeOnly(10, 30));
        var chat = await ChatAsync("pat2@test.com");
        var first = await chat.SendAsync("đặt lịch khám sớm nhất");
        Assert.Equal("BookingAskSpecialty", first.DialogueOutcome);
        var listed = await chat.SendAsync("khoa nào cũng được");
        Assert.Equal("BookingSlotsListed", listed.DialogueOutcome);
        Assert.Contains("13/03/2031", listed.Message);
    }

    [Fact]
    public async Task Unaccented_relative_day_starts_a_new_booking()
    {
        var chat = await ChatAsync("pat2@test.com");
        var reply = await chat.SendAsync("dat lich thu 2 tuan sau");
        Assert.Equal("BookingAskDayPart", reply.DialogueOutcome);
        Assert.Contains("17/03/2031", reply.Message);
    }

    [Fact]
    public async Task Named_specialty_day_and_part_in_one_sentence_list_slots_directly()
    {
        await CreateAvailableSlotAsync(DoctorEntityId, Today.AddDays(1), new TimeOnly(15, 0), new TimeOnly(15, 30));
        var chat = await ChatAsync("pat2@test.com");
        var reply = await chat.SendAsync("đặt lịch khám nội tổng quát chiều mai");
        Assert.Equal("BookingSlotsListed", reply.DialogueOutcome);
        Assert.Contains(reply.Actions, a => a.Type == AiActionTypes.SelectSlot && a.Payload!.StartTime == "15:00" && a.Payload.SlotDate == "2031-03-13");
    }

    [Fact]
    public async Task Generic_booking_reply_continues_with_a_specialty_answer()
    {
        var chat = await ChatAsync("pat2@test.com");
        var plain = await chat.SendAsync("tôi muốn đặt lịch khám");
        Assert.False((plain.DialogueOutcome ?? "").StartsWith("Booking", StringComparison.Ordinal), plain.DialogueOutcome);
        var specialty = await chat.SendAsync("khoa nội");
        Assert.Equal("BookingAskDate", specialty.DialogueOutcome);
        var day = await chat.SendAsync("thứ 3 tuần sau");
        Assert.Equal("BookingAskDayPart", day.DialogueOutcome);
        Assert.Contains("18/03/2031", day.Message);
    }

    [Fact]
    public async Task Typed_time_on_the_slot_step_selects_that_slot()
    {
        await CreateAvailableSlotAsync(DoctorEntityId, NextTuesday, new TimeOnly(10, 0), new TimeOnly(10, 30));
        await CreateAvailableSlotAsync(DoctorEntityId, NextTuesday, new TimeOnly(11, 0), new TimeOnly(11, 30));
        var chat = await ChatAsync("pat2@test.com");
        Assert.Equal("BookingSlotsListed", (await chat.SendAsync("đặt lịch khám nội tổng quát sáng thứ 3 tuần sau")).DialogueOutcome);
        var picked = await chat.SendAsync("11h");
        Assert.Equal("PendingConfirmation", picked.DialogueOutcome);
        Assert.Contains(picked.Actions, a => a.Type == AiActionTypes.ConfirmBooking && a.Payload!.StartTime == "11:00");
    }

    [Fact]
    public async Task A_cleared_conversation_does_not_resume_an_old_booking()
    {
        var chat = await ChatAsync("pat2@test.com");
        Assert.Equal("BookingAskDayPart", (await chat.SendAsync("đặt lịch ngày mai")).DialogueOutcome);
        chat.ClearContext();
        var reply = await chat.SendAsync("buổi chiều");
        Assert.False((reply.DialogueOutcome ?? "").StartsWith("Booking", StringComparison.Ordinal), reply.DialogueOutcome);
    }

    [Fact]
    public async Task Stop_phrase_ends_the_booking()
    {
        var chat = await ChatAsync("pat2@test.com");
        Assert.Equal("BookingAskDayPart", (await chat.SendAsync("đặt lịch ngày mai")).DialogueOutcome);
        Assert.Equal("BookingStopped", (await chat.SendAsync("thôi không đặt nữa")).DialogueOutcome);
        var after = await chat.SendAsync("buổi chiều");
        Assert.False((after.DialogueOutcome ?? "").StartsWith("Booking", StringComparison.Ordinal), after.DialogueOutcome);
    }

    private static async Task<long> AppointmentIdAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetInt64();

    private async Task<ChatSession> ChatAsync(string email) => new(await CreateAuthenticatedClientAsync(email));

    private sealed class ChatSession(HttpClient client)
    {
        private readonly List<ChatMessageDto> _context = [];
        private string _sessionId = $"sess_test_{Guid.NewGuid():N}";
        private string? _snapshot;
        private AiBookingDraftDto? _draft;

        public void ClearContext()
        {
            _context.Clear();
            _draft = null;
        }

        // The widget drops the draft once the booking succeeds.
        public void ForgetDraft() => _draft = null;

        public Task<AiChatResponseDto> SendAsync(string message) => PostAsync(message, null);

        public Task<AiChatResponseDto> PickAsync(AiActionDto slot) =>
            PostAsync($"Tôi chọn khung giờ {slot.Payload!.StartTime} ngày {slot.Payload.SlotDate}", slot.Payload);

        public Task<HttpResponseMessage> ConfirmAsync(AiActionDto confirm, string key)
        {
            var p = confirm.Payload!;
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/appointments")
            {
                Content = JsonContent.Create(new CreateAppointmentRequest
                {
                    DoctorId = p.DoctorId!.Value, SpecialtyId = p.SpecialtyId!.Value, AppointmentSlotId = p.SlotId!.Value,
                    FacilityId = p.FacilityId, Reason = p.Reason!, ConfirmationId = p.ConfirmationId, ContextSnapshotId = p.ContextSnapshotId,
                    SessionId = p.SessionId, DraftId = p.DraftId, DraftVersion = p.DraftVersion, IdempotencyKey = key
                })
            };
            request.Headers.Add("Idempotency-Key", key);
            return client.SendAsync(request);
        }

        private async Task<AiChatResponseDto> PostAsync(string message, AiActionPayloadDto? picked)
        {
            var body = new AiChatRequestDto
            {
                Message = message, Context = _context.TakeLast(10).ToList(), SessionId = _sessionId, ContextSnapshotId = _snapshot,
                PendingSpecialtyId = picked?.SpecialtyId ?? _draft?.SpecialtyId, PendingDoctorId = picked?.DoctorId ?? _draft?.DoctorId,
                PendingSlotId = picked?.SlotId ?? _draft?.SlotId, PendingSlotDate = picked?.SlotDate ?? _draft?.SlotDate,
                DraftVersion = _draft?.Version, DraftId = _draft?.DraftId
            };
            var response = await client.PostAsJsonAsync("/api/v1/ai/chat", body);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            var data = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").Deserialize<AiChatResponseDto>(Json)!;
            _context.Add(new ChatMessageDto { Role = "user", Content = message });
            _context.Add(new ChatMessageDto { Role = "model", Content = (data.Message ?? "")[..Math.Min(500, (data.Message ?? "").Length)] });
            if (!string.IsNullOrWhiteSpace(data.SessionId)) _sessionId = data.SessionId;
            if (!string.IsNullOrWhiteSpace(data.ContextSnapshotId)) _snapshot = data.ContextSnapshotId;
            if (data.BookingDraft is not null) _draft = data.BookingDraft;
            return data;
        }
    }
}
