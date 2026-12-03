using System.Text.RegularExpressions;
using ClinicManagement.Infrastructure.AI.Knowledge;

namespace ClinicManagement.Infrastructure.AI.FollowUp;

/// <summary>Topics a patient may ask about that the clinic assistant does not cover at all.</summary>
internal static class PatientChatScope
{
    private static readonly Regex OffTopic = new(
        @"\b(?:thoi tiet|du bao thoi tiet|nhiet do ngoai troi|troi mua|bao lu|bitcoin|tien ao|tien dien tu|crypto|co phieu|chung khoan|gia vang|ty gia|ti gia|xo so|ve so|bong da|world cup|vo dich|tran dau|ca si|bai hat|phim|tieu thuyet|nau an|nau mon|cong thuc nau|du lich|khach san|ve may bay|lap trinh|python|javascript|giai toan|phuong trinh|tin tuc|thoi su|chinh tri|bau cu|choi game|tro choi dien tu|lam tho|dich sang tieng)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Phrasings the intent classifier misses ("làm việc tới mấy giờ", "nghỉ trưa") would otherwise reach the
    // documents, which do not hold the hours; the hours must come from the same source as the site footer.
    private static readonly Regex OpeningHours = new(
        @"\b(?:lam viec|mo cua|dong cua|tiep nhan benh nhan|nhan benh)\b.{0,20}\b(?:may gio|luc may gio|gio nao|den khi nao|toi khi nao)\b|\b(?:may gio|gio nao)\b.{0,20}\b(?:mo cua|dong cua|nghi trua|het gio lam)\b|\bnghi trua\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex OtherSubject = new(@"\b(?:bac si|bs|khoa|nha thuoc|quay thuoc|xet nghiem|lich hen|lich kham)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public const string OutOfScopeMessage =
        "Xin lỗi, câu hỏi này nằm ngoài phạm vi hỗ trợ của trợ lý ClinicCare nên tôi không trả lời được. Tôi có thể giúp bạn:\n" +
        "- Gợi ý chuyên khoa phù hợp theo triệu chứng\n" +
        "- Đặt, đổi hoặc hủy lịch khám\n" +
        "- Xem lịch hẹn, kết quả cận lâm sàng, đơn thuốc và hóa đơn của bạn\n" +
        "- Phí khám, giờ làm việc và địa chỉ phòng khám";

    public static bool IsOutOfScope(string message) =>
        ClinicKnowledgeGatePolicy.IsOutsideClinic(message) || OffTopic.IsMatch(KnowledgeText.Normalize(message));

    public static bool AsksClinicOpeningHours(string message)
    {
        var text = KnowledgeText.Normalize(message);
        return text.Length <= 120 && OpeningHours.IsMatch(text) && !OtherSubject.IsMatch(text) && !KnowledgeQuestionPolicy.HasSymptoms(message);
    }
}
