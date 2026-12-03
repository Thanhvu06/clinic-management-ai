using System.Text.RegularExpressions;

namespace ClinicManagement.Infrastructure.AI.Knowledge;

/// <summary>An answer that was shown but says the clinic documents or data hold no information.</summary>
internal static class KnowledgeGapText
{
    private static readonly Regex NoInformation = new(
        @"\b(?:tai lieu|he thong|cliniccare|phong kham|hien|hien tai|du lieu)\b[^.!?]{0,40}\b(?:khong|chua)\s+(?:co |duoc )?(?:cung cap|co thong tin|co du lieu|de cap|neu|nhac|ghi|thong tin)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool SaysNoInformation(string? message) =>
        !string.IsNullOrWhiteSpace(message) &&
        (NoInformation.IsMatch(KnowledgeText.Normalize(message)) || ClinicKnowledgeAnswerer.IsNoInformationAnswer(message));
}
