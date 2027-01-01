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

    private void RememberSafetyTurn(AiChatRequestDto request, AiChatResponseDto response)
    {
        if (_turnCache is null || string.IsNullOrWhiteSpace(request.SessionId)) return;
        var key = ("patient-safety", _currentUserService.UserId, request.SessionId);
        if (response.Urgency == "EMERGENCY" || response.DialogueOutcome?.StartsWith("SafetySelfHarm", StringComparison.Ordinal) == true)
            _turnCache.Set(key, true, TimeSpan.FromMinutes(30));
        else
            _turnCache.Remove(key);
    }

    private bool PreviousWarning(AiChatRequestDto request)
    {
        if (_turnCache?.Get<bool>(("patient-safety", _currentUserService.UserId, request.SessionId)) == true) return true;
        var last = request.Context?.LastOrDefault(turn => turn.Role == "model")?.Content.Trim();
        if (string.IsNullOrEmpty(last)) return false;
        string[] warnings = [
            Reminder, AiSafetyGuard.PatientEmergencyMessage(new() { IsEmergency = true }),
            AiSafetyGuard.PatientEmergencyMessage(new() { IsEmergency = true, MatchedCategory = AiSafetyGuard.MedicalEmergency }),
            AiSafetyGuard.PatientSelfHarmMessage(true), AiSafetyGuard.PatientSelfHarmMessage(false),
            AiSafetyGuard.SelfHarmCheckInMessage, AiSafetyGuard.SelfHarmThirdPartyMessage
        ];
        return warnings.Any(warning => last == warning || last.StartsWith(warning + "\n\n", StringComparison.Ordinal));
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
        if (PreviousWarning(request))
            return Task.FromResult<AiChatResponseDto?>(new AiChatResponseDto
            {
                Message = Reminder, Reply = Reminder, Urgency = "EMERGENCY", DialogueOutcome = "SafetyEmergency",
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
