using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Tools;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private bool _emergencyWatch;
    private bool _headacheWatch;
    private string? _safetyAdvisory;
    private string? _medicalAdviceKind;

    private async Task<AiSafetyGuardResult> InspectPatientSafetyAsync(string message, CancellationToken ct)
    {
        var safety = PatientDangerSigns.Check(message, await _safetyGuard.InspectPatientAsync(message, ct));
        // A plain "tôi bị đau đầu" scores 0.67, only 0.035 above the watch floor, so a small change to the example
        // index would drop its 115 line. A severity word ("dữ dội", "đột ngột") alone does not escalate a headache
        // either, so every headache kept out of EMERGENCY keeps the line without the score.
        var watchedHeadache = !safety.IsEmergency && !safety.IsSelfHarm &&
            (AiSafetyGuard.IsHeadacheWithoutDangerCue(message) || AiSafetyGuard.IsAnyHeadacheMention(message));
        _emergencyWatch = safety.NeedsEmergencyWatch || watchedHeadache;
        _headacheWatch = (safety.NeedsEmergencyWatch && AiSafetyGuard.IsHeadacheMessage(message)) || watchedHeadache;
        _safetyAdvisory = safety.MatchedCategory is AiSafetyGuard.HealthInformationQuestion or AiSafetyGuard.ResolvedEpisode or AiSafetyGuard.FamilyHistoryRisk
            ? safety.MatchedCategory : null;
        _medicalAdviceKind = safety.MedicalAdviceKind;
        return safety;
    }

    // A headache that bge-m3 placed near an emergency but the cue rules kept out of EMERGENCY keeps the 115 line
    // whatever the provider answered (greeting, failure or switched off): that line is its only safety net left.
    private void AppendEmergencyWatch(AiChatResponseDto response)
    {
        if (!_emergencyWatch || response.Urgency == "EMERGENCY" ||
            (response.SpecialtySuggestions.Count == 0 && !_headacheWatch) ||
            response.Message.Contains("115", StringComparison.Ordinal)) return;
        response.Message = $"{response.Message.TrimEnd()}\n\n{AiSafetyGuard.EmergencyWatchLine}";
    }
}
