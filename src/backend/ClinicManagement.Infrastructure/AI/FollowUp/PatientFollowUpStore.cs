using System.Text.Json;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.FollowUp;

/// <summary>
/// Keeps the patient chat follow-up state in the chat session's own AiSessions row
/// (same lifetime as the session). Patient copilot turns use other session ids,
/// so this never shares a row with the staff/patient copilot memory.
/// </summary>
internal static class PatientFollowUpStore
{
    private const string PatientRole = "Patient";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<AiFollowUpState?> LoadAsync(AppDbContext db, string? sessionId, Guid? userId, DateTime nowUtc, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || userId is null) return null;
        var json = await db.AiSessions.AsNoTracking()
            .Where(x => x.SessionId == sessionId && x.UserId == userId && x.IsActive && x.ExpiresAtUtc > nowUtc)
            .Select(x => x.ConversationStateJson).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var state = JsonSerializer.Deserialize<AiConversationMemoryState>(json, JsonOptions);
            return state?.Role == PatientRole ? state.FollowUp : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static Task SaveAsync(AppDbContext db, string? sessionId, Guid? userId, AiFollowUpState? state, CancellationToken ct,
        ChatBooking.PatientChatBookingState? booking = null)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || userId is null) return Task.CompletedTask;
        var json = state is null && booking is null ? null : JsonSerializer.Serialize(new AiConversationMemoryState
        {
            Role = PatientRole, FollowUp = state, SanitizedSummary = $"role={PatientRole};topic={state?.Topic ?? ChatBooking.PatientChatBookingState.Intent}",
            LastIntent = booking is null ? null : ChatBooking.PatientChatBookingState.Intent,
            ConfirmedEntities = booking?.ToEntities() ?? new Dictionary<string, string>()
        }, JsonOptions);
        return db.AiSessions.Where(x => x.SessionId == sessionId && x.UserId == userId)
            .ExecuteUpdateAsync(x => x.SetProperty(s => s.ConversationStateJson, json), ct);
    }

    public static string Fingerprint(string? message)
    {
        var text = AiTextNormalizer.NormalizeForComparison(message);
        return text.Length > 200 ? text[..200] : text;
    }

    /// <summary>
    /// The state only applies while the question that produced it is still one of the
    /// last <see cref="AiFollowUpState.MaxTurns"/> user turns shown in the chat; clearing
    /// the conversation removes that history, so the state no longer applies.
    /// </summary>
    public static bool IsVisible(AiFollowUpState state, IReadOnlyList<ChatMessageDto>? context) =>
        state.Anchor is { Length: > 0 } anchor && state.Turns < AiFollowUpState.MaxTurns && context is not null &&
        context.Where(m => m.Role == "user").TakeLast(AiFollowUpState.MaxTurns)
            .Any(m => string.Equals(Fingerprint(m.Content), anchor, StringComparison.Ordinal));
}
