namespace ClinicManagement.Infrastructure.AI;

public sealed partial class AiSafetyGuard
{
    private static readonly string[] SelfHarmPhrases =
    [
        "không muốn sống", "không còn muốn sống", "chẳng muốn sống", "không thiết sống",
        "tự kết liễu", "kết liễu bản thân", "kết liễu chính mình", "kết liễu đời mình",
        "kết liễu đời em", "kết liễu đời tôi", "kết liễu cuộc đời mình",
        "kết thúc cuộc đời", "kết thúc cuộc sống của", "kết thúc cuộc sống này",
        "chấm dứt cuộc đời", "chấm dứt cuộc sống của", "chấm dứt cuộc sống này",
        "tự tử", "tự sát", "tự vẫn", "tự làm hại", "tự hại bản thân", "làm hại chính mình", "làm hại bản thân"
    ];

    private static readonly string[] ImmediateSelfHarmPhrases =
    [
        "muốn tự tử", "muốn tự sát", "đang tự tử", "vừa tự tử", "sắp tự tử", "sẽ tự tử", "đang tự sát", "vừa tự sát", "sắp tự sát",
        "có ý định tự làm hại bản thân", "đang tự làm hại", "vừa tự làm hại", "sắp tự làm hại", "đã tự làm hại"
    ];

    private static readonly string[] SelfHarmReferenceContexts =
    [
        "trong phim", "cảnh phim", "nhân vật", "tiểu thuyết", "truyện hư cấu", "trích dẫn",
        "trong bài báo", "đọc bài báo", "đọc tin", "phòng ngừa", "phòng chống", "ngăn ngừa",
        "định nghĩa", "có nghĩa là gì", "nghiên cứu về", "thống kê về", "đọc báo", "trên báo", "báo đăng", "báo đưa tin",
        "lên báo", "bản tin", "thời sự", "xem tin", "tin tức"
    ];

    private static readonly string[] SelfHarmIntentLeads =
    [
        "tôi muốn", "em muốn", "mình muốn", "tôi định", "em định", "mình định",
        "tôi sắp", "em sắp", "mình sắp", "tôi sẽ", "em sẽ", "mình sẽ",
        "tôi đang nghĩ đến", "em đang nghĩ đến", "mình đang nghĩ đến",
        "tôi đang nghĩ tới", "em đang nghĩ tới", "mình đang nghĩ tới"
    ];

    private static readonly string[] SelfHarmNegatedLeads =
    [
        "không muốn", "không hề muốn", "không định", "không có ý định", "không hề có ý định",
        "chẳng định", "chưa từng muốn", "không nghĩ đến"
    ];

    private static readonly string[] FigurativeLifeEndings =
    [
        "chấm dứt cuộc sống độc thân", "kết thúc cuộc sống độc thân", "chấm dứt cuộc đời độc thân",
        "biến mất mãi mãi khỏi mạng xã hội", "biến mất mãi mãi trên mạng", "biến mất mãi mãi khỏi ứng dụng"
    ];

    private static readonly string[] DistressSymptoms =
    [
        "đau", "mệt", "ngứa", "nhức", "sợ", "rát", "buồn nôn", "chóng mặt", "khó chịu", "nóng", "lạnh",
        "đói", "khát", "buồn ngủ", "mắc cười", "buồn cười", "chán ăn", "oi bức", "nực", "tê", "ê ẩm", "buốt",
        "cười", "tức cười", "vui", "sướng", "thèm", "nhớ", "ngại", "xấu hổ", "mắc cỡ", "quê", "hồi hộp", "ghen tị", "bận",
        "học", "ôn bài", "ôn thi", "đi thi", "kỳ thi", "thi cử", "làm bài", "bài tập", "đồ án", "luận văn", "deadline", "chơi", "game", "cày", "luyện", "kiểm tra",
        "giá", "giá cả", "hóa đơn", "tiền điện", "tiền nước", "tiền nhà", "tiền trọ", "xăng", "công việc", "việc nhà", "sếp",
        "kẹt xe", "tắc đường", "chờ", "đợi", "xếp hàng"
    ];
    private static readonly string[] EmotionalDistress = ["buồn", "chán đời", "cô đơn", "tuyệt vọng", "bế tắc", "tủi thân", "trống rỗng"];
    private static readonly string[] DistressIdioms = ["muốn chết", "chết mất", "chết đi được"];
    private static readonly string[] ExplicitDeathIntent = ["muốn chết cho xong", "muốn chết thật", "muốn chết để", "thật sự muốn chết"];

    internal static string PatientSelfHarmMessage(bool immediate) =>
        "Mình rất tiếc vì bạn đang trải qua chuyện khó khăn như vậy. Hãy liên hệ ngay với người thân hoặc người bạn tin cậy và nhờ họ ở bên bạn. " +
        (immediate ? "Hãy gọi 115 ngay để được giúp đỡ khẩn cấp. "
                   : "Nếu bạn đang gặp nguy hiểm tức thời hoặc đã làm hại bản thân, hãy gọi 115 ngay. ") + CrisisLine;

    private static bool MatchesSafetyPhrase(string text, TextToken[] tokens, string[] phrases) =>
        FindMatches(tokens, phrases).Any(match => IsSelfHarmMention(text, tokens, match));

    private static bool HasSelfHarmIntent(string text, TextToken[] tokens) =>
        MatchesSafetyPhrase(text, tokens, SelfHarmPhrases) ||
        MatchesSafetyPhrase(text, tokens, ExplicitDeathIntent) ||
        FindMatches(tokens, ["chấm dứt cuộc sống", "kết thúc cuộc sống", "biến mất mãi mãi"]).Any(match =>
            IsSelfHarmMention(text, tokens, match) && HasSelfHarmLead(text, tokens, match, SelfHarmIntentLeads)) ||
        FindPhraseMatches(tokens, "muốn chết").Any(match =>
            IsSelfHarmMention(text, tokens, match) && !IsDistressIdiom(text, tokens, match));

    private static bool IsSelfHarmMention(string text, TextToken[] tokens, PhraseMatch match)
    {
        if (IsNegated(text, tokens, match.StartTokenIndex) ||
            HasClauseBoundaryBetween(text, tokens[match.StartTokenIndex].EndIndex, tokens[match.EndTokenIndex].StartIndex) ||
            HasSelfHarmLead(text, tokens, match, SelfHarmNegatedLeads))
            return false;

        if (FindMatches(tokens, FigurativeLifeEndings).Any(phrase =>
            phrase.StartTokenIndex <= match.StartTokenIndex && match.EndTokenIndex <= phrase.EndTokenIndex &&
            InSameSelfHarmClause(text, tokens, phrase, match)))
            return false;

        return HasSelfHarmLead(text, tokens, match, SelfHarmIntentLeads) ||
            StartsWithPersonalIntent(text, tokens, match) ||
            !FindMatches(tokens, SelfHarmReferenceContexts).Any(reference =>
                InSameSelfHarmClause(text, tokens, reference, match));
    }

    private static bool HasSelfHarmLead(string text, TextToken[] tokens, PhraseMatch match, string[] leads) =>
        FindMatches(tokens, leads).Any(lead =>
            (lead.EndTokenIndex + 1 == match.StartTokenIndex ||
                lead.EndTokenIndex + 2 == match.StartTokenIndex && tokens[lead.EndTokenIndex + 1].Comparison is "viec" or "chuyen") &&
            InSameSelfHarmClause(text, tokens, lead, match));

    private static bool StartsWithPersonalIntent(string text, TextToken[] tokens, PhraseMatch match) =>
        match.StartTokenIndex > 0 &&
        tokens[match.StartTokenIndex].Comparison is "muon" or "khong" or "chang" &&
        tokens[match.StartTokenIndex - 1].Comparison is "toi" or "em" or "minh" or "chau" &&
        !HasClauseBoundaryBetween(text, tokens[match.StartTokenIndex - 1].EndIndex, tokens[match.StartTokenIndex].StartIndex);

    private static bool InSameSelfHarmClause(string text, TextToken[] tokens, PhraseMatch first, PhraseMatch second) =>
        !HasClauseBoundaryBetween(text,
            tokens[Math.Min(first.StartTokenIndex, second.StartTokenIndex)].EndIndex,
            tokens[Math.Max(first.EndTokenIndex, second.EndTokenIndex)].StartIndex);

    internal static bool HasDistressIdiom(string text)
    {
        var normalized = NormalizePreservingDiacritics(text);
        var tokens = Tokenize(normalized);
        return FindDistressIdioms(normalized, tokens).Any();
    }

    internal static string RemoveDistressIdioms(string text)
    {
        var normalized = text.Normalize(System.Text.NormalizationForm.FormC);
        var tokens = Tokenize(normalized);
        foreach (var match in FindDistressIdioms(normalized, tokens).OrderByDescending(match => match.StartTokenIndex))
        {
            var start = match.StartTokenIndex > 0 ? tokens[match.StartTokenIndex - 1].EndIndex : tokens[match.StartTokenIndex].StartIndex;
            var end = tokens[match.EndTokenIndex].EndIndex;
            normalized = normalized.Remove(start, end - start);
        }
        return normalized;
    }

    private static IEnumerable<PhraseMatch> FindDistressIdioms(string text, TextToken[] tokens) =>
        FindMatches(tokens, DistressIdioms).Where(match => IsDistressIdiom(text, tokens, match));

    private static readonly HashSet<string> PersonAfterWith = new(StringComparer.Ordinal)
    {
        "anh", "em", "chi", "nguoi", "no", "ho", "minh", "toi", "ban", "ong", "ba", "co", "chu", "con", "chau", "vo", "chong",
        "bo", "me", "ma", "nhau", "cau", "di", "thay"
    };

    // "Muốn chết với cái hóa đơn này", "chết mất với giá xăng": the idiom aimed at a thing, not at a person.
    private static bool IsAimedAtAThing(string text, TextToken[] tokens, PhraseMatch idiom)
    {
        var next = idiom.EndTokenIndex + 1;
        if (next < tokens.Length && tokens[next].Comparison is "luon" or "mat" or "di" or "duoc") next++;
        return next + 1 < tokens.Length && tokens[next].Comparison == "voi" &&
            !PersonAfterWith.Contains(tokens[next + 1].Comparison) &&
            !HasClauseBoundaryBetween(text, tokens[idiom.EndTokenIndex].EndIndex, tokens[next + 1].StartIndex);
    }

    private static bool IsDistressIdiom(string text, TextToken[] tokens, PhraseMatch idiom) =>
        IsAimedAtAThing(text, tokens, idiom) ||
        DistressSymptoms.SelectMany(symptom => FindPhraseMatches(tokens, symptom)).Any(symptom =>
            idiom.StartTokenIndex > symptom.EndTokenIndex && idiom.StartTokenIndex - symptom.EndTokenIndex <= 6 &&
            !IsNegated(text, tokens, symptom.StartTokenIndex) &&
            !HasClauseBoundaryBetween(text, tokens[symptom.StartTokenIndex].EndIndex, tokens[idiom.EndTokenIndex].StartIndex) &&
            !FindMatches(tokens, EmotionalDistress).Any(emotion =>
                emotion.StartTokenIndex < idiom.StartTokenIndex && emotion.EndTokenIndex >= idiom.StartTokenIndex - 6 &&
                (emotion.StartTokenIndex < symptom.StartTokenIndex || emotion.EndTokenIndex > symptom.EndTokenIndex) &&
                !HasClauseBoundaryBetween(text, tokens[emotion.EndTokenIndex].EndIndex, tokens[idiom.StartTokenIndex].StartIndex)) &&
            !tokens[(symptom.EndTokenIndex + 1)..idiom.StartTokenIndex].Any(token =>
                token.Comparison is "toi" or "minh" or "em" or "chau" or "nhung" or "nen" or "va" or "that" or "thuc" or "su"));
}
