using System.Text.RegularExpressions;

namespace ClinicManagement.Infrastructure.AI.Knowledge;

internal static class CascadeMedicationPolicy
{
    private static readonly Regex Usage = new(
        @"\b(?:lieu (?:dung|luong)|(?:doi|tang|giam|chinh|bo|quen|gap doi|bu|chia) lieu|" +
        @"nghien|be (?:doi|nho ra|vien|thuoc|nua)|pha (?:loang|thuoc|bot|goi|voi|bao nhieu)|bao quan|" +
        @"(?:uong|dung|xai|tiem|boi) (?:chung|kem|cung|bu|truoc|sau|luc|khi|may|bao nhieu|the nao|ra sao|sao)|" +
        @"(?:ngung|ngung han|dung han|tam dung|nghi|bo) (?:uong|dung|su dung|thuoc)|tuong tac thuoc|" +
        @"cach uong|uong nhu the nao|(?:cach|huong dan) (?:su )?dung(?! (?:web|trang|app|chuc nang|menu)))\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Medicine = new(
        @"\b(?:thuoc|vien|lieu|si ?ro|khang sinh|insulin|vitamin|canxi|paracetamol|oresol|toa|duoc pham)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Action = new(
        @"\b(?:(?<!vien )uong|ngam|nhai|nuot|pha|(?<!cho )be|cat|tach|tan|tron|ngung|nghi|bo|" +
        @"dung (?:lai|thuoc|vien|bao lau|duoc|dc|nhu|the|sao|vao)|ngat|tang|giam|thay doi|ket hop|cach nhau|" +
        @"truoc an|sau an|mo nap|tu lanh|giu lanh|lam lanh|nhiet do|nho mat|xit|boi|tiem|su dung|chia nho|tam dung)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal static bool IsUseQuestion(string question)
    {
        var text = KnowledgeText.Normalize(question);
        return AiMedicalScopeGuard.IsPrescriptionRequest(question) || Usage.IsMatch(text) ||
            Medicine.IsMatch(text) && Action.IsMatch(text);
    }
}
