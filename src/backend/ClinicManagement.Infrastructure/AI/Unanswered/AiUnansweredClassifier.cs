using System.Text.RegularExpressions;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Application.AI.Unanswered;

namespace ClinicManagement.Infrastructure.AI.Unanswered;

public static class AiUnansweredClassifier
{
    private static readonly HashSet<string> UnsupportedSubIntents = new(StringComparer.Ordinal)
    {
        "StaffLookupUnsupported", AiPlannerErrorCodes.ToolNotAllowed
    };

    private static readonly HashSet<string> NonErrorProviderFailures = new(StringComparer.Ordinal)
    {
        AiProviderStatusContract.FailureNone, AiProviderStatusContract.FailureConfigurationDisabled,
        AiProviderStatusContract.FailureSafetyBlocked, AiProviderStatusContract.FailureClientCancelled
    };

    private static readonly (string Group, Regex Pattern)[] Groups =
    [
        ("Thống kê, báo cáo", Rx(@"\b(?:thong ke|bao cao|ti le|ty le|so sanh|so voi|bao nhieu|trung binh|cai thien)\b")),
        ("Thanh toán, doanh thu", Rx(@"\b(?:doanh thu|thanh toan|hoa don|vien phi|chi phi|bao hiem|gia|tien)\b")),
        ("Thuốc, kho", Rx(@"\b(?:thuoc|don thuoc|toa|ton kho|kho|lo thuoc)\b")),
        ("Cận lâm sàng", Rx(@"\b(?:xet nghiem|can lam sang|chi dinh|sieu am|x quang|ket qua)\b")),
        ("Lịch hẹn", Rx(@"\b(?:lich hen|dat lich|lich kham|huy lich|doi lich|cuoc hen|slot|khung gio|gio trong)\b")),
        ("Bệnh nhân, hồ sơ", Rx(@"\b(?:benh nhan|nguoi benh|ho so|benh an|tien su|chan doan|di ung)\b")),
        ("Nhân sự, lịch trực", Rx(@"\b(?:lich truc|ca truc|lich lam viec|nghi phep|luong|nhan vien|bac si)\b")),
        ("Triệu chứng, tư vấn", Rx(@"\b(?:dau|sot|ho|trieu chung|benh gi|kham khoa nao|met|non)\b"))
    ];

    private static readonly Regex Fillers = Rx(@"\b(?:vui long|lam on|cho toi|giup toi|giup minh|cho minh|a|nhe|nha|vay|oi|giup|dum|xin|ban|ad|admin|nhi|ha)\b");

    public static string? ForStaff(AiCopilotResponseDto response)
    {
        if (response.AssistantMode == AiAssistantModes.SafetyBlocked) return null;
        var toolsRan = response.ExecutedToolNames.Count > 0;
        if (response.AssistantMode == AiAssistantModes.Unavailable) return AiUnansweredOutcomes.Error;
        if (toolsRan) return response.AssistantMode == AiAssistantModes.Degraded ? AiUnansweredOutcomes.Error : null;
        if (response.ProviderWasCalled && response.ProviderState is AiProviderStatusContract.Degraded or AiProviderStatusContract.Unavailable &&
            !NonErrorProviderFailures.Contains(response.ProviderFailureCode))
            return AiUnansweredOutcomes.Error;
        if (response.SubIntent is { } subIntent && UnsupportedSubIntents.Contains(subIntent) ||
            response.ErrorCode == "MEDICAL_PRESCRIPTION_OUT_OF_SCOPE")
            return AiUnansweredOutcomes.Unsupported;
        if (response.Intent == AiChatIntentTypes.UnclearOrOutOfScope ||
            response.Intent == AiChatIntentTypes.ClarificationRequired && response.PlannerMode == AiPlannerModes.Fallback &&
            response.SubIntent is null)
            return AiUnansweredOutcomes.Unclear;
        return null;
    }

    public static string? ForPatient(AiChatResponseDto response)
    {
        var outcome = response.DialogueOutcome ?? "";
        if (outcome.StartsWith("Safety", StringComparison.Ordinal)) return null;
        if (response.UnansweredReason == AiUnansweredReasons.MissingInfo) return AiUnansweredOutcomes.MissingInfo;
        if (response.UnansweredReason == AiUnansweredReasons.OutOfScope) return AiUnansweredOutcomes.Unsupported;
        if (outcome is "ToolUnavailable" or "ProviderUnavailable" || response.AssistantStatus == "Offline")
            return AiUnansweredOutcomes.Error;
        if (outcome == "OutOfScopeMedicalRequest") return AiUnansweredOutcomes.Unsupported;
        if (outcome == "UnclearInput") return AiUnansweredOutcomes.Unclear;
        return null;
    }

    public static string IntentGroup(string question)
    {
        var text = AiTextNormalizer.NormalizeForComparison(question);
        return Groups.FirstOrDefault(g => g.Pattern.IsMatch(text)).Group ?? "Khác";
    }

    public static string Fingerprint(string maskedQuestion)
    {
        var text = AiTextNormalizer.NormalizeForComparison(maskedQuestion);
        text = Regex.Replace(text, @"\d+", "#");
        text = Regex.Replace(text, @"[^\p{L}#\[\]\s]", " ");
        text = Fillers.Replace(text, " ");
        text = Regex.Replace(text, @"\s+", " ").Trim();
        return text.Length > 500 ? text[..500] : text;
    }

    private static Regex Rx(string pattern) => new(pattern, RegexOptions.CultureInvariant | RegexOptions.Compiled);
}
