using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Knowledge;
using ClinicManagement.Application.Schedules;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private static readonly KnowledgeSource ClosedDaysSource = new(
        "database-clinic-closed-days",
        "Lịch nghỉ phòng khám",
        "Ngày nghỉ & giờ làm việc");

    private static readonly Regex ClosedDayCueRegex = new(
        @"\b(?:co\s+)?(?:lam viec|mo cua|mo khong|mo lich|hoat dong|dong cua|nghi le|nghi tet|nghi khong|co nghi|co mo|co kham|kham khong|lich nghi|ngay nghi)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex LunarHolidayRegex = new(
        @"\b(?:tet nguyen dan|tet am|tet co truyen|mung\s*[1-9]\s*tet|mong\s*[1-9]\s*tet|ngay\s*tet|giao thua|gio to|hung vuong|am lich|ram thang|trung thu)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex SolarNewYearRegex = new(
        @"\b(?:tet duong(?:\s+lich)?|tet tay)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex NumericDateRegex = new(
        @"(?<![\d/\-])(\d{1,2})\s*[/\-]\s*(\d{1,2})(?:\s*[/\-]\s*(\d{4}))?(?![\d/\-])",
        RegexOptions.CultureInvariant);

    private static readonly Regex SpokenDateRegex = new(
        @"\b(?:ngay|mung|mong)?\s*(\d{1,2})\s+thang\s+(\d{1,2})(?:\s+nam\s+(\d{4}))?\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex GeneralClosedScheduleRegex = new(
        @"\b(?:lich nghi|ngay nghi(?:\s+le)?|nghi le|sap toi.*nghi|nghi.*sap toi)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex DoctorSpecificRegex = new(
        @"\b(?:bac si|bac sy|bs)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex AppointmentPersonalRegex = new(
        @"\b(?:lich hen cua toi|huy lich|doi lich|tai kham)\b",
        RegexOptions.CultureInvariant);

    private async Task<AiChatResponseDto?> ResolveClosedDayQuestionAsync(
        AiChatRequestDto request,
        string message,
        int version,
        CancellationToken ct)
    {
        var plain = AiTextNormalizer.NormalizeForComparison(message);
        if (string.IsNullOrWhiteSpace(plain) || AppointmentPersonalRegex.IsMatch(plain))
            return null;

        var hasCue = ClosedDayCueRegex.IsMatch(plain);
        var isSolarNewYear = SolarNewYearRegex.IsMatch(plain);
        var isLunar = !isSolarNewYear && LunarHolidayRegex.IsMatch(plain);
        var isGeneralClosed = GeneralClosedScheduleRegex.IsMatch(plain);

        if (!hasCue && !isLunar && !isGeneralClosed)
            return null;

        var today = _dateTimeProvider.VietnamToday;
        var facility = await _dbContext.Facilities.AsNoTracking()
            .Where(f => f.IsActive)
            .OrderBy(f => f.Id)
            .FirstOrDefaultAsync(ct);
        var phone = !string.IsNullOrWhiteSpace(facility?.Phone) ? facility.Phone.Trim() : null;
        var openingHours = await GetOpeningHoursAsync(facility?.Code, ct);
        var phoneAdvice = phone is not null
            ? $"Bạn vui lòng gọi {phone} để xác nhận lịch làm việc chính xác."
            : "Bạn vui lòng liên hệ số điện thoại phòng khám để xác nhận lịch làm việc chính xác.";

        // 1. Lunar calendar holiday questions: never convert lunar dates automatically.
        if (isLunar)
        {
            var upcoming = await _dbContext.ClinicClosedDays.AsNoTracking()
                .Where(c => c.ClosedDate >= today)
                .OrderBy(c => c.ClosedDate)
                .Take(10)
                .ToListAsync(ct);

            var sb = new StringBuilder();
            sb.Append("Trợ lý không tự quy đổi ngày theo lịch âm. ");
            if (upcoming.Count > 0)
            {
                var list = string.Join(", ", upcoming.Select(c => $"{ClinicClosedDayMessages.FormatDate(c.ClosedDate)} ({c.Reason})"));
                sb.Append($"Các ngày nghỉ phòng khám đã cập nhật sắp tới: {list}. ");
            }
            else
            {
                sb.Append("Hiện hệ thống chưa có lịch nghỉ lễ nào được nhập cho thời gian tới. ");
            }
            sb.Append(phoneAdvice);

            var response = await BookingPolicyResponseAsync(request, sb.ToString(), [ClosedDaysSource], version, ct);
            response.DialogueOutcome = "ClinicClosedDayInquiry";
            response.Actions.Add(await CreateContactReceptionActionAsync(ct));
            return response;
        }

        // 2. Specific solar date or fixed solar holiday question.
        var explicitDate = TryExtractSolarDate(plain, today, isSolarNewYear, out var hasExplicitYear);
        if (explicitDate.HasValue)
        {
            var targetDate = await ResolveTargetYearAsync(explicitDate.Value, hasExplicitYear, today, ct);

            // If user asks about a specific doctor on an open date, let doctor-schedule handler answer unless clinic is closed.
            var closedDay = await _dbContext.ClinicClosedDays.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ClosedDate == targetDate, ct);

            if (closedDay != null)
            {
                var text = ClinicClosedDayMessages.BookingBlocked(closedDay.ClosedDate, closedDay.Reason);
                var response = await BookingPolicyResponseAsync(request, text, [ClosedDaysSource], version, ct);
                response.DialogueOutcome = "ClinicClosedDayInquiry";
                response.Actions.Add(await CreateContactReceptionActionAsync(ct));
                return response;
            }

            if (DoctorSpecificRegex.IsMatch(plain))
                return null;

            var dateText = ClinicClosedDayMessages.FormatDate(targetDate);
            string answerText;
            if (!_dbContext.OperatingHours.IsOpen(targetDate))
            {
                answerText = $"Ngày {dateText} là Chủ nhật, phòng khám nghỉ theo lịch làm việc thường ({openingHours}).";
            }
            else
            {
                var daySchedule = DescribeRegularDaySchedule(targetDate, openingHours);
                answerText = $"Hiện chưa có thông báo nghỉ riêng cho ngày {dateText} trong hệ thống. Theo lịch làm việc thường, phòng khám mở cửa {daySchedule} ({openingHours}). {phoneAdvice}";
            }

            var openResponse = await BookingPolicyResponseAsync(request, answerText, [ClosedDaysSource], version, ct);
            openResponse.DialogueOutcome = "ClinicClosedDayInquiry";
            openResponse.Actions.Add(await CreateContactReceptionActionAsync(ct));
            return openResponse;
        }

        // 3. General upcoming closed-days / holiday schedule question.
        if (isGeneralClosed && !DoctorSpecificRegex.IsMatch(plain))
        {
            var upcoming = await _dbContext.ClinicClosedDays.AsNoTracking()
                .Where(c => c.ClosedDate >= today)
                .OrderBy(c => c.ClosedDate)
                .Take(10)
                .ToListAsync(ct);

            var text = upcoming.Count > 0
                ? $"Các ngày nghỉ sắp tới của phòng khám đã cập nhật: {string.Join(", ", upcoming.Select(c => $"{ClinicClosedDayMessages.FormatDate(c.ClosedDate)} ({c.Reason})"))}. Lịch làm việc thường: {openingHours}."
                : $"Hiện phòng khám chưa có ngày nghỉ riêng nào được cập nhật sắp tới. Lịch làm việc thường: {openingHours}. {phoneAdvice}";

            var response = await BookingPolicyResponseAsync(request, text, [ClosedDaysSource], version, ct);
            response.DialogueOutcome = "ClinicClosedDayInquiry";
            response.Actions.Add(await CreateContactReceptionActionAsync(ct));
            return response;
        }

        return null;
    }

    private async Task<DateOnly> ResolveTargetYearAsync(DateOnly candidate, bool hasExplicitYear, DateOnly today, CancellationToken ct)
    {
        if (hasExplicitYear || candidate >= today)
            return candidate;

        var nextYear = TryBuildDate(candidate.Year + 1, candidate.Month, candidate.Day);
        if (!nextYear.HasValue)
            return candidate;

        // If the admin already entered next year's date, prefer next year; if only this year's exists, keep this year; otherwise upcoming next year.
        if (await _dbContext.ClinicClosedDays.AsNoTracking().AnyAsync(c => c.ClosedDate == nextYear.Value, ct))
            return nextYear.Value;
        if (await _dbContext.ClinicClosedDays.AsNoTracking().AnyAsync(c => c.ClosedDate == candidate, ct))
            return candidate;
        return nextYear.Value;
    }

    private static DateOnly? TryExtractSolarDate(string plain, DateOnly today, bool isSolarNewYear, out bool hasExplicitYear)
    {
        hasExplicitYear = false;

        var spoken = SpokenDateRegex.Match(plain);
        if (spoken.Success)
        {
            var day = int.Parse(spoken.Groups[1].Value, CultureInfo.InvariantCulture);
            var month = int.Parse(spoken.Groups[2].Value, CultureInfo.InvariantCulture);
            hasExplicitYear = spoken.Groups[3].Success;
            var year = hasExplicitYear ? int.Parse(spoken.Groups[3].Value, CultureInfo.InvariantCulture) : today.Year;
            return TryBuildDate(year, month, day);
        }

        var numeric = NumericDateRegex.Match(plain);
        if (numeric.Success)
        {
            var day = int.Parse(numeric.Groups[1].Value, CultureInfo.InvariantCulture);
            var month = int.Parse(numeric.Groups[2].Value, CultureInfo.InvariantCulture);
            hasExplicitYear = numeric.Groups[3].Success;
            var year = hasExplicitYear ? int.Parse(numeric.Groups[3].Value, CultureInfo.InvariantCulture) : today.Year;
            return TryBuildDate(year, month, day);
        }

        if (isSolarNewYear) return new DateOnly(today.Year, 1, 1);
        if (Regex.IsMatch(plain, @"\bgiai phong mien nam\b", RegexOptions.CultureInvariant)) return new DateOnly(today.Year, 4, 30);
        if (Regex.IsMatch(plain, @"\bquoc te lao dong\b", RegexOptions.CultureInvariant)) return new DateOnly(today.Year, 5, 1);
        if (Regex.IsMatch(plain, @"\bquoc khanh\b", RegexOptions.CultureInvariant)) return new DateOnly(today.Year, 9, 2);

        if (Regex.IsMatch(plain, @"\bhom nay\b", RegexOptions.CultureInvariant)) { hasExplicitYear = true; return today; }
        if (Regex.IsMatch(plain, @"\b(?:ngay kia|ngay mot)\b", RegexOptions.CultureInvariant)) { hasExplicitYear = true; return today.AddDays(2); }
        if (Regex.IsMatch(plain, @"\b(?:ngay mai|mai)\b", RegexOptions.CultureInvariant)) { hasExplicitYear = true; return today.AddDays(1); }

        return null;
    }

    private static DateOnly? TryBuildDate(int year, int month, int day)
    {
        if (year is < 2000 or > 2100 || month is < 1 or > 12 || day is < 1 or > 31)
            return null;
        return day <= DateTime.DaysInMonth(year, month) ? new DateOnly(year, month, day) : null;
    }

    private string DescribeRegularDaySchedule(DateOnly date, string openingHours)
    {
        if (_dbContext.OperatingHours.IsTwentyFourSeven)
            return "24/7";
        return date.DayOfWeek == DayOfWeek.Saturday
            ? "buổi sáng Thứ 7 (08:00–11:30)"
            : "giờ hành chính Thứ 2 – Thứ 6 (08:00–17:00)";
    }
}
