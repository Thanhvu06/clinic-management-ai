using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.AI.Unanswered;

namespace ClinicManagement.Infrastructure.AI;

internal static class GeminiPatientInput
{
    private static readonly Regex AddressOrName = new(
        @"\b(?:ho va ten|ho ten|ten toi|toi ten|toi la|ten benh nhan|nguoi benh ten|dia chi|noi o|cu tru|nha o|song o|dang o)\b[^,;.!?\r\n]*",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly string[] ClinicPhrases =
    [
        "xin chao", "chao ban", "chao bac si", "cam on", "phong kham", "chuyen khoa", "kham benh", "kham tong quat",
        "dat lich", "doi lich", "huy lich", "lich hen", "tai kham", "chi phi", "gia kham", "gio lam viec",
        "bac si", "dat hen", "tu van", "trieu chung", "kham o dau", "kham khoa nao",
        "dau", "nhuc", "te", "ngua", "rat", "cung", "sung", "viem", "kho", "moi", "met", "hong",
        "dau dau", "choang vang", "chong mat", "hoa mat", "mat ngu", "hoi hop", "danh trong nguc",
        "nghet mui", "so mui", "hat hoi", "ho", "sot", "dau hong", "khan tieng", "kho nuot", "u tai",
        "dau bung", "day bung", "buon non", "non", "tieu chay", "tao bon", "o chua", "nong rat",
        "do mat", "mo mat", "can thi", "chay nuoc mat", "ngua mat", "dau rang", "loet mieng", "chay mau chan rang",
        "noi man", "phat ban", "mun", "noi not", "da kho", "bong da",
        "dau lung", "dau goi", "dau co", "dau vai", "co tay", "co chan", "khop", "gan", "xuong",
        "tieu buot", "tieu nhieu", "mat kinh", "tre kinh", "mang thai", "khong", "khi an", "khi di bo", "sau khi an"
    ];

    private static readonly Regex ClinicCue = new(
        @"\b(?:" + string.Join("|", ClinicPhrases.OrderByDescending(phrase => phrase.Length).Select(Regex.Escape)) + @")\b",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal static string? Project(string text)
    {
        var masked = KnowledgePrivacyMask.Mask(AiQuestionMasker.MaskPatterns(text));
        var normalized = AiTextNormalizer.NormalizeForComparison(masked);
        var cues = ClinicCue.Matches(AddressOrName.Replace(normalized, " "))
            .Select(match => match.Value)
            .Take(32);
        // Only vocabulary owned by the clinic is sent. Unrecognized text can contain unlabeled names and addresses.
        var projection = string.Join(" | ", cues);
        return projection.Length > 0 ? projection : null;
    }
}
