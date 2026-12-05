using System.Text.RegularExpressions;

namespace ClinicManagement.Infrastructure.AI.Planning;

internal static partial class StaffCopilotParameters
{
    internal static (int StartHour, int EndHour)? Shift(string text)
    {
        var shift = ExplicitShift().Match(text);
        if (!shift.Success) shift = RelativeShift().Match(text);
        return shift.Groups[1].Value switch
        {
            "sang" => (0, 12),
            "chieu" => (12, 18),
            "toi" => (18, 24),
            _ => null
        };
    }

    internal static bool IsUnarrived(string text) => Unarrived().IsMatch(text);

    internal static bool IsRevenueBreakdown(string text) => DepartmentBreakdown().IsMatch(text);

    internal static bool IsCount(string text) => Count().IsMatch(text);

    internal static bool IsRanking(string text) => Ranking().IsMatch(text);

    internal static bool HasReceptionFilters(string text) =>
        IsUnarrived(text) || IsCount(text) || IsRanking(text) || Shift(text) is not null || ReceptionFilters().IsMatch(text);

    internal static (string First, string Second)? RevenuePeriods(string text)
    {
        foreach (Match separator in ComparisonSeparator().Matches(text))
        {
            var first = text[..separator.Index];
            var second = text[(separator.Index + separator.Length)..];
            if (StaffCopilotPeriod.Phrase(first) is not null &&
                (StaffCopilotPeriod.Phrase(second) is not null || PreviousPeriod().IsMatch(second)))
                return (first, second);
        }

        return null;
    }

    [GeneratedRegex(@"\bbuoi (sang|chieu|toi)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ExplicitShift();

    [GeneratedRegex(@"\b(sang|chieu|toi) (?:nay|maii?|hom (?:nay|qua|kia)|ngay (?:maii?|kia|\d{1,2})|thu (?:hai|ba|tu|nam|sau|bay|[2-7])|chu nhat)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RelativeShift();

    [GeneratedRegex(@"\b(?:chua (?:den|toi|tiep nhan|check[- ]?in|co mat|xuat hien|trinh dien)|chua thay (?:den|toi|mat|khach))\b", RegexOptions.CultureInvariant)]
    private static partial Regex Unarrived();

    [GeneratedRegex(@"\b(?:theo|tung|moi) (?:tung |moi )?(?:chuyen )?khoa\b|\b(?:chuyen )?khoa nao\b", RegexOptions.CultureInvariant)]
    private static partial Regex DepartmentBreakdown();

    [GeneratedRegex(@"\b(?:so voi|voi|va|(?:dat |ben )?canh|so(?= (?:tuan|thang|quy|ky) ))\b", RegexOptions.CultureInvariant)]
    private static partial Regex ComparisonSeparator();

    [GeneratedRegex(@"\bky truoc\b", RegexOptions.CultureInvariant)]
    private static partial Regex PreviousPeriod();

    [GeneratedRegex(@"\b(?:bao nhieu|so luong|dem)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Count();

    [GeneratedRegex(@"\b(?:dong nhat|nhieu nhat|xep hang)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Ranking();

    [GeneratedRegex(@"\b(?:khoa|bac si|trang thai|xac nhan|vang mat|tiep nhan|check[- ]?in|da huy|hoan tat|cho (?:huy|doi)|bo hen)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ReceptionFilters();
}
