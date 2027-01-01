using System.Text.Json;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Infrastructure.AI.ChatBooking;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClinicManagement.Infrastructure.AI.SemanticSafety;

public sealed record PatientSafetyScreening(AiSafetyGuardResult Safety, AiChatResponseDto? Reply);

/// <summary>
/// The patient safety layers of /ai/chat (rule and semantic emergency/self-harm gates, then the end-of-pipeline
/// self-harm net) with the reply they produce, shared by every endpoint that takes text a patient typed, so the
/// same sentence gets the same outcome, urgency, text and buttons whichever path it was sent through.
/// </summary>
public sealed class PatientSafetyScreen(
    IAiSafetyGuard guard, IAiAuditService audit, AppDbContext db, ICurrentUserService currentUser,
    ILogger<PatientSafetyScreen>? logger = null)
{
    private readonly ILogger _logger = logger ?? NullLogger<PatientSafetyScreen>.Instance;

    public Task<AiSafetyGuardResult> InspectAsync(string? message, CancellationToken ct) =>
        guard.InspectPatientAsync(message ?? string.Empty, ct);

    internal static AiSafetyGuardResult? SafetyNet(string? message) => AiSafetyGuard.SafetyNet(message) switch
    {
        SafetyNetHit.Urgent => new AiSafetyGuardResult { IsSelfHarm = true, IsEmergency = true, MatchedCategory = "self_harm" },
        SafetyNetHit.CheckIn => new AiSafetyGuardResult { IsSelfHarm = true, OffersEmergencyCall = true, MatchedCategory = AiSafetyGuard.SelfHarmCheckIn },
        _ => null
    };

    /// <summary>
    /// Screens text typed outside /ai/chat (booking wizard, quick reads). The net runs whatever the text would
    /// otherwise have done there, since a wizard step or a read has no clarifying reply for the net to replace.
    /// </summary>
    public async Task<PatientSafetyScreening> ScreenTypedAsync(string? message, string? sessionId, CancellationToken ct, string? auditSource = null)
    {
        var safety = await InspectAsync(message, ct);
        if (string.IsNullOrWhiteSpace(message)) return new(safety, null);
        if (safety.IsEmergency || safety.IsSelfHarm) return new(safety, await RespondAsync(message, safety, sessionId, ct, auditSource));
        if (SafetyNet(message) is not { } net) return new(safety, null);
        _logger.LogInformation("Self-harm safety net screened typed text outside chat ({Category})", net.MatchedCategory);
        return new(safety, await RespondAsync(message, net, sessionId, ct, auditSource));
    }

    public async Task<AiChatResponseDto> RespondAsync(string? message, AiSafetyGuardResult safety, string? sessionId, CancellationToken ct,
        string? auditSource = null)
    {
        await audit.LogActionAsync(new AiAuditLogEntry
        {
            UserId = currentUser.UserId,
            SessionId = sessionId,
            ActionType = "SafetyGuard",
            Outcome = safety.IsSelfHarm ? "SELF_HARM" : "EMERGENCY",
            ErrorCode = safety.IsSelfHarm ? "SELF_HARM_RISK" : "EMERGENCY_RED_FLAG",
            // Only the path is recorded, never the text.
            MetadataJson = auditSource is null ? null : JsonSerializer.Serialize(new { source = auditSource, operation = "safety", providerWasCalled = false })
        }, ct);
        var response = new AiChatResponseDto
        {
            Message = AiSafetyGuard.PatientEmergencyMessage(safety),
            Urgency = safety.IsEmergency ? "EMERGENCY" : "ROUTINE",
            SafetyNotice = safety.IsEmergency ? "TÌNH HUỐNG Y TẾ CẤP CỨU: Gọi 115 hoặc đến cơ sở cấp cứu gần nhất." : null,
            PromptVersion = GeminiAiProvider.CurrentPromptVersion,
            AssistantStatus = "Online",
            ProviderStatus = "NotCalled",
            ProviderState = AiProviderStatusContract.SafetyBlocked,
            DialogueOutcome = !safety.IsSelfHarm ? "SafetyEmergency" : safety.MatchedCategory switch
            {
                AiSafetyGuard.SelfHarmCheckIn => "SafetySelfHarmCheckIn",
                AiSafetyGuard.SelfHarmThirdParty => "SafetySelfHarmThirdParty",
                _ => "SafetySelfHarm"
            },
            // Every self-harm reply tells the patient to call 115 when in danger, so it always carries the button.
            Actions = safety.IsEmergency || safety.OffersEmergencyCall || safety.IsSelfHarm ?
            [
                new() { Id = "act-emergency-115", Type = AiActionTypes.CallEmergency, Label = "Gọi cấp cứu 115", Style = "danger", RequiresAuthentication = false, RequiresConfirmation = false, Payload = new AiActionPayloadDto { TargetUrl = "tel:115" } }
            ] : []
        };
        if (safety.IsSelfHarm && !safety.IsEmergency && PatientChatBookingIntent.HasBookingVerb(message))
            await OfferBookingAfterSupportAsync(response, message!, ct);
        return response;
    }

    // A booking asked for next to a fear of self-harm: the support reply comes first, then the booking stays open.
    private async Task OfferBookingAfterSupportAsync(AiChatResponseDto response, string message, CancellationToken ct)
    {
        var support = response.Message;
        await SymptomSpecialtyRules.ApplyAsync(db, response, message, ct, namedOnly: true);
        if (response.Actions.All(action => action.Type != AiActionTypes.StartBooking))
            response.Actions.Add(new AiActionDto
            {
                Id = "act-support-booking", Type = AiActionTypes.StartBooking, Label = "Đặt lịch khám", Style = "primary",
                Payload = new AiActionPayloadDto { TargetUrl = SafeRoutes.BookAppointment }
            });
        response.Message = $"{support}\n\nKhi bạn sẵn sàng, bạn vẫn có thể tiếp tục đặt lịch khám bằng nút bên dưới.";
        response.Reply = response.Message;
    }
}
