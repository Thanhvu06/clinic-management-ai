using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Infrastructure.AI.FollowUp;
using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.AI.Tools;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private const string PricingTopic = "pricing";
    private const string AppointmentsTopic = "appointments";
    private const string SpecialtyTopic = "specialty";
    private const string FollowUpAppointmentOutcome = "FollowUpAppointmentResolved";
    private const int MaxRememberedCodes = 20;

    private static readonly Regex AppointmentReference = new(
        @"\b(?:lich|lich hen|lich kham|cuoc hen) (?:do|nay|ay|kia|vua roi|vua xem|dau tien|som nhat|gan nhat)\b", RegexOptions.CultureInvariant);
    private static readonly Regex SpecialtyReference = new(
        @"(?<![\p{L}\p{M}])(?:chuyên khoa|chuyen khoa|khoa) (?:đó|này|ấy|đấy|do|nay|ay|day|(?:bạn )?(?:vừa|mới) (?:được đề xuất|gợi ý|nhắc|nói)(?: bên trên)?|(?:vua|moi) goi y)(?![\p{L}\p{M}])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex SingleFeeSpecialty = new(@"Chi phí khám chuyên khoa \*\*(?<name>[^*]+)\*\*", RegexOptions.CultureInvariant);

    private AiFollowUpState? _followUpAnswered;

    public async Task<AiChatResponseDto> ChatAsync(AiChatRequestDto request, CancellationToken cancellationToken = default)
    {
        _knowledgeAttempted = false;
        _followUpAnswered = null;
        (_chatBooking, _chatBookingPaused, _chatBookingOpened) = (null, null, null);
        _emergencyWatch = false;
        _headacheWatch = false;
        var original = request.Message;
        request.Message = await ReplaceSpecialtyReferenceAsync(request, cancellationToken) ?? original;
        AiChatResponseDto response;
        try
        {
            response = await ChatCoreAsync(request, cancellationToken);
        }
        finally
        {
            request.Message = original;
        }
        response = await ApplySelfHarmSafetyNetAsync(request, response, cancellationToken);
        response = await RecoverProcessQuestionAsync(request, response, cancellationToken);
        if (response.DialogueOutcome == "UnclearInput") await ApplyOutOfScopeAsync(response, original ?? "", cancellationToken);
        FinishChatBookingTurn(response);
        AppendOpenWizardReminder(request, response);
        MarkMissingInformation(response);
        AppendEmergencyWatch(response);
        await RememberPatientFollowUpAsync(request, response, cancellationToken);
        RememberSafetyTurn(request, response);
        return response;
    }

    /// <summary>
    /// Answers a follow-up question from the topic of the last answered turn. The caller runs it after the
    /// emergency, self-harm and prompt-injection checks, and no-show lock questions are left to their own
    /// rule, so those always win over the context.
    /// </summary>
    private async Task<AiChatResponseDto?> ResolvePatientFollowUpAsync(AiChatRequestDto request, string message, CancellationToken ct)
    {
        if (!AcceptsFollowUp(request) || NoShowPolicyAnswer.IsLockQuestion(message)) return null;
        var version = ResolveDraftVersion(request.DraftVersion, hasSubstantiveChanges: false);
        if (PatientChatScope.AsksClinicOpeningHours(message) &&
            !IsNgayMaiHotlineQuestion(AiTextNormalizer.NormalizeForComparison(message)))
            return await HandleFacilityInquiryAsync(request, message, version, ct);
        var state = await VisibleFollowUpAsync(request, ct);
        if (state is null) return null;

        var text = AiTextNormalizer.NormalizeForComparison(message);
        if (state.Topic == AppointmentsTopic && state.Codes.Count > 0 && AppointmentReference.IsMatch(text))
        {
            _followUpAnswered = state;
            return await AnswerAppointmentFollowUpAsync(request, state.Codes, version, ct);
        }

        if (await ResolvePatientRecordReferenceAsync(request, state, text, version, ct) is { } record)
            return record;

        if ((state.Topic == PricingTopic && IsShortFollowUp(text) ||
             state.Topic is PricingTopic or SpecialtyTopic && AsksFollowUpFee(text)) &&
            !PatientChatPricing.HasReportedSymptoms(message, text) &&
            await PatientChatPricing.NamesPricedSpecialtyAsync(_dbContext, message, ct))
        {
            _followUpAnswered = state;
            return await HandlePricingInquiryAsync(request, $"Phí khám {message}", version, ct);
        }
        return null;
    }

    // "khoa đó" is replaced before the safety checks only because it never removes words they look for.
    private async Task<string?> ReplaceSpecialtyReferenceAsync(AiChatRequestDto request, CancellationToken ct)
    {
        if (request.Message is not { Length: > 0 } message || !SpecialtyReference.IsMatch(message) || !AcceptsFollowUp(request)) return null;
        return await VisibleFollowUpAsync(request, ct) is { Specialty: { Length: > 0 } specialty }
            ? SpecialtyReference.Replace(message, $"khoa {specialty}")
            : null;
    }

    private static bool AcceptsFollowUp(AiChatRequestDto request) =>
        string.IsNullOrWhiteSpace(request.Intent) && !request.HasOpenBookingWizard && !request.PendingSpecialtyId.HasValue;

    private async Task<AiFollowUpState?> VisibleFollowUpAsync(AiChatRequestDto request, CancellationToken ct)
    {
        var state = await PatientFollowUpStore.LoadAsync(_dbContext, request.SessionId, _currentUserService.UserId, _dateTimeProvider.UtcNow, ct);
        return state is not null && PatientFollowUpStore.IsVisible(state, request.Context) ? state : null;
    }

    private static bool AsksFollowUpFee(string text) =>
        Regex.IsMatch(text, @"\b(?:phi|chi phi|gia|muc thu|bao nhieu tien|mat bao nhieu|may dong|tinh gia|tinh phi)\b");

    private static bool IsShortFollowUp(string text) =>
        text.Length <= 80 && (Regex.IsMatch(text, @"^(?:the |vay |thế )?con\b") || Regex.IsMatch(text, @"\b(?:thi sao|the thi sao)\b"));

    private async Task<AiChatResponseDto> AnswerAppointmentFollowUpAsync(AiChatRequestDto request, IReadOnlyList<string> codes, int version, CancellationToken ct)
    {
        var response = new AiChatResponseDto
        {
            Urgency = "ROUTINE", PromptVersion = GeminiAiProvider.CurrentPromptVersion, DialogueOutcome = FollowUpAppointmentOutcome,
            PrimaryIntent = AiChatIntentTypes.ViewAppointments, AssistantStatus = "Online", ProviderStatus = "NotCalled", ProviderState = "NotCalled"
        };
        var userId = _currentUserService.UserId;
        var patientId = userId is null ? null : await _dbContext.Patients.AsNoTracking()
            .Where(p => p.UserId == userId).Select(p => (long?)p.Id).FirstOrDefaultAsync(ct);
        var appointment = patientId is null ? null : await _dbContext.Appointments.AsNoTracking()
            .Where(a => a.PatientId == patientId && (codes.Contains(a.ShortCode!) || codes.Contains(a.AppointmentCode)))
            .OrderBy(a => a.AppointmentDate).ThenBy(a => a.StartTime).ThenBy(a => a.Id)
            .Select(a => new
            {
                a.Id, Code = a.ShortCode ?? a.AppointmentCode, a.AppointmentDate, a.StartTime, a.Status, Specialty = a.Specialty.Name,
                Doctor = _dbContext.Users.Where(u => u.Id == a.Doctor.UserId).Select(u => u.FullName).FirstOrDefault()
            }).FirstOrDefaultAsync(ct);
        if (appointment is null)
        {
            response.Message = "Tôi không còn tìm thấy lịch vừa hiển thị trong tài khoản của bạn. Bạn hãy mở Lịch hẹn của tôi hoặc nhập mã lịch (ví dụ LH0123) để xem chi tiết.";
        }
        else
        {
            var detail = $"**{appointment.Code}** ({appointment.AppointmentDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} lúc " +
                $"{appointment.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture)}, chuyên khoa {appointment.Specialty})";
            var doctor = string.IsNullOrWhiteSpace(appointment.Doctor) ? "chưa có bác sĩ được phân công" : $"bác sĩ **{appointment.Doctor}** khám";
            var status = CopilotDisplayText.Localize(appointment.Status.ToString());
            response.Message = codes.Count > 1
                ? $"Bạn vừa xem {codes.Count} lịch hẹn. Lịch sớm nhất là {detail}: {doctor}. Trạng thái: {status}. Nếu bạn muốn hỏi lịch khác, hãy nhập mã lịch đó."
                : $"Lịch {detail}: {doctor}. Trạng thái: {status}.";
            response.Actions.Add(new AiActionDto
            {
                Id = "act-nav-appointment-detail", Type = AiActionTypes.OpenAppointmentDetail, Label = $"Xem chi tiết lịch {appointment.Code}",
                Style = "secondary", RequiresAuthentication = true, RequiresConfirmation = false,
                Payload = new AiActionPayloadDto
                {
                    AppointmentId = appointment.Id, AppointmentCode = appointment.Code,
                    TargetUrl = $"{SafeRoutes.Appointments}?appointmentId={appointment.Id}"
                }
            });
        }
        response.Reply = response.Message;
        await PreserveExistingDraftAsync(request, response, ct);
        return WithDraftVersionSync(response, version);
    }

    private async Task RememberPatientFollowUpAsync(AiChatRequestDto request, AiChatResponseDto response, CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (string.IsNullOrWhiteSpace(request.SessionId) || userId is null) return;
        var anchor = PatientFollowUpStore.Fingerprint(request.Message);
        AiFollowUpState? next;
        var safetyTurn = response.Urgency == "EMERGENCY" || (response.DialogueOutcome ?? "").StartsWith("Safety", StringComparison.Ordinal);
        var booking = safetyTurn ? null : _chatBooking is { } kept ? kept with { Anchor = anchor } : null;
        if (safetyTurn)
            next = null;
        else if (_followUpAnswered is { } answered)
            next = new AiFollowUpState
            {
                Topic = answered.Topic, Codes = answered.Codes, Anchor = anchor,
                Specialty = SingleFeeSpecialty.Match(response.Message) is { Success: true } fee ? fee.Groups["name"].Value : answered.Specialty
            };
        else if (response.PrimaryIntent == AiChatIntentTypes.PricingInquiry && response.DialogueOutcome == "PricingInquiryResolved")
            next = new AiFollowUpState
            {
                Topic = PricingTopic, Anchor = anchor,
                Specialty = SingleFeeSpecialty.Match(response.Message) is { Success: true } fee ? fee.Groups["name"].Value : null
            };
        else if (DisplayedAppointmentCodes(response) is { Count: > 0 } codes)
            next = new AiFollowUpState { Topic = AppointmentsTopic, Codes = codes, Anchor = anchor };
        else if (PatientRecordFollowUp(response, anchor) is { } record)
            next = record;
        else if (response.SpecialtySuggestions.Count == 1)
            next = new AiFollowUpState { Topic = SpecialtyTopic, Specialty = response.SpecialtySuggestions[0].SpecialtyName, Anchor = anchor };
        else
            next = null;

        try
        {
            await PatientFollowUpStore.SaveAsync(_dbContext, request.SessionId, userId, next, ct, booking);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Không lưu được ngữ cảnh câu hỏi tiếp nối của phiên chat.");
        }
    }

    private static List<string> DisplayedAppointmentCodes(AiChatResponseDto response)
    {
        var codes = new List<string>();
        foreach (var result in response.ToolResults.Where(r => r.Status == "completed" && r.ResultType == "appointments" && r.Data is not null))
        {
            var data = JsonSerializer.SerializeToElement(result.Data, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) continue;
            foreach (var item in items.EnumerateArray())
                if (item.TryGetProperty("appointmentCode", out var code) && code.GetString() is { Length: > 0 } value)
                    codes.Add(value);
        }
        if (codes.Count == 0)
            codes.AddRange(response.Actions.Where(a => a.Type == AiActionTypes.OpenAppointmentDetail)
                .Select(a => a.Payload?.AppointmentCode).OfType<string>().Where(c => c.Length > 0));
        return codes.Distinct(StringComparer.Ordinal).Take(MaxRememberedCodes).ToList();
    }

    private async Task ApplyOutOfScopeAsync(AiChatResponseDto response, string message, CancellationToken ct, bool semantic = false)
    {
        if (!semantic && !PatientChatScope.IsOutOfScope(message)) return;
        response.Message = PatientChatScope.OutOfScopeMessage;
        response.Reply = response.Message;
        response.ClarificationPrompt = null;
        response.UnansweredReason = AiUnansweredReasons.OutOfScope;
        response.Actions.Add(new AiActionDto
        {
            Id = "act-start-booking", Type = AiActionTypes.StartBooking, Label = "Đặt lịch khám", Style = "primary",
            RequiresAuthentication = false, RequiresConfirmation = false, Payload = new AiActionPayloadDto { TargetUrl = SafeRoutes.BookAppointment }
        });
        response.Actions.Add(new AiActionDto
        {
            Id = "act-nav-my-appointments", Type = AiActionTypes.ViewMyAppointments, Label = "Xem lịch hẹn của tôi", Style = "secondary",
            RequiresAuthentication = true, RequiresConfirmation = false, Payload = new AiActionPayloadDto { TargetUrl = SafeRoutes.Appointments }
        });
        response.Actions.Add(await CreateContactReceptionActionAsync(ct));
    }

    private static void MarkMissingInformation(AiChatResponseDto response)
    {
        if (response.UnansweredReason is not null) return;
        var outcome = response.DialogueOutcome ?? "";
        if ((outcome.StartsWith("Knowledge", StringComparison.Ordinal) || outcome == "FacilityInquiryResolved") &&
            KnowledgeGapText.SaysNoInformation(response.Message))
            response.UnansweredReason = AiUnansweredReasons.MissingInfo;
    }
}
