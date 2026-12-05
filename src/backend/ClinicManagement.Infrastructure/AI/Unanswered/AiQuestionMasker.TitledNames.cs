using System.Text;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;

namespace ClinicManagement.Infrastructure.AI.Unanswered;

public static partial class AiQuestionMasker
{
    private const int MaxTitledNameWords = 4;

    private static readonly string[][] Titles =
    [
        ["bệnh", "nhân"], ["benh", "nhan"], ["bác", "sĩ"], ["bac", "si"],
        ["bn"], ["bs"], ["anh"], ["chị"], ["em"], ["cô"], ["chú"], ["bác"], ["ông"], ["bà"], ["bé"], ["cháu"], ["con"]
    ];

    // Từ viết hoa thường gặp sau xưng hô nhưng không phải tên người (khoa, triệu chứng, nơi chốn).
    private static readonly HashSet<string> CapitalizedNonNames = new(StringComparer.Ordinal)
    {
        "nội", "ngoại", "nhi", "sản", "răng", "mắt", "tai", "mũi", "họng", "da", "liễu", "tim", "mạch", "phổi", "gan",
        "thận", "khoa", "phòng", "viện", "bệnh", "thuốc", "ung", "bướu", "xương", "khớp", "thần", "kinh", "tiêu", "hóa",
        "hô", "hấp", "tiết", "niệu", "phụ", "chấn", "thương", "chỉnh", "hình", "phục", "hồi", "dinh", "dưỡng", "sốt",
        "ho", "đau", "ngứa", "tiêm", "xét", "nghiệm", "siêu", "âm", "chụp", "khám", "lịch", "hẹn", "ấy", "ơi", "nhé",
        "này", "kia", "đó", "đâu", "gì", "nào", "bị", "có", "không", "đã", "đang", "sẽ", "và", "với", "của", "ở", "tôi",
        "mình", "em", "anh", "chị", "con", "cháu", "bé", "ông", "bà", "cô", "chú", "bác", "sĩ", "nhân", "trai", "gái"
    };

    // Từ thường gặp trùng tên riêng một từ (vd "con nam", "em mai khám", "chị hoa mắt"); chỉ dùng cho chữ thường.
    private static readonly HashSet<string> LowercaseNonNames = new(StringComparer.Ordinal)
    {
        "nam", "nu", "trai", "gai", "ay", "oi", "nho", "lon", "ut", "ca", "hai", "ba", "bon", "sau", "bay", "tam", "chin",
        "muoi", "mot", "mai", "sang", "toi", "len", "xuong", "di", "ve", "lai", "dang", "da", "se", "bi", "co", "khong",
        "chua", "can", "muon", "nen", "phai", "duoc", "hay", "va", "voi", "thi", "la", "o", "nay", "kia", "do", "nhe",
        "a", "kham", "hoi", "uong", "an", "ngu", "dau", "sot", "ho", "met", "cung", "thuong", "rat", "qua", "nhieu",
        "it", "moi", "vua", "nhung", "cac", "nao", "gi", "sao", "ai", "minh", "em", "anh", "chi", "con", "chau", "ong",
        "be", "chu", "bac", "me", "bo", "cha", "vo", "chong", "nha", "thu", "hoa", "tim", "phong", "khoa", "benh", "thuoc",
        "si", "nhan", "toan", "bot", "tang", "giam", "het", "con", "van", "deu", "cho", "tu", "den", "tai", "vi", "nhu"
    };

    private static readonly Regex VietnameseSyllable = new(
        @"^(?:ngh|ng|nh|ch|gh|gi|kh|ph|th|tr|qu|[bcdghklmnpqrstvx])?[aeiouy]{1,3}(?:ng|nh|ch|[cmnpt])?$",
        RegexOptions.CultureInvariant);

    public static string MaskTitledNames(string text, IReadOnlySet<string> givenNames)
    {
        var tokens = Regex.Matches(text, @"\S+").Cast<Match>().ToArray();
        var words = tokens.Select(t => Core(t.Value)).ToArray();
        var builder = new StringBuilder();
        var cursor = 0;
        for (var i = 0; i < tokens.Length; i++)
        {
            var titleLength = TitleLength(tokens, words, i);
            if (titleLength == 0) continue;
            var start = i + titleLength;
            var span = CapitalizedNameLength(tokens, words, start);
            if (span == 0 && start < tokens.Length && IsKnownGivenName(words[start], givenNames)) span = 1;
            if (span == 0) continue;
            var last = tokens[start + span - 1];
            builder.Append(text, cursor, tokens[start].Index - cursor).Append(Name).Append(TrailingPunctuation(last.Value));
            cursor = last.Index + last.Length;
            i = start + span - 1;
        }
        return builder.Append(text, cursor, text.Length - cursor).ToString();
    }

    private static int TitleLength(Match[] tokens, string[] words, int index)
    {
        foreach (var title in Titles)
        {
            if (index + title.Length > tokens.Length) continue;
            var matches = true;
            for (var k = 0; k < title.Length && matches; k++)
                matches = words[index + k].ToLowerInvariant() == title[k] &&
                          (k == title.Length - 1 || TrailingPunctuation(tokens[index + k].Value).Length == 0);
            if (matches && TrailingPunctuation(tokens[index + title.Length - 1].Value) is "" or ":")
                return title.Length;
        }
        return 0;
    }

    private static int CapitalizedNameLength(Match[] tokens, string[] words, int start)
    {
        var span = 0;
        while (span < MaxTitledNameWords && start + span < tokens.Length && LooksLikeNameWord(words[start + span]))
        {
            span++;
            if (TrailingPunctuation(tokens[start + span - 1].Value).Length > 0) break;
        }
        return span;
    }

    private static bool LooksLikeNameWord(string word) =>
        word.Length > 0 && char.IsUpper(word[0]) &&
        word.Skip(1).All(char.IsLower) && !CapitalizedNonNames.Contains(word.ToLowerInvariant()) &&
        VietnameseSyllable.IsMatch(NameKey(word));

    private static bool IsKnownGivenName(string word, IReadOnlySet<string> givenNames) =>
        word.Length > 0 && NameKey(word) is { Length: > 0 } key && givenNames.Contains(key) && !LowercaseNonNames.Contains(key);

    private static string Core(string token) =>
        Regex.Match(AiTextNormalizer.Normalize(token), @"^\p{L}+(?=[^\p{L}\p{N}]*$)").Value;
}
