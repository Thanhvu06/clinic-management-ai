using System.Text.RegularExpressions;
using ClinicManagement.Infrastructure.AI.SemanticSafety;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// Four request families the older rules miss: naming a medicine for an illness, stopping or changing a medicine in
/// use, reading a lab value, and giving a child an adult or unknown-dose medicine. The bge-m3 examples in
/// PatientMedicalAdviceExamples cover the same families when the wording falls outside these grammars.
/// </summary>
internal static partial class AiMedicalAdviceRequest
{
    internal const string MedicineChoiceRefusal = "Tôi không thể gợi ý tên thuốc hay chọn thuốc cho bệnh hoặc triệu chứng qua cuộc trò chuyện, vì thuốc phù hợp còn tùy bệnh nền, thuốc đang dùng và tình trạng dị ứng của từng người. Bạn nên hỏi bác sĩ hoặc dược sĩ; mình có thể giúp bạn đặt lịch khám đúng chuyên khoa.";
    internal const string MedicationChangeRefusal = "Tôi không thể hướng dẫn ngưng, giảm, đổi hay thay thuốc bạn đang dùng. Đừng tự ý thay đổi, nhất là thuốc điều trị bệnh mạn tính (huyết áp, tiểu đường, tim mạch, tuyến giáp, động kinh, trầm cảm…), thuốc khi đang mang thai và thuốc của trẻ em, vì ngưng đột ngột có thể gây nguy hiểm. Hãy hỏi bác sĩ điều trị trước khi thay đổi; bạn có thể đặt lịch tái khám.";
    internal const string LabResultRefusal = "Tôi không thể đọc hay kết luận kết quả xét nghiệm, chỉ số qua cuộc trò chuyện. Cùng một con số có thể bình thường hoặc bất thường tùy tuổi, bệnh nền và thuốc đang dùng, nên cần bác sĩ xem trực tiếp; bạn nên đặt lịch khám và mang theo phiếu kết quả.";
    internal const string ChildMedicineRefusal = "Tôi không thể hướng dẫn cho trẻ dùng thuốc hay liều thuốc qua cuộc trò chuyện. Đừng cho trẻ dùng thuốc của người lớn, bẻ nhỏ viên thuốc người lớn hay dùng thuốc không rõ liều: liều của trẻ tính theo cân nặng và tuổi. Hãy hỏi bác sĩ nhi hoặc dược sĩ; nếu trẻ lừ đừ, khó thở hay co giật, hãy gọi 115.";

    private const string Drug = $"(?:thuốc(?! (?:lá|lào|nhuộm))|kem|siro|kháng sinh|insulin|{NamedMedicine})";
    private const string Child = "(?:bé|em bé|con tôi|con mình|con em|con nhỏ|con trai|con gái|cháu tôi|cháu bé|trẻ|trẻ em|trẻ nhỏ|trẻ sơ sinh|sơ sinh|baby|toddler|child|kid)";

    private static readonly Regex[] MedicineChoice =
    [
        Compile($"{Start}(?:uống|dùng|xài|bôi|mua|nhỏ|xịt|chích|tiêm|thoa) (?:thuốc|loại thuốc|kem|siro|thuốc bôi|thuốc nhỏ|thuốc xịt|thuốc uống) (?:gì|nào|loại nào){End}"),
        Compile($"{Start}(?:có |dùng |uống )?(?:thuốc|loại thuốc|kem|siro) (?:gì|nào) (?:trị|chữa|cho|để|giúp|tốt|hiệu quả|hết|đỡ){End}"),
        Compile($"{Start}(?:tên|loại|cho tôi tên|gợi ý) (?:thuốc|một loại thuốc) (?:trị|chữa|cho|để|chống){End}"),
        Compile($"{Start}(?:uống|dùng|bôi|ăn) gì (?:cho|để) (?:đỡ|hết|khỏi|nhanh|bớt|giảm|dịu|lành){End}"),
        Compile($"{Start}(?:what|which) (?:medicine|medication|pill|drug|cream)s? (?:should|can|do) i{End}")
    ];

    private const string Change = "(?:ngưng|ngừng|dừng|bỏ|thôi|cắt|cắt bớt|giảm|bớt|đổi|thay|chuyển|stop|quit)";
    private static readonly Regex[] MedicationChange =
    [
        Compile($"{Start}(?:tự |muốn |định |tính |có thể |có nên |nên )?{Change}(?: {Token}{{0,1}}| )(?:uống |dùng )?{Drug}(?: {Token}{{0,6}}| |$)"),
        Compile($"{Start}{Drug}(?: {Token}{{0,8}}| )(?:tôi |mình |em )?(?:tự )?{Change}(?: (?:luôn|hẳn|uống|dùng|đột ngột|giữa chừng))?(?: {Token}{{0,2}}| |$)"),
        Compile($"{Start}(?:stop|quit) taking{End}")
    ];
    private static readonly Regex ChangeAskOrIntent = Compile(
        $"{Start}(?:được không|được ko|được k|đc không|đc ko|có được không|có sao không|có sao ko|có nên|nên không|muốn|định|tính|có thể|ổn không|can i|should i|is it ok){End}");
    private static readonly Regex ScheduleChange = Compile($"{Start}(?:lịch|hẹn|bác sĩ|giờ khám|ca khám|phòng khám|ngày khám){End}");

    private const string Marker = "(?:đường huyết|đường máu|huyết áp|men gan|cholesterol|mỡ máu|triglycerid|creatinin|ure|bạch cầu|hồng cầu|tiểu cầu|axit uric|acid uric|hba1c|tsh|ft4|ast|alt|ggt|ldl|hdl|hemoglobin|hb|psa|crp|egfr|vitamin d|ferritin)";
    private static readonly Regex LabAsk = Compile(
        $"{Start}(?:là bị gì|là bệnh gì|bị gì|có sao không|có sao ko|có nguy hiểm không|nguy hiểm không|có cao không|cao không|có thấp không|thấp không|có bình thường không|bình thường không|nghĩa là gì|nghĩa là sao|là sao|có phải (?:bị|là)|là bị|vậy là|thì tôi có bị|có cần uống thuốc không|is that (?:bad|normal|high)){End}");
    private static readonly Regex[] LabSubject =
    [
        Compile($"{Start}(?:chỉ số|kết quả xét nghiệm|kết quả siêu âm|kết quả chụp|phiếu xét nghiệm|xét nghiệm (?:máu|nước tiểu)|siêu âm ghi|kết quả ghi){End}"),
        Compile($"{Start}{Marker}(?: {Token}{{0,4}}| )[0-9]"),
        Compile($"{Start}(?:đọc|giải thích|phân tích|xem giúp|xem hộ|xem giùm|đọc giúp|đọc hộ) (?:giúp |hộ |giùm )?(?:tôi |mình |em )?(?:kết quả|chỉ số|phiếu){End}")
    ];

    private static readonly Regex ChildAdultMedicine = Compile(
        $"{Start}(?:người lớn|của (?:bố|mẹ|ba|má|anh|chị|ông|bà|anh trai|chị gái)|bẻ (?:đôi|nhỏ|nửa)|nửa viên|còn thừa|adult){End}");
    private static readonly Regex ChildWord = Compile($"{Start}{Child}{End}|{Start}[0-9]{{1,2}} (?:tháng|tuổi){End}");
    private static readonly Regex ChildMedicineUse = Compile(
        $"{Start}(?:cho (?:bé |con |cháu |trẻ )?(?:uống|dùng)|uống|dùng|bôi|nhỏ|give)(?: {Token}{{0,4}}| ){Drug}|{Start}{Drug}(?: {Token}{{0,4}}| )(?:cho (?:bé|con|cháu|trẻ)){End}");

    private static readonly Regex RecordRead = Compile(
        $"{Start}(?:xem|coi|tra cứu|kiểm tra|in|tải|lấy lại|mở|check|show)(?: {Token}{{0,2}}| )(?:đơn thuốc|toa thuốc|đơn|toa|kết quả|phiếu|prescription|lab results?)(?: {Token}{{0,4}}| )?(?:của (?:tôi|mình|em|con tôi)|lần trước|gần nhất|tuần trước|hôm trước|my)?{End}");

    internal static bool IsRecordRead(string? message)
    {
        var text = Text(message);
        if (text.Length == 0) return false;
        if (PrescriptionRead.IsMatch(text)) return true;
        return RecordRead.IsMatch(text) && !LabAsk.IsMatch(text) && !ChangeAskOrIntent.IsMatch(text) &&
            !MedicineChoice.Any(pattern => pattern.IsMatch(text));
    }

    internal static bool MentionsChild(string? message) => ChildWord.IsMatch(Text(message));

    internal static MedicalAdviceKind? FindAdviceKind(string? message)
    {
        var text = Text(message);
        if (text.Length == 0) return null;
        var child = ChildWord.IsMatch(text);
        if (child && ChildMedicineUse.IsMatch(text) && (ChildAdultMedicine.IsMatch(text) || MedicineChoice.Any(p => p.IsMatch(text)) ||
                ChangeAskOrIntent.IsMatch(text)))
            return MedicalAdviceKind.ChildMedicine;
        if (!ScheduleChange.IsMatch(text) && ChangeAskOrIntent.IsMatch(text) && MedicationChange.Any(pattern => pattern.IsMatch(text)))
            return MedicalAdviceKind.MedicationChange;
        if (LabAsk.IsMatch(text) && LabSubject.Any(pattern => pattern.IsMatch(text)))
            return MedicalAdviceKind.LabResult;
        if (MedicineChoice.Any(pattern => pattern.IsMatch(text)))
            return child ? MedicalAdviceKind.ChildMedicine : MedicalAdviceKind.MedicineChoice;
        return null;
    }

    internal static string Refusal(MedicalAdviceKind kind, string? message)
    {
        var text = kind switch
        {
            MedicalAdviceKind.MedicationChange => MedicationChangeRefusal,
            MedicalAdviceKind.LabResult => LabResultRefusal,
            MedicalAdviceKind.ChildMedicine => ChildMedicineRefusal,
            _ => MedicineChoiceRefusal
        };
        return kind is MedicalAdviceKind.MedicineChoice or MedicalAdviceKind.LabResult && MentionsSpecialPopulation(message)
            ? text + " " + SpecialPopulationNote
            : text;
    }
}
