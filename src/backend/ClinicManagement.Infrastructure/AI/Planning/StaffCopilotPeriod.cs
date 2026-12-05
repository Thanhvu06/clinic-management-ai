using System.Globalization;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;

namespace ClinicManagement.Infrastructure.AI.Planning;

public sealed record StaffCopilotPeriod(DateOnly From, DateOnly To, bool IsDefault = false)
{
    public string Label => From == To
        ? $"{(IsDefault ? "Hôm nay, " : "Ngày ")}{From:dd/MM/yyyy}"
        : $"Từ {From:dd/MM/yyyy} đến {To:dd/MM/yyyy}";

    private const string Weekday = @"(?:thu (?:hai|ba|tu|nam|sau|bay|[2-7])|chu nhat)";
    private const string Week = @"(?:nay|hien tai|truoc|vua roi|sau|toi|ke tiep)";
    private const string Token = @"(?:ngay\s+)?(?<day>\d{1,2})/(?<month>\d{1,2})(?:/(?<year>\d{4}))?(?![\d/])|(?<iso>\d{4}-\d{2}-\d{2})|(?:sang |chieu |toi )?(?:hom nay|hom qua|hom kia|ngay maii?|ngay kia|trong ngay|sang nay|chieu nay|toi nay)|(?:sang|chieu|toi) mai|" + Weekday +
        @"(?: tuan " + Week + @")?|tuan " + Week + @"|trong tuan(?! " + Week + @")|thang (?:nay|hien tai|truoc|vua roi|sau|toi|ke tiep|\d{1,2}(?:/\d{4})?)|quy (?:nay|hien tai|truoc|lien truoc|vua roi|vua qua)|\d+ ngay (?:qua|gan day)";
    private static readonly Regex DateTokens = new($@"(?<![\d/])\b(?:{Token})\b", RegexOptions.CultureInvariant);
    private static readonly Regex Range = new($@"\btu\s+(?<from>{Token})\s+(?:den|toi)\s+(?<to>{Token})\b", RegexOptions.CultureInvariant);
    private static readonly Regex Unsupported = new(@"\b(?:nam (?:nay|truoc|sau|toi|\d{4})|quy\s+(?:[1-4]|sau)|tuan \d+|thu \d+|ngay \d+|\d+ (?:tuan|thang|nam) (?:qua|gan day)|gan day|sap toi|ke tu)\b|\d+/\d+|\d{4}-\d{1,2}-\d{1,2}", RegexOptions.CultureInvariant);

    public static bool HasDate(string text) => DateTokens.IsMatch(text) || Unsupported.IsMatch(text) || Regex.IsMatch(text, @"\btu\b.+\bden\b");

    public static string WithoutDates(string text) => DateTokens.Replace(Range.Replace(text, " "), " ");

    /// <summary>The period words of a normalized question ("tuan nay", "tu 01/11 den 03/11/2026"), or null.</summary>
    public static string? Phrase(string text)
    {
        var range = Range.Match(text);
        if (range.Success) return range.Value;
        var token = DateTokens.Match(text);
        return token.Success ? Canonical(token.Value) : null;
    }

    public static StaffCopilotPeriod? Parse(string input, DateOnly today, bool usePreviousYearForFutureMonth = false)
    {
        var text = AiTextNormalizer.NormalizeForComparison(input);
        if (Regex.IsMatch(text, @"\bthang \d{1,2}/(?!\d{4}\b)\d+")) return null;
        try
        {
            var range = Range.Match(text);
            if (range.Success && !HasDate(text.Remove(range.Index, range.Length)))
            {
                var left = range.Groups["from"].Value;
                var right = range.Groups["to"].Value;
                var rightYear = ExplicitYear(right);
                var leftYear = ExplicitYear(left);
                var start = Resolve(left, today, rightYear);
                var end = Resolve(right, today, leftYear);
                if (start is null || end is null) return null;
                if (end.To < start.From && start.From.Month == 12 && end.To.Month == 1 && leftYear is null && rightYear.HasValue)
                    start = Resolve(left, today, rightYear.Value - 1);
                if (start is not null && end.To < start.From && start.From.Month == 12 && end.To.Month == 1 && rightYear is null && leftYear.HasValue)
                    end = Resolve(right, today, leftYear.Value + 1);
                return start is not null && end is not null && end.To.DayNumber - start.From.DayNumber is >= 0 and <= 365
                    ? new(start.From, end.To)
                    : null;
            }

            var tokens = DateTokens.Matches(text);
            if (tokens.Count == 0) return HasDate(text) ? null : new(today, today, true);
            var token = tokens[0];
            if (tokens.Count != 1 || HasDate(text.Remove(token.Index, token.Length)) ||
                Regex.IsMatch(text[..token.Index], @"\b(?:tu|den)\s+$", RegexOptions.CultureInvariant))
                return null;
            return Resolve(token.Value, today, usePreviousYearForFutureMonth: usePreviousYearForFutureMonth);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static int? ExplicitYear(string token)
    {
        var match = Regex.Match(token, @"/(?<y>\d{4})$|^(?<y>\d{4})-");
        return match.Success ? int.Parse(match.Groups["y"].Value, CultureInfo.InvariantCulture) : null;
    }

    private static StaffCopilotPeriod? Resolve(string token, DateOnly today, int? inferredYear = null,
        bool usePreviousYearForFutureMonth = false)
    {
        token = Canonical(token);
        var match = DateTokens.Match(token);
        if (match.Groups["iso"].Success)
            return DateOnly.TryParseExact(token, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso)
                ? new(iso, iso) : null;
        if (match.Groups["day"].Success)
        {
            var day = Number(match.Groups["day"].Value);
            var month = Number(match.Groups["month"].Value);
            var year = ExplicitYear(token) ?? inferredYear ?? today.Year;
            var date = new DateOnly(year, month, day);
            return new(date, date);
        }

        var weekStart = today.AddDays(-((int)today.DayOfWeek + 6) % 7);
        if (token.StartsWith("tuan ", StringComparison.Ordinal))
        {
            var start = weekStart.AddDays(token[5..] switch { "truoc" => -7, "nay" => 0, _ => 7 });
            return new(start, start.AddDays(6));
        }
        if (token.StartsWith("thang ", StringComparison.Ordinal))
        {
            var thisMonth = new DateOnly(today.Year, today.Month, 1);
            var month = token[6..] switch
            {
                "nay" => thisMonth,
                "truoc" => thisMonth.AddMonths(-1),
                "sau" or "toi" => thisMonth.AddMonths(1),
                var number => new DateOnly(ExplicitYear(token) ?? inferredYear ??
                    (usePreviousYearForFutureMonth && Number(number.Split('/')[0]) > today.Month ? today.Year - 1 : today.Year),
                    Number(number.Split('/')[0]), 1)
            };
            var end = new DateOnly(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));
            return new(month, month == thisMonth ? today : end);
        }
        if (token is "quy nay" or "quy truoc")
        {
            var start = new DateOnly(today.Year, 1 + (today.Month - 1) / 3 * 3, 1);
            return token == "quy nay" ? new(start, today) : new(start.AddMonths(-3), start.AddDays(-1));
        }
        if (token.Contains(" ngay ", StringComparison.Ordinal))
        {
            if (!int.TryParse(token.Split(' ')[0], out var days) || days is < 1 or > 366) return null;
            return new(today.AddDays(1 - days), today);
        }

        var weekQualifier = token.IndexOf(" tuan ", StringComparison.Ordinal);
        var weekday = (weekQualifier >= 0 ? token[..weekQualifier] : token) switch
        {
            "thu hai" or "thu 2" => 0, "thu ba" or "thu 3" => 1, "thu tu" or "thu 4" => 2,
            "thu nam" or "thu 5" => 3, "thu sau" or "thu 6" => 4, "thu bay" or "thu 7" => 5,
            "chu nhat" => 6, _ => -1
        };
        if (weekday >= 0)
        {
            var candidate = weekStart.AddDays(weekday);
            if (weekQualifier >= 0)
            {
                candidate = candidate.AddDays(token[(weekQualifier + 6)..] switch { "truoc" => -7, "nay" => 0, _ => 7 });
                return new(candidate, candidate);
            }
            var nearest = candidate.DayNumber - today.DayNumber > 3 ? candidate.AddDays(-7)
                : today.DayNumber - candidate.DayNumber > 3 ? candidate.AddDays(7) : candidate;
            return new(nearest, nearest);
        }

        var offset = token.EndsWith("hom qua", StringComparison.Ordinal) ? -1
            : token.EndsWith("hom kia", StringComparison.Ordinal) ? -2
            : token.EndsWith("ngay kia", StringComparison.Ordinal) ? 2
            : (token.EndsWith("mai", StringComparison.Ordinal) || token.EndsWith("maii", StringComparison.Ordinal)) ? 1 : 0;
        var relative = today.AddDays(offset);
        return new(relative, relative);
    }

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private static string Canonical(string token) => token == "trong tuan" ? "tuan nay" : token
        .Replace(" hien tai", " nay", StringComparison.Ordinal)
        .Replace(" vua roi", " truoc", StringComparison.Ordinal)
        .Replace(" vua qua", " truoc", StringComparison.Ordinal)
        .Replace(" lien truoc", " truoc", StringComparison.Ordinal)
        .Replace(" ke tiep", " sau", StringComparison.Ordinal);
}
