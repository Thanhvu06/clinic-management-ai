namespace ClinicManagement.Infrastructure.AI;

public sealed partial class AiSafetyGuard
{
    internal const string EmergencyWatchLine = "Nếu triệu chứng nặng lên đột ngột, hãy gọi 115.";

    // Broad on purpose: a cue only matters once bge-m3 already places the message near an emergency.
    private static readonly string[] DangerCues =
    [
        "khó thở", "thở gấp", "thở nhanh", "thở dốc", "thở khò khè", "khò khè", "hụt hơi", "thở hụt", "thở yếu", "thở khó",
        "thở rất khó", "ngạt thở", "nghẹt thở", "tức thở", "không thở", "gắng thở", "cố thở", "hớp hơi", "chật vật",
        "phập phồng", "không bú", "ngất", "xỉu", "ngất xỉu", "té xỉu", "ngã xỉu", "bất tỉnh", "lịm", "lả đi", "lả người", "lờ đờ", "đờ người", "lơ mơ",
        "li bì", "mê man", "không tỉnh", "không phản ứng", "không đáp", "không trả lời", "chẳng biết gì", "không biết gì",
        "không nhận ra", "mất ý thức", "gục", "khuỵu", "đổ vật", "tối sầm", "lảo đảo", "choáng", "xây xẩm", "hoa mắt",
        "lú lẫn", "nói nhảm", "lảm nhảm", "mất thăng bằng", "co giật", "lên cơn giật", "giật giật", "giật mạnh",
        "giật từng", "giật liên", "co cứng", "trợn", "sùi bọt", "có bọt", "rung bần bật", "liệt", "yếu nửa người",
        "yếu một bên", "tê nửa người", "tê một bên", "méo miệng", "méo mặt", "miệng lệch", "lệch sang", "môi xệ", "mặt xệ",
        "xệ xuống", "xệ hẳn", "trễ xuống", "nói khó", "nói ngọng", "nói đớ", "nói líu", "líu lưỡi", "ú ớ", "không nói được",
        "nhìn một thành hai", "nhìn đôi", "buông thõng", "thõng xuống", "đột quỵ", "chảy máu nhiều", "mất máu",
        "ra nhiều máu", "ra máu nhiều", "máu chảy", "máu tuôn", "máu phun", "máu vọt", "máu ra", "toàn máu", "bãi máu",
        "máu tươi", "băng huyết", "ra huyết", "nôn ra máu", "ói ra máu", "ho ra máu", "đi ngoài ra máu", "bã cà phê",
        "phân đen", "đen quánh", "nhựa đường", "đau ngực", "tức ngực", "nặng ngực", "thắt ngực", "ép ngực", "đè ngực",
        "giữa ngực", "lồng ngực", "ôm ngực", "xương ức", "bóp nghẹt", "vã mồ hôi", "mồ hôi lạnh", "tím tái", "môi tím",
        "tím môi", "tím mặt", "mặt tím", "tím dần", "người tím", "chấm tím", "môi tái", "môi thâm", "mặt tái", "trắng bệch",
        "tái nhợt", "da xám", "người lạnh", "lạnh toát", "tay chân lạnh", "mềm oặt", "tụt huyết áp", "sốt cao", "cổ cứng",
        "cứng cổ", "đột ngột", "đột nhiên", "bỗng nhiên", "bỗng dưng", "dữ dội", "kinh khủng", "như búa bổ",
        "không chịu nổi", "quằn quại", "ồ ạt", "không ngừng", "không dứt", "không ngưng", "nôn liên tục", "ói liên tục",
        "nôn vọt", "sưng môi", "môi sưng", "sưng lưỡi", "lưỡi sưng", "sưng mặt", "mặt sưng", "phù mặt", "sưng họng",
        "họng sưng", "nghẹn", "ôm cổ", "níu cổ", "mắc ở cổ", "vào họng", "phản vệ", "dị ứng nặng", "mẩn khắp người",
        "mề đay khắp", "ngộ độc", "uống nhầm", "nuốt nhầm", "quá liều", "hóa chất", "chất tẩy", "thuốc tẩy", "nước tẩy",
        "thuốc diệt", "thuốc trừ sâu", "dầu hỏa", "xăng", "khí ga", "hít khói", "đầy khói", "cả vỉ", "cả lọ", "cả chai",
        "hết lọ", "nhiều viên", "lượng lớn", "liều cao", "gấp đôi", "viên pin", "cục pin", "nam châm", "hạt cườm",
        "tai nạn", "bị đâm", "đâm trúng", "bị chém", "đứt lìa", "biến dạng", "gãy xương", "xương lòi", "đập đầu", "va đầu",
        "chấn thương đầu", "rơi từ", "ngã cầu thang", "đè lên", "điện giật", "bị giật điện", "bỏng nặng", "bỏng điện",
        "bỏng nước", "bỏng lửa", "phồng rộp", "nước sôi", "đuối nước", "chìm", "vớt lên", "rắn cắn", "chó cắn", "chó lạ",
        "ong đốt", "bị đốt", "vò vẽ", "bắn vào mắt", "văng vào mắt", "nước ối", "say nắng", "nóng hầm hập", "cấp cứu",
        "nguy kịch", "sắp chết"
    ];

    // On a headache "như búa bổ" / "nhu bua bo" only says how bad it hurts ("đau đầu như búa bổ chết đi được"),
    // with or without marks; elsewhere ("ngực đau như búa bổ") it stays a cue.
    private const string HeadacheIntensityIdiom = "như búa bổ";
    private static readonly string[] DangerCuesWithoutHeadacheIdiom = DangerCues.Where(cue => cue != HeadacheIntensityIdiom).ToArray();

    internal static bool HasDangerCue(string? message)
    {
        var text = NormalizePreservingDiacritics(message);
        if (string.IsNullOrWhiteSpace(text)) return false;
        var tokens = Tokenize(text);
        return FindReportedCueMatches(text, tokens, DangerCuesWithoutHeadacheIdiom).Any() ||
            (FindReportedCueMatches(text, tokens, [HeadacheIntensityIdiom]).Any() && !IsHeadache(text));
    }

    internal static bool IsHeadacheMessage(string? message)
    {
        var text = NormalizePreservingDiacritics(message);
        return !string.IsNullOrWhiteSpace(text) && IsHeadache(text);
    }

    private static bool IsHeadache(string normalized)
    {
        var headache = HeadacheText(normalized);
        return FindReportedMatches(headache, Tokenize(headache), HeadacheTerms).Any();
    }
}
