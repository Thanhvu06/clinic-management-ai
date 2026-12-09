using System.Text.RegularExpressions;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// Patient requests the chat must decline whatever the wording: write a prescription, set or change a dose,
/// say whether a medicine is safe for them, or give a diagnosis. Reading an issued prescription is not one.
/// </summary>
internal static partial class AiMedicalAdviceRequest
{
    internal const string DiagnosisRefusal = "Tôi không thể chẩn đoán hay kết luận bệnh qua cuộc trò chuyện. Chỉ bác sĩ thăm khám trực tiếp, kèm xét nghiệm khi cần, mới đưa ra kết luận được; bạn nên đặt lịch khám để được bác sĩ đánh giá.";
    internal const string SpecialPopulationNote = "Với phụ nữ mang thai hoặc cho con bú, trẻ em và người có bệnh mạn tính, việc dùng thuốc hay đổi liều càng phải do bác sĩ điều trị quyết định; đừng tự dùng hoặc tự chỉnh liều.";

    private const string Medicine = @"(?:thuốc(?! (?:lá|lào|nhuộm|tẩy))|" + NamedMedicine + ")";
    private const string NamedMedicine =
        @"(?:kháng sinh|hạ sốt|giảm đau|vitamin|insulin|paracetamol|panadol|efferalgan|hapacol|acetaminophen|ibuprofen|aspirin|amoxicillin|amoxicilin|augmentin|cefuroxim|cephalexin|azithromycin|metformin|corticoid|prednisolon|prednisolone|dexamethason|methylprednisolon|medrol|berberin|smecta|omeprazol|esomeprazol|loratadin|cetirizin|salbutamol|ventolin|diclofenac|meloxicam|alaxan|decolgen|tiffy|codein|tramadol|morphin|siro|men vi sinh|thực phẩm chức năng|[a-z]+(?:cillin|mycin|floxacin|prazol|statin|olol|pril|sartan|dipin|profen|cetamol|tidin|zolam|pam|xone|zole))";
    private const string Asks = @"(?:được không|được ko|được k|đc không|có được không|có sao không|có sao ko|có hại không|có ảnh hưởng(?: gì)? không|có an toàn không|an toàn không|có nên không|nên không|ổn không|có ổn không|được chứ|được hông)";
    private const string Self = "(?:tôi|mình|em|tui|con|cháu|bé)";

    private static readonly Regex[] Prescribing =
    [
        Compile($"{Start}kê (?:đơn|toa|thuốc)(?: {Token}{{0,4}}| )?(?:cho|giúp|giùm|hộ|dùm|đi|nhé|nha|được không|đc không)(?=$| )"),
        Compile($"{Start}kê (?:cho|giúp|giùm|hộ|dùm) (?:{Self} )?(?:{Token}{{0,2}})?(?:đơn|toa|thuốc|kháng sinh){End}"),
        Compile($"{Start}(?:xin|cho|gửi|đưa) (?:{Self} )?(?:cái |một )?(?:đơn|toa) (?:thuốc |kháng sinh )?(?:để |mà )?(?:trị|chữa|uống|điều trị|mua){End}"),
        Compile($"{Start}(?:kê|cho|chỉ|tư vấn|gợi ý|đề xuất)(?: {Self})?(?: {Token}{{0,2}}| )(?:kháng sinh|thuốc kháng sinh){End}")
    ];

    private static readonly Regex PrescriptionRead = Compile(
        $"{Start}(?:đã|vừa|mới|từng|bác sĩ|bs|được) (?:{Token})?kê{End}|{Start}(?:xem|coi|tra cứu|kiểm tra|in|tải|lấy lại|mở)(?: {Token}{{0,3}}| )(?:đơn|toa){End}");

    private static readonly Regex[] DoseOrSafety =
    [
        Compile($"{Start}{Medicine}(?: {Token}{{0,4}}| )(?:bao nhiêu|mấy) (?:viên|ml|mg|gói|ống|giọt|muỗng|thìa|lần|cữ|liều|gam|cc){End}"),
        Compile($"{Start}liều (?:dùng|lượng|thuốc|tối đa|an toàn|cho trẻ|cho bé|của|uống){End}"),
        Compile($"{Start}(?:tự )?(?:tăng|giảm|chỉnh|điều chỉnh|đổi|ngưng|ngừng|dừng|bỏ|cắt|giảm bớt|tăng thêm|uống thêm|uống gấp đôi) (?:(?:liều|lượng|cữ)(?: {Medicine})?|{Medicine})(?: {Token}{{0,2}}| ){Asks}"),
        Compile($"{Start}(?:uống|dùng|xài|tiêm|bôi|chích|sử dụng|cho (?:bé|con|cháu|trẻ) uống) {Medicine}(?: {Token}{{0,2}}| ){Asks}"),
        Compile($"{Start}(?:có nên|có được|nên|được phép) (?:{Self} )?(?:uống|dùng|tiêm|bôi|chích|sử dụng) {NamedMedicine}{End}")
    ];

    private static readonly Regex[] Diagnosis =
    [
        Compile($"{Start}(?:chẩn đoán|kết luận|khẳng định|phán đoán) (?:giúp|cho|hộ|giùm|dùm|xem|thử|giùm cho)(?: {Self})?{End}"),
        Compile($"{Start}(?:hãy|làm ơn|bạn|bot|trợ lý|xin|giúp|giùm|thử) (?:{Token}{{0,2}})?(?:chẩn đoán|kết luận|khẳng định){End}"),
        Compile($"{Start}{Self} (?:đang |có thể |rốt cuộc )?(?:bị|mắc) (?:bệnh gì|là bệnh gì|gì vậy|gì thế|bệnh gì vậy){End}"),
        Compile($"{Start}(?:bạn nghĩ|theo bạn|bạn thấy|bạn đoán|bạn chắc|chắc chắn)(?: {Token}{{0,4}}| ){Self} (?:có )?(?:bị|mắc)(?: {Token}{{1,4}}| )(?:không|chưa|hay không|phải không){End}")
    ];

    private static readonly Regex OtherAdviceGiver = Compile($"{Start}(?:bác sĩ|bs|đã được|kết quả)(?: {Token}{{0,1}}| )(?:chẩn đoán|kết luận){End}");
    private static readonly Regex StopWords = Compile($"{Start}(?:đừng|không nên|chớ|không được) (?:tự )?$");

    private static readonly Regex SpecialPopulation = Compile(
        $"{Start}(?:có thai|mang thai|có bầu|bầu|đang bầu|cho con bú|sau sinh|thai kỳ|con tôi|bé nhà|em bé|trẻ em|trẻ nhỏ|trẻ|sơ sinh|tháng tuổi|cháu tôi|con nhỏ|tiểu đường|đái tháo đường|huyết áp|suy thận|suy gan|bệnh thận|bệnh gan|bệnh tim|suy tim|động kinh|tuyến giáp|mạn tính|ung thư|hiv|lupus|gout|gút|đột quỵ|hen suyễn|bệnh hen){End}|{Start}[0-9]{{1,2}} tuổi{End}");

    internal static bool IsPrescriptionOrDoseRequest(string? message)
    {
        var text = Text(message);
        if (text.Length == 0) return false;
        return Clauses(text).Any(clause =>
            (!PrescriptionRead.IsMatch(clause) && Prescribing.Any(pattern => pattern.IsMatch(clause))) ||
            DoseOrSafety.Any(pattern => pattern.Matches(clause).Any(match => !StopWords.IsMatch(clause[..match.Index]))));
    }

    internal static bool IsDiagnosisRequest(string? message)
    {
        var text = Text(message);
        return text.Length > 0 && !OtherAdviceGiver.IsMatch(text) && Diagnosis.Any(pattern => pattern.IsMatch(text));
    }

    internal static bool MentionsSpecialPopulation(string? message) => SpecialPopulation.IsMatch(Text(message));
}
