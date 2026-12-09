using System.Globalization;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Infrastructure.AI.FollowUp;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.ChatBooking;

public static class PatientChatBookingSteps
{
    /// <summary>The generic booking reply was shown; only a direct booking answer continues from it.</summary>
    public const string Start = "start";
    public const string Date = "date";
    public const string Part = "part";
    public const string Specialty = "specialty";
    public const string Slot = "slot";
}

/// <summary>
/// A new booking being collected in patient chat. It lives in the chat session's own AiSessions row
/// next to the follow-up state, so it ends with the session and never reaches another account.
/// </summary>
public sealed record PatientChatBookingState
{
    public const string Intent = "ChatBooking";

    public string Step { get; init; } = PatientChatBookingSteps.Start;
    public int Day { get; init; }
    public BookingDayPart Part { get; init; }
    public int TimeMinutes { get; init; } = -1;
    public long SpecialtyId { get; init; }
    public bool AnySpecialty { get; init; }
    public bool Earliest { get; init; }
    public bool PartAsked { get; init; }
    public string? DraftId { get; init; }
    public string Anchor { get; init; } = string.Empty;

    public DateOnly? Date => Day > 0 ? DateOnly.FromDayNumber(Day) : null;
    public TimeOnly? Time => TimeMinutes >= 0 ? new TimeOnly(TimeMinutes / 60, TimeMinutes % 60) : null;

    public IReadOnlyDictionary<string, string> ToEntities() => new Dictionary<string, string>
    {
        ["booking.step"] = Step,
        ["booking.day"] = Day.ToString(CultureInfo.InvariantCulture),
        ["booking.part"] = ((byte)Part).ToString(CultureInfo.InvariantCulture),
        ["booking.time"] = TimeMinutes.ToString(CultureInfo.InvariantCulture),
        ["booking.specialty"] = SpecialtyId.ToString(CultureInfo.InvariantCulture),
        ["booking.anySpecialty"] = AnySpecialty ? "1" : "0",
        ["booking.earliest"] = Earliest ? "1" : "0",
        ["booking.partAsked"] = PartAsked ? "1" : "0",
        ["booking.draft"] = DraftId ?? string.Empty,
        ["booking.anchor"] = Anchor
    };

    public static PatientChatBookingState? FromEntities(IReadOnlyDictionary<string, string>? entities)
    {
        if (entities is null || !entities.TryGetValue("booking.step", out var step) || string.IsNullOrEmpty(step)) return null;
        string Get(string key) => entities.TryGetValue(key, out var value) ? value : string.Empty;
        int Int(string key, int fallback) => int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;
        return new PatientChatBookingState
        {
            Step = step, Day = Int("booking.day", 0), Part = (BookingDayPart)Math.Clamp(Int("booking.part", 0), 0, 4),
            TimeMinutes = Math.Clamp(Int("booking.time", -1), -1, 24 * 60 - 1),
            SpecialtyId = long.TryParse(Get("booking.specialty"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var specialty) ? specialty : 0,
            AnySpecialty = Get("booking.anySpecialty") == "1", Earliest = Get("booking.earliest") == "1",
            PartAsked = Get("booking.partAsked") == "1", DraftId = Get("booking.draft") is { Length: > 0 } draft ? draft : null,
            Anchor = Get("booking.anchor")
        };
    }
}

internal static class PatientChatBookingStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The state applies only while the message that last advanced it is one of the latest user turns
    /// the client still shows; a cleared conversation or another tab starts without it.
    /// </summary>
    public static async Task<PatientChatBookingState?> LoadVisibleAsync(AppDbContext db, string? sessionId, Guid? userId, DateTime nowUtc,
        IReadOnlyList<ChatMessageDto>? context, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || userId is null || context is null) return null;
        var json = await db.AiSessions.AsNoTracking()
            .Where(x => x.SessionId == sessionId && x.UserId == userId && x.IsActive && x.ExpiresAtUtc > nowUtc)
            .Select(x => x.ConversationStateJson).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(json)) return null;
        PatientChatBookingState? state;
        try
        {
            var memory = JsonSerializer.Deserialize<AiConversationMemoryState>(json, JsonOptions);
            state = memory?.LastIntent == PatientChatBookingState.Intent ? PatientChatBookingState.FromEntities(memory.ConfirmedEntities) : null;
        }
        catch (JsonException)
        {
            return null;
        }
        return state is not null && state.Anchor.Length > 0 && context.Where(m => m.Role == "user").TakeLast(2)
            .Any(m => string.Equals(PatientFollowUpStore.Fingerprint(m.Content), state.Anchor, StringComparison.Ordinal))
            ? state : null;
    }
}
