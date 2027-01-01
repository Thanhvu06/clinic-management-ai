using System.ComponentModel.DataAnnotations;

namespace ClinicManagement.Application.AI.DTOs;

public sealed class AiBookingWizardRequestDto
{
    [Required, MaxLength(128), RegularExpression("^[A-Za-z0-9_-]+$")]
    public string SessionId { get; set; } = string.Empty;
    [Required, RegularExpression("^(start|pick|back|reason|text)$")]
    public string Step { get; set; } = "start";
    [MaxLength(512)] public string? OptionToken { get; set; }
    [MaxLength(200)] public string? Text { get; set; }
    [MaxLength(500)] public string? TypedMessage { get; set; }
    // Length and safety errors are returned without reflecting the submitted text.
    [MaxLength(2000)] public string? Reason { get; set; }
    [MaxLength(256)] public string? CurrentRoute { get; set; }
    [MaxLength(16)] public string? Locale { get; set; }
    // Optional typed doctor/specialty name, read only on "start" and matched
    // server-side against the same lists the wizard shows. Never an ID.
    [MaxLength(120)] public string? Hint { get; set; }
    [Range(1, long.MaxValue)] public long? DoctorId { get; set; }
    [Range(1, long.MaxValue)] public long? SpecialtyId { get; set; }
}

public sealed record AiBookingWizardOptionDto(string Token, string Label, string? Hint = null);
public sealed class AiBookingWizardSummaryDto
{
    public string? SpecialtyName { get; set; }
    public string? DoctorName { get; set; }
    public string? FacilityName { get; set; }
    public bool RequiresFacilitySelection { get; set; }
    public string? SlotDate { get; set; }
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }
    public bool ReasonProvided { get; set; }
}

public sealed class AiBookingWizardResponseDto
{
    public string Step { get; set; } = "specialty";
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public List<AiBookingWizardOptionDto> Options { get; set; } = new();
    public bool CanGoBack { get; set; }
    public string? BackToken { get; set; }
    public string? ReasonToken { get; set; }
    public string? TextToken { get; set; }
    public AiBookingWizardSummaryDto? Summary { get; set; }
    public AiActionDto? ReviewAction { get; set; }
    // The same confirmation the review prompt names, so the chat shows one confirm button.
    public AiActionDto? ConfirmAction { get; set; }
    public List<AiActionDto> Actions { get; set; } = new();
    public IReadOnlyList<AiSuggestionItemDto> Suggestions { get; set; } = Array.Empty<AiSuggestionItemDto>();
    public string AssistantMode { get; set; } = "Ready";
    public string? ErrorCode { get; set; }
    public bool ProviderWasCalled { get; set; } = false;
    public bool RouteToChat { get; set; }
    // The /ai/chat reply for typed text the patient safety screen stopped; the client shows it in place of the wizard.
    public AiChatResponseDto? PatientSafety { get; set; }
}
