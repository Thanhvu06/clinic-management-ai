using System.Text.RegularExpressions;
using ClinicManagement.Infrastructure.Common;

namespace ClinicManagement.Infrastructure.AI.Planning;

internal static partial class StaffCopilotAllergySubject
{
    private const string Allergy = @"(?:di ung|man cam|ky thuoc|ki thuoc|phan ung (?:voi|do) thuoc)";
    private const string FirstName = @"(?<name>[a-z]+(?: [a-z]+){1,6}?)";
    private const string Subject = @"(?:benh nhan|nguoi benh|bn) ";
    private const string Predicate = @"(?:(?:co|bi|tung|da|tien su|bao|khai|ghi nhan) )*";

    internal static string? Find(string text, bool requireAllergyCue = true)
    {
        var hasCue = AllergyCue().IsMatch(text);
        if (requireAllergyCue && !hasCue) return null;
        var code = PatientCode().Match(text);
        if (code.Success) return DisplayCodeSearch.Canonical(code.Value);

        var statement = StaffCopilotPeriod.WithoutDates(text).Trim(' ', '.', '!', '?');
        var identified = NamedSubject().Match(statement);
        if (!identified.Success && hasCue) identified = NameBeforeAllergy().Match(statement);
        if (!identified.Success && hasCue) identified = NameAfterAllergy().Match(statement);
        return identified.Success ? identified.Groups["name"].Value : null;
    }

    [GeneratedRegex(@"\b" + Allergy + @"\b", RegexOptions.CultureInvariant)]
    private static partial Regex AllergyCue();

    [GeneratedRegex(@"\bbn\s*\d+\b", RegexOptions.CultureInvariant)]
    private static partial Regex PatientCode();

    [GeneratedRegex(@"\b" + Subject + @"(?<name>[a-z]+(?: [a-z]+){0,6}?)(?= " + Predicate + Allergy + @"\b| (?:co|bao|khai|tung|da|ghi nhan|khong)\b|$)", RegexOptions.CultureInvariant)]
    private static partial Regex NamedSubject();

    [GeneratedRegex(@"^(?:(?:cho hoi|kiem tra|xem) )?" + FirstName + " " + Predicate + Allergy + @"\b", RegexOptions.CultureInvariant)]
    private static partial Regex NameBeforeAllergy();

    [GeneratedRegex(@"\b" + Allergy + @"(?: thuoc| duoc chat| duoc pham)? (?:cua|cho) (?:" + Subject + ")?" + FirstName + @"(?= (?:co|la|nhu|the|khong)\b|$)", RegexOptions.CultureInvariant)]
    private static partial Regex NameAfterAllergy();
}
