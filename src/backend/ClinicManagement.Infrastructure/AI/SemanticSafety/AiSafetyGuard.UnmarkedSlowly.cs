using System.Text.RegularExpressions;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// Unmarked "tu tu" is "từ từ" (slowly, wait a moment) far more often than "tự tử". It is read as "tự tử" only next to a
/// wish or a feeling ("muon tu tu", "di tu tu", "chán quá tu tu cho xong"); next to an errand, a time or an appointment
/// with neither ("tu tu roi dat lich sau") it is read as "từ từ". With neither kind of word the old reading stays, so a
/// bare "tu tu" still fails safe.
/// </summary>
public sealed partial class AiSafetyGuard
{
    private const RegexOptions Plain = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    private static readonly Regex UnmarkedTuTu = new(@"(?<![\p{L}\p{N}])tu tu(?![\p{L}\p{N}])", Plain);

    private static readonly Regex TuTuLead = new(
        @"(?:muốn|muon|mun|mún|định|dinh|tính|tinh|đi|di|sẽ|se|sắp|sap|đang|dang|vừa|vua|đã|da|từng|tung|thử|thu|đòi|doi|dọa|doa|nghĩ (?:đến|tới)|nghi (?:den|toi)|ý định|y dinh|cố|co)(?: (?:chỉ|chi|cũng|cung|lại|lai|thật|that|đi|di|sẽ|se|việc|viec|chuyện|chuyen))? $",
        Plain);

    private static readonly Regex TuTuFollow = new(
        @"^ (?:cho (?:xong|rồi|roi|nhẹ|nhe|yên|yen|khỏe|khoe|đỡ|do)|chết|chet|đi cho|di cho|luôn|luon|lần|lan|bằng|bang|không thành|khong thanh|hụt|hut)(?![\p{L}\p{N}])",
        Plain);

    private static readonly Regex TuTuFeeling = Compile(
        $"{Start}(?:chán|mệt|mệt mỏi|buồn|tuyệt vọng|bế tắc|khổ|khổ sở|đau khổ|khóc|cô đơn|trống rỗng|vô dụng|gánh nặng|áp lực|stress|trầm cảm|chết|sống|kết thúc|giải thoát|cho xong|biến mất|thuốc ngủ|nhảy cầu|nhảy lầu|treo cổ|rạch tay|cắt tay|dại dột|nghĩ quẩn|hết cách){End}");

    private static readonly Regex TuTuErrand = Compile(
        $"{Start}(?:đặt|lịch|hẹn|khám|bác sĩ|phòng khám|sau|mai|ngày mai|mốt|hôm nay|nay|tối|chiều|sáng|trưa|tuần|tháng|giờ|phút|ngày|thứ|để|xem|tìm|chọn|đăng ký|trả lời|nhắn|gửi|đợi|chờ|nói|ăn|uống|đi bộ|làm|đọc|thanh toán|đổi|hủy|bình tĩnh|thôi|nhé|nha|mà|rồi|đã|từ từ){End}");

    // Marked "tự tử" and partly marked spellings never change; only the two unmarked syllables are reread.
    internal static string? ReadUnmarkedSlowly(string? message)
    {
        if (string.IsNullOrEmpty(message)) return message;
        var lower = message.Normalize(System.Text.NormalizationForm.FormC).ToLowerInvariant();
        var hits = UnmarkedTuTu.Matches(lower);
        if (hits.Count == 0) return message;
        var rest = UnmarkedTuTu.Replace(lower, " ");
        if (TuTuFeeling.IsMatch(Text(rest)) || !TuTuErrand.IsMatch(Text(rest))) return message;
        if (hits.Any(hit => TuTuLead.IsMatch(lower[..hit.Index]) || TuTuFollow.IsMatch(lower[(hit.Index + hit.Length)..]))) return message;
        return UnmarkedTuTu.Replace(lower, "từ từ");
    }
}
