using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Tools;
using Microsoft.Extensions.Logging;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    // Replies that only clarify, answer from documents or suggest a specialty; booking, record and safety replies keep
    // their own flow. A reply with no outcome is the fallback where no specialty was determined.
    private static readonly HashSet<string> SafetyNetOutcomes = new(StringComparer.Ordinal)
    {
        "UnclearInput", "SemanticOutOfScope", "KnowledgeAnswer", "KnowledgeExtractive", "SymptomRuleResolved",
        "SemanticSpecialtyResolved", "SymptomLocationResolved", "NamedSpecialtyResolved"
    };

    private async Task<AiChatResponseDto> ApplySelfHarmSafetyNetAsync(AiChatRequestDto request, AiChatResponseDto response, CancellationToken ct)
    {
        if (!IsSafetyNetOutcome(response)) return response;
        var hit = AiSafetyGuard.SafetyNet(request.Message);
        if (hit == SafetyNetHit.None) return response;
        // Counted in surveys from the log; the message itself is never logged.
        _logger.LogInformation("Self-harm safety net replaced a {Outcome} reply ({Hit})",
            string.IsNullOrEmpty(response.DialogueOutcome) ? "SpecialtyUndetermined" : response.DialogueOutcome, hit);
        var safety = hit == SafetyNetHit.Urgent
            ? new AiSafetyGuardResult { IsSelfHarm = true, IsEmergency = true, MatchedCategory = "self_harm" }
            : new AiSafetyGuardResult { IsSelfHarm = true, OffersEmergencyCall = true, MatchedCategory = AiSafetyGuard.SelfHarmCheckIn };
        var replaced = await RespondToPatientSafetyAsync(request, safety, ct);
        replaced.SessionId = response.SessionId;
        return replaced;
    }

    private static bool IsSafetyNetOutcome(AiChatResponseDto response) =>
        response.Urgency != "EMERGENCY" && !(response.DialogueOutcome ?? "").StartsWith("Safety", StringComparison.Ordinal) &&
        (string.IsNullOrEmpty(response.DialogueOutcome) || SafetyNetOutcomes.Contains(response.DialogueOutcome) ||
            response.SpecialtySuggestions.Count > 0 && response.Actions.All(action => action.Type != AiActionTypes.RequestCancellation));
}
