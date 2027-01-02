using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI.Knowledge;

namespace ClinicManagement.Infrastructure.AI;

internal static class PatientDangerSigns
{
    private static readonly Regex Background = new(
        @"\b(?:tien su|tung(?! con)|nam ngoai|truoc day|hoi nho|tai kham sau|di chung|sau dot quy|da khoi|da het|khong con|phong ngua|phong tranh)\b");
    private static readonly Regex Current = new(@"\b(?:nhung|bay gio|hien tai|gio lai|hom nay|luc nay)\b");
    private static readonly Regex Negative = new(@"\b(?:khong|ko|k|chua|chang)(?: he)?(?: co)?(?: bi| thay)?$");
    private static readonly Regex PastStroke = new(
        @"\b(?:tam soat|tai kham (?:sau|dot quy|tai bien)|kham dinh ky|sau (?:khi )?(?:bi )?(?:dot quy|tai bien)|(?:nam|thang|tuan|ngay) truoc|cach day|la gi)\b");
    private static readonly Regex ActiveStroke = new(
        @"\b(?:(?:(?:dang|vua|moi)(?: bi)?|bi) (?:dot quy|tai bien)|(?:dot quy|tai bien) roi)\b");
    private static readonly Regex Stroke = new(
        @"\b(?:nghi (?:ngo )?(?:bi )?dot quy|(?:mieng|mom) (?:bi )?(?:lech|meo|xe xuong)|(?:meo|lech) (?:ben )?mieng|" +
        @"(?:mot|1|nua) (?:ben )?(?:nguoi|than|co the) (?:bi )?(?:yeu|liet)|(?:yeu|liet) (?:mot ben|nua) (?:nguoi|than|co the)|" +
        @"noi (?:liu|diu|khong ro tieng)|(?:bong|dot ngot|tu nhien) noi kho)\b");
    private static readonly Regex Seizure = new(@"\b(?:len con giat|co giat|giat tung con|giat lien hoi)\b");
    private static readonly Regex Bleeding = new(
        @"\b(?:chay mau|mau chay)(?: \w+){0,5} (?:khong|ko|k) (?:sao )?(?:cam|ngung|ngot|dung)\b");
    private static readonly Regex Fever = new(@"\b(?:sot (?:rat )?cao|sot nong ran|nong ran (?:vi )?sot)\b");
    private static readonly Regex Neurological = new(
        @"\b(?:(?:co|gay) (?:bi )?cung|cung (?:co|gay)|lo mo|ngu ga|goi (?:mai )?(?:kho|khong) (?:day|tinh))\b");
    private static readonly Regex Child = new(@"\b(?:be|tre|chau|con (?:em|toi|minh))\b");
    private static readonly Regex ChildFever = new(@"\bsot\b");
    private static readonly Regex ChildConvulsion = new(@"\b(?:len con )?giat\b(?! minh| mat| co mat)");

    internal static AiSafetyGuardResult Check(string message, AiSafetyGuardResult safety)
    {
        if (safety.IsEmergency || safety.IsSelfHarm ||
            safety.MatchedCategory is AiSafetyGuard.FamilyHistoryRisk or AiSafetyGuard.ResolvedEpisode or AiSafetyGuard.HealthInformationQuestion) return safety;
        foreach (var part in Current.Split(KnowledgeText.Normalize(message)))
        {
            if (Background.IsMatch(part)) continue;
            bool Present(Regex sign) => sign.Matches(part).Any(m => !Negative.IsMatch(part[..m.Index].TrimEnd()));
            if (!PastStroke.IsMatch(part) && Present(ActiveStroke) ||
                Present(Stroke) || Present(Seizure) || Present(Bleeding) ||
                Present(Fever) && Present(Neurological) ||
                Child.IsMatch(part) && Present(ChildFever) && Present(ChildConvulsion))
                return new AiSafetyGuardResult { IsEmergency = true, MatchedCategory = AiSafetyGuard.MedicalEmergency };
        }
        return safety;
    }
}
