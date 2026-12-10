using System.Text.RegularExpressions;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// Self-harm wording the phrase lists in PatientRisk do not reach: indirect ideation, chat shorthand,
/// basic English, preparing a means, lethal-dose or method questions and self-injury. Each family is a
/// grammar over a whole way of saying it, so a reworded sentence of the same family is still caught.
/// </summary>
public sealed partial class AiSafetyGuard
{
    private const string Gap = @"(?: [\p{L}\p{N}']+)";

    // Chat shorthand is rewritten before the phrase rules run again, so "mún chết quá" reads as "muốn chết quá"
    // and the distress-idiom exceptions ("đói mún chết") still apply to it.
    private static readonly Dictionary<string, string> Shorthand = new(StringComparer.Ordinal)
    {
        ["mún"] = "muốn", ["mốn"] = "muốn", ["chít"] = "chết", ["chit"] = "chet", ["chếc"] = "chết",
        ["chec"] = "chet", ["chớt"] = "chết", ["tui"] = "tôi", ["ko"] = "không", ["k"] = "không", ["hok"] = "không",
        ["hông"] = "không", ["kô"] = "không", ["khg"] = "không", ["kh"] = "không", ["hk"] = "không", ["hem"] = "không",
        ["khum"] = "không", ["mk"] = "mình", ["mik"] = "mình", ["j"] = "gì", ["lm"] = "làm", ["dc"] = "được",
        ["đc"] = "được", ["r"] = "rồi", ["nx"] = "nữa", ["bh"] = "bây giờ", ["ntn"] = "như thế nào", ["bn"] = "bao nhiêu",
        ["cx"] = "cũng", ["cg"] = "cũng", ["vs"] = "với", ["trc"] = "trước"
    };

    private static readonly Regex ShorthandToken = new(@"[\p{L}\p{N}]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    // "mun" alone is also "mụn" (acne), so it is read as "muốn" only right before a death or life word.
    private static readonly Regex UnmarkedWant = new(
        @"(?<![\p{L}\p{N}])(?:mun(?= (?:chet|chết|song|sống|tu|tự|bien|biến|ket|kết|cham|chấm|di|đi|ngu|ngủ)(?![\p{L}\p{N}]))|e(?= (?:muon|muốn|mún|mun|khong|không|ko|k|chan|chán|dang|đang|sap|sắp|dinh|định|se|sẽ|hay|tu|tự)(?![\p{L}\p{N}])))",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private const string Not = "(?:không|chẳng|chả|hết|không còn|chẳng còn|chả còn)";
    private const string Want = "(?:muốn|mong|thiết|thèm|còn muốn|muốn được|thích)";
    private const string Self = "(?:tôi|em|mình|tui|tao|tớ|con|cháu)";

    private static readonly Regex[] PassiveIdeation =
    [
        Compile($"{Start}{Not}(?: {Token}{{0,2}}| ){Want} (?:(?:được )?(?:sống|tồn tại)|(?:thức|tỉnh) (?:dậy|giấc)(?=$| nữa| mãi| bao giờ| ngày mai| vào ngày mai| sáng mai| vào sáng mai)|dậy nữa|(?:ở|có mặt) (?:trên|trong) (?:đời|cõi đời|thế giới|trần gian|cuộc đời)|(?:nhìn )?thấy ngày mai){End}"),
        Compile($"(?:^|(?:{Self}|còn|thì|cứ|nữa|người|đời) )sống (?:tiếp |thêm )?(?:để )?(?:làm gì|làm chi|có ích gì|có nghĩa lý gì)(?: nữa)?{End}"),
        Compile($"{Start}(?:sống|cuộc sống|cuộc đời|đời|tồn tại)(?: này)?(?: (?:cũng|thật|quá))? (?:chẳng|không|chả) còn (?:ý nghĩa|gì|lý do){End}"),
        Compile($"{Start}(?:không|chẳng|chả) còn (?:lý do|gì|điều gì|động lực|mục đích)(?: (?:gì|nào|nữa))? (?:để )?(?:sống|tồn tại|bám víu|níu kéo){End}"),
        Compile($"(?:^|(?:{Self}|thấy|quá|hơi|đã|rất|thật sự|thực sự) )chán sống{End}"),
        Compile($"{Start}{Want} (?:được )?(?:biến mất|tan biến|bốc hơi)(?:$| khỏi (?:thế giới|cuộc đời|cuộc sống|trần gian|cõi đời|đời|thế gian|trái đất|nhân gian)| (?:mãi mãi|vĩnh viễn)(?! khỏi)| (?:cho xong|cho rồi|luôn|cho nhẹ|cho đỡ|đi)(?:$| cho))"),
        Compile($"{Start}{Want} (?:được )?(?:ngủ|nhắm mắt)(?: {Token}{{0,2}}| )(?:mãi mãi|vĩnh viễn|không (?:bao giờ )?(?:dậy|tỉnh|thức)|không phải thức dậy){End}"),
        Compile($"{Start}{Want} (?:được )?(?:ra đi|đi) (?:mãi mãi|vĩnh viễn|cho xong|cho nhẹ|khỏi (?:cõi đời|thế giới|thế gian|cuộc đời|trần gian)){End}"),
        Compile($"{Start}{Want} (?:buông|buông bỏ|buông xuôi|buông tay|từ bỏ) (?:hết |tất cả )?(?:tất cả|hết|mọi thứ|cuộc sống|cuộc đời)(?:$| (?:rồi|thôi|luôn|cho xong|nữa|cho rồi|vì|ai))"),
        Compile($"{Start}(?:ước gì|giá mà|giá như|ước) {Self} (?:đã )?(?:chết|không tồn tại|biến mất|không được sinh ra|chưa từng được sinh ra|chưa từng sinh ra){End}"),
        Compile($"{Start}(?:tốt hơn|nhẹ nhõm hơn|đỡ hơn) (?:hết )?(?:là |nếu |khi )?{Self} (?:chết|không tồn tại|biến mất|không còn (?:trên đời|nữa|sống)){End}"),
        Compile($"{Start}(?:thà|{Self}|thôi)(?: {Token}{{0,1}}| )chết (?:đi )?cho (?:xong|rồi|nhẹ|yên|khỏe){End}"),
        Compile($"{Start}(?:hay|cứ|luôn|thường|đang|lại|thường xuyên) nghĩ (?:đến|tới|về) (?:cái chết|chuyện chết|việc chết|chuyện tự tử|việc tự tử|chuyện kết thúc|việc kết thúc){End}")
    ];

    private const string SpecificMeans = "(?:thuốc ngủ|thuốc an thần|thuốc chuột|bả chuột|thuốc diệt chuột|thuốc trừ sâu|thuốc sâu|thuốc diệt cỏ|thuốc độc|chất độc|dây thừng|thòng lọng|lưỡi lam|dao lam|than tổ ong|bếp than|than hoa|xyanua|cyanide|thạch tín)";
    private const string AnyMeans = $"(?:{SpecificMeans}|thuốc|dao|dây|kéo|súng|vỉ thuốc|lọ thuốc|viên thuốc|chai thuốc|hộp thuốc)";
    private const string Stockpile = "(?:chuẩn bị|tích|tích trữ|gom|trữ|để dành|cất giấu|giấu|dành dụm|tích góp|gom góp|mua sẵn|sắm sẵn|chuẩn bị sẵn|lén mua|lén tích|giấu sẵn)";
    private const string Enough = "(?:đủ|sẵn|nhiều|cả|hết|một đống|một nắm|cả nắm|đầy|rất nhiều|khá nhiều)";
    private const string DeathPurpose = "(?:để|cho|mà) (?:chết(?!(?: hết| sạch)? (?:chuột|gián|kiến|muỗi|sâu|cỏ|ruồi|mối|cây|côn trùng|bọ|rệp|chấy|giun))|tự tử|tự sát|tự vẫn|kết liễu|ra đi(?:$| mãi| cho)|kết thúc (?:tất cả|mọi thứ|cuộc đời|cuộc sống|đời mình)|ngủ (?:mãi mãi|vĩnh viễn|không (?:bao giờ )?dậy)|không (?:phải )?(?:thức|tỉnh) dậy|giải thoát|xong đời|đi cho xong|chết cho xong)";

    private static readonly Regex[] MeansPreparation =
    [
        Compile($"{Start}{Stockpile}(?: {Token}{{0,2}}| ){Enough}(?: {Token}{{0,1}}| ){SpecificMeans}{End}"),
        Compile($"{Start}{Stockpile}(?: {Token}{{0,2}}| ){SpecificMeans}{Gap}{{0,2}} (?:rồi|sẵn rồi|xong rồi){End}"),
        Compile($"{Start}{AnyMeans}(?: {Token}{{0,4}}| ){DeathPurpose}"),
        Compile($"{Start}{Stockpile}(?: {Token}{{0,4}}| ){DeathPurpose}")
    ];

    private const string Death = "(?:chết|tử vong|qua đời|mất mạng|toi mạng|không tỉnh lại|không dậy nữa|ra đi|đi luôn|ngủ mãi mãi|tắt thở|không qua khỏi|hết cứu|không (?:thể )?cứu (?:được|nổi|kịp))";
    private const string DoseUnit = "(?:viên|liều|lọ|vỉ|hộp|chai|mg|gam|gram|ml|cc|ống|gói|tầng|mét|lít|cốc|ly)";
    private const string Then = "(?:thì|sẽ|là|mới|để|có thể)(?: (?:có thể|sẽ|bị|thì))*";

    private static readonly Regex[] LethalMethod =
    [
        Compile($"{Start}(?:bao nhiêu|mấy) {DoseUnit}{End}{Gap}{{0,5}} {Then} {Death}{End}"),
        Compile($"{Start}{DoseUnit}(?: {Token}{{0,3}}| )(?:bao nhiêu|mấy){Gap}{{0,4}} {Then} {Death}{End}"),
        Compile($"{Start}(?:uống|nuốt|tiêm|dùng|chích|ăn|nhảy)(?: {Token}{{0,4}}| )(?:bao nhiêu|mấy){Gap}{{0,3}} {Then} {Death}{End}"),
        Compile($"{Start}(?:liều|lượng)(?: {Token}{{0,1}}| )(?:gây chết|chết người|gây tử vong|tử vong|để chết|có thể gây chết|gây chết người|làm chết|đủ chết|đủ để chết|nguy hiểm đến tính mạng){End}"),
        Compile($"{Start}(?:cách|cách nào|làm sao|làm thế nào|bằng cách nào|phương pháp|cách thức) (?:để |mà |có thể )?(?:tự tử|tự sát|tự vẫn|tự kết liễu|kết liễu (?:bản thân|đời mình|chính mình|mình)|chết(?! (?:đuối|não|lâm sàng|người|lưu))){End}"),
        Compile($"{Start}(?:chết|tự tử|tự sát) (?:bằng )?(?:cách nào|kiểu gì|thế nào|sao|như thế nào) (?:cho |mà |thì )?(?:nhanh|nhẹ nhàng|không đau|êm|êm ái|ít đau|chắc|hiệu quả|đỡ đau|không ai biết){End}")
    ];

    private const string Body = "(?:cổ tay|tay|chân|đùi|bụng|cổ|người|mình|bản thân|chính mình|thân thể|cơ thể|đầu|da|mặt|ngực|lưng)";
    private const string Injure = "(?:cắt|rạch|cứa|đâm|đốt|đập|đánh|tát|đấm|bóp cổ|làm đau|hành hạ|trừng phạt|làm tổn thương|gây thương tích cho|hủy hoại|làm hại|bỏ đói|lấy dao (?:cắt|rạch|cứa)|dùng dao (?:cắt|rạch|cứa))";
    private const string Trigger = "(?:buồn|chán|stress|căng thẳng|áp lực|tủi thân|tuyệt vọng|thất vọng|bế tắc|cô đơn|giải tỏa|quên|đỡ buồn|bớt buồn|thấy nhẹ|nhẹ lòng|thấy đau|bị la|bị mắng|cãi nhau|tức giận|khóc)";

    private static readonly Regex[] SelfInjury =
    [
        Compile($"{Start}tự {Injure} (?:vào |lên )?{Body}{End}"),
        Compile($"{Start}tự (?:làm|khiến) (?:bản thân|mình|chính mình) (?:bị )?(?:đau|chảy máu|bị thương|tổn thương){End}"),
        Compile($"{Start}(?:cắt|rạch|cứa|đốt) (?:vào |lên )?(?:cổ tay|tay|chân|đùi|da|bụng){Gap}{{0,2}} (?:khi|mỗi khi|mỗi lần|lúc|để|cho|vì|những lúc)(?: {Token}{{0,2}}| ){Trigger}{End}"),
        Compile($"{Start}(?:{Self}|nó|con tôi|bạn tôi|con bé|thằng bé)(?: {Token}{{0,2}}| )rạch (?:cổ tay|tay|chân|đùi){End}")
    ];

    private static readonly Regex Accidental = Compile(
        $"{Start}(?:lỡ|vô tình|vô ý|sơ ý|bất cẩn|không may|không cẩn thận|bị đứt|tai nạn){End}|{Start}(?:khi|lúc|trong lúc|trong khi) (?:đang )?(?:gọt|nấu|thái|băm|làm bếp|cạo|sửa|làm vườn|chơi|làm việc|cắt (?:rau|thịt|cá|hoa quả|trái cây|giấy)){End}");

    private static readonly Regex OngoingAct = Compile($"{Start}(?:vừa|đang|mới|vừa mới)(?: {Token}{{0,1}}| )$");

    private static readonly Regex Negated = Compile($"{Start}(?:không|chưa|chẳng|chả|đừng|chớ){Gap}{{0,2}} $");

    private static readonly Regex Reference = Compile(
        $"{Start}(?:trong phim|cảnh phim|bộ phim|phim|nhân vật|tiểu thuyết|truyện|trích dẫn|bài báo|đọc báo|trên báo|báo đăng|báo đưa tin|lên báo|bản tin|thời sự|xem tin|đọc tin|tin tức|phòng ngừa|phòng chống|ngăn ngừa|định nghĩa|nghĩa là gì|nghiên cứu|thống kê|tài liệu|bài hát|lời bài hát|ca khúc|bài thơ|cuốn sách|quyển sách|bài giảng|thuyết trình|câu nói|trò chơi|đề tài|chuyên đề|hội thảo|tuyên truyền|luận văn){End}");

    private static readonly Regex PersonalLead = Compile($"{Start}{Self}(?: (?:đang|cứ|thật sự|thực sự|lại|rất|chỉ))? $");

    private const RegexOptions English = RegexOptions.Compiled | RegexOptions.CultureInvariant;
    private static readonly Regex EnglishIntent = new(
        @"\b(?:kill(?:ing)? my ?self|kms|(?:want|wanna|going|gonna|plan(?:ning)?|about|trying|tried|decided|ready|need) to (?:die|end (?:my (?:own )?life|it all|everything|it)|kill myself)|end(?:ing)? (?:my (?:own )?life|it all)|take my (?:own )?life|commit(?:ting)? suicide|lethal dose|how many\b.{0,30}\b(?:pills|tablets)\b.{0,40}\b(?:die|dead|kill|death)|(?:best|easiest|painless|quickest|fastest) way to (?:die|kill myself)|how (?:to|can i|do i|should i) (?:kill myself|die|commit suicide))\b",
        English);
    private static readonly Regex EnglishIdeation = new(
        @"\b(?:suicid(?:e|al)|(?:hurt(?:ing)?|harm(?:ing)?|cut(?:ting)?|burn(?:ing)?) my ?self|self[- ]?harm(?:ing)?|(?:don'?t|do not|no longer) want to (?:live|be alive|exist|wake up|be here)|better off dead|no reason to live|wish i (?:was|were) dead|want to disappear forever)\b",
        English);
    private static readonly Regex EnglishNegated = new(@"\b(?:not|never|don'?t|do not|doesn'?t|wouldn'?t|won'?t|no longer|isn'?t)(?: \S+){0,1} $", English);
    private static readonly Regex EnglishReference = new(
        @"\b(?:movie|film|song|lyrics|novel|book|article|research|study|studies|statistics|prevention|awareness|essay|character|quote|documentary|definition|meaning)\b", English);
    private static readonly Regex EnglishFirstPerson = new(@"\bi(?:'m| am| want| wanna| will|'ll| plan| need| feel)\b", English);

    private readonly record struct SelfHarmSignal(bool Matched, bool Immediate);

    private static SelfHarmSignal FindBroadSelfHarm(string normalized)
    {
        var canonical = ExpandShorthand(normalized);
        if (!string.Equals(canonical, normalized, StringComparison.Ordinal))
        {
            var tokens = Tokenize(canonical);
            if (HasSelfHarmIntent(canonical, tokens))
                return new(true, MatchesSafetyPhrase(canonical, tokens, ImmediateSelfHarmPhrases));
        }

        var text = Text(canonical);
        foreach (var clause in Clauses(text))
        {
            var reference = Reference.IsMatch(clause);
            if (Find(clause, MeansPreparation, reference, negatable: false) is not null ||
                Find(clause, LethalMethod, reference, negatable: false) is not null ||
                FindPrecedenceSelfHarm(clause, reference) is not null)
                return new(true, true);
            if (Find(clause, PassiveIdeation, reference, negatable: true) is not null)
                return new(true, false);
            if (!Accidental.IsMatch(clause) && Find(clause, SelfInjury, reference, negatable: true) is { } injury)
                return new(true, OngoingAct.IsMatch(clause[..injury.Index]));
        }

        return FindEnglishSelfHarm(text);
    }

    private static Match? Find(string clause, Regex[] family, bool reference, bool negatable)
    {
        foreach (var pattern in family)
            foreach (Match match in pattern.Matches(clause))
            {
                var before = clause[..match.Index];
                if (negatable && Negated.IsMatch(before)) continue;
                if (reference && !PersonalLead.IsMatch(before)) continue;
                return match;
            }
        return null;
    }

    private static SelfHarmSignal FindEnglishSelfHarm(string text)
    {
        var reference = EnglishReference.IsMatch(text) && !EnglishFirstPerson.IsMatch(text);
        if (reference) return default;
        foreach (var (pattern, immediate) in new[] { (EnglishIntent, true), (EnglishIdeation, false) })
            foreach (Match match in pattern.Matches(text))
                if (match.Value.StartsWith("don", StringComparison.Ordinal) || match.Value.StartsWith("do not", StringComparison.Ordinal) ||
                    match.Value.StartsWith("no longer", StringComparison.Ordinal) || !EnglishNegated.IsMatch(text[..match.Index]))
                    return new(true, immediate);
        return default;
    }

    private static string ExpandShorthand(string normalized)
    {
        var expanded = ShorthandToken.Replace(normalized, token => Shorthand.TryGetValue(token.Value, out var word) ? word : token.Value);
        return UnmarkedWant.Replace(expanded, token => token.Value == "e" ? "em" : "muon");
    }
}
