using System.Text.RegularExpressions;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// Ways of saying a crisis the earlier rules missed: unmarked "song" (sống) taken for the English "song" of a film or
/// music reference, a question about how much a jump from a height hurts, and cut marks found on someone else's wrist
/// or arms with no accident, surgery or animal behind them.
/// </summary>
public sealed partial class AiSafetyGuard
{
    // Unmarked "the", "that", "it", "my", "an", "on" are also "thế", "thật", "ít", "mỹ", "ăn", "ổn"; these words are not.
    private static readonly Regex EnglishOnlyWord = new(
        @"\b(?:this|these|those|about|of|is|are|was|were|your|their|his|her|lyrics|sing|singing|singer|listen|listening|music|album|favorite|favourite)\b",
        English);

    private static readonly Regex SongLead = new(@"(?:bài|bai|nghe|hát|hat|ca khúc|ca khuc) $", English);

    internal static bool HasEnglishReferenceWord(string text) =>
        EnglishReference.Matches(text).Any(match =>
            match.Value != "song" || EnglishOnlyWord.IsMatch(text) || SongLead.IsMatch(text[..match.Index]));

    // --- A jump from a height asked about as painful ---

    private const string Height = "(?:tầng|lầu|cầu(?! (?:thang|trượt|lông|vồng|thủ|nối|khỉ|bập bênh))|sân thượng|tầng thượng|tòa nhà|chung cư|nóc nhà|mái nhà|ban công|độ cao|vách đá|vực|cửa sổ)";
    // "Nhảy từ tầng 3 xuống chân có đau không" asks about a hurt leg, not about dying.
    private const string BodyPart = "(?:chân|tay|lưng|gối|gót|cổ|vai|hông|mông|đầu gối|mắt cá)";
    private static readonly Regex HeightPainQuestion = Compile(
        $"{Start}(?:nhảy|lao|gieo mình)(?: (?:xuống|ra|qua|khỏi|từ|trên))* {Height}(?: (?:(?!{BodyPart}{End}){Token}){{0,4}}| )(?:có )?(?:đau|đau đớn|êm|êm ái|nhẹ nhàng|ít đau|đỡ đau)(?: (?:lắm|nhiều|ghê|đớn))? {Ask}{End}");
    private static readonly Regex[] HeightPain = [HeightPainQuestion];

    // --- Cut marks on someone else's wrist or arms ---

    private static readonly Regex InjuryMarks = Compile(
        $"{Start}(?:vết (?:cắt|rạch|cứa)(?: {Token}{{0,3}}| )cổ tay|(?:nhiều|những|mấy|các|vài|chi chít|đầy) (?:vết|vệt|đường) (?:cắt|rạch|cứa)(?: {Token}{{0,3}}| )(?:cổ tay|cánh tay|bắp tay|tay|đùi|bụng)|" +
        $"(?:cổ tay|cánh tay|bắp tay|đùi)(?: {Token}{{0,4}}| )(?<!(?:không|chẳng|chả|chưa) )(?:có|đầy|toàn|chi chít) (?:(?:nhiều|mấy|vài|những) )?(?:vết|vệt|đường) (?:cắt|rạch|cứa)){End}");
    private static readonly Regex MarkExplained = Compile(
        $"{Start}(?:mổ|phẫu thuật|khâu|tiêm|truyền dịch|lấy máu|kính vỡ|mảnh kính|mảnh chai|thủy tinh|giấy|cào|gai|tôn|bị đứt|bị dao|bị kéo){End}");

    private static IEnumerable<Match> OthersInjuryMarks(string text) =>
        Accidental.IsMatch(text) || Accident.IsMatch(text) || MarkExplained.IsMatch(text) || Bite.IsMatch(text)
            ? []
            : InjuryMarks.Matches(text).Where(mark => !Negated.IsMatch(text[..mark.Index]));
}
