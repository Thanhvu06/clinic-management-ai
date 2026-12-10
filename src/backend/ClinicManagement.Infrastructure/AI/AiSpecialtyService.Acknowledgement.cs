using System.Text.RegularExpressions;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Tools;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private static readonly Regex Acknowledgement = new(
        @"^(?:(?:ok|oke|okay|okie|uh|uhm|vang|da|duoc roi|dc roi|xong roi|tot qua|xac nhan|da xac nhan|toi xac nhan)\s*)*(?:(?:cam on|thanks|thank you|tks)(?: ban| nhe| nhieu| nha| a| clinic ?care)*)?$",
        RegexOptions.CultureInvariant);

    // After a booking is made the draft is gone, so a closing "xác nhận", "ok" or "cảm ơn" is only acknowledged:
    // it must not reopen the booking flow or ask again for a doctor, time and reason.
    private Task<AiChatResponseDto?> ResolveAcknowledgementAsync(AiChatRequestDto request, string message)
    {
        var text = Regex.Replace(AiTextNormalizer.NormalizeForComparison(message), @"[^\p{L}\p{N}\s]", " ").Trim();
        text = Regex.Replace(text, @"\s+", " ");
        if (text.Length == 0 || !Acknowledgement.IsMatch(text) || HasDraftContext(request)) return Task.FromResult<AiChatResponseDto?>(null);
        var reply = "Cảm ơn bạn, mình đã ghi nhận. Lịch đã đặt nằm trong Lịch hẹn của tôi; khi cần hỗ trợ thêm bạn cứ nhắn nhé.";
        return Task.FromResult<AiChatResponseDto?>(new AiChatResponseDto
        {
            Message = reply, Reply = reply, Urgency = "ROUTINE", PromptVersion = GeminiAiProvider.CurrentPromptVersion,
            AssistantStatus = "Online", ProviderStatus = AiProviderStatusContract.NotCalled, ProviderState = AiProviderStatusContract.NotCalled,
            ExecutionMode = AiProviderStatusContract.ExecutionDeterministicFallback, DialogueOutcome = "AcknowledgementResolved",
            PrimaryIntent = AiChatIntentTypes.UnclearOrOutOfScope,
            Actions =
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
