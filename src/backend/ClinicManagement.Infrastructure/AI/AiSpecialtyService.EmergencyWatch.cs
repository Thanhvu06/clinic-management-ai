using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Tools;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private bool _emergencyWatch;
    private bool _headacheWatch;

    private async Task<AiSafetyGuardResult> InspectPatientSafetyAsync(string message, CancellationToken ct)
    {
        var safety = await _safetyGuard.InspectPatientAsync(message, ct);
        // A plain "tôi bị đau đầu" scores 0.67, only 0.035 above the watch floor, so a small change to the example
        // index would drop its 115 line; any headache the cue rules kept out of EMERGENCY keeps it without the score.
        var cueFreeHeadache = !safety.IsEmergency && !safety.IsSelfHarm && AiSafetyGuard.IsHeadacheWithoutDangerCue(message);
        _emergencyWatch = safety.NeedsEmergencyWatch || cueFreeHeadache;
        _headacheWatch = (safety.NeedsEmergencyWatch && AiSafetyGuard.IsHeadacheMessage(message)) || cueFreeHeadache;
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
