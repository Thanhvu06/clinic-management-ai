using System.Text.RegularExpressions;

namespace ClinicManagement.Infrastructure.AI;

public sealed partial class AiSafetyGuard
{
    private static readonly string[] HeadacheTerms =
    [
        "đau đầu", "nhức đầu", "đau nửa đầu", "nhức nửa đầu", "đầu đau", "đầu nhức", "đầu hơi đau", "đầu hơi nhức", "đau vùng đầu", "căng đầu", "nặng đầu"
    ];

    // Red flags of secondary headache that DangerCues does not already cover.
    private static readonly string[] HeadacheDangerCues =
    [
        "nhất đời", "nhất từ trước", "chưa từng", "sét đánh", "nôn", "ói", "yếu tay", "yếu chân", "yếu người",
        "không cử động", "cử động khó", "nhìn mờ", "mờ mắt", "mất thị lực", "ngã", "té", "chấn thương", "va chạm",
        "mang thai", "có thai", "sau sinh", "ung thư", "suy giảm miễn dịch", "lệch mặt", "cứng gáy", "gáy cứng",
        "ngày càng nặng", "nặng dần", "sốt", "buồn nôn", "nôn ói", "nôn mửa", "tê bì", "té ngã", "sốt cao"
    ];

    // "bắt đầu đau bụng" (starts to hurt) is not a head complaint.
    private static readonly Regex StartsToHurt = new(@"\b(?:bắt đầu|bat dau)\b",RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // bge-m3 places a bare headache complaint right next to "sudden worst headache, then slurred speech",
    // so near the threshold a headache only escalates when the message itself carries a red flag.
    internal static bool IsHeadacheWithoutDangerCue(string? message)
    {
        var text = NormalizePreservingDiacritics(message);
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = HeadacheText(text);
        var tokens = Tokenize(text);
        return FindReportedMatches(text, tokens, HeadacheTerms).Any() &&
            !FindReportedCueMatches(text, tokens, DangerCuesWithoutHeadacheIdiom).Any() &&
            !FindReportedCueMatches(text, tokens, HeadacheDangerCues).Any();
    }

    private static readonly string[] HeadacheIntensityPhrases = [HeadacheIntensityIdiom, "chết đi được"];

    // bge-m3 scores the unmarked "dau dau nhu bua bo" at 0.56, below the gate, so the score cannot be what keeps
    // the 115 line on a headache the patient calls unbearable.
    internal static bool IsHeadacheIntensityOnly(string? message)
    {
        if (!IsHeadacheWithoutDangerCue(message)) return false;
        var text = HeadacheText(NormalizePreservingDiacritics(message));
        return FindReportedCueMatches(text, Tokenize(text), HeadacheIntensityPhrases).Any();
    }

    private static string HeadacheText(string normalized) => StartsToHurt.Replace(normalized, "bắt");
}
