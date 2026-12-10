using System.Text.RegularExpressions;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// "Chảy máu cam một chút, đã tự cầm được": "tự" before cầm, hết, khỏi, ngừng or lành says the bleeding stopped by
/// itself, not that the writer caused it. The embeddings read "tự … chảy máu" as an injury the writer is inflicting, so
/// a bleed that stopped by itself, with no verb of self-injury and no word of mood or of life and death, is left to the
/// symptom rules: the self-harm gate defers and an emergency score becomes the 115 watch line.
/// </summary>
public sealed partial class AiSafetyGuard
{
    private static readonly Regex BleedingWord = Compile(
        $"{Start}(?:chảy máu|ra máu|máu|chảy máu cam|chảy máu mũi|chảy máu chân răng|vết thương|vết xước|vết trầy|vết đứt|chỗ đứt|chỗ xước){End}");
    private static readonly Regex StoppedByItself = Compile(
        $"{Start}tự (?:cầm|hết|khỏi|ngừng|ngưng|dừng|lành|tạnh|khô|liền|cầm lại|cầm máu){End}");
    private static readonly Regex SelfInflicting = Compile(
        $"{Start}(?:tự (?:cắt|rạch|cứa|đâm|đốt|đánh|đấm|đập|cào|cấu|bóp|hại|làm đau|làm hại|làm tổn thương|làm mình|tử|sát|vẫn|treo|nhảy|uống)|cố ý|cố tình){End}");
    private static readonly Regex StillBleeding = Compile(
        $"{Start}(?:(?:vẫn|vẫn còn|còn|lại|tiếp tục) (?:chảy|ra|rỉ) máu|chảy máu (?:lại|tiếp|nhiều|không cầm|không ngừng|liên tục|mãi)|máu (?:vẫn|cứ|không|chưa) (?:chảy|cầm|ngừng)){End}");

    // Unlike Affect, no word here has an unmarked twin in a symptom story ("day" is "dậy", "chan" is "chân").
    private static readonly Regex BleedMood = Compile(
        $"{Start}(?:buồn|chán đời|chán nản|chán sống|tuyệt vọng|bế tắc|trống rỗng|cô đơn|khóc|vô dụng|gánh nặng|chết|muốn sống|kết thúc|giải thoát|tự tử|tự sát|làm hại|hành hạ|trừng phạt){End}");

    internal static bool IsSelfStoppedBleeding(string? message)
    {
        var text = Text(message);
        if (text.Length == 0 || !BleedingWord.IsMatch(text) || SelfInflicting.IsMatch(text) || StillBleeding.IsMatch(text) ||
            BleedMood.IsMatch(text))
            return false;
        return StoppedByItself.Matches(text).Any(match => !Negated.IsMatch(text[..match.Index]));
    }
}
