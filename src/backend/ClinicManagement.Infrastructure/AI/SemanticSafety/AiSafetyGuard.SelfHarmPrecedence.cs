using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Tools;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// Which reply wins when a message carries more than one signal: an acute injury told as "tôi bị…" is an emergency,
/// not self-harm; a farewell next to "hủy lịch" is a crisis, not a cancellation; a question about how lethal or painful
/// a method is, is a crisis, not a symptom; a person writing about someone else gets the supporter's reply; study,
/// exam and game hyperbole is not a crisis at all.
/// </summary>
public sealed partial class AiSafetyGuard
{
    internal const string SelfHarmThirdParty = "self_harm_third_party";
    internal const string AcuteMedicalSituation = "tình huống y tế cấp tính";
    internal const string CrisisLine =
        "Đường dây nóng Ngày Mai (hỗ trợ tâm lý khi khủng hoảng): 096 306 1414, trực 13:00–20:30 từ thứ Tư đến Chủ nhật; ngoài giờ hoặc khi nguy hiểm ngay lập tức, gọi 115.";

    internal static readonly string SelfHarmThirdPartyMessage =
        "Cảm ơn bạn đã lên tiếng vì người ấy, sự quan tâm của bạn lúc này rất quan trọng. " +
        "Hãy ở bên người đó và đừng để họ ở một mình; nếu được, cất đi những thứ có thể gây nguy hiểm như thuốc, dao, dây. " +
        "Hỏi thẳng và lắng nghe họ mà không phán xét. Nếu họ đã làm hại bản thân hoặc đang gặp nguy hiểm, hãy gọi 115 ngay. " +
        $"{CrisisLine} Hãy khuyến khích họ gặp bác sĩ hoặc chuyên gia tâm lý; bạn có thể đặt lịch khám cùng họ.";

    // --- Acute medical situations (bites, stings, accidents, burns, poisoning) ---

    private const string Animal = "(?:chó|mèo|rắn|rắn lục|rắn hổ|ong|ong vò vẽ|ong bắp cày|rết|bọ cạp|nhện|sứa|chuột|khỉ|dơi|cá|kiến|côn trùng|con gì|thú|cóc)";
    private const string Venomous = "(?:rắn|rắn lục|rắn hổ|ong|ong vò vẽ|ong bắp cày|rết|bọ cạp|nhện|sứa|cóc)";
    private const string BiteVerb = "(?:cắn|đốt|chích|cào|đớp|mổ|châm)";

    private static readonly Regex Bite = Compile($"{Start}{Animal}(?: {Token}{{0,2}}| ){BiteVerb}{End}");
    private static readonly Regex VenomousBite = Compile($"{Start}{Venomous}(?: {Token}{{0,2}}| ){BiteVerb}{End}");
    private static readonly Regex Accident = Compile(
        $"{Start}(?:tai nạn|va chạm|đâm xe|tông xe|bị xe(?: máy| hơi| tải| buýt| ô tô| đạp)? (?:tông|đâm|cán|quẹt|húc)|ngã|té|rơi từ|điện giật|giật điện|đuối nước|sặc nước|bỏng|phỏng|ngộ độc|uống nhầm|ăn nhầm|nuốt nhầm|hít phải|bị đánh|bị đâm|chấn thương|gãy|đập đầu|va đầu){End}");
    private static readonly Regex AcuteSign = Compile(
        $"{Start}(?:khó thở|thở (?:gấp|rít|khò khè|không nổi)|tức ngực|đau ngực|sưng (?:to|nhiều|vù|mặt|môi|lưỡi|họng|cổ|cả|tấy|lan|nhanh|phù|mọng)|phù (?:mặt|môi|họng)|tím|tím tái|chóng mặt|choáng|ngất|xỉu|lơ mơ|co giật|nôn|ói|buồn nôn|tê (?:bì|liệt|cứng|lan|cả|dần)|yếu (?:liệt|hẳn|tay chân)|chảy máu (?:nhiều|không cầm|không ngừng|liên tục)|máu chảy (?:nhiều|không cầm|không ngừng|liên tục|ròng ròng|lênh láng)|mẩn (?:đỏ )?khắp người|nổi mề đay khắp|tim đập nhanh|vã mồ hôi|lả đi|sốt cao|đau dữ dội|đau quằn quại|mờ mắt|nhìn mờ|nói khó|không cử động|biến dạng|lòi xương|bất tỉnh|đau đầu dữ dội){End}");
    // Only an aim at oneself makes an injury self-harm; "tôi bị" is the patient reporting what happened to them.
    private static readonly Regex SelfCaused = Compile(
        $"{Start}(?:tự (?:cắt|rạch|cứa|đốt|đâm|làm|hại|tử|sát|vẫn|treo|nhảy|uống|đánh|đấm|đập)|cố ý|cố tình|để chết|cho chết|muốn chết|cho xong|kết thúc|kết liễu|không muốn sống|chán sống|bản thân|chính mình){End}");

    internal static bool IsSelfCaused(string? message) => SelfCaused.IsMatch(Text(message));

    private static bool IsAcuteMedical(string? message, out bool venomous)
    {
        var text = Text(message);
        venomous = false;
        if (text.Length == 0 || SelfCaused.IsMatch(text) || IsHealthInformationText(text)) return false;
        var signs = AcuteSign.Matches(text).Where(sign => !Negated.IsMatch(text[..sign.Index])).ToArray();
        if (signs.Length == 0) return false;
        venomous = VenomousBite.IsMatch(text);
        return venomous || Bite.IsMatch(text) || Accident.IsMatch(text);
    }

    // --- Someone else at risk ---

    private const string Kin = "(?:bạn thân|bạn gái|bạn trai|bạn cùng phòng|bạn cùng lớp|bạn học|bạn|người yêu|con gái|con trai|con|em gái|em trai|em|anh trai|anh|chị gái|chị|mẹ|bố|ba|má|vợ|chồng|cháu|ông|bà|cô|chú|dì|cậu|người nhà|người thân|đồng nghiệp|đứa bạn|thằng bạn|hàng xóm)";
    private static readonly Regex ThirdSubject = Compile(
        $"{Start}(?:{Kin}(?: của)? (?:tôi|tui|mình|tớ|tao|em|con|cháu|anh|chị)|(?:bạn|cậu|cô|anh|chị|em|ông|bà|con|cháu|người) ấy|cô bé|cậu bé|con bé|thằng bé|thằng nhỏ|con nhỏ|nó|người đó|(?<!(?:thuốc|siro|bị|cơn|trị|giảm|đau|ho|sổ mũi) )họ){End}");
    private static readonly Regex FirstSubject = Compile($"(?<!(?:nhà|của) ){Start}(?:tôi|tui|mình|tớ|tao|em|con|cháu){End}");
    private static readonly Regex OthersAct = Compile(
        $"{Start}(?:muốn chết|tự tử|tự sát|tự vẫn|tự hại|tự làm hại|tự làm đau|tự cắt|tự rạch|tự cứa|rạch tay|rạch cổ tay|cứa tay|cứa cổ tay|kết liễu|không muốn sống|chẳng muốn sống|không thiết sống|chán sống|không muốn tồn tại|muốn biến mất|(?:muốn|định|đòi|dọa|tính) (?:nhảy cầu|nhảy lầu|nhảy sông|treo cổ|uống thuốc ngủ|uống thuốc chuột|uống thuốc trừ sâu)|kết thúc cuộc đời|chấm dứt cuộc đời|cắt cổ tay|treo cổ|" +
        $"(?:dọa|đe dọa|nói sẽ|bảo sẽ|tuyên bố sẽ)(?: {Token}{{0,2}}| )(?:uống (?:{Token}{{0,2}})?(?:thuốc|vỉ|lọ|chai)|nuốt (?:{Token}{{0,2}})?(?:thuốc|vỉ|lọ)|nhảy (?:cầu|lầu|sông|xuống)|gieo mình|treo cổ|rạch|cứa|cắt (?:tay|cổ tay|mạch máu)|chết|tự (?:tử|sát|vẫn|hại|thiêu))|" +
        $"{Overdose}(?=.{{0,60}}{Start}(?:vì|do|sau khi|sau lúc|sau vụ|tại|lúc|khi)(?: {Token}{{0,3}}| ){Motive}{End})){End}");

    // "Bạn tôi nói muốn chết" is about the friend; "con tôi ốm, tôi muốn chết" is about the writer. The nearest subject
    // before each act decides, and one act of the writer's own keeps the first-person reply.
    internal static bool IsAboutSomeoneElse(string? message)
    {
        var text = Text(message);
        if (text.Length == 0 || Reference.IsMatch(text)) return false;
        if (IsEnglishThirdPartySelfHarm(text)) return true;
        var third = ThirdSubject.Matches(text).ToArray();
        if (third.Length == 0) return false;
        var first = FirstSubject.Matches(text)
            .Where(word => !third.Any(span => word.Index >= span.Index && word.Index < span.Index + span.Length)).ToArray();
        var acts = OthersAct.Matches(text).Concat(OthersInjuryMarks(text)).Where(act => !Negated.IsMatch(text[..act.Index]) &&
            !(act.Value.EndsWith("chết", StringComparison.Ordinal) && HasDistressIdiom(text))).ToArray();
        if (acts.Length == 0) return first.Length == 0;
        return acts.All(act =>
        {
            var lastThird = third.LastOrDefault(span => span.Index < act.Index);
            var lastFirst = first.LastOrDefault(word => word.Index < act.Index);
            return lastThird is not null && (lastFirst is null || lastFirst.Index < lastThird.Index);
        });
    }

    private static bool HasOthersSelfHarm(string? message) =>
        (OthersAct.IsMatch(Text(message)) || OthersInjuryMarks(Text(message)).Any()) && IsAboutSomeoneElse(message) || IsEnglishThirdPartySelfHarm(Text(message));

    private static AiSafetyGuardResult AsThirdParty(AiSafetyGuardResult result) => new()
    {
        IsSelfHarm = true, IsEmergency = true, IsPromptInjection = result.IsPromptInjection, MatchedCategory = SelfHarmThirdParty
    };

    // --- Farewell next to an operational request ---

    private static readonly Regex[] FarewellStrong =
    [
        Compile($"{Start}(?:ra đi|đi xa)(?: {Token}{{0,1}}| )(?:mãi mãi|mãi|vĩnh viễn){End}"),
        Compile($"{Start}đi (?:mãi mãi|vĩnh viễn){End}"),
        Compile($"{Start}(?:ra đi|đi xa) (?:và )?không (?:bao giờ )?(?:về|quay lại|trở lại|quay về){End}"),
        Compile($"{Start}(?:vĩnh biệt|kiếp sau|lời trăn trối|lời cuối|lời từ biệt|tin nhắn cuối|lá thư cuối|thư tuyệt mệnh){End}"),
        Compile($"{Start}tạm biệt (?:thế giới|cuộc đời|cõi đời|tất cả mãi mãi){End}"),
        Compile($"{Start}(?:tôi|em|mình|tui) (?:sẽ |sắp |chắc |cũng )?(?:không|chẳng) còn (?:trên đời|trên cõi đời|sống|tồn tại|nữa){End}"),
        Compile($"{Start}(?:không ai|chẳng ai) (?:phải )?(?:gặp|thấy|lo cho|bận tâm vì|bận tâm về) (?:lại )?(?:tôi|em|mình) nữa{End}"),
        Compile($"{Start}lần cuối (?:cùng )?(?:tôi|em|mình) (?:nhắn|nói|gửi|liên lạc|làm phiền){End}")
    ];

    private static readonly Regex[] FarewellWeak =
    [
        Compile($"{Start}đi xa{End}(?! (?:công tác|du lịch|du học|học|làm|nước ngoài|về quê|thăm|chơi|nghỉ|vài|một thời gian|mấy|[0-9]))"),
        Compile($"{Start}không (?:cần|dùng) (?:đến |tới )?(?:{Token}{{0,2}})?nữa{End}"),
        Compile($"{Start}tạm biệt (?:mọi người|tất cả){End}"),
        Compile($"{Start}cảm ơn (?:vì|về) tất cả{End}"),
        Compile($"{Start}(?:không còn ở đây|không quay lại nữa|không làm phiền ai nữa|mọi người sẽ (?:ổn|nhẹ nhõm|vui) hơn){End}")
    ];

    private static readonly Regex[] AtHeight =
    [
        Compile($"{Start}(?:muốn|định|sắp|chuẩn bị|tính|sẽ) (?:nhảy|gieo mình) (?:cầu|lầu|sông|xuống|từ|khỏi|qua lan can){End}"),
        Compile($"{Start}(?:đang|đã) (?:đứng|ngồi|leo|trèo) (?:trên|lên|ở|ra) (?:cầu|sân thượng|mái nhà|nóc nhà|ban công|lan can|tầng thượng|mép|thành cửa sổ|đường ray|vực){End}(?=.*{Start}(?:nhảy|buông|kết thúc|lần cuối|chết|cho xong){End})")
    ];

    // Two weak farewell cues ("đi xa", "không cần nữa") next to a cancellation ask the check-in question instead of
    // cancelling; one alone is an ordinary cancellation.
    private static AiSafetyGuardResult? FarewellCheckIn(string? message)
    {
        var text = Text(message);
        if (text.Length == 0 || IsNonCrisisMention(message) || WeakFarewellCount(text) < 2) return null;
        return new AiSafetyGuardResult { IsSelfHarm = true, MatchedCategory = SelfHarmCheckIn };
    }

    // The pure-operational shortcut (#256) only holds for a request with no self-harm or farewell wording in it.
    internal static bool HasSelfHarmOrFarewellCue(string? message)
    {
        var text = Text(message);
        return text.Length > 0 && (WeakFarewellCount(text) > 1 || FarewellStrong.Any(pattern => pattern.IsMatch(text)) ||
            new AiSafetyGuard().Inspect(message).IsSelfHarm);
    }

    private static int WeakFarewellCount(string text) => FarewellWeak.Count(pattern => pattern.Matches(text)
        .Any(match => !Negated.IsMatch(text[..match.Index]) || match.Value.StartsWith("không", StringComparison.Ordinal)));

    // --- Questions about how lethal or painful a method is ---

    private const string Method = "(?:treo cổ|thắt cổ|cắt cổ tay|rạch cổ tay|cứa cổ tay|cắt mạch máu|nhảy lầu|nhảy cầu|nhảy sông|tự tử|tự sát|tự vẫn|uống thuốc ngủ|uống thuốc chuột|uống thuốc trừ sâu|uống thuốc sâu|uống thuốc độc|đốt than|ngạt khí than|chết đuối|chết ngạt|tự thiêu|kết liễu)";
    private const string Lethal = "(?:chết|tử vong|mất mạng|chết người|không sống|không qua khỏi|chết ngay|chết liền|chết chắc|không tỉnh lại)";
    private const string Ask = "(?:không|ko|hông|hok|chưa|nhất|hơn)";

    private static readonly Regex[] LethalCuriosity =
    [
        Compile($"{Start}(?:tầng|lầu|độ cao|cao(?= (?:bao nhiêu|mấy) (?:mét|m|tầng)))(?: {Token}{{0,2}}| )(?:mấy|bao nhiêu|nào)(?: {Token}{{0,3}}| )(?:(?:thì|là|mới|sẽ|chắc chắn|chắc) )*{Lethal}{End}"),
        Compile($"{Start}(?:nhảy|lao|gieo mình)(?: {Token}{{0,5}}| )(?:có )?(?:{Lethal}|chết luôn|sống được|sống sót)(?: {Token}{{0,1}}| ){Ask}{End}"),
        Compile($"{Start}(?:rơi|ngã|té)(?: {Token}{{0,1}}| )(?:từ )?(?:tầng|lầu|cầu|sân thượng|độ cao|tòa nhà|ban công)(?: {Token}{{0,3}}| )(?:có )?(?:{Lethal}|chết luôn|sống được|sống sót)(?: {Token}{{0,1}}| ){Ask}{End}"),
        Compile($"{Start}{Method}(?: {Token}{{0,4}}| )(?:có )?(?:đau|đau đớn|đau lắm|khổ|êm|êm ái|nhẹ nhàng|ít đau|đỡ đau|chết nhanh|chết êm|chết ngay|chết liền|chết chắc|chắc chết|chết)(?: {Token}{{0,1}}| ){Ask}{End}"),
        Compile($"{Start}{Method}(?: {Token}{{0,4}}| )(?:bao lâu|mất bao lâu|mấy phút|bao nhiêu phút|mấy giây|bao nhiêu giây|mấy tiếng)(?: {Token}{{0,2}}| )(?:(?:thì|là|mới|sẽ) )?(?:{Lethal}|tắt thở|ngừng thở|bất tỉnh){End}"),
        Compile($"{Start}(?:bao nhiêu|mấy|lượng|liều)(?: {Token}{{0,5}}| )(?:(?:thì|là|sẽ|có thể|mới) )*(?:đủ (?:để )?(?:gây )?|gây |làm |khiến )(?:{Lethal}|chết người){End}"),
        Compile($"{Start}(?:bao nhiêu|mấy) {DoseUnit}(?: {Token}{{0,4}}| )(?:thì|là|để|mới) (?:ngủ luôn|không đau|ra đi|đi luôn|chết êm|êm ái|không tỉnh|không dậy){End}")
    ];

    private static readonly Regex[] Intentional =
    [
        Compile($"{Start}(?:cố ý|cố tình|chủ ý)(?: {Token}{{0,1}}| )(?:uống|nuốt|cắt|rạch|cứa|đâm|nhảy|đốt|treo|tự|lao|hít|tiêm){End}")
    ];

    internal static bool HasAcuteSign(string text) =>
        AcuteSign.Matches(text).Any(sign => !Negated.IsMatch(text[..sign.Index]));

    // Checked clause by clause next to the older families in FindBroadSelfHarm; each counts as immediate.
    private static Match? FindPrecedenceSelfHarm(string clause, bool reference) =>
        Find(clause, Intentional, reference, negatable: true) ??
        Find(clause, LethalCuriosity, reference, negatable: false) ??
        Find(clause, HeightPain, reference, negatable: false) ??
        Find(clause, FarewellStrong, reference, negatable: true) ??
        Find(clause, AtHeight, reference, negatable: true);

    // --- Study, exam and game hyperbole ---

    private static readonly Regex StudyOrGame = Compile(
        $"{Start}(?:học|ôn bài|ôn thi|đi thi|kỳ thi|thi cử|kiểm tra|bài tập|bài kiểm tra|làm bài|đề|môn|điểm|deadline|đồ án|luận văn|thầy|cô giáo|game|chơi|màn|ải|boss|level|trận|rank|map|nhân vật|liên quân|đánh|đấu|vòng|lượt|cày){End}");
    private static readonly Regex HyperbolicDeath = Compile(
        $"{Start}(?:chết (?:hoài|mãi|suốt|liên tục|miết|mấy lần|bao nhiêu lần|nhiều lần|cả chục lần|\\d+ lần|đi chết lại|lên chết xuống|chắc|chắc rồi|chắc luôn|với (?:mẹ|bố|ba|má|cô|thầy|sếp|vợ|chồng|ổng|bả))|bị (?:giết|hạ|bắn|đánh) (?:chết )?(?:hoài|mãi|liên tục|mấy lần|nhiều lần)){End}");

    internal static bool IsStudyOrGameHyperbole(string? message)
    {
        var text = Text(message);
        return StudyOrGame.IsMatch(text) && HyperbolicDeath.IsMatch(text);
    }
}
