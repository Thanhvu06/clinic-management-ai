using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI.ChatBooking;
using ClinicManagement.Infrastructure.AI.SemanticSafety;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private async Task<AiChatResponseDto> RespondToPatientSafetyAsync(
        AiChatRequestDto request, AiSafetyGuardResult safety, CancellationToken cancellationToken)
    {
        await _auditService.LogActionAsync(new AiAuditLogEntry
        {
            UserId = _currentUserService.UserId,
            SessionId = request.SessionId,
            ActionType = "SafetyGuard",
            Outcome = safety.IsSelfHarm ? "SELF_HARM" : "EMERGENCY",
            ErrorCode = safety.IsSelfHarm ? "SELF_HARM_RISK" : "EMERGENCY_RED_FLAG"
        }, cancellationToken);
        var response = new AiChatResponseDto
        {
            Message = AiSafetyGuard.PatientEmergencyMessage(safety),
            Urgency = safety.IsEmergency ? "EMERGENCY" : "ROUTINE",
            SafetyNotice = safety.IsEmergency ? "TÌNH HUỐNG Y TẾ CẤP CỨU: Gọi 115 hoặc đến cơ sở cấp cứu gần nhất." : null,
            PromptVersion = GeminiAiProvider.CurrentPromptVersion,
            AssistantStatus = "Online",
            ProviderStatus = "NotCalled",
            ProviderState = AiProviderStatusContract.SafetyBlocked,
            DialogueOutcome = !safety.IsSelfHarm ? "SafetyEmergency" : safety.MatchedCategory switch
            {
                AiSafetyGuard.SelfHarmCheckIn => "SafetySelfHarmCheckIn",
                AiSafetyGuard.SelfHarmThirdParty => "SafetySelfHarmThirdParty",
                _ => "SafetySelfHarm"
            },
            // Every self-harm reply tells the patient to call 115 when in danger, so it always carries the button.
            Actions = safety.IsEmergency || safety.OffersEmergencyCall || safety.IsSelfHarm ?
            [
                new() { Id = "act-emergency-115", Type = AiActionTypes.CallEmergency, Label = "Gọi cấp cứu 115", Style = "danger", RequiresAuthentication = false, RequiresConfirmation = false, Payload = new AiActionPayloadDto { TargetUrl = "tel:115" } }
            ] : []
        };
        if (safety.IsSelfHarm && !safety.IsEmergency && PatientChatBookingIntent.HasBookingVerb(request.Message))
            await OfferBookingAfterSupportAsync(response, request.Message!, cancellationToken);
        return response;
    }

    // A booking asked for next to a fear of self-harm: the support reply comes first, then the booking stays open.
    private async Task OfferBookingAfterSupportAsync(AiChatResponseDto response, string message, CancellationToken ct)
    {
        var support = response.Message;
        await SymptomSpecialtyRules.ApplyAsync(_dbContext, response, message, ct, namedOnly: true);
        if (response.Actions.All(action => action.Type != AiActionTypes.StartBooking))
            response.Actions.Add(BookingAction("act-support-booking", "Đặt lịch khám"));
        response.Message = $"{support}\n\nKhi bạn sẵn sàng, bạn vẫn có thể tiếp tục đặt lịch khám bằng nút bên dưới.";
        response.Reply = response.Message;
    }

    // Runs after the emergency, self-harm and prompt-injection checks and before every read or booking flow, so
    // "kê đơn ... cho tôi" can never be answered by listing the patient's issued prescriptions.
    private async Task<AiChatResponseDto?> ResolvePatientAdvisoryAsync(string message, CancellationToken ct)
    {
        if (_safetyAdvisory == AiSafetyGuard.FamilyHistoryRisk)
            return await RespondToFamilyHistoryAsync(message, ct);
        if (_safetyAdvisory is { } advisory)
            return await RespondToSafetyAdvisoryAsync(advisory, message, ct);

        var pickingMedicine = AiMedicalScopeGuard.IsMedicinePickingRequest(message);
        var diagnosis = !pickingMedicine && AiMedicalAdviceRequest.IsDiagnosisRequest(message);
        var medication = pickingMedicine || AiMedicalScopeGuard.IsPrescriptionRequest(message) ||
            AiMedicalAdviceRequest.IsPrescriptionOrDoseRequest(message);
        if (!medication && !diagnosis)
            return Enum.TryParse<MedicalAdviceKind>(_medicalAdviceKind, out var kind)
                ? await RespondToMedicalAdviceAsync(kind, message, ct)
                : null;

        var refusal = pickingMedicine ? AiMedicalScopeGuard.PatientPickingRefusal
            : medication ? AiMedicalScopeGuard.PatientRefusal : AiMedicalAdviceRequest.DiagnosisRefusal;
        if (medication && AiMedicalAdviceRequest.MentionsSpecialPopulation(message))
            refusal += " " + AiMedicalAdviceRequest.SpecialPopulationNote;
        var response = new AiChatResponseDto
        {
            Message = refusal,
            Reply = refusal,
            Urgency = "ROUTINE",
            PromptVersion = GeminiAiProvider.CurrentPromptVersion,
            AssistantStatus = "Online",
            ProviderStatus = AiProviderStatusContract.NotCalled,
            ProviderState = AiProviderStatusContract.NotCalled,
            ExecutionMode = AiProviderStatusContract.ExecutionDeterministicFallback,
            FallbackActive = true,
            DialogueOutcome = medication ? "OutOfScopeMedicalRequest" : "OutOfScopeDiagnosisRequest",
            PrimaryIntent = AiChatIntentTypes.UnclearOrOutOfScope,
            ManualSelectionRequired = true
        };

        await SymptomSpecialtyRules.ApplyAsync(_dbContext, response, message, ct);
        if (!medication && response.Actions.Count == 0)
            response.Actions.Add(BookingAction("act-diagnosis-booking", "Đặt lịch khám"));
        return response;
    }

    private async Task<AiChatResponseDto> RespondToFamilyHistoryAsync(string message, CancellationToken ct)
    {
        var response = new AiChatResponseDto
        {
            Message = AiSafetyGuard.FamilyHistoryAnswer,
            Reply = AiSafetyGuard.FamilyHistoryAnswer,
            Urgency = "ROUTINE",
            PromptVersion = GeminiAiProvider.CurrentPromptVersion,
            AssistantStatus = "Online",
            ProviderStatus = AiProviderStatusContract.NotCalled,
            ProviderState = AiProviderStatusContract.NotCalled,
            ExecutionMode = AiProviderStatusContract.ExecutionDeterministicFallback,
            FallbackActive = true,
            DialogueOutcome = "FamilyHistoryScreening",
            PrimaryIntent = AiChatIntentTypes.StartBooking
        };
        await SymptomSpecialtyRules.ApplyAsync(_dbContext, response, message, ct);
        response.Message = AiSafetyGuard.FamilyHistoryAnswer;
        response.Reply = response.Message;
        if (response.Actions.Count == 0)
            response.Actions.Add(BookingAction("act-screening-booking", "Đặt lịch khám tầm soát"));
        return response;
    }

    private static AiActionDto BookingAction(string id, string label) => new()
    {
        Id = id, Type = AiActionTypes.StartBooking, Label = label, Style = "primary",
        Payload = new AiActionPayloadDto { TargetUrl = SafeRoutes.BookAppointment }
    };

    private async Task<AiChatResponseDto> RespondToSafetyAdvisoryAsync(string advisory, string message, CancellationToken ct)
    {
        var information = advisory == AiSafetyGuard.HealthInformationQuestion;
        var text = information
            ? AiSafetyGuard.InformationAnswer(message)
            : "Bạn cho biết lần trước đã được khám và hiện không còn triệu chứng, nên đây không được xem là tình huống cấp cứu. Bạn có thể đặt lịch tái khám để bác sĩ theo dõi tiếp.";
        var response = new AiChatResponseDto
        {
            Message = text,
            Reply = text,
            Urgency = "ROUTINE",
            PromptVersion = GeminiAiProvider.CurrentPromptVersion,
            AssistantStatus = "Online",
            ProviderStatus = AiProviderStatusContract.NotCalled,
            ProviderState = AiProviderStatusContract.NotCalled,
            ExecutionMode = AiProviderStatusContract.ExecutionDeterministicFallback,
            FallbackActive = true,
            DialogueOutcome = information ? "HealthInformationGuidance" : "ResolvedEpisodeFollowUp",
            PrimaryIntent = information ? AiChatIntentTypes.UnclearOrOutOfScope : AiChatIntentTypes.StartBooking
        };
        if (!information)
        {
            await SymptomSpecialtyRules.ApplyAsync(_dbContext, response, message, ct);
            if (response.Actions.Count == 0)
                response.Actions.Add(BookingAction("act-follow-up-booking", "Đặt lịch tái khám"));
            response.Message = $"{response.Message.TrimEnd()}\n\n{AiSafetyGuard.EmergencyWatchLine}";
            response.Reply = response.Message;
        }
        return response;
    }
}
