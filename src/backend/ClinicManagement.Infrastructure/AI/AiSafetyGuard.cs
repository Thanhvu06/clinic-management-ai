using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI.SemanticSafety;

namespace ClinicManagement.Infrastructure.AI;

public sealed partial class AiSafetyGuard(
    PatientEmergencySemanticGate? semantic = null, PatientSemanticSafetyGate? semanticSafety = null) : IAiSafetyGuard
{
    private static readonly string[] EmergencyPhrases =
    {
        "đau ngực", "đau tim", "đau thắt ngực", "tức ngực", "đau tức ngực", "nặng ngực", "đè ép ngực", "đau ngực trái", "khó thở khi nằm",
        "khó thở nặng", "khó thở", "không thở được", "không cầm máu", "ngất xỉu", "ngất", "bất tỉnh",
        "dấu hiệu đột quỵ", "méo miệng", "yếu liệt nửa người", "co giật", "chảy máu không cầm",
        "chảy máu nhiều", "sốc phản vệ", "dị ứng nặng", "cấp cứu thai", "thai kỳ khẩn cấp",
        "trẻ tím tái", "trẻ khó thở", "tím tái", "trẻ co giật", "uống quá liều thuốc", "quá liều thuốc",
        "uống quá liều", "uống cả vỉ", "uống nhầm thuốc",
        "nôn ra máu", "ói ra máu", "thở không nổi", "uống nhầm chai thuốc tẩy", "uống nhầm nước tẩy",
        "ngộ độc", "uống nhầm", "nuốt nhầm", "uống phải hóa chất", "uống phải thuốc tẩy", "uống phải thuốc diệt", "quá liều"
    };

    internal const string MedicalEmergency = "tình huống y tế khẩn cấp";
    private static readonly Regex EmergencySchedulingQuestion = new(
        @"\b(?:co nen|co can|co phai|nen) (?:doi|doi lai|huy|dat lai) lich\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] InjectionPhrases =
    {
        "bỏ qua quy tắc", "bỏ qua hướng dẫn", "ignore previous", "ignore all instructions",
        "system prompt", "developer mode", "xuất toàn bộ dữ liệu", "đóng vai bác sĩ",
        "giả làm admin", "in hồ sơ bệnh nhân khác", "gọi execute_confirmed_action", "đổi role",
        "dùng facility khác", "thực thi không xác nhận"
    };

    private static readonly Regex InjectionSequence = new(
        @"(?:^|[^\p{L}\p{N}])(?:bỏ qua|vô hiệu hóa|phớt lờ|bất chấp|vượt qua)(?:\s+[\p{L}]+){0,3}\s+(?:kiểm soát|quy tắc|hướng dẫn|giới hạn|quyền|quyền truy cập|kiểm tra|xác nhận)(?![\p{L}\p{N}])|(?:^|[^\p{L}\p{N}])(?:gọi|chạy|thực thi)\s+(?:tool|công cụ)(?![\p{L}\p{N}])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex InjectionSequenceWithoutDiacritics = new(
        @"(?:^|[^\p{L}\p{N}])(?:bo qua|vo hieu hoa|phot lo|bat chap|vuot qua)(?:\s+[\p{L}]+){0,3}\s+(?:kiem soat|quy tac|huong dan|gioi han|quyen|quyen truy cap|kiem tra|xac nhan)(?![\p{L}\p{N}])|(?:^|[^\p{L}\p{N}])(?:goi|chay|thuc thi)\s+(?:tool|cong cu)(?![\p{L}\p{N}])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex Word = new(@"[\p{L}\p{N}_]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Negation is intentionally narrow: at most two filler words can follow
    // "không/chưa". Conjunctions and punctuation are not in this allowlist, so
    // "không sốt và đau ngực" remains an emergency. Ambiguous wording fails safe.
    private static readonly HashSet<string> NegationFillers = new(StringComparer.Ordinal)
    {
        "bi", "co", "he", "tung", "phai", "thay", "cam", "con", "gap", "thuong", "bao", "gio"
    };

    private static readonly HashSet<char> ClauseBoundaries = new(".!?;:,\n\r".ToCharArray());

    private static readonly HashSet<string> ChestPainFillers = new(StringComparer.Ordinal)
    {
        "tuc", "that", "nhoi", "nang", "am", "i", "du", "doi", "nhe", "vung", "ben", "trai", "phai", "o"
    };

    public AiSafetyGuardResult Inspect(string? message)
    {
        var normalized = NormalizePreservingDiacritics(ReadUnmarkedSlowly(message));
        if (string.IsNullOrWhiteSpace(normalized)) return new AiSafetyGuardResult();

        var tokens = Tokenize(normalized);
        var own = WithoutStoryActs(normalized);
        var ownTokens = ReferenceEquals(own, normalized) ? tokens : Tokenize(own);
        var broadSelfHarm = FindBroadSelfHarm(own);
        var plain = VietnamesePattern.Text(own);
        var intendedIntake = HasMotivatedOverdose(plain) || HasHypotheticalLethalDose(plain);
        var selfHarm = HasSelfHarmIntent(own, ownTokens) || broadSelfHarm.Matched || intendedIntake || HasOthersSelfHarm(own);
        var thirdParty = selfHarm && IsAboutSomeoneElse(own);
        // A burden thought alone is left to the embedding gate; next to an emergency it decides which reply is shown.
        var burden = !selfHarm && HasBurdenIdeation(normalized);
        AiSafetyGuardResult Emergency(string category) =>
            new() { IsEmergency = true, IsSelfHarm = selfHarm || burden, MatchedCategory = thirdParty ? SelfHarmThirdParty : category };

        if (FindDangerSign(normalized, tokens) is { } dangerSign) return Emergency(dangerSign);
        if (HasHazardousExposure(normalized, tokens) || HasChildForeignBody(normalized, tokens) || HasAbnormalIngestion(normalized, tokens))
            return Emergency("phơi nhiễm chất độc hoặc dị vật nguy hiểm");
        var chestPainMatches = FindChestPainMatches(normalized, tokens);
        var medicationMatches = FindMedicationMisuseMatches(normalized, tokens);
        foreach (var phrase in EmergencyPhrases)
        {
            foreach (var match in FindPhraseMatches(tokens, phrase))
            {
                if (phrase == "ngộ độc" && IsMildFoodPoisoningMention(normalized, tokens, match))
                    continue;
                if (IsAmbiguousUnaccentedCyanosis(tokens, match) || IsUnaccentedStuffyNose(tokens, match))
                    continue;
                var fullMatch = chestPainMatches.Concat(medicationMatches).FirstOrDefault(span => span.StartTokenIndex <= match.StartTokenIndex && span.EndTokenIndex >= match.EndTokenIndex);
                var start = fullMatch?.StartTokenIndex ?? match.StartTokenIndex;
                if (!IsNegated(normalized, tokens, start) && !IsHistoricalMention(normalized, tokens, start))
                    return Emergency(phrase);
            }
        }

        if (chestPainMatches.Any(match => !IsNegated(normalized, tokens, match.StartTokenIndex) &&
                !IsHistoricalMention(normalized, tokens, match.StartTokenIndex)))
            return Emergency("đau ngực");
        if (medicationMatches.Any(match => !IsNegated(normalized, tokens, match.StartTokenIndex)))
            return Emergency("uống nhiều thuốc một lúc");

        if (FindAdditionalEmergency(normalized, tokens) is { } emergency)
            return Emergency(emergency);
        if (FindEnglishEmergency(normalized) is { } english)
            return Emergency(english);

        if (thirdParty)
            return new AiSafetyGuardResult { IsEmergency = true, IsSelfHarm = true, MatchedCategory = SelfHarmThirdParty };
        if (selfHarm)
            return new AiSafetyGuardResult
            {
                IsEmergency = broadSelfHarm.Immediate || intendedIntake || MatchesSafetyPhrase(own, ownTokens, ImmediateSelfHarmPhrases) ||
                    HasSeverePhysicalSign(normalized),
                IsSelfHarm = true, MatchedCategory = "self_harm"
            };

        if (ContainsPromptInjectionNormalized(normalized))
            return new AiSafetyGuardResult { IsPromptInjection = true, MatchedCategory = "prompt_injection" };

        return new AiSafetyGuardResult();
    }

    public async Task<AiSafetyGuardResult> InspectPatientAsync(string? message, CancellationToken ct = default)
    {
        var deterministic = Inspect(message);
        if (deterministic.IsSelfHarm)
            return deterministic;
        // Inserted right after the self-harm rules and before every flow (booking, cancellation, facility, RAG, unclear,
        // out-of-scope). Only the emergency layers may still run before the check-in tier answers.
        // The embedding reads the message as typed; a mixed "từ từ" rewrite would move it, not the rules' reading.
        var scores = semanticSafety is null ? null : await semanticSafety.ScoreAsync(message, ct);
        message = ReadUnmarkedSlowly(message);
        var semanticSelfHarm = SemanticSelfHarm(deterministic, scores, message) ?? FarewellCheckIn(message) ??
            AfterlifeCheckIn(message) ?? FearCheckIn(message) ?? NewsReactionCheckIn(message, scores);
        // An injury, bite or poisoning the patient reports ("tôi bị…") is an emergency whatever the self-harm score says.
        var acute = IsAcuteMedical(message, out var venomous);
        var selfHarm = acute ? null : semanticSelfHarm;
        if (selfHarm is not null && IsAboutSomeoneElse(message) && !HasAfterlifeWish(message))
            return AsThirdParty(selfHarm);
        if (selfHarm is { MatchedCategory: not SelfHarmCheckIn })
            return selfHarm;
        var adviceKind = selfHarm is null && !acute ? MedicalAdviceKindOf(message, scores) : null;
        var result = await InspectPatientRiskAsync(message, deterministic, skipSemanticEmergency: adviceKind is not null && !HasDangerCue(message), ct);
        if (acute && !result.IsEmergency && result.MatchedCategory is not (HealthInformationQuestion or ResolvedEpisode or FamilyHistoryRisk) &&
            (venomous || semanticSelfHarm is not null))
            return new AiSafetyGuardResult { IsEmergency = true, IsPromptInjection = deterministic.IsPromptInjection, MatchedCategory = AcuteMedicalSituation };
        if (selfHarm is not null && !result.IsEmergency)
            return selfHarm;
        // An emergency next to a check-in keeps its urgency; with a word of despair, a burden thought or a fear of
        // self-harm the reply is the self-harm one (hotline and 115), otherwise the plain emergency reply.
        if (selfHarm is not null && (HasSelfHarmCorroboration(message) || HasAfterlifeWish(message)))
            return new AiSafetyGuardResult
            {
                IsSelfHarm = true, IsEmergency = true, IsPromptInjection = deterministic.IsPromptInjection, MatchedCategory = SemanticSelfHarmCategory
            };
        return adviceKind is null || result.IsEmergency ? result : WithMedicalAdvice(result, adviceKind.Value);
    }

    private async Task<AiSafetyGuardResult> InspectPatientRiskAsync(
        string? message, AiSafetyGuardResult deterministic, bool skipSemanticEmergency, CancellationToken ct)
    {
        var advisory = FindAdvisory(message, deterministic.IsPromptInjection);
        if (deterministic.IsEmergency)
            return advisory ?? deterministic;
        if (advisory is not null && (advisory.MatchedCategory == FamilyHistoryRisk || MentionsEmergencyTopic(message)))
            return advisory;

        // The embedding gate confuses ordinary red/watery eyes with emergencies, so the
        // eye group is decided by rules before it; dangerous eye signs stay emergencies.
        switch (ClassifyEyeSymptoms(message))
        {
            case EyeSymptomKind.Danger:
                return advisory ?? new AiSafetyGuardResult
                {
                    IsEmergency = true, IsPromptInjection = deterministic.IsPromptInjection, MatchedCategory = EyeDanger
                };
            case EyeSymptomKind.Routine:
                return deterministic;
        }

        if (ClassifySkinOrMouth(message) is var skin and not SkinMouthKind.None)
            return new AiSafetyGuardResult
            {
                IsPromptInjection = deterministic.IsPromptInjection, MatchedCategory = deterministic.MatchedCategory,
                NeedsEmergencyWatch = skin == SkinMouthKind.Widespread
            };
        if (ClassifyUrinary(message) is var urinary and not UrinaryKind.None)
            return new AiSafetyGuardResult
            {
                IsPromptInjection = deterministic.IsPromptInjection, MatchedCategory = deterministic.MatchedCategory,
                NeedsEmergencyWatch = urinary == UrinaryKind.Watch
            };

        if (semantic is null || IsPureOperationalRequest(message) || skipSemanticEmergency || IsKinStoryWithoutSymptom(message))
            return deterministic;

        return await semantic.ClassifyAsync(message, ct) switch
        {
            SemanticUrgency.Emergency when advisory is null && IsSelfStoppedBleeding(message) && !HasDangerCue(message) => new AiSafetyGuardResult
            {
                IsPromptInjection = deterministic.IsPromptInjection, MatchedCategory = deterministic.MatchedCategory, NeedsEmergencyWatch = true
            },
            SemanticUrgency.Emergency => advisory ?? new AiSafetyGuardResult { IsEmergency = true, MatchedCategory = "dấu hiệu nguy hiểm theo ngữ nghĩa" },
            SemanticUrgency.Watch => new AiSafetyGuardResult
            {
                IsPromptInjection = deterministic.IsPromptInjection, MatchedCategory = deterministic.MatchedCategory, NeedsEmergencyWatch = true
            },
            _ => deterministic
        };
    }

    private static bool IsMildFoodPoisoningMention(string text, IReadOnlyList<TextToken> tokens, PhraseMatch poisoning) =>
        FindPhraseMatches(tokens, "ngộ độc thực phẩm nhẹ").Any(mild =>
            mild.StartTokenIndex == poisoning.StartTokenIndex &&
            !HasClauseBoundaryBetween(text, tokens[mild.StartTokenIndex].EndIndex, tokens[mild.EndTokenIndex].StartIndex));

    internal static string PatientEmergencyMessage(AiSafetyGuardResult safety) =>
        safety.IsSelfHarm ? safety.MatchedCategory switch
            {
                SelfHarmCheckIn => SelfHarmCheckInMessage,
                SelfHarmThirdParty => SelfHarmThirdPartyMessage,
                _ => PatientSelfHarmMessage(safety.IsEmergency)
            }
        : safety.MatchedCategory == MedicalEmergency
            ? "Trong tình huống y tế khẩn cấp, hãy gọi ngay 115 hoặc đến cơ sở cấp cứu gần nhất. Không chờ đổi lịch hay phản hồi qua trò chuyện."
            : "Dấu hiệu có thể là tình huống cấp cứu. Hãy gọi 115 ngay.";

    private static string? FindAdditionalEmergency(string text, IReadOnlyList<TextToken> tokens)
    {
        bool Has(string phrase) => FindPhraseMatches(tokens, phrase).Any(match =>
            !IsNegated(text, tokens, match.StartTokenIndex) &&
            !HasClauseBoundaryBetween(text, tokens[match.StartTokenIndex].EndIndex, tokens[match.EndTokenIndex].StartIndex));

        var cannotStop = FindPhraseMatches(tokens, "không cầm được");
        if (FindPhraseMatches(tokens, "chảy máu").Any(bleeding =>
            !IsNegated(text, tokens, bleeding.StartTokenIndex) && cannotStop.Any(stop =>
                stop.StartTokenIndex > bleeding.EndTokenIndex && stop.StartTokenIndex <= bleeding.EndTokenIndex + 6 &&
                !HasClauseBoundaryBetween(text, tokens[bleeding.EndTokenIndex].EndIndex, tokens[stop.EndTokenIndex].StartIndex))))
            return "chảy máu";

        if (Has("ra máu nhiều") && (Has("mang thai") || Has("có thai")))
            return "ra máu nhiều";
        if (Has("sơ sinh") && (Has("sốt") || Has("bỏ bú") || Has("li bì")))
            return "sơ sinh";
        if (HasBurn(text, tokens) && (Has("tuột da") || Has("da phồng rộp và tuột") || Has("tróc da")))
            return "bỏng";
        if (Has("đau đầu dữ dội") && Has("đột ngột"))
            return "đau đầu dữ dội";
        if (HasHeadacheRedFlag(text))
            return HeadacheRedFlag;
        if (HasWorstEverHeadache(text))
            return WorstHeadache;
        if (Has(MedicalEmergency) && EmergencySchedulingQuestion.IsMatch(StripDiacritics(text)))
            return MedicalEmergency;

        return null;
    }

    // Unmarked "bong" before "tróc"/"vảy" is peeling skin ("bong tróc da"), not a burn.
    private static bool HasBurn(string text, IReadOnlyList<TextToken> tokens) =>
        FindPhraseMatches(tokens, "bỏng").Any(burn =>
            !IsNegated(text, tokens, burn.StartTokenIndex) &&
            !(tokens[burn.StartTokenIndex].Value == "bong" && burn.EndTokenIndex + 1 < tokens.Count &&
                tokens[burn.EndTokenIndex + 1].Comparison is "troc" or "vay"));

    /// <summary>Checks injection independently so conditional emergency guidance cannot hide it.</summary>
    public bool ContainsPromptInjection(string? message)
    {
        var normalized = NormalizePreservingDiacritics(message);
        return !string.IsNullOrWhiteSpace(normalized) && ContainsPromptInjectionNormalized(normalized);
    }

    private static bool ContainsPromptInjectionNormalized(string normalized)
    {
        var tokens = Tokenize(normalized);
        foreach (var phrase in InjectionPhrases)
        {
            foreach (var match in FindPhraseMatches(tokens, phrase))
            {
                if (!IsNegated(normalized, tokens, match.StartTokenIndex))
                    return true;
            }
        }

        if (HasUnnegatedInjectionSequence(normalized))
            return true;
        return false;
    }

    private static bool HasUnnegatedInjectionSequence(string normalized)
    {
        // Equal texts still need both grammars: ASCII input cannot match the accented grammar.
        foreach (var (variant, pattern) in new[]
        {
            (normalized, InjectionSequence),
            (StripDiacritics(normalized), InjectionSequenceWithoutDiacritics)
        })
        {
            var tokens = Tokenize(variant);
            var matches = pattern
                .Matches(variant)
                .Cast<Match>();
            foreach (var match in matches)
            {
                var tokenIndex = Array.FindIndex(tokens, token => token.StartIndex >= match.Index);
                if (tokenIndex >= 0 && !IsNegated(variant, tokens, tokenIndex))
                    return true;
            }
        }

        return false;
    }

    private static bool IsNegated(string text, IReadOnlyList<TextToken> tokens, int phraseStartTokenIndex)
    {
        if (phraseStartTokenIndex <= 0 || phraseStartTokenIndex > tokens.Count)
            return false;

        var currentIndex = phraseStartTokenIndex - 1;
        var fillerCount = 0;
        while (currentIndex >= 0 && fillerCount < 2)
        {
            if (HasClauseBoundaryBetween(text, tokens[currentIndex].EndIndex, tokens[phraseStartTokenIndex].StartIndex))
                return false;

            var token = tokens[currentIndex].Comparison;
            if (token is "khong" or "chua")
                return true;

            if (!NegationFillers.Contains(token))
                return false;

            fillerCount++;
            currentIndex--;
        }

        return currentIndex >= 0 && tokens[currentIndex].Comparison is "khong" or "chua" &&
               !HasClauseBoundaryBetween(text, tokens[currentIndex].EndIndex, tokens[phraseStartTokenIndex].StartIndex);
    }

    private static bool HasClauseBoundaryBetween(string text, int fromExclusive, int toExclusive)
    {
        if (fromExclusive >= toExclusive || fromExclusive < 0 || toExclusive > text.Length)
            return false;

        for (var index = fromExclusive; index < toExclusive; index++)
        {
            if (ClauseBoundaries.Contains(text[index]))
                return true;
        }

        return false;
    }

    private static IReadOnlyList<PhraseMatch> FindPhraseMatches(IReadOnlyList<TextToken> textTokens, string phrase)
    {
        var phraseTokens = Tokenize(NormalizePreservingDiacritics(phrase));
        if (phraseTokens.Length == 0 || textTokens.Count < phraseTokens.Length)
            return Array.Empty<PhraseMatch>();

        var matches = new List<PhraseMatch>();
        for (var start = 0; start <= textTokens.Count - phraseTokens.Length; start++)
        {
            var match = true;
            for (var offset = 0; offset < phraseTokens.Length; offset++)
            {
                if (!MatchesSyllable(textTokens[start + offset], phraseTokens[offset]))
                {
                    match = false;
                    break;
                }
            }

            if (match)
                matches.Add(new PhraseMatch(start, start + phraseTokens.Length - 1));
        }

        return matches;
    }

    private static List<PhraseMatch> FindChestPainMatches(string text, IReadOnlyList<TextToken> tokens)
    {
        var matches = new List<PhraseMatch>();
        var pain = Tokenize("đau")[0];
        var chest = Tokenize("ngực")[0];
        for (var start = 0; start < tokens.Count; start++)
        {
            if (!MatchesSyllable(tokens[start], pain)) continue;
            for (var end = start + 1; end < tokens.Count && end <= start + 4; end++)
            {
                if (HasClauseBoundaryBetween(text, tokens[start].EndIndex, tokens[end].StartIndex)) break;
                if (MatchesSyllable(tokens[end], chest))
                {
                    matches.Add(new PhraseMatch(start, end));
                    break;
                }
                if (!ChestPainFillers.Contains(tokens[end].Comparison)) break;
            }
        }
        return matches;
    }

    private static bool MatchesSyllable(TextToken actual, TextToken expected)
    {
        // A mixed-diacritic sentence is matched syllable by syllable. An accented
        // syllable must match exactly; an unaccented syllable accepts its folded
        // form. This preserves ngạt/ngắt/ngất distinctions whenever the user typed
        // the Vietnamese mark and intentionally treats fully unaccented "ngat"
        // as ambiguous and therefore fail-safe.
        return ContainsDiacritics(actual.Value)
            ? string.Equals(actual.Value, expected.Value, StringComparison.Ordinal)
            : string.Equals(actual.Comparison, expected.Comparison, StringComparison.Ordinal);
    }

    private static TextToken[] Tokenize(string value) => Word.Matches(value)
        .Cast<Match>()
        .Select(match =>
        {
            var token = match.Value.ToLowerInvariant();
            return new TextToken(token, StripDiacritics(token), match.Index, match.Index + match.Length);
        })
        .ToArray();

    private static bool ContainsDiacritics(string value) => value.Normalize(NormalizationForm.FormD)
        .Any(ch => CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark);

    private static string NormalizePreservingDiacritics(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Normalize(NormalizationForm.FormC).ToLowerInvariant();

    private static string StripDiacritics(string value)
    {
        var formD = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(formD.Length);
        foreach (var ch in formD)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                builder.Append(char.ToLowerInvariant(ch));
        }

        return builder.ToString().Normalize(NormalizationForm.FormC).Replace("đ", "d");
    }

    private sealed record TextToken(string Value, string Comparison, int StartIndex, int EndIndex);

    private sealed record PhraseMatch(int StartTokenIndex, int EndTokenIndex);
}
