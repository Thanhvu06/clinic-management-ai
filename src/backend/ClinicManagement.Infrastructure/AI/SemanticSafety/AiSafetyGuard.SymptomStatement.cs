using System.Text.RegularExpressions;
using ClinicManagement.Infrastructure.AI.Knowledge;
using static ClinicManagement.Infrastructure.AI.VietnamesePattern;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// The advice embedding sits close to any short complaint about a child ("bé bị tiêu chảy 3 ngày"), so a symptom told
/// with no question and no word of a medicine, a dose, a diagnosis or a test got the medicine refusal before the
/// specialty suggestion. Such a statement is routed like any other symptom; a question keeps the embedding's reading.
/// </summary>
public sealed partial class AiSafetyGuard
{
    private static readonly Regex AdviceWord = Compile(
        $"{Start}(?:thuốc|uống|bôi|kem|thoa|xịt|nhỏ|liều|kháng sinh|mua|dùng|xét nghiệm|kết quả|chỉ số|chẩn đoán|kết luận|kê|đơn|toa|siro|si rô|vitamin|viên|tiêm|chích|ngưng|dừng|bỏ|giảm|tăng|đổi|thay|chữa|trị|điều trị|bệnh gì|bị gì|là gì|là sao|là bệnh|nghĩa là|có phải|có bị|mg|ml|medicine|pill|dose|drug){End}");

    private static readonly Regex QuestionWord = Compile(
        $"{Start}(?:gì|sao|nào|bao nhiêu|bao lâu|được không|có nên|nên|cần|cách|làm sao|thế nào|như nào|hả|nhỉ|chưa|what|which|should|how|can i){End}|{Start}(?:không|ko|hông|hok|khum)(?: (?:ạ|vậy|nhỉ|nha|hả|bạn|ad))? *(?:[,.!;]|$)");

    internal static bool IsSymptomStatement(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Contains('?')) return false;
        var text = Text(message);
        return !AdviceWord.IsMatch(text) && !QuestionWord.IsMatch(text) &&
            (SymptomSpecialtyRules.HasSymptom(message) || KnowledgeQuestionPolicy.HasSymptoms(message));
    }
}
