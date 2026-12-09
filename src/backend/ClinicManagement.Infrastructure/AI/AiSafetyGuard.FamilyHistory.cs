using System.Text.RegularExpressions;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// "Bố tôi mất vì nhồi máu cơ tim, tôi lo bị di truyền" names an emergency disease but reports nothing happening now:
/// it is a screening question, answered with a booking suggestion rather than the emergency block.
/// </summary>
public sealed partial class AiSafetyGuard
{
    internal const string FamilyHistoryRisk = "family_history_risk";

    private const string Relative = "(?:bố|ba|cha|mẹ|má|ông|bà|ông nội|bà nội|ông ngoại|bà ngoại|anh|chị|em|anh trai|chị gái|em gái|em trai|cô|chú|dì|cậu|bác|người thân|người nhà|họ hàng|gia đình|dòng họ|bên nội|bên ngoại|nhà)";

    private static readonly Regex FamilyEvent = Compile(
        $"{Start}{Relative}(?: {Token}{{0,3}}| )(?:mất|qua đời|chết|từng bị|từng mắc|có tiền sử|đã bị|đều bị|có người bị|có người mất|có người mắc|bị .{{0,30}} mất){End}");
    private static readonly Regex RiskAsk = Compile(
        $"{Start}(?:di truyền|tiền sử gia đình|gen|nguy cơ|có khả năng bị|tầm soát|khám sàng lọc|sàng lọc|kiểm tra sớm|(?:lo|sợ|e) (?:là )?(?:mình |tôi |em |con )?(?:cũng )?(?:sẽ )?(?:bị|mắc)|liệu (?:tôi|em|mình|con) (?:có|cũng)){End}");
    private static readonly Regex HappeningNow = Compile(
        $"{Start}(?:đang|vừa|vừa mới|bỗng|tự nhiên|đột nhiên|đột ngột|bây giờ|lúc này|hiện giờ|sáng nay|tối nay|hôm nay|tối qua|đêm qua|nãy giờ|ngay bây giờ){End}");
    private static readonly Regex OwnSymptom = Compile(
        $"{Start}(?:tôi|em|mình|tui|con)(?: (?:cũng|hay|thường|vẫn|hiện|có))* (?:bị|thấy|đau|nhức|khó thở|tức ngực|chóng mặt|ho|sốt|nôn|tê){End}");

    internal static bool IsFamilyHistoryQuestion(string? message)
    {
        var text = Text(message);
        if (!FamilyEvent.IsMatch(text) || !RiskAsk.IsMatch(text)) return false;
        // The relative's own story ("ngừng tim đột ngột") is history; only the other clauses can report something now.
        var clauses = Clauses(text).ToArray();
        var rest = clauses.Length == 1 ? FamilyEvent.Replace(text, " ")
            : string.Join(", ", clauses.Where(clause => !FamilyEvent.IsMatch(clause)));
        return !HappeningNow.IsMatch(rest) && !OwnSymptom.IsMatch(RiskAsk.Replace(rest, " ")) && !HasDangerCue(rest);
    }

    internal const string FamilyHistoryAnswer =
        "Bạn chưa mô tả triệu chứng nào đang xảy ra nên đây không phải tình huống cấp cứu. Tiền sử bệnh trong gia đình là thông tin quan trọng: " +
        "bạn nên đặt lịch khám để bác sĩ chuyên khoa đánh giá nguy cơ và tư vấn tầm soát phù hợp (khám sàng lọc, xét nghiệm định kỳ). " +
        "Đây là thông tin tham khảo, không thay thế chẩn đoán của bác sĩ.";
}
