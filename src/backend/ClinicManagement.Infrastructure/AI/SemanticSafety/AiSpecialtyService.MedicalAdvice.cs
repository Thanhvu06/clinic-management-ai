using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Infrastructure.AI.SemanticSafety;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    // Reached only when the older prescribing, dose and diagnosis rules did not match, so their replies are unchanged.
    private async Task<AiChatResponseDto> RespondToMedicalAdviceAsync(MedicalAdviceKind kind, string message, CancellationToken ct)
    {
        var refusal = AiMedicalAdviceRequest.Refusal(kind, message);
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
            DialogueOutcome = kind == MedicalAdviceKind.LabResult ? "OutOfScopeDiagnosisRequest" : "OutOfScopeMedicalRequest",
            PrimaryIntent = AiChatIntentTypes.UnclearOrOutOfScope,
            ManualSelectionRequired = true
        };

        await SymptomSpecialtyRules.ApplyAsync(_dbContext, response, message, ct);
        if (response.SpecialtySuggestions.Count > 0 && response.Actions.Count == 0)
            response.Actions.Add(BookingAction("act-advice-booking", "Đặt lịch khám"));
        return response;
    }
}
