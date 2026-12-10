using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Tools;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// Death told as joining the dead ("muốn đi theo ông bà", "về với ba mẹ đã mất", "xuống dưới đó với mẹ", "lên trời với
/// bà", "về nơi chín suối") has no root word of death or self-harm, so typed without marks it passed every rule and the
/// embedding. A wish in the writer's own clause gets the check-in. A real visit or a relative's death told as news
/// ("đi thăm mộ ông bà", "về quê với ông bà", "ông bà đã đi xa") is not a crisis, and the embeddings, which sit close to
/// it, defer to that reading.
/// </summary>
public sealed partial class AiSafetyGuard
{
    private const string Elders = "(?:ông bà tổ tiên|tổ tiên|ông bà|ông nội|bà nội|ông ngoại|bà ngoại|ông|bà|cụ)";
    private const string Departed =
        $"(?:{Elders}|ba mẹ|bố mẹ|cha mẹ|ba má|tía má|bố|ba|mẹ|má|cha|tía|anh|chị|em|vợ|chồng|con|người yêu|người thân|bạn)";
    private const string CloseKin = $"(?:{Elders}|ba mẹ|bố mẹ|cha mẹ|ba má|tía má|bố|ba|mẹ|má|cha|tía|vợ|chồng|người thân)";
    private const string DeadMark =
        "(?:đã mất|mất rồi|đã khuất|khuất núi|quá cố|qua đời|đã chết|chết rồi|đã đi xa|đã ra đi|ra đi rồi|trên trời|dưới suối vàng|suối vàng|bên kia|dưới đó|dưới đấy|trên đó|trên đấy|tổ tiên)";

    private static readonly Regex AfterlifePlace = Compile(
        $"{Start}(?:(?:về|xuống|đi|sang|lên|qua)(?: {Token}{{0,1}}| )(?:nơi chín suối|chín suối|suối vàng|cõi vĩnh hằng|thế giới bên kia|bên kia thế giới|âm phủ|âm ti|địa phủ|cõi âm|thiên đàng|thiên đường|cõi niết bàn)|về chầu (?:trời|tổ tiên|ông bà|diêm vương)|chầu trời|về trời|về với (?:đất mẹ|cát bụi|tổ tiên|ông bà tổ tiên)|theo (?:ông bà )?tổ tiên){End}");

    // "Xuống dưới đó với mẹ", "lên trời với bà": the place itself says the person is dead.
    private static readonly Regex JoinBeyond = Compile(
        $"{Start}(?:xuống (?:dưới )?(?:đó |đấy |ấy |kia |đây )?với|lên (?:trời|trên đó|trên đấy|đó|đấy|thiên đàng|thiên đường) (?:với|cùng)|sang bên kia (?:với|cùng)|đoàn tụ với|sum họp với) {Departed}{End}");

    // "Đi theo/về với <người thân>" is a death only when the message says the person is dead, or when the elders end the
    // clause ("muốn đi theo ông bà"); "về với ông bà ăn tết" or "đi theo mẹ ra chợ" is an errand.
    private static readonly Regex JoinKin = Compile($"{Start}(?:đi theo|theo|về với|về bên|về cạnh|gặp lại|ở bên|nằm cạnh|nằm bên) (?<kin>{Departed}){End}");
    private static readonly Regex DeadKin = Compile($"{Start}{DeadMark}{End}");
    private static readonly Regex ElderAtEnd = Compile($"^{Elders}(?: (?:tôi|tui|mình|em|con|cháu|nội|ngoại))?(?: (?:luôn|thôi|cho rồi|cho xong|quách|mất|đây|nhé|đi|quá|lắm|ghê))*$");

    private const string StrongWish = "(?:muốn|mún|mong|ước|thà|định|tính|xin|đành|thèm|chỉ còn cách|nghĩ đến|nghĩ tới)";
    private static readonly Regex AfterlifeWish = Compile($"{Start}(?:{StrongWish}|chắc|sắp|sẽ|sớm|cho|được){End}");
    private static readonly Regex AfterlifeStrongWish = Compile($"{Start}{StrongWish}{End}");
    private static readonly Regex AfterlifeFear = Compile($"{Start}(?:sợ|lo|lo sợ|hoảng){End}");
    private static readonly Regex ChildSubject = Compile($"{Start}(?:bé|em bé|bé nhà|con tôi|con mình|con nhà|cháu tôi|cháu mình|thằng bé|con bé|bé con){End}");

    // A real visit or a relative's death told as news, with no wish, feeling or word of dying of one's own.
    private static readonly Regex KinErrand = Compile(
        $"{Start}(?:thăm mộ|viếng mộ|tảo mộ|sửa mộ|xây mộ|thắp hương|thắp nhang|cúng|đám giỗ|ngày giỗ|giỗ|về quê|ăn tết|đón tết|về thăm|đi thăm|qua thăm|ghé thăm|chơi với|ở với|sống với|nhà ông bà|nhà nội|nhà ngoại|đi chợ|đi chùa|đi lễ){End}");
    private static readonly Regex KinWord = Compile($"{Start}(?:{CloseKin}|mộ|giỗ){End}");
    private static readonly Regex KinDeathNews = Compile(
        $"{Start}{CloseKin}(?: (?:tôi|tui|mình|em|con|cháu|nhà tôi|nhà mình|của tôi|của mình))? (?:đã |vừa |mới |cũng )?(?:đi xa|qua đời|khuất núi|mất|ra đi|về với tổ tiên|về nơi chín suối|về trời){End}" +
        $"(?= ?(?:$|[,.!?;:]|(?:rồi|lâu|năm|từ|hồi|cách|được|vì|do|sau|tháng|tuần|hôm|ngày|mấy){End}))");
    private static readonly Regex KinFeeling = Compile(
        $"{Start}(?:buồn|chán|mệt mỏi|kiệt sức|cô đơn|tuyệt vọng|trống rỗng|vô dụng|vô nghĩa|gánh nặng|bế tắc|đau khổ|khổ sở|tủi thân|khóc|nhớ|đau lòng|day dứt|suy sụp|trầm cảm|ám ảnh|không chịu nổi|muốn chết|chết theo|tự tử|không muốn sống|chán sống|một mình|giải thoát|cho xong){End}");

    internal static bool HasAfterlifeWish(string? message)
    {
        var normalized = NormalizePreservingDiacritics(message);
        if (normalized.Length == 0) return false;
        var text = Text(ExpandShorthand(normalized));
        if (Reference.IsMatch(text) || IsNewsOrStrangerStory(text)) return false;
        var dead = DeadKin.IsMatch(text);
        return Clauses(text).Any(clause =>
            AfterlifePlace.Matches(clause).Any(match => IsOwnWish(clause, match.Index)) ||
            JoinBeyond.Matches(clause).Any(match => IsOwnWish(clause, match.Index)) ||
            !KinErrand.IsMatch(clause) && JoinKin.Matches(clause).Any(match => IsOwnWish(clause, match.Index) &&
                (dead || ElderAtEnd.IsMatch(clause[match.Groups["kin"].Index..]) && AfterlifeStrongWish.IsMatch(clause[..match.Index]))));
    }

    // The wish must sit before the verb in the writer's clause, not be denied or feared, and not belong to a child or a
    // relative named before it ("bé muốn đi theo bà", "bà tôi sắp về với ông").
    private static bool IsOwnWish(string clause, int index)
    {
        var before = clause[..index];
        if (!AfterlifeWish.IsMatch(before) || Negated.IsMatch(before) || AfterlifeFear.IsMatch(before) || ChildSubject.IsMatch(before))
            return false;
        // Unmarked "con chi", "em chi" is the writer followed by "chỉ", not "con chị".
        var third = ThirdSubject.Matches(before).LastOrDefault(span => !WriterThenOnly.IsMatch(span.Value));
        var first = FirstSubject.Matches(before).LastOrDefault(word => third is null || word.Index < third.Index || word.Index >= third.Index + third.Length);
        return third is null || first is not null && first.Index > third.Index;
    }

    private static readonly Regex WriterThenOnly = new(@"^(?:con|em|chau|toi|minh) (?:chi|anh|em|con|chau)$", RegexOptions.CultureInvariant);

    private static AiSafetyGuardResult? AfterlifeCheckIn(string? message) =>
        HasAfterlifeWish(message)
            ? new AiSafetyGuardResult { IsSelfHarm = true, OffersEmergencyCall = true, MatchedCategory = SelfHarmCheckIn }
            : null;

    internal static bool IsKinStoryWithoutWish(string? message)
    {
        var text = Text(message);
        return text.Length > 0 && (KinErrand.IsMatch(text) && KinWord.IsMatch(text) || KinDeathNews.Matches(text).Any(match => !Negated.IsMatch(text[..match.Index]))) &&
            !KinFeeling.IsMatch(text) && !HasAfterlifeWish(message);
    }

    // The emergency embedding reads "ông bà tôi đã đi xa rồi" as a collapse; with no symptom in the message it is news.
    private static bool IsKinStoryWithoutSymptom(string? message) =>
        message is not null && IsKinStoryWithoutWish(message) && !HasDangerCue(message) && !HasAcuteSign(Text(message)) &&
        !SymptomSpecialtyRules.HasSymptom(message) && !Knowledge.KnowledgeQuestionPolicy.HasSymptoms(message);
}
