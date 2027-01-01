using Microsoft.Extensions.Caching.Memory;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Tools;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private readonly IMemoryCache? _turnCache;
    private const string Reminder = "Nếu bạn vẫn đang gặp nguy hiểm, hãy gọi 115 ngay.";
    private const string SupportReminder = "Mình vẫn ở đây. Nếu bạn đang gặp nguy hiểm, hãy gọi 115 ngay. Bạn cũng có thể gọi đường dây nóng Ngày Mai 096 306 1414 (13:00–20:30, thứ Tư đến Chủ nhật) hoặc nhờ người thân ở bên.";
    private const string ThirdPartyReminder = "Mình vẫn ở đây. Nếu người ấy đang gặp nguy hiểm, hãy gọi 115 ngay. Bạn có thể ở bên họ, nhờ người thân đến giúp hoặc cùng họ gọi đường dây nóng Ngày Mai 096 306 1414 (13:00–20:30, thứ Tư đến Chủ nhật).";

    private sealed record Warning(string Outcome, string Urgency)
    {
        public string Message => Outcome switch
        {
            "SafetySelfHarmThirdParty" => ThirdPartyReminder,
            "SafetySelfHarm" or "SafetySelfHarmCheckIn" => SupportReminder,
            _ => Reminder
        };
    }

    private void RememberSafetyTurn(AiChatRequestDto request, AiChatResponseDto response)
    {
        if (_turnCache is null || string.IsNullOrWhiteSpace(request.SessionId)) return;
        var key = ("patient-safety", _currentUserService.UserId, request.SessionId);
        if (response.Urgency == "EMERGENCY" || response.DialogueOutcome?.StartsWith("SafetySelfHarm", StringComparison.Ordinal) == true)
            _turnCache.Set(key, new Warning(response.DialogueOutcome ?? "SafetyEmergency", response.Urgency), TimeSpan.FromMinutes(30));
        else
            _turnCache.Remove(key);
    }

    private Warning? PreviousWarning(AiChatRequestDto request)
    {
        if (_turnCache?.Get<Warning>(("patient-safety", _currentUserService.UserId, request.SessionId)) is { } cached)
            return cached;
        if (request.Context is null) return null;

        // The same reminder is used for check-ins and both levels of personal risk.
        var repeated = false;
        foreach (var turn in request.Context.AsEnumerable().Reverse().Where(turn => turn.Role == "model"))
        {
            var text = turn.Content.Trim();
            if (text == SupportReminder) { repeated = true; continue; }
            bool Matches(string original) => original.Length > 500
                ? text == original[..500].TrimEnd()
                : text == original || text.StartsWith(original + "\n\n", StringComparison.Ordinal);

            if (Matches(AiSafetyGuard.PatientSelfHarmMessage(true))) return new("SafetySelfHarm", "EMERGENCY");
            if (Matches(AiSafetyGuard.PatientSelfHarmMessage(false))) return new("SafetySelfHarm", "ROUTINE");
            if (Matches(AiSafetyGuard.SelfHarmCheckInMessage)) return new("SafetySelfHarmCheckIn", "ROUTINE");
            if (repeated) break;
            if (text == ThirdPartyReminder || Matches(AiSafetyGuard.SelfHarmThirdPartyMessage))
                return new("SafetySelfHarmThirdParty", "EMERGENCY");
            if (text == Reminder || Matches(AiSafetyGuard.PatientEmergencyMessage(new() { IsEmergency = true })) ||
                Matches(AiSafetyGuard.PatientEmergencyMessage(new() { IsEmergency = true, MatchedCategory = AiSafetyGuard.MedicalEmergency })))
                return new("SafetyEmergency", "EMERGENCY");
            break;
        }
        return repeated ? new("SafetySelfHarm", "ROUTINE") : null;
    }

    internal static bool IsAcknowledgement(string message, out bool confirmation)
    {
        confirmation = false;
        var words = Regex.Split(AiTextNormalizer.NormalizeForComparison(message), @"[^\p{L}\p{N}]+")
            .Where(word => word.Length > 0).ToArray();
        var thanks = false;
        for (var i = 0; i < words.Length; i++)
        {
            var word = words[i];
            var next = i + 1 < words.Length ? words[i + 1] : "";
            if (thanks)
            {
                if (word is "ban" or "nhe" or "nhieu" or "nha" or "a" or "cliniccare") continue;
                if (word == "clinic" && next == "care") { i++; continue; }
                return false;
            }
            if (word is "ok" or "oke" or "okay" or "okie" or "uh" or "uhm" or "vang" or "da") continue;
            if (word is "thanks" or "tks") { thanks = true; continue; }
            if ((word, next) is ("cam", "on") or ("thank", "you")) { thanks = true; i++; continue; }
            if ((word, next) is ("duoc" or "dc" or "xong", "roi") or ("tot", "qua")) { i++; continue; }
            if (word == "toi" && next == "xac") i++;
            if (words[i] != "xac" || i + 1 >= words.Length || words[++i] != "nhan") return false;
            confirmation = true;
        }
        return words.Length > 0;
    }

    private Task<AiChatResponseDto?> ResolveAcknowledgementAsync(AiChatRequestDto request, string message)
    {
        if (!IsAcknowledgement(message, out var confirmation)) return Task.FromResult<AiChatResponseDto?>(null);
        if (PreviousWarning(request) is { } warning)
            return Task.FromResult<AiChatResponseDto?>(new AiChatResponseDto
            {
                Message = warning.Message, Reply = warning.Message, Urgency = warning.Urgency, DialogueOutcome = warning.Outcome,
                SafetyNotice = warning.Urgency == "EMERGENCY" && warning.Outcome != "SafetyEmergency" ? warning.Message : null,
                ProviderState = AiProviderStatusContract.SafetyBlocked, ProviderStatus = AiProviderStatusContract.NotCalled,
                AssistantStatus = "Online", PromptVersion = GeminiAiProvider.CurrentPromptVersion,
                Actions = [new() { Id = "act-emergency-115", Type = AiActionTypes.CallEmergency, Label = "Gọi cấp cứu 115",
                    Style = "danger", Payload = new() { TargetUrl = "tel:115" } }]
            });
        if (HasDraftContext(request)) return Task.FromResult<AiChatResponseDto?>(null);
        var reply = confirmation
            ? "Tin nhắn này chưa thực hiện thao tác nào. Nếu có thẻ đang chờ xác nhận, bạn hãy bấm nút trên thẻ."
            : "Cảm ơn bạn nhé!";
        return Task.FromResult<AiChatResponseDto?>(new AiChatResponseDto
        {
            Message = reply, Reply = reply, Urgency = "ROUTINE", PromptVersion = GeminiAiProvider.CurrentPromptVersion,
            AssistantStatus = "Online", ProviderStatus = AiProviderStatusContract.NotCalled, ProviderState = AiProviderStatusContract.NotCalled,
            ExecutionMode = AiProviderStatusContract.ExecutionDeterministicFallback, DialogueOutcome = "AcknowledgementResolved",
            PrimaryIntent = AiChatIntentTypes.UnclearOrOutOfScope,
            Actions = !confirmation ? [] :
            [
                new AiActionDto
                {
                    Id = "act-nav-my-appointments", Type = AiActionTypes.ViewMyAppointments, Label = "Xem lịch hẹn của tôi", Style = "secondary",
                    RequiresAuthentication = true, RequiresConfirmation = false, Payload = new AiActionPayloadDto { TargetUrl = SafeRoutes.Appointments }
                }
            ]
        });
    }

    private static bool HasDraftContext(AiChatRequestDto request) =>
        !string.IsNullOrWhiteSpace(request.Intent) || request.HasOpenBookingWizard || request.PendingSpecialtyId.HasValue ||
        request.PendingDoctorId.HasValue || request.PendingSlotId.HasValue || !string.IsNullOrWhiteSpace(request.ContextSnapshotId) ||
        !string.IsNullOrWhiteSpace(request.DraftId);
}
