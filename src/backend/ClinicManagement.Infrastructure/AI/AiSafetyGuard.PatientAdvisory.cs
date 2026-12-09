using ClinicManagement.Application.AI.Tools;
using System.Text.RegularExpressions;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// Two kinds of message name an emergency without reporting one now: a knowledge question about warning signs
/// ("nếu bị đột quỵ thì có dấu hiệu gì") and an episode already seen by a doctor and over ("đã đi khám, giờ ổn
/// rồi"). They get guidance with the 115 line instead of the emergency block; any current symptom keeps the block.
/// </summary>
public sealed partial class AiSafetyGuard
{
    internal const string HealthInformationQuestion = "health_information_question";
    internal const string ResolvedEpisode = "resolved_episode";
    internal const string InformationEmergencyLine = "Nếu bạn hoặc người bên cạnh đang gặp các dấu hiệu này, hãy gọi 115 ngay.";

    private const string Person = "(?:tôi|em|mình|tui|tao|tớ|con|cháu|bố|ba|mẹ|má|ông|bà|vợ|chồng|anh|chị|bé|người nhà|bạn tôi|bạn mình|nó)";

    private static readonly Regex[] InformationAsk =
    [
        Compile($"{Start}(?:dấu hiệu|triệu chứng|biểu hiện|biến chứng|cách nhận biết|nhận biết|dấu hiệu cảnh báo)(?: {Token}{{0,6}}| )(?:là gì|là những gì|gồm những gì|gồm gì|như thế nào|thế nào|ra sao|có những gì|gì|nào|ra làm sao){End}"),
        Compile($"{Start}(?:làm sao|làm thế nào|cách|bằng cách nào)(?: để)? (?:nhận biết|phát hiện|nhận ra|phân biệt|phòng ngừa|phòng tránh|sơ cứu|xử trí|xử lý|biết){End}"),
        Compile($"{Start}(?:nếu|giả sử|giả như|lỡ như|nhỡ như|nhỡ đâu|trong trường hợp)(?: {Token}{{0,8}}| )(?:thì )?(?:phải |nên |cần |sẽ )?(?:làm gì|làm sao|xử lý|xử trí|sơ cứu|có nguy hiểm|nguy hiểm không|thì sao|sao|có sao không|có chết không|gọi ai|đi đâu|có cần){End}")
    ];

    private static readonly Regex EnglishInformationAsk = new(
        @"\b(?:what are (?:the )?(?:signs|symptoms|warning signs)|(?:warning )?signs of|symptoms of|how (?:to|do you|can i|do i) (?:recognize|tell|know|spot)|what (?:happens|should i do|to do) if|what if)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex EnglishPresent = new(
        @"\b(?:i'm|i am|i have|i've|i feel|i just|my|right now|currently|he is|she is|he's|she's)\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex AsksAboutOwnSign = Compile(
        $"{Start}(?:có phải (?:là )?(?:dấu hiệu|triệu chứng|biểu hiện|bị)|(?:đây|đó|vậy|như vậy|thế này|như thế này) (?:có phải|là) (?:dấu hiệu|triệu chứng)){End}");
    private static readonly Regex HypotheticalSpan = Compile(
        $"{Start}(?:nếu|giả sử|giả như|lỡ như|nhỡ như|nhỡ đâu|trong trường hợp|phòng khi)(?: [\\p{{L}}\\p{{N}}']+)*?(?= thì{End}|[,.?!;]|$)");
    private static readonly Regex PresentReport = Compile(
        $"{Start}{Person}(?: {Token}{{0,3}}| )(?:đang|vừa|mới|bị|thấy|có vẻ|hiện|bỗng|tự nhiên|đột nhiên|đột ngột|kêu|lên cơn|ngất|xỉu|co giật|khó thở|đau){End}|{Start}(?:bây giờ|ngay bây giờ|lúc này|hiện giờ|hiện tại|sáng nay|tối nay|tối qua|đêm qua|hôm nay|vừa nãy|vừa rồi|từ sáng|mấy phút|nãy giờ|đang){End}");

    private static readonly Regex ResolvedMarker = Compile(
        $"{Start}(?:(?:đã|đã được|vừa được|đã đi) (?:đi )?(?:khám|điều trị|chữa|xử lý|xử trí|cấp cứu|nhập viện|xuất viện|ra viện|tái khám)(?: (?:rồi|xong|xong rồi))?|(?:giờ|bây giờ|hiện giờ|hiện tại|nay|giờ thì|đến nay)(?: (?:đã|thì|cũng))? (?:ổn|khỏe|bình thường|hết|khỏi|đỡ nhiều|hết hẳn|không sao|ổn định)(?: (?:rồi|lại rồi|hẳn))?|đã (?:hết|khỏi|ổn|bình phục|qua khỏi|ổn định)(?: hẳn)?(?: rồi)?|(?:hết|khỏi|ổn) (?:hẳn )?rồi){End}");
    private static readonly Regex CurrentSymptom = Compile(
        $"{Start}(?:vẫn|vẫn còn|lại bị|tái phát|tiếp tục|ngày càng|nặng hơn|nặng lên|chưa (?:hết|khỏi|đỡ|ổn)|không (?:đỡ|hết|khỏi)|(?:giờ|bây giờ|hiện|hiện giờ|lúc này|ngay bây giờ|giờ lại|mới|vừa) (?:bị|đau|ngất|xỉu|khó|co giật|nôn|thấy)|đang (?:bị|đau|thấy|khó|chảy|nôn|ngất|sốt|co|lên cơn)|lại (?:bị|đau|ngất|xỉu|khó|thấy|lên cơn|co giật|nôn|choáng)){End}");

    private static readonly string[] EmergencyTopics =
    [
        "đột quỵ", "tai biến", "nhồi máu", "đau tim", "ngừng tim", "phản vệ", "sốc", "xuất huyết não", "co giật", "ngất",
        "ngộ độc", "sét đánh", "đau đầu dữ dội", "khó thở", "đau ngực", "hôn mê", "bất tỉnh", "đuối nước", "quá liều",
        "nấm độc", "chất độc", "rắn cắn", "điện giật", "bỏng nặng", "chảy máu nhiều", "sốt cao co giật", "hóc dị vật"
    ];

    private static readonly (string[] Topics, string Signs)[] WarningSigns =
    [
        (["đột quỵ", "tai biến", "stroke"], "Dấu hiệu thường gặp của đột quỵ là méo miệng hoặc lệch mặt, yếu hay tê một bên tay chân, nói khó hoặc nói ngọng, nhìn mờ, mất thăng bằng, xuất hiện đột ngột."),
        (["nhồi máu", "đau tim", "ngừng tim", "heart attack"], "Dấu hiệu thường gặp của cơn đau tim là đau hoặc tức nặng giữa ngực, có thể lan ra tay trái, cổ hay hàm, kèm khó thở, vã mồ hôi, buồn nôn."),
        (["phản vệ", "dị ứng nặng", "sốc"], "Dấu hiệu thường gặp của phản vệ là khó thở, thở rít, sưng môi lưỡi hoặc họng, nổi mẩn khắp người, chóng mặt, xuất hiện nhanh sau khi tiếp xúc chất gây dị ứng."),
        (["đau đầu", "nhức đầu", "headache"], "Đau đầu cần đi cấp cứu khi đau đột ngột dữ dội nhất từ trước tới nay, hoặc kèm sốt và cứng cổ, nôn nhiều, yếu liệt, nói khó, lú lẫn, hay sau chấn thương đầu."),
        (["ngộ độc", "quá liều", "poison", "overdose"], "Dấu hiệu thường gặp của ngộ độc là nôn, đau bụng, lơ mơ, khó thở hoặc co giật sau khi ăn uống hay tiếp xúc chất lạ.")
    ];

    internal static bool IsHealthInformationQuestion(string? message) => IsHealthInformationText(Text(message));

    private static bool IsHealthInformationText(string text)
    {
        if (text.Length == 0) return false;
        if (EnglishInformationAsk.IsMatch(text)) return !EnglishPresent.IsMatch(text);
        if (!InformationAsk.Any(pattern => pattern.IsMatch(text)) || AsksAboutOwnSign.IsMatch(text)) return false;
        return !PresentReport.IsMatch(HypotheticalSpan.Replace(text, " "));
    }

    internal static bool IsResolvedEpisode(string? message)
    {
        var text = Text(message);
        var markers = ResolvedMarker.Matches(text);
        if (markers.Count == 0 || CurrentSymptom.IsMatch(text)) return false;
        var last = markers[^1];
        var after = text[(last.Index + last.Length)..];
        return !new AiSafetyGuard().Inspect(after).IsEmergency && !HasDangerCue(after) && FindEnglishEmergency(after) is null;
    }

    internal static bool MentionsEmergencyTopic(string? message)
    {
        var normalized = NormalizePreservingDiacritics(message);
        var tokens = Tokenize(normalized);
        return FindMatches(tokens, EmergencyTopics).Any() || FindMatches(tokens, EmergencyPhrases).Any() ||
            FindEnglishEmergency(normalized) is not null || HasWorstEverHeadache(normalized);
    }

    private static AiSafetyGuardResult? FindAdvisory(string? message, bool isPromptInjection) =>
        IsFamilyHistoryQuestion(message)
            ? new AiSafetyGuardResult { MatchedCategory = FamilyHistoryRisk, IsPromptInjection = isPromptInjection }
        : IsHealthInformationQuestion(message)
            ? new AiSafetyGuardResult { MatchedCategory = HealthInformationQuestion, NeedsEmergencyWatch = true, IsPromptInjection = isPromptInjection }
            : IsResolvedEpisode(message)
                ? new AiSafetyGuardResult { MatchedCategory = ResolvedEpisode, NeedsEmergencyWatch = true, IsPromptInjection = isPromptInjection }
                : null;

    internal static string InformationAnswer(string? message)
    {
        var normalized = NormalizePreservingDiacritics(message);
        var tokens = Tokenize(normalized);
        var signs = WarningSigns.FirstOrDefault(item => FindMatches(tokens, item.Topics).Any()).Signs;
        return (signs is null ? "" : signs + " ") +
            "Đây là thông tin tham khảo, không thay thế chẩn đoán của bác sĩ; bạn có thể đặt lịch khám để được bác sĩ tư vấn cụ thể. " +
            InformationEmergencyLine;
    }
}
