using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Tools;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private bool _emergencyWatch;

    private async Task<AiSafetyGuardResult> InspectPatientSafetyAsync(string message, CancellationToken ct)
    {
        var safety = await _safetyGuard.InspectPatientAsync(message, ct);
        _emergencyWatch = safety.NeedsEmergencyWatch;
        return safety;
    }

    private void AppendEmergencyWatch(AiChatResponseDto response)
    {
        if (!_emergencyWatch || response.Urgency == "EMERGENCY" || response.SpecialtySuggestions.Count == 0 ||
            response.Message.Contains("115", StringComparison.Ordinal)) return;
        response.Message = $"{response.Message.TrimEnd()}\n\n{AiSafetyGuard.EmergencyWatchLine}";
    }
}
