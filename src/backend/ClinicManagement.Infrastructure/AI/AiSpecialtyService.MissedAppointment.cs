using System.Text.RegularExpressions;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Infrastructure.AI.Knowledge;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// "Tôi lỡ lịch hẹn", "quên mất lịch khám", "bỏ lỡ buổi khám sáng nay" tell what happened; they do not ask to cancel.
/// The semantic router put some of them on the cancellation list. They get guidance with a reschedule and a new-booking
/// button instead; an explicit "hủy"/"đổi" request, a lock or lateness rule question and an open booking keep their flow.
/// </summary>
public partial class AiSpecialtyService
{
    private static readonly Regex MissedVisit = new(
        @"\b(?<verb>bo lo|lo|nho|quen mat|quen)(?: mat)? (?:(?:buoi|cuoc|ca|gio|lich) )?(?:lich hen|lich kham|hen kham|hen|lich|kham|di kham|den kham|toi kham)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ForgotToGo = new(@"\bquen (?:mat )?(?:di|den|toi) kham\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ExplicitChange = new(
        @"\b(?:huy|doi|doi lai|dat lai|chuyen|doi sang|doi qua) (?:lich|hen|sang|qua|ngay|gio|buoi|cuoc hen)\b|\bhuy\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    // Marked "lo" is worry, "nho" is remembering and "quen" is being used to; only the marked "lỡ", "nhỡ", "quên", or a
    // message typed with no marks at all, is a missed visit.
    private static readonly Regex MarkedMiss = new(@"(?<![\p{L}])(?:lỡ|nhỡ|quên)(?![\p{L}])", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal const string MissedAppointmentMessage =
        "Không sao, bạn vẫn có thể sắp xếp lại buổi khám. Nếu lịch hẹn đó vẫn còn trong mục Lịch hẹn của tôi và cho phép đổi, " +
        "bạn chọn Đổi lịch hẹn để chọn ngày giờ khác; nếu lịch đã qua hoặc đã được ghi nhận Vắng mặt, bạn có thể đặt lịch mới với khung giờ còn trống. " +
        "Lần sau nếu biết không đến được, bạn hãy hủy hoặc báo lễ tân sớm, vì nhiều lần vắng mặt có thể bị tạm khóa đặt lịch online.";

    internal static bool IsMissedAppointmentStory(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return false;
        var plain = KnowledgeText.Normalize(message);
        var match = MissedVisit.Match(plain);
        var missed = match.Success && (match.Groups["verb"].Value is not ("lo" or "nho" or "quen") ||
            MarkedMiss.IsMatch(message.ToLowerInvariant()) || !HasMarks(message));
        if (!missed && !ForgotToGo.IsMatch(plain)) return false;
        if (ExplicitChange.IsMatch(plain) || NoShowPolicyAnswer.IsLockQuestion(message) || NoShowPolicyAnswer.IsBookingPolicyQuestion(message))
            return false;
        // "Quên mất lịch khám": unmarked "mat" is also "mắt", so the symptom check runs on the rest of the message.
        var rest = ForgotToGo.Replace(MissedVisit.Replace(plain, " "), " ");
        return !SymptomSpecialtyRules.HasSymptom(rest);
    }

    private static bool HasMarks(string message) => !string.Equals(KnowledgeText.Normalize(message, false), KnowledgeText.Normalize(message), StringComparison.Ordinal);

    private async Task<AiChatResponseDto?> ResolveMissedAppointmentAsync(AiChatRequestDto request, string message, CancellationToken ct)
    {
        if (request.HasOpenBookingWizard || request.PendingSpecialtyId.HasValue || !string.IsNullOrWhiteSpace(request.Intent) ||
            !IsMissedAppointmentStory(message))
            return null;
        var response = new AiChatResponseDto
        {
            Message = MissedAppointmentMessage,
            Reply = MissedAppointmentMessage,
            Urgency = "ROUTINE",
            SessionId = request.SessionId,
            PromptVersion = GeminiAiProvider.CurrentPromptVersion,
            AssistantStatus = "Online",
            ProviderStatus = "NotCalled",
            ProviderState = "NotCalled",
            PrimaryIntent = AiChatIntentTypes.ViewAppointments,
            DialogueOutcome = "MissedAppointmentGuidance",
            Actions =
            [
                new AiActionDto
                {
                    Id = "act-missed-reschedule", Type = AiActionTypes.RequestReschedule, Label = "Đổi lịch hẹn", Style = "primary",
                    RequiresAuthentication = true, Payload = new AiActionPayloadDto { TargetUrl = SafeRoutes.Appointments }
                },
                BookingAction("act-missed-booking", "Đặt lịch mới")
            ]
        };
        response.Actions.Add(await CreateContactReceptionActionAsync(ct));
        return response;
    }
}
