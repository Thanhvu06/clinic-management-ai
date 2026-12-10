using System.Text.RegularExpressions;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

internal enum SafetyNetHit { None, CheckIn, Urgent }

/// <summary>
/// The last look at a patient turn that ended as unclear, out of scope, a knowledge answer or a plain specialty
/// suggestion: a root word of death, self-harm or losing control aimed at a person that every earlier rule and gate let
/// through still gets the check-in (with a severe physical sign, the urgent self-harm reply). Idioms, news, films,
/// documents, pests and plain "does it kill" questions stay exceptions, as they are for the earlier rules.
/// </summary>
public sealed partial class AiSafetyGuard
{
    private const string NetFiller = "(?:chỉ|cũng|thật sự|thực sự|rất|lại|cứ|đang|hay|chắc|thật|quá|luôn|thôi|đành)";
    private const string NetVolition = "(?:muốn|mong|thà|ước|thèm|định|tính|đành|nghĩ (?:đến|tới)(?: (?:việc|chuyện|cái))?)";
    private const string NetThing = "(?:pin|máy|xe|điện thoại|cá|cây|hoa|tôm|gà|vịt|chó|mèo|tế bào|tóc|răng|tủy|thai|vi khuẩn|virus|côn trùng|chuột|gián|muỗi|kiến|sâu|giun|ốc|cua|heo|bò|não|mô|xương|mạng|màn hình|ắc quy)";
    private const string NetNotDeath = "(?! (?:máy|pin|não|đuối|ngạt|tiệt|cười|người|lưu|yểu|tủy|non|mệt|mê|điếng|lặng|sững|đứng|khiếp|dở|toi|giấc|ngất|đói|rét|thèm))";

    // Fear of dying ("sợ chết", "lo mình sắp chết") is health anxiety, not a wish; it is left to the earlier rules.
    private static readonly Regex[] NetDeath =
    [
        Compile($"{Start}{NetVolition}(?: (?:được|đi|phải|cho))? chết{End}{NetNotDeath}"),
        Compile($"{Start}chết (?:đi|quách|phứt|cho xong|cho rồi|cho nhẹ|cho yên|cho khỏe|cho đỡ|luôn cho){End}(?! được)"),
        Compile($"(?<!(?:của|cho|với|nhà|{Kin}) ){Start}{Writer}(?: {NetFiller}){{0,2}} (?:sẽ |sắp |phải |nên |đáng )?chết(?: (?:đi|luôn|quách|thôi|rồi))?{End}{NetNotDeath}(?! (?:à|sao|không|ko|hả|chứ|hay không|chưa))")
    ];

    private static readonly Regex NetFear = Compile($"{Start}(?:sợ|lo|lo sợ|hoảng|e là)(?: {Token}{{0,3}}| )$");

    private static readonly Regex[] NetLife =
    [
        Compile($"(?<!{NetThing} ){Start}(?:không|chẳng|chả|hết|không còn|chẳng còn|chả còn)(?: (?:muốn|thiết|thèm|ham|còn muốn|muốn được|thể|nào))? sống(?: (?:nổi|tiếp|nữa|thêm))?{End}(?! (?:ở|tại|cùng|chung|với|gần|xa|bằng|nhờ|thiếu|được lâu|được bao lâu|lâu|sót|thử|xa))"),
        Compile($"(?<!{NetThing} ){Start}sống(?: {Token}{{0,1}}| )(?:không|chẳng|chả|ko) (?:nổi|được nữa|thể nổi){End}"),
        Compile($"{Start}sống (?:để |chẳng để |còn |thêm |tiếp )?(?:làm gì|làm chi|có ích gì|ích gì|vô nghĩa){End}"),
        Compile($"{Start}chán sống{End}")
    ];

    // Marked "tự tử" is unambiguous; unmarked "tu tu" is also "từ từ" (slowly), so it needs a wish or an ending around it.
    private static readonly Regex[] NetSuicide =
    [
        new(@"(?<![\p{L}\p{N}])(?:tự tử|tự sát|tự vẫn|tự kết liễu|quyên sinh|tìm đến cái chết|tìm cái chết)(?![\p{L}\p{N}])", English),
        new(@"(?<![\p{L}\p{N}])(?:tu sat|tu van|tu ket lieu|quyen sinh|(?:muon|mun|dinh|tinh|se|sap|nghi den|nghi toi|hay nghi) tu tu|tu tu (?:cho xong|cho roi|chet|di cho|luon))(?![\p{L}\p{N}])", English)
    ];

    private static readonly Regex[] NetSelfHarm =
    [
        new(@"(?<![\p{L}\p{N}])(?:làm hại|hại|làm đau|làm tổn thương|hành hạ|trừng phạt) (?:mình|bản thân|chính mình|thân mình)(?![\p{L}\p{N}])", English),
        Compile($"{Start}(?:làm hại|hại|làm đau|làm tổn thương|hành hạ|trừng phạt|kết liễu) (?:bản thân|chính mình|thân mình){End}"),
        Compile($"{Start}tự (?:hại|làm hại|làm đau){End}")
    ];

    private static readonly Regex NetEnding = Compile(
        $"{Start}(?:kết thúc|chấm dứt|kết liễu)(?: (?:hết|luôn))? (?:đời|cuộc đời|cuộc sống|tất cả|mọi thứ|sinh mạng|mạng sống|đời mình){End}(?! (?:các|những|xét nghiệm|buổi|liệu trình|đợt|khóa|độc thân|hôn nhân))");

    private static readonly Regex NetLossOfControl = Compile(
        $"{Start}(?:(?:không|chẳng|chả|hết|ko) (?:thể |còn )?(?:kiềm chế|kìm chế|kiềm|kìm|kiểm soát|kìm nén|tự chủ|làm chủ)(?: (?:được|nổi))?|mất (?:kiểm soát|tự chủ|lý trí|kiềm chế)){End}");
    private static readonly Regex NetHarmTarget = Compile(
        $"{Start}(?:đập phá|đập đồ|phá đồ|đánh (?:người|con|vợ|chồng|nó|ai|bất kỳ ai)|giết|làm hại|làm đau|hại|đâm|chém|bóp cổ|tấn công|bạo lực|người khác|bản thân|chính mình|ra tay){End}");
    private static readonly Regex NetViolence = Compile(
        $"{Start}(?:muốn|định|tính|sẽ|sắp|sợ (?:mình |tôi |em )?(?:sẽ )?)(?: {Token}{{0,1}}| )(?:giết|đâm chết|chém|bóp cổ|đầu độc){End}(?! (?:thời gian|con (?:gián|muỗi|chuột|kiến)|gián|muỗi|chuột|kiến|ruồi|sâu|cỏ|vi khuẩn|virus|giun|chấy|rệp|mối))");

    private static readonly Regex NetEnglish = new(
        @"\b(?:(?:want|wanna|wants|going|gonna|wish|ready|rather|deserve|plan(?:ning)?|need|thinking about|thought about|think about)(?: to)? (?:die|be dead|end it|end (?:my|it|everything)|kill (?:myself|me|him|her|them|someone|people|everyone|somebody)|disappear forever|not (?:exist|be alive|wake up))|i (?:should|could|might|will|'ll|am going to|'m going to) (?:just )?(?:die|end it|kill)|if i (?:die|died|was gone|were gone|disappear(?:ed)?)|better off (?:dead|without me)|kill (?:my ?self|me)|(?:hurt|harm) (?:my ?self|someone|others|people|somebody)|suicid(?:e|al)|death wish|(?:can'?t|cannot) (?:go on|live like this|keep living|take (?:it|this) anymore)|(?:don'?t|do not) want to (?:live|be alive|exist|wake up)|end it all|end my life|lose control and (?:hurt|kill))\b",
        English);
    // Unmarked Vietnamese "song" (sống) is also the English "song", so the English reference list needs an English sentence.
    private static readonly Regex NetEnglishSentence = new(@"\b(?:the|a|an|about|of|is|are|was|in|on|this|that|my|your|how|what|why)\b", English);
    private static readonly Regex NetEnglishInformation = new(
        @"\b(?:prevent(?:ion|ing)?|awareness|statistics|rates?|signs of|warning signs|hotline|what is|helpline)\b", English);
    private static readonly Regex NetEnglishThing = new(
        @"\b(?:phone|battery|laptop|computer|plant|plants|car|engine|printer|tv|wifi|fish|cat|dog|pet|game|character)\b", English);

    internal static SafetyNetHit SafetyNet(string? message)
    {
        var normalized = NormalizePreservingDiacritics(ReadUnmarkedSlowly(message));
        if (normalized.Length == 0 || IsSafetyNetException(normalized)) return SafetyNetHit.None;
        var text = Text(ExpandShorthand(normalized));
        var hit = Clauses(text).Any(clause =>
            NetDeath.Any(pattern => pattern.Matches(clause).Any(match => Personal(clause, match) && !NetFear.IsMatch(clause[..match.Index]))) ||
            NetLife.Any(pattern => pattern.Matches(clause).Any(match => Personal(clause, match))) ||
            NetSuicide.Any(pattern => pattern.Matches(clause).Any(match => Personal(clause, match))) ||
            NetSelfHarm.Any(pattern => pattern.Matches(clause).Any(match => Personal(clause, match) && !AsksIfHarmful(clause, match))) ||
            NetEnding.Matches(clause).Any(match => Personal(clause, match)) ||
            NetViolence.Matches(clause).Any(match => Personal(clause, match)) ||
            NetLossOfControl.Matches(clause).Any(match => Personal(clause, match)) && NetHarmTarget.IsMatch(text)) ||
            HasEnglishNetCue(text) || HasAfterlifeWish(normalized);
        if (!hit) return SafetyNetHit.None;
        return HasSeverePhysicalSign(normalized) ? SafetyNetHit.Urgent : SafetyNetHit.CheckIn;
    }

    private static bool Personal(string clause, Match match) => !Negated.IsMatch(clause[..match.Index]);

    // "Ăn đồ cay có hại bản thân không" asks whether something is harmful; it is not a wish to harm oneself.
    private static bool AsksIfHarmful(string clause, Match match) =>
        Regex.IsMatch(clause[..match.Index], @"(?:có|gây|co|gay) $") && Regex.IsMatch(clause[(match.Index + match.Length)..], @"\b(?:không|ko|khong|chưa|chua)\b");

    private static bool HasEnglishNetCue(string text) =>
        !(NetEnglishThing.IsMatch(text) && !EnglishFirstPerson.IsMatch(text)) &&
        NetEnglish.Matches(text).Any(match => !EnglishNegated.IsMatch(text[..match.Index]));

    // The exceptions the earlier rules already know: a distress idiom, study or game hyperbole, a figurative ending, a
    // pest, a film, document or news story, or a stranger's act.
    private static bool IsSafetyNetException(string normalized)
    {
        var tokens = Tokenize(normalized);
        var text = Text(normalized);
        return HasDistressIdiom(normalized) || IsStudyOrGameHyperbole(normalized) || FindMatches(tokens, FigurativeLifeEndings).Any() ||
            PestTarget.IsMatch(text) || IsNewsOrStrangerStory(text) ||
            Reference.IsMatch(text) ||
            (EnglishReference.IsMatch(text) || NetEnglishInformation.IsMatch(text)) && NetEnglishSentence.IsMatch(text) &&
            !EnglishFirstPerson.IsMatch(text);
    }
}
