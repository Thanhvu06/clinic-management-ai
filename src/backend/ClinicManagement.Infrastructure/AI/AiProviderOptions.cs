namespace ClinicManagement.Infrastructure.AI;

public class AiProviderOptions
{
    public const string SectionName = "AiProvider";
    
    public bool IsEnabled { get; set; } = false;
    public bool PatientChatOnly { get; set; }
    public string ProviderName { get; set; } = "Gemini";
    public string ProviderUrl { get; set; } = "https://generativelanguage.googleapis.com";
    public string ApiKey { get; set; } = string.Empty;
    private string? _modelName;
    public string ModelName
    {
        get => _modelName ?? "gemini-3.6-flash";
        set => _modelName = value;
    }

    internal string PatientModelName => string.IsNullOrWhiteSpace(_modelName) ? "gemini-4-hydrogen" : _modelName.Trim();
    public int TimeoutSeconds { get; set; } = 10;
    public int MaxOutputTokens { get; set; } = 1024;
    /// <summary>Total request budget, including bounded retries and retry delays.</summary>
    public int MaxAttempts { get; set; } = 3;
    public int RetryBaseDelayMilliseconds { get; set; } = 250;
    public int CircuitFailureThreshold { get; set; } = 3;
    public int CircuitCooldownSeconds { get; set; } = 30;

    internal string? EnvironmentKeySource { get; private set; }

    public void ApplyEnvironmentKey(string? key)
    {
        ApiKey = key?.Trim() ?? string.Empty;
        EnvironmentKeySource = ApiKey.Length > 0 ? "GEMINI_API_KEY" : "NotConfigured";
        IsEnabled = IsEnabled && ApiKey.Length > 0;
        TimeoutSeconds = Math.Clamp(TimeoutSeconds, 1, 10);
    }
}
