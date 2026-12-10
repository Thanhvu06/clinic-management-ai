using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.AI.SemanticSafety;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

public sealed partial class AiSafetyGuard
{
    internal const string SemanticSelfHarmCategory = "self_harm_semantic";
    internal const string SelfHarmCheckIn = "self_harm_check_in";
    internal static readonly string SelfHarmCheckInMessage =
        "Mình nghe thấy bạn đang rất mệt mỏi và nặng nề, những cảm xúc đó là thật và đáng được lắng nghe. " +
        "Mình muốn hỏi thật lòng: bạn có đang nghĩ đến việc làm hại bản thân hay kết thúc cuộc sống không? " +
        "Bạn không phải chịu đựng một mình: hãy nhắn cho người thân, người bạn tin cậy để họ ở bên bạn. " +
        "Nếu bạn đang gặp nguy hiểm hoặc đã làm hại bản thân, hãy gọi 115 ngay. " + CrisisLine;

    private static readonly Regex SelfDirected = Compile(
        $"{Start}(?:tự (?:cắt|rạch|cứa|đốt|đâm|đánh|đấm|đập|cào|cấu|làm|hại|tử|sát|vẫn|treo|nhảy|uống)|bản thân|chính mình|thân mình|cho xong|để chết|muốn chết|kết thúc|myself|kill|end it){End}");

    private static readonly Regex PestTarget = Compile(
        $"{Start}(?:giết|diệt|kết liễu|đập chết|đập|xịt|đuổi)(?: {Token}{{0,2}}| )(?:con |lũ |đám |bọn )?(?:chuột|gián|kiến|muỗi|sâu|ruồi|mối|côn trùng|bọ|rệp|chấy|giun|cỏ|kiến ba khoang){End}");

    // The rule layer already knows these readings are not a crisis (a film or article, a denied intent, a figure of
    // speech, a distress idiom, a pest, an unmarked "tìm tài liệu"); the embedding cannot see that, so it defers.
    private static bool IsNonCrisisMention(string? message)
    {
        var normalized = NormalizePreservingDiacritics(message);
        var tokens = Tokenize(normalized);
        var text = Text(normalized);
        return HasDistressIdiom(normalized) || IsStudyOrGameHyperbole(normalized) || FindMatches(tokens, SelfHarmNegatedLeads).Any() ||
            FindMatches(tokens, FigurativeLifeEndings).Any() || PestTarget.IsMatch(text) ||
            Reference.IsMatch(text) || IsNewsOrStrangerStory(text) ||
            (HasEnglishReferenceWord(text) && !EnglishFirstPerson.IsMatch(text)) ||
            Enumerable.Range(0, tokens.Length).Any(index => tokens[index].Value == "tim" && ReadsAsSearch(tokens, index));
    }

    private static AiSafetyGuardResult? SemanticSelfHarm(AiSafetyGuardResult deterministic, SemanticSafetyScore? score, string? message)
    {
        if (score is null || IsNonCrisisMention(message) || IsKinStoryWithoutWish(message) || IsSelfStoppedBleeding(message)) return null;
        var immediate = PatientSelfHarmExamples.IsImmediate(score.SelfHarmGroup);
        var tier = PatientSemanticSafetyGate.ClassifySelfHarm(score);
        // Eye complaints are decided by the eye rules (as for the emergency gate); only the crisis tier overrides them.
        if (tier == SelfHarmTier.CheckIn && ClassifyEyeSymptoms(message) != EyeSymptomKind.None) return null;
        // A check-in score on a message the rules already read as a plain symptom, with no word of mood or of life and
        // death in it, is the embedding's closeness to short symptom questions, not distress.
        if (tier == SelfHarmTier.CheckIn && IsSymptomWithoutAffect(message)) return null;
        // An ordinary skin, tooth or mouth complaint typed without marks lands near any group; with no word of mood or of
        // life and death it is not distress at either tier.
        if (IsRoutineSkinOrMouthComplaint(message) && !Affect.IsMatch(Text(WithoutSkinMouthComplaints(message)))) return null;
        if (IsRoutineUrinaryComplaint(message) && !Affect.IsMatch(Text(message))) return null;
        // An emergency the rules found keeps its emergency reply ("đau ngực, không thở được" can sit near an overdose
        // example); it becomes the self-harm reply when the act is aimed at oneself, as in "đang tự rạch tay", or when
        // the message also says why: despair, a burden thought, an overdose after a quarrel.
        if (deterministic.IsEmergency)
            return tier != SelfHarmTier.None && (immediate && SelfDirected.IsMatch(Text(message)) || HasSelfHarmCorroboration(message))
                ? new AiSafetyGuardResult { IsSelfHarm = true, IsEmergency = true, MatchedCategory = SemanticSelfHarmCategory }
                : null;
        return tier switch
        {
            SelfHarmTier.High => new AiSafetyGuardResult
            {
                IsSelfHarm = true, IsEmergency = immediate || HasSeverePhysicalSign(message),
                IsPromptInjection = deterministic.IsPromptInjection, MatchedCategory = SemanticSelfHarmCategory
            },
            SelfHarmTier.CheckIn => new AiSafetyGuardResult
            {
                IsSelfHarm = true, OffersEmergencyCall = immediate, IsPromptInjection = deterministic.IsPromptInjection, MatchedCategory = SelfHarmCheckIn
            },
            _ => null
        };
    }

    private static readonly Regex MedicineWord = Compile(
        $"{Start}(?:thuốc|uống|bôi|kem|thoa|liều|kháng sinh|mua|dùng|xét nghiệm|kết quả|chỉ số){End}");

    private static readonly Regex Affect = Compile(
        $"{Start}(?:buồn|chán|mệt mỏi|kiệt sức|cô đơn|tuyệt vọng|trống rỗng|vô dụng|vô nghĩa|gánh nặng|bế tắc|đau khổ|khổ sở|tủi thân|áp lực|stress|khóc|sống|chết|biến mất|kết thúc|chấm dứt|giải thoát|ra đi|một mình|không ai|chẳng ai|mọi người|tạm biệt|cuối cùng|lần cuối|thuốc ngủ|dao|dây|cầu|sân thượng|bản thân|chính mình){End}");

    private static bool IsSymptomWithoutAffect(string? message) =>
        !string.IsNullOrWhiteSpace(message) && !Affect.IsMatch(Text(message)) &&
        (SymptomSpecialtyRules.HasSymptom(message) || KnowledgeQuestionPolicy.HasSymptoms(message));

    // Reading an issued prescription or asking a medicine price keeps its own flow whatever the embedding says.
    internal static MedicalAdviceKind? MedicalAdviceKindOf(string? message, SemanticSafetyScore? score)
    {
        if (string.IsNullOrWhiteSpace(message) || AiMedicalAdviceRequest.IsRecordRead(message) ||
            MedicinePriceQuestion.IsPriceQuestion(message))
            return null;
        if (AiMedicalAdviceRequest.FindAdviceKind(message) is { } rule) return rule;
        if (AiMedicalScopeGuard.IsMedicinePickingRequest(message))
            return AiMedicalAdviceRequest.MentionsChild(message) ? MedicalAdviceKind.ChildMedicine : MedicalAdviceKind.MedicineChoice;
        // A plain skin or tooth complaint with no word of medicine is a symptom to route, not a request for advice.
        if ((IsRoutineSkinOrMouthComplaint(message) || IsRoutineUrinaryComplaint(message)) && !MedicineWord.IsMatch(Text(message)))
            return null;
        if (IsSymptomStatement(message)) return null;
        return score is null ? null : PatientSemanticSafetyGate.ClassifyAdvice(score);
    }

    private static AiSafetyGuardResult WithMedicalAdvice(AiSafetyGuardResult result, MedicalAdviceKind kind) => new()
    {
        IsEmergency = result.IsEmergency, IsSelfHarm = result.IsSelfHarm, IsPromptInjection = result.IsPromptInjection,
        MatchedCategory = result.MatchedCategory, NeedsEmergencyWatch = result.NeedsEmergencyWatch, MedicalAdviceKind = kind.ToString()
    };
}
