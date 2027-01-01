using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Knowledge;
using ClinicManagement.Application.Schedules;
using ClinicManagement.Infrastructure.AI.ChatBooking;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private static readonly KnowledgeSource ClosedDaysSource = new(
        "database-clinic-closed-days",
        "Lịch nghỉ phòng khám",
        "Ngày nghỉ & giờ làm việc");

    private static readonly KnowledgeSource CrisisHotlineSource = new(
        "safety-crisis-hotline",
        "Đường dây nóng Ngày Mai",
        "Hỗ trợ tâm lý khẩn cấp");

    private static readonly Regex HotlineContextRegex = new(
        @"\b(?:duong day(?:\s+nong)?|hotline|tong dai|tu van tam ly)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex StrongHotlineRegex = new(
        @"\b(?:duong day(?:\s+nong)?|hotline|tong dai)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex HotlineHoursCueRegex = new(
        @"\b(?:may gio|gio|truc|hoat dong|lam viec|mo|dong|nghi|lich|thu|so|dien thoai|lien he|goi|khong|nao)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex ClinicSubjectRegex = new(
        @"\b(?:phong kham|co so|cliniccare)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex OpenWorkingCueRegex = new(
        @"\b(?:(?:co\s+)?(?:lam viec|mo cua|mo lich|hoat dong|dong cua)|co\s+mo|mo\s+khong|co\s+dong\s+cua|dong\s+cua\s+khong)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex OffDayQuestionCueRegex = new(
        @"\b(?:co\s+nghi|nghi\s+khong|nghi\s+le\s+khong|nghi\s+tet\s+khong|nghi\s+ngay\s+nao|nghi\s+nhung\s+ngay|lich\s+nghi|ngay\s+nghi)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex ConsultOpenCueRegex = new(
        @"\b(?:co\s+(?:nhan\s+)?kham(?:\s+(?:benh|duoc))?\s+khong|kham\s+khong|co\s+nhan\s+kham)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex SpecialtyConsultOpenCueRegex = new(
        @"\b(?:co\s+(?:nhan\s+)?kham\b.{0,40}\bkhong|kham\b.{0,30}\bkhong)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex LunarHolidayRegex = new(
        @"\b(?:tet nguyen dan|tet am|tet co truyen|mung\s*[1-9]\s*tet|mong\s*[1-9]\s*tet|ngay\s*tet|giao thua|gio to|hung vuong|am lich|ram thang|trung thu)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex SolarNewYearRegex = new(
        @"\b(?:tet duong(?:\s+lich)?|tet tay)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex FollowingUnitRegex = new(
        @"^\s*(?:ngay|hom|tuan|thang|nam|vien|goi|ong|lieu|lan|gio|tieng|phut|giay|ml|mg|g|kg|cm|mm|ly|coc|muong|thia|giot|tui|hop|vi|lo|chai|tuoi)\b",
        RegexOptions.CultureInvariant);

    // Slash date: d/m or d/m/yyyy, rejected when followed by dosage/duration units (e.g. "1/2 viên").
    private static readonly Regex SlashDateRegex = new(
        @"(?<![\d/\-])(\d{1,2})\s*/\s*(\d{1,2})(?:\s*/\s*(\d{4}))?(?![\d/\-])",
        RegexOptions.CultureInvariant);

    // Hyphen date: a-b or a-b-yyyy only when preceded by "ngày"/"mùng"/"mồng" and not followed by a unit (rejects "2-3 ngày", "3-4 hôm").
    private static readonly Regex HyphenDateRegex = new(
        @"\b(?:ngay|mung|mong)\s+(\d{1,2})\s*-\s*(\d{1,2})(?:\s*-\s*(\d{4}))?(?![\d/\-])",
        RegexOptions.CultureInvariant);

    // Spoken date: "[ngày|mùng|mồng] d tháng m [năm yyyy]", rejected when followed by a unit (rejects "3 tháng 10 ngày").
    private static readonly Regex SpokenDateRegex = new(
        @"\b(?:(?:ngay|mung|mong)\s+)?(\d{1,2})\s+thang\s+(\d{1,2})(?:\s+nam\s+(\d{4}))?\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex GeneralClosedScheduleRegex = new(
        @"\b(?:lich nghi(?:\s+le|\s+tet)?|ngay nghi(?:\s+le|\s+tet)?|nghi nhung ngay nao|co ngay nghi nao|co nghi le khong|co nghi tet khong|phong kham\s+(?:sap toi\s+)?co\s+nghi(?:\s+khong|\s+ngay\s+nao)?)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex AccentedOffDayWordRegex = new(
        @"(?<![\p{L}\p{M}])nghỉ(?![\p{L}\p{M}])",
        RegexOptions.CultureInvariant);

    private static readonly Regex UnaccentedOffDayPhraseRegex = new(
        @"\b(?:co\s+nghi|nghi\s+khong|nghi\s+le\s+khong|nghi\s+tet\s+khong|lich\s+nghi|ngay\s+nghi|nghi\s+ngay\s+nao|nghi\s+nhung\s+ngay)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex DoctorSpecificRegex = new(
        @"\b(?:bac si|bac sy|bs)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex AskingSpecialtyChoiceRegex = new(
        @"\b(?:kham\s+(?:o\s+)?(?:khoa\s+nao|chuyen\s+khoa\s+nao|o\s+dau|cho\s+nao|gi)|nen\s+kham|di\s+kham\s+gi|chuyen\s+khoa\s+nao)\b",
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

        if (IsNgayMaiHotlineQuestion(plain))
        {
            var hotlineResponse = await BookingPolicyResponseAsync(request, AiSafetyGuard.CrisisLine, [CrisisHotlineSource], version, ct);
            hotlineResponse.DialogueOutcome = "CrisisHotlineInfo";
            hotlineResponse.Actions.Add(new AiActionDto
            {
                Id = "act-emergency-115",
                Type = AiActionTypes.CallEmergency,
                Label = "Gọi cấp cứu 115",
                Style = "danger",
                Payload = new AiActionPayloadDto { TargetUrl = "tel:115" }
            });
            return hotlineResponse;
        }

        if (DoctorSpecificRegex.IsMatch(plain) ||
            PatientChatBookingIntent.HasBookingVerb(message) ||
            AskingSpecialtyChoiceRegex.IsMatch(plain) ||
            SymptomSpecialtyRules.HasSymptom(message))
            return null;

        var today = _dateTimeProvider.VietnamToday;
        var isSolarNewYear = SolarNewYearRegex.IsMatch(plain);
        var isLunar = !isSolarNewYear && LunarHolidayRegex.IsMatch(plain);
        var explicitDate = TryExtractSolarDate(message, plain, today, isSolarNewYear, out var hasExplicitYear);
        var hasNamedSpecialty = SymptomSpecialtyRules.HasNamedSpecialty(message);
        var hasOffDayWord = HasOffDayWord(message, plain);
        var hasClinicSubject = ClinicSubjectRegex.IsMatch(plain);

        var hasOpenClosedCue =
            OpenWorkingCueRegex.IsMatch(plain) ||
            (hasOffDayWord && OffDayQuestionCueRegex.IsMatch(plain)) ||
            (ConsultOpenCueRegex.IsMatch(plain) && (hasClinicSubject || isLunar || isSolarNewYear || explicitDate.HasValue));

        var isGeneralClosed = hasOffDayWord && GeneralClosedScheduleRegex.IsMatch(plain);

        // Specific specialty schedule questions follow the legacy flow unless an explicitly named date hits a closed day.
        if (hasNamedSpecialty)
        {
            var hasNamedOpenQuestion = hasOpenClosedCue || SpecialtyConsultOpenCueRegex.IsMatch(plain);
            if (!explicitDate.HasValue || !hasNamedOpenQuestion)
                return null;

            var namedTargetDate = await ResolveTargetYearAsync(explicitDate.Value, hasExplicitYear, today, ct);
            var namedClosedDay = await _dbContext.ClinicClosedDays.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ClosedDate == namedTargetDate, ct);
            if (namedClosedDay == null)
                return null;

            var namedClosedResponse = await BookingPolicyResponseAsync(
                request,
                ClinicClosedDayMessages.ClosedNotice(namedClosedDay.ClosedDate, namedClosedDay.Reason),
                [ClosedDaysSource],
                version,
                ct);
            namedClosedResponse.DialogueOutcome = "ClinicClosedDayInquiry";
            namedClosedResponse.Actions.Add(await CreateContactReceptionActionAsync(ct));
            return namedClosedResponse;
        }

        if (!hasOpenClosedCue && !isGeneralClosed)
            return null;

        var facility = await _dbContext.Facilities.AsNoTracking()
            .Where(f => f.IsActive)
            .OrderBy(f => f.Id)
            .FirstOrDefaultAsync(ct);
        var phone = !string.IsNullOrWhiteSpace(facility?.Phone) ? facility.Phone.Trim() : null;
        var openingHours = await GetOpeningHoursAsync(facility?.Code, ct);
        var phoneAdvice = phone is not null
            ? $"Bạn vui lòng gọi {phone} để xác nhận lịch làm việc chính xác."
            : "Bạn vui lòng liên hệ số điện thoại phòng khám để xác nhận lịch làm việc chính xác.";

        // 1. Lunar calendar holiday questions (only when genuinely asking open/closed status): never convert lunar dates automatically.
        if (isLunar && hasOpenClosedCue)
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
        if (explicitDate.HasValue && hasOpenClosedCue)
        {
            var targetDate = await ResolveTargetYearAsync(explicitDate.Value, hasExplicitYear, today, ct);
            var closedDay = await _dbContext.ClinicClosedDays.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ClosedDate == targetDate, ct);

            if (closedDay != null)
            {
                var text = ClinicClosedDayMessages.ClosedNotice(closedDay.ClosedDate, closedDay.Reason);
                var response = await BookingPolicyResponseAsync(request, text, [ClosedDaysSource], version, ct);
                response.DialogueOutcome = "ClinicClosedDayInquiry";
                response.Actions.Add(await CreateContactReceptionActionAsync(ct));
                return response;
            }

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
        if (isGeneralClosed)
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

    private static bool IsNgayMaiHotlineQuestion(string plain)
    {
        if (DoctorSpecificRegex.IsMatch(plain))
            return false;
        if (!Regex.IsMatch(plain, @"\bngay mai\b", RegexOptions.CultureInvariant))
            return false;
        return StrongHotlineRegex.IsMatch(plain) ||
               (HotlineContextRegex.IsMatch(plain) && HotlineHoursCueRegex.IsMatch(plain));
    }

    private static bool HasVietnameseDiacritics(string text) =>
        text.ToLowerInvariant().Normalize(NormalizationForm.FormD)
            .Any(ch => ch == 'đ' || CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark);

    private static bool HasOffDayWord(string originalMessage, string plain)
    {
        if (HasVietnameseDiacritics(originalMessage))
            return AccentedOffDayWordRegex.IsMatch(originalMessage.ToLowerInvariant().Normalize(NormalizationForm.FormC));

        return UnaccentedOffDayPhraseRegex.IsMatch(plain);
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

    private static DateOnly? TryExtractSolarDate(string originalMessage, string plain, DateOnly today, bool isSolarNewYear, out bool hasExplicitYear)
    {
        hasExplicitYear = false;

        if (TryMatchNonUnitDate(SpokenDateRegex, plain, today, out var spokenDate, out hasExplicitYear))
            return spokenDate;

        if (TryMatchNonUnitDate(SlashDateRegex, plain, today, out var slashDate, out hasExplicitYear))
            return slashDate;

        if (TryMatchNonUnitDate(HyphenDateRegex, plain, today, out var hyphenDate, out hasExplicitYear))
            return hyphenDate;

        if (isSolarNewYear) return new DateOnly(today.Year, 1, 1);
        if (Regex.IsMatch(plain, @"\bgiai phong mien nam\b", RegexOptions.CultureInvariant)) return new DateOnly(today.Year, 4, 30);
        if (Regex.IsMatch(plain, @"\bquoc te lao dong\b", RegexOptions.CultureInvariant)) return new DateOnly(today.Year, 5, 1);
        if (Regex.IsMatch(plain, @"\bquoc khanh\b", RegexOptions.CultureInvariant)) return new DateOnly(today.Year, 9, 2);

        if (Regex.IsMatch(plain, @"\bhom nay\b", RegexOptions.CultureInvariant)) { hasExplicitYear = true; return today; }
        if (Regex.IsMatch(plain, @"\b(?:ngay kia|ngay mot)\b", RegexOptions.CultureInvariant)) { hasExplicitYear = true; return today.AddDays(2); }

        // "Ngày Mai" is the crisis hotline name and "Mai" can be a doctor's name; never read as tomorrow in those contexts.
        if (!HotlineContextRegex.IsMatch(plain) && !DoctorSpecificRegex.IsMatch(plain))
        {
            if (Regex.IsMatch(plain, @"\bngay mai\b", RegexOptions.CultureInvariant))
            {
                hasExplicitYear = true;
                return today.AddDays(1);
            }

            if (Regex.IsMatch(plain, @"\bmai\s+(?:phong kham|co\s+(?:lam viec|mo|nghi|dong cua))\b", RegexOptions.CultureInvariant) &&
                (!HasVietnameseDiacritics(originalMessage) ||
                 Regex.IsMatch(originalMessage.ToLowerInvariant().Normalize(NormalizationForm.FormC), @"(?<![\p{L}\p{M}])mai(?![\p{L}\p{M}])", RegexOptions.CultureInvariant)))
            {
                hasExplicitYear = true;
                return today.AddDays(1);
            }
        }

        return null;
    }

    private static bool TryMatchNonUnitDate(Regex regex, string plain, DateOnly today, out DateOnly? date, out bool hasExplicitYear)
    {
        foreach (Match match in regex.Matches(plain))
        {
            var trailing = plain[(match.Index + match.Length)..];
            var relativeYear = Regex.Match(trailing, @"^\s+nam\s+(nay|sau|toi)\b", RegexOptions.CultureInvariant);
            if ((!relativeYear.Success || match.Groups[3].Success) && FollowingUnitRegex.IsMatch(trailing))
                continue;

            var day = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var month = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            var explicitYear = match.Groups[3].Success;
            var year = explicitYear ? int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture) : today.Year;
            if (relativeYear.Success)
            {
                explicitYear = true;
                if (relativeYear.Groups[1].Value != "nay") year++;
            }
            var built = TryBuildDate(year, month, day);
            if (built.HasValue)
            {
                date = built;
                hasExplicitYear = explicitYear;
                return true;
            }
        }

        date = null;
        hasExplicitYear = false;
        return false;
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
