using System.Text;
using System.Text.RegularExpressions;
using ClinicManagement.Infrastructure.AI.SemanticSafety;

namespace ClinicManagement.Infrastructure.AI.Knowledge;

public static class VisitPreparationQuestionPolicy
{
    private static readonly Regex ExplicitPriceCue = new(
        @"\b(?:bao nhieu tien|bao nhiu tien|gia bao nhieu|gia bao nhiu|bang gia|chi phi|gia kham|phi kham|tien kham|" +
        @"gia goi|phi goi|co mat phi|mat phi|ton phi|tinh phi|het bao nhieu|bn tien|mien phi)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ExtraSymptomCue = new(
        @"\b(?:sot cao|sot nhe|chay mau|ho ra mau|co giat|bat tinh|bi benh|mac benh)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex MedicineWord = new(
        @"\b(?:thuoc|vien|lieu|si ?ro|khang sinh|insulin|vitamin|canxi|paracetamol|oresol|toa|don thuoc|" +
        @"duoc pham|histamin|giam dau|ha sot|khang viem|thuc pham chuc nang)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex DietCue = new(
        @"\b(?:an kieng|kieng an|che do an|thuc don|dinh duong)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex DiseaseOrWeightCue = new(
        @"\b(?:chua|tri|dieu tri|benh|cao|thap|tieu duong|dai thao duong|mo mau|gout|gut|da day|" +
        @"gan nhiem mo|huyet ap|suy than|tim mach|beo phi|giam can|tang can|gian doan|keto)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex DirectTreatmentDietCue = new(
        @"\b(?:an gi de (?:chua|tri|het|giam|ha)|an gi cho (?:het|khoi|giam|ha)|kieng (?:an )?gi khi bi|an kieng chua benh|" +
        @"nhin an (?:giam can|gian doan|chua benh))\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex PostVisitCue = new(
        @"\b(?:hoan tat|sau (?:khi )?(?:kham|nhan thuoc|linh thuoc)|kham xong|ra ve|roi khoi phong kham)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ActionRequestCue = new(
        @"\b(?:(?:cho|giup|gium) (?:toi|minh|em|tui) (?:dat|huy|doi|chuyen|xem|tra|mo|loc)|" +
        @"(?:toi|minh|em|tui) (?:muon|can) (?:dat|dang ky|huy|doi|chuyen|xem|tra)|" +
        @"(?:huy|doi|chuyen|bo|rut) (?:lich|lich hen|buoi hen|buoi kham|ca kham|yeu cau)|" +
        @"(?:dat lich|dat hen|dat kham) (?:kham |ngay |sang |chieu |voi |cho )?" +
        @"(?:tim|noi|nhi|san|da lieu|tai mui hong|mat|co xuong khop|than kinh|noi tiet|tieu hoa|bac si|bs|ngay mai|hom nay)|" +
        @"(?:lich hen|ho so|don thuoc|ket qua|hoa don|tai khoan|buoi kham) cua (?:toi|minh|em|tui)|" +
        @"ma (?:lich hen|ho so|benh nhan|don thuoc))\b|" +
        @"^(?:dat lich|dat kham|huy lich|doi lich|doi hen|chuyen lich|huy hen|bo lich)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex VisitOrTestContext = new(
        @"\b(?:kham|xet nghiem|xn|sieu am|lay mau|chup|mri|x ?quang|dien tam do|ecg|" +
        @"goi kham|goi suc khoe|tong quat|tai kham|lan dau|buoi kham|ngay kham|noi soi|can lam sang|phong kham|cliniccare|quay tiep nhan)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex FastingCue = new(
        @"\b(?:nhin an|nhin doi|de bung (?:doi|trong)|bung doi)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex EatDrinkCue = new(
        @"\b(?:an sang|an trua|an toi|an uong|an gi|duoc an|co an|uong nuoc|uong sua|nhin tieu|" +
        @"cho be an|cho tre an|cho con an|cho bu|kieng an|kieng ruou|kieng bia|uong ca phe|uong tra)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex BringOrPrepCue = new(
        @"\b(?:(?:can |nen |phai |co )?(?:mang|dem|cam)(?: theo)? (?:gi|nhung gi|giay to|ho so|cccd|can cuoc|giay khai sinh|so tiem chung|giay hen)|" +
        @"giay to(?: gi| nao| can mang| tuy than)|" +
        @"chuan bi(?: gi| nhung gi| sao| the nao| nhu the nao| truoc)|can chuan bi|co chuan bi|buoc chuan bi)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex PediatricCue = new(
        @"\b(?:tre em|tre nho|tre so sinh|so sinh|em be|be nho|be nha|con nho|con nit|nhi khoa|" +
        @"(?:be|tre|con|chau|nhoc)(?: [a-z]+){0,2} \d+ (?:tuoi|thang))\b|^be\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex AdultFastingNumber = new(
        @"\b\d+(?:[.,]\d+)?\s*(?:[-–]\s*\d+(?:[.,]\d+)?\s*)?(?:gio|tieng|lit|ml)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex RejectsAdultRule = new(
        @"\b(?:khong (?:duoc |nen |can |tu )?ap dung|khong lay moc|khong quy dinh|khong co moc|khong ap dung)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool IsPediatricFastingQuestion(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return false;
        var text = KnowledgeText.Normalize(ClinicQuestionNormalizer.Expand(message));
        return PediatricCue.IsMatch(text) && (FastingCue.IsMatch(text) || EatDrinkCue.IsMatch(text));
    }

    internal static bool GivesAdultFastingHoursToChild(string message, Application.AI.Knowledge.KnowledgeAnswer answer)
    {
        if (!IsPediatricFastingQuestion(message)) return false;
        var reply = KnowledgeText.Normalize(answer.Text);
        if (AdultFastingNumber.IsMatch(reply) && !RejectsAdultRule.IsMatch(reply))
            return true;
        return answer.Sources.Count > 0 && answer.Sources.All(s => s.DocId == "prepare-tests") &&
               !RejectsAdultRule.IsMatch(reply);
    }

    public static bool IsVisitPreparationQuestion(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return false;

        var expanded = ClinicQuestionNormalizer.Expand(message);
        var lower = expanded.ToLowerInvariant().Normalize(NormalizationForm.FormC);
        var text = KnowledgeText.Normalize(expanded);
        if (string.IsNullOrWhiteSpace(text)) return false;

        if (ClinicKnowledgeGatePolicy.IsOutsideClinic(expanded) ||
            AiMedicalScopeGuard.IsPrescriptionRequest(expanded) ||
            AiMedicalScopeGuard.IsMedicinePickingRequest(expanded) ||
            AiMedicalAdviceRequest.IsDiagnosisRequest(expanded) ||
            AiMedicalAdviceRequest.IsPrescriptionOrDoseRequest(expanded))
            return false;

        if (PatientChatPricing.HasPricingEvidence(lower, text) || ExplicitPriceCue.IsMatch(text))
            return false;

        if (PatientChatPricing.HasReportedSymptoms(expanded, text) || ExtraSymptomCue.IsMatch(text))
            return false;

        if (MedicineWord.IsMatch(text) || MedicinePriceQuestion.HasMedicineContext(lower) ||
            CascadeMedicationPolicy.IsUseQuestion(expanded))
            return false;

        if (KnowledgeQuestionPolicy.IsTreatmentDietQuestion(expanded) || DirectTreatmentDietCue.IsMatch(text) ||
            DietCue.IsMatch(text) && DiseaseOrWeightCue.IsMatch(text))
            return false;

        if (ActionRequestCue.IsMatch(text) || PostVisitCue.IsMatch(text))
            return false;

        if (FastingCue.IsMatch(text))
            return true;

        if (!VisitOrTestContext.IsMatch(text))
            return false;

        return EatDrinkCue.IsMatch(text) || BringOrPrepCue.IsMatch(text);
    }
}
