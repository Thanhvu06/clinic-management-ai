using System.Text.Json;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Application.AI.Tools;

namespace ClinicManagement.Infrastructure.AI.Planning;

/// <summary>
/// Staff follow-up questions ("còn tuần này thì sao?", "khoa nào đóng góp nhiều nhất?") are
/// rewritten into a full question from the last answered lookup and routed again, so they get
/// exactly the tool, role check and arguments a typed question would.
/// </summary>
internal static class StaffCopilotFollowUp
{
    private static readonly HashSet<string> TrackedTools = new(StringComparer.Ordinal)
    {
        "admin.compare_revenue", "admin.revenue_by_department", "admin.compare_overview", "admin.count_appointments",
        "admin.analyze_no_shows", "admin.list_open_visits", "admin.unanswered_questions", "admin.operational_suggestions",
        "reception.list_appointments_by_date", "reception.list_available_slots", "doctor.period_stats", "doctor.list_cases_by_date"
    };
    private static readonly HashSet<string> RevenueTools = new(StringComparer.Ordinal)
    {
        "admin.compare_revenue", "admin.revenue_by_department", "admin.compare_overview"
    };
    private static readonly HashSet<string> AppointmentCountTools = new(StringComparer.Ordinal)
    {
        "admin.count_appointments", "reception.list_appointments_by_date"
    };

    private static readonly Regex FollowUpFiller = new(@"\b(?:the|vay|con|thi|sao|the nao|ra sao|nua|nhi|a|nhe|thi sao|trong|cua)\b", RegexOptions.CultureInvariant);
    private static readonly Regex DepartmentQuestion = new(
        @"\bkhoa nao\b.*\b(?:dong gop|nhieu nhat|cao nhat|lon nhat|dong nhat|it nhat|thap nhat)\b|^(?:con |the )?(?:chia |tach |xem )?theo (?:tung )?(?:chuyen )?khoa\b",
        RegexOptions.CultureInvariant);
    private static readonly Regex OtherTopic = new(@"\b(?:vang mat|bo hen|luot kham dang mo|cau hoi|ton kho|thuoc|nghi phep)\b", RegexOptions.CultureInvariant);

    public static AiPlannerDecision? Plan(AiCopilotPlanningContext context, string text)
    {
        if (!StaffCopilotLookupRouting.Applies(context.Role) || context.Memory?.FollowUp is not { Query: { Length: > 0 } query } state ||
            state.Turns >= AiFollowUpState.MaxTurns || !TrackedTools.Contains(state.Topic))
            return null;

        string? rewritten = null;
        if (DepartmentQuestion.IsMatch(text) && !OtherTopic.IsMatch(text))
        {
            var period = StaffCopilotPeriod.Phrase(text) ?? CurrentPhrase(query);
            if (RevenueTools.Contains(state.Topic))
                rewritten = $"doanh thu theo khoa {period}".Trim();
            else if (AppointmentCountTools.Contains(state.Topic))
                rewritten = $"{StaffCopilotPeriod.WithoutDates(query).Trim()} khoa nao dong nhat {period}".Trim();
        }
        else if (StaffCopilotPeriod.Phrase(text) is { } phrase && IsOnlyPeriod(text))
        {
            rewritten = state.Topic == "admin.compare_revenue"
                ? RevenueComparisonQuery(phrase)
                : $"{StaffCopilotPeriod.WithoutDates(query).Trim()} {phrase}";
        }
        if (rewritten is null) return null;

        var decision = StaffCopilotLookupRouting.Plan(context, Regex.Replace(rewritten, @"\s+", " ").Trim());
        return decision is { SubIntent: "StaffLookup" } ? decision : null;
    }

    /// <summary>The state to keep after a turn: a fresh topic, the aged previous one, or nothing.</summary>
    public static AiFollowUpState? Next(AiActorRole role, AiFollowUpState? previous, AiPlannerDecision decision, IReadOnlyList<AiToolExecutionResult> results)
    {
        if (!StaffCopilotLookupRouting.Applies(role)) return null;
        if (results.Count > 0)
        {
            var call = decision.ToolCalls.Count == 1 ? decision.ToolCalls[0] : null;
            return call is not null && TrackedTools.Contains(call.Name) && results.All(r => r.Status == "completed") &&
                call.Arguments.ValueKind == JsonValueKind.Object && call.Arguments.TryGetProperty("query", out var query) &&
                query.GetString() is { Length: > 0 and <= 500 } text
                ? new AiFollowUpState { Topic = call.Name, Query = text }
                : null;
        }
        return previous is null || previous.Turns + 1 >= AiFollowUpState.MaxTurns ? null
            : new AiFollowUpState { Topic = previous.Topic, Query = previous.Query, Turns = previous.Turns + 1 };
    }

    private static bool IsOnlyPeriod(string text)
    {
        var rest = FollowUpFiller.Replace(StaffCopilotPeriod.WithoutDates(text), " ");
        return Regex.Replace(rest, @"[^\p{L}\p{N}]+", "").Length == 0;
    }

    private static string CurrentPhrase(string query) =>
        StaffCopilotPeriod.Phrase(Regex.Split(query, @"\b(?:so voi|voi)\b", RegexOptions.CultureInvariant)[0]) ?? "";

    private static string RevenueComparisonQuery(string phrase) => $"doanh thu {phrase} so voi ky truoc";
}
