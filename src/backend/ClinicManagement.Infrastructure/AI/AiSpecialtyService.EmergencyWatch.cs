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
        var intensityOnly = !safety.IsEmergency && !safety.IsSelfHarm && AiSafetyGuard.IsHeadacheIntensityOnly(message);
        _emergencyWatch = safety.NeedsEmergencyWatch || intensityOnly;
        _headacheWatch = (safety.NeedsEmergencyWatch && AiSafetyGuard.IsHeadacheMessage(message)) || intensityOnly;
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
