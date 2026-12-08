using ClinicManagement.Application.AI;
using Microsoft.Extensions.Logging;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// Development hosts load user secrets, which can silently replace the patient model;
/// one startup line makes the model actually in use visible in every run log.
/// </summary>
public static class AiProviderStartupLog
{
    public static void LogPatientModel(ILogger logger, AiProviderConfigurationSnapshot snapshot)
    {
        if (!snapshot.IsEnabled)
            return;

        logger.LogInformation(
            "Patient AI provider {ProviderName} enabled with model {PatientModelName} (source: {PatientModelSource}).",
            snapshot.ProviderName,
            snapshot.PatientModelName,
            snapshot.PatientModelSource);
    }
}
