namespace ClinicManagement.Application.AI;

/// <summary>
/// Truthful provider state shown to clients. Online means the external provider (Gemini)
/// was called for this turn and answered. LocalModel means the clinic's own local LLM
/// (Ollama) wrote the answer and nothing left the clinic. NotCalled means the turn was
/// handled by rules; neither NotCalled nor LocalModel is evidence that Gemini is online.
/// <para>
/// "Provider" in ProviderStatus, ProviderWasCalled, ProviderAttemptCount and
/// ExecutionProviderAssisted always means the external provider. A turn answered by the
/// local LLM reports ExecutionLocalModelAssisted, ProviderWasCalled = false and a
/// ProviderStatus that describes Gemini for that turn (Disabled when it is switched off,
/// NotCalled when it is on but was not used); the local LLM outcome goes in LocalModelStatus.
/// Responses recorded before this split used ProviderAssisted/Success/true for those turns;
/// they are recognisable by ProviderState = LocalModel.
/// </para>
/// </summary>
public static class AiProviderStatusContract
{
    public const string NotCalled = "NotCalled";
    public const string Online = "Online";
    public const string LocalModel = "LocalModel";
    public const string Degraded = "Degraded";
    public const string Unavailable = "Unavailable";
    public const string Disabled = "Disabled";
    public const string SafetyBlocked = "SafetyBlocked";

    public const string ExecutionProviderAssisted = "ProviderAssisted";
    public const string ExecutionDeterministicFallback = "DeterministicFallback";
    public const string ExecutionManualHandoff = "ManualHandoff";
    public const string ExecutionLocalModelAssisted = "LocalModelAssisted";

    public const string LocalModelNotCalled = "NotCalled";
    public const string LocalModelSuccess = "Success";
    public const string LocalModelFailed = "Failed";

    public const string FailureNone = "None";
    public const string FailureRateLimited = "RateLimited";
    public const string FailureTimeout = "Timeout";
    public const string FailureNetworkError = "NetworkError";
    public const string FailureServerError = "ServerError";
    public const string FailureAuthenticationFailed = "AuthenticationFailed";
    public const string FailureModelUnavailable = "ModelUnavailable";
    public const string FailureInvalidResponse = "InvalidResponse";
    public const string FailureSafetyBlocked = "SafetyBlocked";
    public const string FailureCircuitOpen = "CircuitOpen";
    public const string FailureClientCancelled = "ClientCancelled";
    public const string FailureConfigurationDisabled = "ConfigurationDisabled";
    public const string FailureAttemptBudgetExceeded = "AttemptBudgetExceeded";
    public const string FailureUnknown = "UnknownProviderFailure";

    public static string FromProviderResult(string? providerStatus, bool called)
    {
        if (!called) return NotCalled;
        return providerStatus?.Trim() switch
        {
            "Success" or "Healthy" => Online,
            "Disabled" => Disabled,
            "AuthFailure" or "InvalidModelOrEndpoint" or "ProviderCircuitOpen" => Unavailable,
            "Cancelled" or "ClientCancelled" => NotCalled,
            _ => Degraded
        };
    }

    public static string FailureCodeFromProviderStatus(string? providerStatus) => providerStatus?.Trim() switch
    {
        null or "" or "Success" or "Healthy" => FailureNone,
        "RateLimited" => FailureRateLimited,
        "Timeout" => FailureTimeout,
        "NetworkError" => FailureNetworkError,
        "ProviderServerError" or "ServerError" => FailureServerError,
        "AuthFailure" or "AuthenticationFailed" => FailureAuthenticationFailed,
        "InvalidModelOrEndpoint" or "ModelUnavailable" => FailureModelUnavailable,
        "InvalidResponse" => FailureInvalidResponse,
        "SafetyBlocked" => FailureSafetyBlocked,
        "ProviderCircuitOpen" or "CircuitOpen" => FailureCircuitOpen,
        "Cancelled" or "ClientCancelled" => FailureClientCancelled,
        "Disabled" or "ConfigurationDisabled" => FailureConfigurationDisabled,
        "AttemptBudgetExceeded" => FailureAttemptBudgetExceeded,
        _ => FailureUnknown
    };

    /// <summary>
    /// Only provider reliability failures count toward the shared circuit. A
    /// caller cancellation or a configuration/authentication error must not
    /// make healthy traffic unavailable to other users.
    /// </summary>
    public static bool IsCircuitFailure(string? providerStatus) => providerStatus?.Trim() switch
    {
        "Timeout" or "NetworkError" or "RateLimited" or "ProviderServerError" or "ServerError" or
        FailureTimeout or FailureNetworkError or FailureRateLimited or FailureServerError => true,
        _ => false
    };

    public static bool IsClientCancellation(string? providerStatus) =>
        string.Equals(providerStatus, "Cancelled", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(providerStatus, "ClientCancelled", StringComparison.OrdinalIgnoreCase);
}
