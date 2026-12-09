using System.Globalization;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;

namespace ClinicManagement.Infrastructure.AI.ChatBooking;

public enum BookingDateStatus { None, Valid, Invalid, Past, TooFar }

/// <summary>What a patient's booking sentence says about the day and time, read in Vietnam time.</summary>
public sealed record BookingDateRequest(
    BookingDateStatus Status,
    DateOnly? Date,
    string? InvalidText,
    TimeOnly? Time,
    BookingDayPart Part,
    bool Earliest,
    bool PastTime)
{
    public bool HasAny => Status != BookingDateStatus.None || Time.HasValue || Part != BookingDayPart.None || Earliest;
}

public static class PatientBookingDateParser
{
    /// <summary>The assistant lists and books slots from today through the next 13 days, the same window as the booking wizard.</summary>
    public const int WindowDays = 14;

    private const RegexOptions Options = RegexOptions.CultureInvariant;

    private static readonly Regex NumericDate = new(@"(?<![\d/\-.:])(\d{1,2})\s*([/\-])\s*(\d{1,2})(?:\s*\2\s*(\d{4}))?(?![\d/\-.:])", Options);
    private static readonly Regex Yesterday = new(@"\b(?:hom qua|bua qua|ngay hom qua)\b", Options);
    private static readonly Regex DayBeforeYesterday = new(@"\bhom kia\b", Options);
    private static readonly Regex Today = new(@"\b(?:hom nay|bua nay|ngay nay|(?:sang|trua|chieu|toi) nay)\b", Options);
    private static readonly Regex AfterTomorrowPlain = new(@"\b(?:ngay kia|ngay mot|bua mot)\b", Options);
    private static readonly Regex AfterTomorrowAccented = new(@"(?<![\p{L}\p{M}])mốt(?![\p{L}\p{M}])", Options);
    // "Mai" is also a given name ("bác sĩ Mai"), so it is not a day after a person title.
    private static readonly Regex Tomorrow = new(@"(?<!\b(?:bac si|bac sy|bs|bsi|co|chi|anh|em|ba|ong|cho) )\bmai\b", Options);
    private static readonly Regex Weekday = new(
        @"\b(?:(?:thu|t)\s*(?<n>[2-7])|thu\s+(?<w>hai|ba|tu|nam|sau|bay)|(?<sun>chu nhat|cn))\b(?:\s+(?:cua\s+)?(?<week>tuan\s+(?:nay|sau|toi|truoc)))?", Options);
    private static readonly Regex Weekend = new(@"\bcuoi tuan(?:\s+(?<week>nay|sau|toi|truoc))?\b", Options);
    private static readonly Regex LastWeek = new(@"\btuan truoc\b", Options);
    private static readonly Regex DayOfMonth = new(@"\bngay\s+(\d{1,2})\b(?![/\d\-])(?!\s*(?:thang|/))", Options);
    private static readonly Regex DayAndMonthWords = new(@"\bngay\s+(\d{1,2})\s+thang\s+(\d{1,2})(?:\s+(?:nam\s+)?(\d{4}))?\b", Options);
    private static readonly Regex Earliest = new(@"\b(?:som nhat|gan nhat|cang som cang tot|lich trong som nhat)\b", Options);
    private static readonly Regex Clock = new(@"(?<![\d/:\-])(\d{1,2})\s*(?:(?:gio|h|g)\s*(?:(\d{1,2})|(?<half>ruoi))?|:\s*(\d{2}))(?![\d/\-])(?![a-z])", Options);
    private const int RecentPastDays = 60;
    private static readonly Regex PartPlain = new(@"\b(?:buoi\s+)(?<p>sang|trua|chieu|toi)\b|\b(?<p>sang|trua|chieu|toi)\s+(?:mai|nay|mot|kia|thu|chu nhat|cn|ngay|hom|cuoi)\b", Options);
    private static readonly Regex PartAccented = new(@"(?<![\p{L}\p{M}])(?<p>sáng|trưa|chiều|tối)(?![\p{L}\p{M}])", Options);

    public static BookingDateRequest Parse(string? message, DateTime vietnamNow)
    {
        var today = DateOnly.FromDateTime(vietnamNow);
        var plain = AiTextNormalizer.NormalizeForComparison(message);
        var accented = AiTextNormalizer.Normalize(message).ToLowerInvariant();
        if (plain.Length == 0) return new(BookingDateStatus.None, null, null, null, BookingDayPart.None, false, false);

        var part = ParsePart(plain, accented);
        var (time, timeText) = ParseTime(plain, part);
        if (time is { } t && part == BookingDayPart.None) part = PartOf(t);
        var earliest = Earliest.IsMatch(plain);

        var withoutTime = timeText is null ? plain : plain.Replace(timeText, " ", StringComparison.Ordinal);
        var (date, invalid) = ParseDate(withoutTime, plain, accented, today);
        var status = invalid is not null ? BookingDateStatus.Invalid
            : date is null ? BookingDateStatus.None
            : date < today ? BookingDateStatus.Past
            : date > today.AddDays(WindowDays - 1) ? BookingDateStatus.TooFar
            : BookingDateStatus.Valid;

        var pastTime = false;
        if (status == BookingDateStatus.Valid && date == today && PassedToday(time, part, TimeOnly.FromDateTime(vietnamNow)))
        {
            status = BookingDateStatus.Past;
            pastTime = true;
        }
        return new(status, date, invalid, time, part, earliest, pastTime);
    }

    public static bool PassedToday(TimeOnly? time, BookingDayPart part, TimeOnly now) =>
        time is { } t ? t <= now
        : part switch
        {
            BookingDayPart.Morning => now >= AiBookingWizardPreference.AfternoonStart,
            BookingDayPart.Afternoon => now >= AiBookingWizardPreference.EveningStart,
            BookingDayPart.Evening => now >= AiBookingWizardPreference.EveningEnd,
            _ => false
        };

    public static string WeekdayName(DateOnly date) => date.DayOfWeek switch
    {
        DayOfWeek.Monday => "Thứ Hai",
        DayOfWeek.Tuesday => "Thứ Ba",
        DayOfWeek.Wednesday => "Thứ Tư",
        DayOfWeek.Thursday => "Thứ Năm",
        DayOfWeek.Friday => "Thứ Sáu",
        DayOfWeek.Saturday => "Thứ Bảy",
        _ => "Chủ Nhật"
    };

    public static string Label(DateOnly date) =>
        $"{WeekdayName(date)}, {date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";

    private static (DateOnly? Date, string? Invalid) ParseDate(string text, string plain, string accented, DateOnly today)
    {
        var words = DayAndMonthWords.Match(text);
        if (words.Success)
            return Calendar(int.Parse(words.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(words.Groups[2].Value, CultureInfo.InvariantCulture),
                words.Groups[3].Success ? int.Parse(words.Groups[3].Value, CultureInfo.InvariantCulture) : null, today,
                $"{words.Groups[1].Value}/{words.Groups[2].Value}{(words.Groups[3].Success ? "/" + words.Groups[3].Value : "")}");

        var numeric = NumericDate.Match(text);
        // A yearless dash pair ("8-10") is a range of hours or numbers far more often than a date.
        if (numeric.Success && (numeric.Groups[4].Success || numeric.Groups[2].Value == "/"))
            return Calendar(int.Parse(numeric.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(numeric.Groups[3].Value, CultureInfo.InvariantCulture),
                numeric.Groups[4].Success ? int.Parse(numeric.Groups[4].Value, CultureInfo.InvariantCulture) : null, today,
                numeric.Value.Replace(" ", string.Empty, StringComparison.Ordinal));

        if (Yesterday.IsMatch(plain)) return (today.AddDays(-1), null);
        if (DayBeforeYesterday.IsMatch(plain)) return (today.AddDays(-2), null);

        var weekday = Weekday.Match(text);
        if (weekday.Success)
        {
            var offset = weekday.Groups["sun"].Success ? 6
                : weekday.Groups["n"].Success ? int.Parse(weekday.Groups["n"].Value, CultureInfo.InvariantCulture) - 2
                : Array.IndexOf(new[] { "hai", "ba", "tu", "nam", "sau", "bay" }, weekday.Groups["w"].Value);
            var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            var week = weekday.Groups["week"].Value;
            if (week.EndsWith("sau", StringComparison.Ordinal) || week.EndsWith("toi", StringComparison.Ordinal)) return (monday.AddDays(7 + offset), null);
            if (week.EndsWith("truoc", StringComparison.Ordinal)) return (monday.AddDays(offset - 7), null);
            if (week.EndsWith("nay", StringComparison.Ordinal)) return (monday.AddDays(offset), null);
            // A bare weekday is the next one; today's own weekday means next week, as in the booking wizard.
            var target = monday.AddDays(offset);
            return (target <= today ? target.AddDays(7) : target, null);
        }

        var weekend = Weekend.Match(text);
        if (weekend.Success)
        {
            var saturday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).AddDays(5);
            var week = weekend.Groups["week"].Value;
            if (week is "sau" or "toi") return (saturday.AddDays(7), null);
            if (week == "truoc") return (saturday.AddDays(-7), null);
            return (today.DayOfWeek == DayOfWeek.Sunday ? today : saturday, null);
        }
        if (LastWeek.IsMatch(plain)) return (today.AddDays(-7), null);

        if (Today.IsMatch(plain)) return (today, null);
        if (AfterTomorrowPlain.IsMatch(plain) || AfterTomorrowAccented.IsMatch(accented)) return (today.AddDays(2), null);
        if (Tomorrow.IsMatch(plain)) return (today.AddDays(1), null);

        var dayOnly = DayOfMonth.Match(text);
        if (dayOnly.Success)
        {
            var requested = int.Parse(dayOnly.Groups[1].Value, CultureInfo.InvariantCulture);
            var month = requested < today.Day ? new DateOnly(today.Year, today.Month, 1).AddMonths(1) : new DateOnly(today.Year, today.Month, 1);
            return requested >= 1 && requested <= DateTime.DaysInMonth(month.Year, month.Month)
                ? (new DateOnly(month.Year, month.Month, requested), null)
                : (null, $"ngày {requested}");
        }
        return (null, null);
    }

    private static (DateOnly? Date, string? Invalid) Calendar(int day, int month, int? year, DateOnly today, string text)
    {
        if (year.HasValue) return Valid(year.Value, month, day) is { } exact ? (exact, null) : (null, text);
        var thisYear = Valid(today.Year, month, day);
        if (thisYear is { } current && current >= today) return (current, null);
        // A yearless date a few weeks back is a slip for a past day, not a booking almost a year ahead.
        if (thisYear is { } recent && today.DayNumber - recent.DayNumber <= RecentPastDays) return (recent, null);
        return Valid(today.Year + 1, month, day) is { } next ? (next, null) : (null, text);
    }

    private static DateOnly? Valid(int year, int month, int day) =>
        year is >= 1 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month)
            ? new DateOnly(year, month, day) : null;

    private static BookingDayPart ParsePart(string plain, string accented)
    {
        var parts = PartPlain.Matches(plain).Select(m => m.Groups["p"].Value)
            .Concat(PartAccented.Matches(accented).Select(m => AiTextNormalizer.NormalizeForComparison(m.Groups["p"].Value)))
            .Select(p => p switch
            {
                "sang" => BookingDayPart.Morning,
                "trua" or "chieu" => BookingDayPart.Afternoon,
                "toi" => BookingDayPart.Evening,
                _ => BookingDayPart.None
            })
            .Where(p => p != BookingDayPart.None).Distinct().ToList();
        return parts.Count == 1 ? parts[0] : BookingDayPart.None;
    }

    private static (TimeOnly? Time, string? Text) ParseTime(string plain, BookingDayPart part)
    {
        var match = Clock.Match(plain);
        if (!match.Success) return (null, null);
        var hour = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var minute = match.Groups["half"].Success ? 30
            : match.Groups[2].Success ? int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)
            : match.Groups[3].Success ? int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
        if (hour > 23 || minute > 59) return (null, null);
        if (part is BookingDayPart.Afternoon or BookingDayPart.Evening && hour is >= 1 and < 12) hour += 12;
        return (new TimeOnly(hour, minute), match.Value);
    }

    private static BookingDayPart PartOf(TimeOnly time) =>
        time < AiBookingWizardPreference.AfternoonStart ? BookingDayPart.Morning
        : time < AiBookingWizardPreference.EveningStart ? BookingDayPart.Afternoon
        : BookingDayPart.Evening;
}
