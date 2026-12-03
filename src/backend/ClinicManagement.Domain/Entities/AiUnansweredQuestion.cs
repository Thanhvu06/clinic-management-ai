namespace ClinicManagement.Domain.Entities;

/// <summary>A chatbot turn the assistant could not answer. Only the masked question is stored, never the reply.</summary>
public class AiUnansweredQuestion
{
    public long Id { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Outcome { get; set; } = string.Empty;
    public string IntentGroup { get; set; } = string.Empty;
    public string MaskedQuestion { get; set; } = string.Empty;
    public string Fingerprint { get; set; } = string.Empty;
}
