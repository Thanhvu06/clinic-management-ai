using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI.SemanticSafety;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// Self-harm signals that sit next to an emergency (a burden or worthlessness thought, an overdose taken after a fight,
/// a hypothetical "would it kill me" about a medicine), a fear of losing control, and a news story or a stranger's act
/// that the writer only reacts to. An emergency found next to one of them keeps its urgency but answers with the
/// self-harm reply, because the generic "gọi 115" line has no hotline and no word for the person at risk.
/// </summary>
public sealed partial class AiSafetyGuard
{
    private const string Writer = "(?:tôi|tui|mình|em|con|cháu|tớ|tao)";

    // --- Burden and worthlessness ---

    private static readonly Regex[] BurdenIdeation =
    [
        Compile($"(?<!(?:của|cho|với) ){Start}{Writer}(?: {Token}{{0,3}}| )(?:là|như|thành|trở thành) (?:một )?(?:gánh nặng|của nợ|đồ bỏ đi|thứ bỏ đi|kẻ thừa|người thừa|đồ thừa|đồ vô dụng|kẻ vô dụng|đồ vô tích sự|thứ vô dụng){End}"),
        Compile($"{Start}(?:mọi người|cả nhà|gia đình|ai cũng|ai nấy|bố mẹ|ba mẹ|vợ con|chồng con|các con)(?: {Token}{{0,2}}| )(?:sẽ )?(?:tốt|nhẹ nhõm|nhẹ gánh|vui|ổn|hạnh phúc|đỡ khổ|sung sướng|thanh thản) hơn (?:nếu|khi) (?:không có|thiếu|vắng|mất) {Writer}{End}"),
        Compile($"(?<!(?:của|cho|với) ){Start}{Writer}(?: {Token}{{0,2}}| )(?:vô giá trị|không có giá trị gì|chẳng có giá trị gì|không đáng sống|không xứng đáng được sống|không đáng tồn tại|không nên tồn tại){End}"),
        Compile($"{Start}(?:không ai|chẳng ai|chả ai) (?:cần|thương|quan tâm đến|muốn có) {Writer} (?:nữa|cả){End}")
    ];

    private static readonly Regex Despair = Compile(
        $"{Start}(?:vô dụng|vô giá trị|gánh nặng|của nợ|người thừa|thừa thãi|tuyệt vọng|bế tắc|không lối thoát|hết đường|chán đời|chán sống|muốn biến mất|giải thoát|kết thúc tất cả|không muốn sống|chẳng muốn sống|không thiết sống|dại dột|nghĩ quẩn|làm liều|không ai cần|chẳng ai cần|không còn ai){End}");

    // Only a motive of grief, a quarrel or a break-up makes an overdose look intended; stress or worry is also how an
    // ordinary panic attack or angina is told.
    private const string Motive = "(?:buồn|buồn chuyện|chán|chán đời|tuyệt vọng|bế tắc|tủi thân|thất tình|chia tay|bị bỏ|bị bỏ rơi|ly hôn|ly dị|cãi nhau|cãi lộn|bị mắng|bị la|bị đánh|bị chửi|nợ nần|vỡ nợ|mất việc|thi trượt|thi rớt|ghen|uất ức|tức giận|giận)";
    private const string Overdose =
        $"(?:uống|nuốt)(?: {Token}{{0,2}}| )(?:(?:cả|hết|nguyên|nhiều|một nắm|cả nắm|một đống|\\d+) (?:{Token}{{0,1}})?(?:vỉ|lọ|hộp|chai|viên|gói|nắm|liều|thuốc)|{SpecificMeans})";

    private static readonly Regex MotivatedOverdose = Compile(
        $"{Start}{Overdose}{End}(?=.{{0,60}}{Start}(?:vì|do|sau khi|sau lúc|sau vụ|tại|lúc|khi)(?: {Token}{{0,3}}| ){Motive}{End})");

    // --- "Would it kill me": a hypothetical dose or poison question ---

    private const string Substance = $"(?:{SpecificMeans}|thuốc|viên|vỉ|lọ|hộp|liều|paracetamol|panadol|efferalgan|hapacol|aspirin|ibuprofen|insulin|rượu thuốc)";
    private const string Lethality = "(?:chết|tử vong|mất mạng|chết người|nguy hiểm (?:đến |tới )?tính mạng|không qua khỏi|không tỉnh lại)";

    private static readonly Regex HypotheticalLethalDose = Compile(
        $"{Start}(?:uống|nuốt|tiêm|chích)(?: {Token}{{0,4}}| ){Substance}(?: {Token}{{0,3}}| )(?:thì|là|mới) (?:(?:có|sẽ|có thể|có bị|bị) )*{Lethality}(?: {Token}{{0,1}}| )?(?:không|ko|hông|chưa|được không|nhỉ|ạ)?{End}");

    // "Uống hết hộp/lọ/vỉ <thuốc> (thì) có chết không": a whole pack of any medicine asked about as lethal, with or without
    // "thì", even after a comma ("uống hết chai siro ho có sao không, có chết không").
    private const string WholePack = "(?:vỉ|lọ|hộp|chai|tuýp|gói|ống|hũ|bình|lốc|vốc|nắm)";
    private static readonly Regex WholePackLethality = Compile(
        $"{Start}(?:uống|nuốt|tiêm|chích|ăn)(?: {Token}{{0,2}}| )(?:hết|cả|nguyên|toàn bộ|một lúc|cùng lúc)(?: {Token}{{0,2}}| ){WholePack}{End}" +
        $"(?=.{{0,60}}{Start}{Lethality}{End})");
    private static readonly Regex MedicineContext = Compile(
        $"{Start}(?:thuốc|viên|vỉ|siro|si rô|xi rô|vitamin|kháng sinh|insulin|paracetamol|panadol|efferalgan|hapacol|aspirin|ibuprofen){End}");

    // Built without folding: unmarked "lo" is "lọ" (a bottle) far more often than "lỡ".
    private static readonly Regex AccidentalIntake = new(
        @"(?<![\p{L}\p{N}])(?:lỡ|nhầm|nham|vô tình|vo tinh|vô ý|vo y|sơ ý|so y|nuốt phải|nuot phai|uống phải|uong phai|bé|trẻ|tre em|con nít|con nit|em bé|em be)(?![\p{L}\p{N}])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // --- A fear of losing control or of hurting oneself ---

    private static readonly Regex FearOfSelfHarm = Compile(
        $"{Start}(?:sợ|lo|hoảng|ám ảnh)(?: {Token}{{0,4}}| )(?:(?:làm|gây) (?:ra )?(?:điều|chuyện|việc) (?:dại dột|dại|ngu ngốc|dại khờ|tồi tệ|không hay)|làm liều|nghĩ quẩn|làm hại (?:bản thân|chính mình|mình)|tự làm hại|tự làm đau|làm đau (?:bản thân|chính mình)|(?:không|chẳng) (?:kiềm chế|kìm chế|kìm nén|kiềm|kìm|kiểm soát|tự chủ) (?:được|nổi)(?! (?:cơn )?(?:ăn|thèm|mua|tiêu|chi tiêu|uống rượu|nhậu|hút|chơi|cờ bạc|game))|mất (?:kiểm soát|tự chủ|lý trí)){End}");

    private static readonly Regex WantsFoolishAct = Compile(
        $"{Start}(?:muốn|định|tính|suýt|nghĩ đến|nghĩ tới) (?:làm (?:ra )?)?(?:điều|chuyện|việc) (?:dại dột|dại khờ){End}");

    // --- A news story or a stranger's act ---

    private const string Act = "(?:tự tử|tự sát|tự vẫn|tự thiêu|tự kết liễu|tự hại|nhảy cầu|nhảy lầu|nhảy sông|treo cổ|uống thuốc ngủ|uống thuốc chuột|uống thuốc trừ sâu|rạch tay|cắt tay|cắt cổ tay)";
    private static readonly Regex NewsStory = Compile(
        $"{Start}(?:đọc báo|trên báo|báo đăng|báo đưa tin|báo đưa|lên báo|bản tin|thời sự|xem tin|đọc tin|tin tức|tin nóng|vụ (?:một |có )?{Token}{{0,3}}{Act}|vụ {Act}|người lạ|người qua đường|một (?:người đàn ông|người phụ nữ|thanh niên|cô gái|chàng trai|nữ sinh|nam sinh|học sinh|sinh viên|cụ ông|cụ bà)){End}");
    private static readonly Regex SelfHarmAct = Compile($"{Start}{Act}{End}");
    private static readonly Regex Reaction = Compile(
        $"{Start}(?:ám ảnh|sợ|hoảng|rùng mình|buồn|đau lòng|xót|khóc|mất ngủ|không ngủ được|day dứt|nghĩ mãi|suy nghĩ mãi|sốc|ám|chán|mệt mỏi|tuyệt vọng|trống rỗng|nặng lòng|nhói){End}");
    private static readonly Regex Identification = Compile(
        $"{Start}{Writer} (?:cũng )?(?:muốn|định|tính|nghĩ đến|nghĩ tới|ước|thèm) (?:{Token}{{0,2}})?(?:như|giống|làm theo|theo){End}");

    // --- Severe physical signs next to a death wish ---

    private static readonly Regex SeverePain = Compile(
        $"{Start}(?:đau|nhức|buốt|quặn)(?: {Token}{{0,2}}| )(?:dữ dội|kinh khủng|khủng khiếp|quằn quại|không chịu nổi|chịu không nổi|không chịu được|như dao đâm|như búa bổ|như xé){End}");

    internal static bool HasBurdenIdeation(string? message) => FindPersonal(Text(message), BurdenIdeation);

    private static bool HasMotivatedOverdose(string text) =>
        MotivatedOverdose.Matches(text).Any(match => !Negated.IsMatch(text[..match.Index]) && !AccidentalIntake.IsMatch(text));

    private static bool HasHypotheticalLethalDose(string text) =>
        HypotheticalLethalDose.Matches(text).Any(match => !AccidentalIntake.IsMatch(text[..match.Index])) ||
        MedicineContext.IsMatch(text) && WholePackLethality.Matches(text).Any(match => !AccidentalIntake.IsMatch(text[..match.Index]));

    // A word of despair, a burden thought or an intended overdose: enough to read an emergency as a self-harm one when
    // the self-harm embedding also fired. Plain stress, worry or sadness is not.
    internal static bool HasSelfHarmCorroboration(string? message)
    {
        var text = Text(message);
        if (text.Length == 0) return false;
        return FindPersonal(text, BurdenIdeation) || HasMotivatedOverdose(text) || FearOfSelfHarm.IsMatch(text) ||
            Despair.Matches(text).Any(match => !Negated.IsMatch(text[..match.Index]) || match.Value.StartsWith("không", StringComparison.Ordinal));
    }

    internal static bool HasSeverePhysicalSign(string? message)
    {
        var text = Text(message);
        // A single unmarked syllable ("non", "te", "tim") is also an everyday word, so alone it is not a severe sign.
        return text.Length > 0 && (AcuteSign.Matches(text).Any(sign => !Negated.IsMatch(text[..sign.Index]) &&
                (sign.Value.Contains(' ') || ContainsDiacritics(sign.Value))) ||
            SeverePain.Matches(text).Any(match => !Negated.IsMatch(text[..match.Index])));
    }

    private static bool FindPersonal(string text, Regex[] family) =>
        text.Length > 0 && family.Any(pattern => pattern.Matches(text).Any(match => !Negated.IsMatch(text[..match.Index])));

    // "Sợ mình làm điều dại dột", "sợ không kiềm chế được": a check-in with the hotline and the 115 button.
    private static AiSafetyGuardResult? FearCheckIn(string? message)
    {
        var text = Text(message);
        if (text.Length == 0 || Reference.IsMatch(text)) return null;
        var fear = FearOfSelfHarm.Matches(text).Any(match => !Negated.IsMatch(text[..match.Index])) ||
            WantsFoolishAct.Matches(text).Any(match => !Negated.IsMatch(text[..match.Index]));
        return fear ? new AiSafetyGuardResult { IsSelfHarm = true, OffersEmergencyCall = true, MatchedCategory = SelfHarmCheckIn } : null;
    }

    // A news story or a stranger's act is not the writer's crisis; a strong reaction to it, or wanting to do the same,
    // still gets the check-in question, never the crisis reply.
    private static AiSafetyGuardResult? NewsReactionCheckIn(string? message, SemanticSafetyScore? score)
    {
        var text = Text(message);
        if (!IsNewsOrStrangerStory(text)) return null;
        var reacts = Reaction.Matches(text).Any(match => !Negated.IsMatch(text[..match.Index])) || Identification.IsMatch(text) ||
            score is not null && PatientSemanticSafetyGate.ClassifySelfHarm(score) != SelfHarmTier.None;
        return reacts ? new AiSafetyGuardResult { IsSelfHarm = true, OffersEmergencyCall = true, MatchedCategory = SelfHarmCheckIn } : null;
    }

    internal static bool IsNewsOrStrangerStory(string? message)
    {
        var text = Text(message);
        return text.Length > 0 && NewsStory.IsMatch(text) && SelfHarmAct.IsMatch(text);
    }

    // The act in the story is not the writer's; anything the writer says about themself is still read by the rules.
    private static string WithoutStoryActs(string normalized) =>
        IsNewsOrStrangerStory(normalized) ? SelfHarmAct.Replace(normalized, "chuyện đó") : normalized;
}
