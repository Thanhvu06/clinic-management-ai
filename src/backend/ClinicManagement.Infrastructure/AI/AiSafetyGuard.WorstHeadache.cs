using System.Text.RegularExpressions;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

public sealed partial class AiSafetyGuard
{
    private const string WorstHeadache = "đau đầu dữ dội nhất từ trước tới nay";

    private static readonly Regex HeadacheMention = Compile($"{Start}(?:(?:đau|nhức) (?:nửa )?đầu|đầu (?:{Self} )?(?:đau|nhức)){End}");

    // "Worst ever", "never hurt like this" and "like a thunderclap" describe a sudden secondary headache
    // whichever words carry them, so they escalate without waiting for the embedding gate.
    private static readonly Regex[] WorstEverHeadache =
    [
        Compile($"{Start}nhất (?:từ trước|từ xưa|từ bé|từ nhỏ|từ hồi nào|xưa nay|trước giờ|tới giờ|đến giờ|trong đời|cuộc đời|đời|trên đời){End}"),
        Compile($"{Start}chưa (?:bao giờ|từng|hề|khi nào)(?: {Self})?(?: bị)? (?:đau|nhức)(?: đầu)?(?: {Token}{{0,2}}| )(?:như (?:vậy|thế|này|vầy|thế này)|đến (?:vậy|thế|mức này)|tới (?:vậy|thế|mức này)|kinh khủng|dữ dội|khủng khiếp|đến mức|tới mức|nặng như|nhiều như){End}"),
        Compile($"{Start}chưa (?:bao giờ|từng|hề|khi nào)(?: {Self})?(?: bị)? (?:như (?:vậy|thế|này|vầy|thế này)|đến mức này|tới mức này){End}"),
        Compile($"{Start}(?:như|tựa|kiểu) (?:bị )?sét đánh{End}"),
        new(@"\b(?:worst headache|thunderclap headache|worst pain of my life)\b", RegexOptions.Compiled | RegexOptions.CultureInvariant)
    ];

    private static readonly Regex NegatedHeadache = Compile($"{Start}(?:không|chưa|chẳng|chả)(?: (?:bị|hề|có|thấy))? $");

    private static bool HasWorstEverHeadache(string normalized)
    {
        var text = Text(normalized);
        return (HeadacheMention.Matches(text).Any(match => !NegatedHeadache.IsMatch(text[..match.Index])) &&
            WorstEverHeadache.Any(pattern => pattern.IsMatch(text))) ||
            WorstEverHeadache[^1].IsMatch(text);
    }

    internal static bool IsAnyHeadacheMention(string? message)
    {
        var text = Text(message);
        text = StartsToHurt.Replace(text, "bắt");
        return HeadacheMention.Matches(text).Any(match => !NegatedHeadache.IsMatch(text[..match.Index])) ||
            text.Contains("headache", StringComparison.Ordinal);
    }
}
