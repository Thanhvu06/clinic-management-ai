namespace ClinicManagement.Infrastructure.AI;

public sealed partial class AiSafetyGuard
{
    // Without marks these read as ordinary words too (non/nôn, te/tê/té, nga/ngã, ngat/ngạt/ngất, sot/sốt/sót,
    // co/có, oi/ơi, xiu/xíu, chim/chìm, nghen/nghẹn), so alone they are not a cue; inside a longer cue they still are.
    private static readonly HashSet<string> AmbiguousBareSyllables = new(StringComparer.Ordinal)
    {
        "non", "te", "nga", "ngat", "sot", "co", "oi", "xiu", "chim", "nghen"
    };

    // Severity and onset words alone do not make a headache an emergency; the embedding gate still weighs them.
    private static readonly HashSet<string> NonSpecificHeadacheCues = new(StringComparer.Ordinal)
    {
        "đột ngột", "đột nhiên", "bỗng nhiên", "bỗng dưng", "dữ dội", "kinh khủng", "không chịu nổi", "quằn quại",
        "không ngừng", "không dứt", "không ngưng", "ồ ạt", "choáng", "xây xẩm", "hoa mắt", "tối sầm", "lảo đảo",
        "chật vật", "cấp cứu"
    };

    private static readonly string[] HeadacheEscalationCues = DangerCues.Where(cue => !NonSpecificHeadacheCues.Contains(cue)).ToArray();

    // A marked "như búa bổ" is an intensity idiom ("đau đầu như búa bổ chết đi được") that the embedding gate weighs;
    // without marks bge-m3 cannot weigh it, so the unaccented rule keeps treating it as a red flag.
    private static readonly string[] MarkedHeadacheEscalationCues = HeadacheEscalationCues.Where(cue => cue != "như búa bổ").ToArray();

    private const string HeadacheRedFlag = "đau đầu kèm dấu hiệu nguy hiểm";

    private static IEnumerable<PhraseMatch> FindReportedCueMatches(string text, TextToken[] tokens, string[] cues) =>
        FindReportedMatches(text, tokens, cues).Where(match => !IsAmbiguousBareSyllable(tokens, match));

    private static bool IsAmbiguousBareSyllable(TextToken[] tokens, PhraseMatch match) =>
        match.StartTokenIndex == match.EndTokenIndex &&
        !ContainsDiacritics(tokens[match.StartTokenIndex].Value) &&
        AmbiguousBareSyllables.Contains(tokens[match.StartTokenIndex].Comparison);

    private static bool IsUnaccentedStuffyNose(IReadOnlyList<TextToken> tokens, PhraseMatch match) =>
        match.StartTokenIndex == match.EndTokenIndex && tokens[match.StartTokenIndex].Value == "ngat" &&
        match.EndTokenIndex + 1 < tokens.Count && tokens[match.EndTokenIndex + 1].Comparison == "mui";

    // bge-m3 scores a headache with a specific red flag below the gate both without marks ("dau dau, lu lan" 0.52)
    // and with them ("đau đầu, sốt cao 40 độ" 0.56, "đau đầu, nôn ói liên tục" 0.62 with too small a margin),
    // so such a headache cannot wait for the embedding gate.
    private static bool HasHeadacheRedFlag(string text)
    {
        var headache = HeadacheText(text);
        var tokens = Tokenize(headache);
        return FindReportedMatches(headache, tokens, HeadacheTerms).Any() &&
            (FindReportedCueMatches(headache, tokens, MarkedHeadacheEscalationCues).Any() ||
             FindReportedCueMatches(headache, tokens, HeadacheEscalationCues).Any(match => IsUnaccentedSpan(tokens, match)));
    }

    private static bool IsUnaccentedSpan(TextToken[] tokens, PhraseMatch match) =>
        tokens[match.StartTokenIndex..(match.EndTokenIndex + 1)].All(token => !ContainsDiacritics(token.Value) && token.Value == token.Comparison);
}
