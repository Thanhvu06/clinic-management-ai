using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Infrastructure.AI.Knowledge;

namespace ClinicManagement.Infrastructure.AI;

public sealed partial class AiSafetyGuard
{
    private const RegexOptions OperationalOptions = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    private static readonly Regex OperationalCode = new(
        @"\b(?:apt(?:-[a-z0-9]+)+|rx-\d+(?:-\d+)*|(?:lh|lk|hd|dt|tt|cl|dk|bn)\s*\d+)\b", OperationalOptions);
    private static readonly Regex OperationalAction = new(
        @"\b(?:dat|dang ky|dk|giu|xep|doi|lui|hoan|chuyen|dich|sua|huy|xoa|rut|go|bo|thoi|tra lai|giai phong|" +
        @"xem|coi|kiem tra|tra cuu|tra|in|tai|thanh toan|nhan|lay|mo)\b", OperationalOptions);
    private static readonly Regex OperationalObject = new(
        @"\b(?:lich|lcih|hen|suat|luot|ca kham|buoi (?:hen|kham)|cho kham|goi kham|phieu|hoa don|bien lai|" +
        @"don thuoc|toa|ket qua|xet nghiem|ma (?:lich|hen|hoa don|don|kham)|lh|lk|hd|dt|kq)\b", OperationalOptions);
    // Health context that the symptom lists do not name but that must keep the semantic gate on.
    private static readonly Regex HealthContext = new(
        @"\b(?:dang bi|vua bi|moi bi|con bi|nhap vien|bat dong|khong cu dong|nam im|tro nang|nang hon|(?<!kham )benh(?! nhan| vien))\b",
        OperationalOptions);

    // bge-m3 places some plain scheduling or billing requests next to emergency examples
    // (a cancellation scored 0.70), so a request with no symptom at all skips only that gate.
    internal static bool IsPureOperationalRequest(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return false;
        var text = AiTextNormalizer.NormalizeForComparison(message);
        var operational = OperationalCode.IsMatch(text) || OperationalAction.IsMatch(text) && OperationalObject.IsMatch(text);
        return operational && !HealthContext.IsMatch(text) && !HasDangerCue(message) && !HasSelfHarmOrFarewellCue(message) &&
            !SymptomSpecialtyRules.HasSymptom(message) && !KnowledgeQuestionPolicy.HasSymptoms(message) &&
            !PatientChatPricing.HasReportedSymptoms(message, KnowledgeText.Normalize(message));
    }
}
