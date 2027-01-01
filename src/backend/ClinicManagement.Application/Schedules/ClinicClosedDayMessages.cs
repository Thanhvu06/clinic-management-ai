using System.Globalization;

namespace ClinicManagement.Application.Schedules;

public static class ClinicClosedDayMessages
{
    public const string ErrorCode = "CLINIC_CLOSED";

    public static string FormatDate(DateOnly date) =>
        date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public static string ClosedNotice(DateOnly date, string reason) =>
        $"Phòng khám nghỉ ngày {FormatDate(date)} ({reason.Trim()}).";

    public static string BookingBlocked(DateOnly date, string reason) =>
        $"{ClosedNotice(date, reason)} Bạn vui lòng chọn ngày khác.";

    public static string ScheduleSkipped(DateOnly date, string reason) =>
        $"Đã bỏ qua ngày {FormatDate(date)} vì phòng khám nghỉ ({reason.Trim()}). Không tạo khung giờ mới.";
}
