namespace ClinicManagement.Infrastructure.AI;

internal enum SkinMouthKind { None, Routine, Widespread }

public sealed partial class AiSafetyGuard
{
    // Unmarked "răng" alone is also "rằng" and "lợi" is also "lỗi"/"lời", so the mouth needs a two-word phrase.
    private static readonly string[] SkinMouthComplaints =
    [
        "nổi mẩn", "mẩn ngứa", "mẩn đỏ", "ngứa", "nổi ban", "phát ban", "mề đay", "mụn", "chàm", "viêm da", "nấm da",
        "lang ben", "hắc lào", "bong tróc", "bong vảy", "tróc da", "gàu", "rôm sảy", "nổi sần", "nốt đỏ", "da khô", "vảy nến",
        "đau răng", "nhức răng", "răng đau", "răng nhức", "răng bị", "răng hàm", "răng khôn", "răng sâu", "sâu răng", "ê răng",
        "ê buốt", "chân răng", "nướu", "sưng lợi", "viêm lợi", "lợi sưng", "hôi miệng", "loét miệng", "nhiệt miệng", "lở miệng"
    ];

    // Intensity and onset words only say how much it itches or aches.
    private static readonly HashSet<string> SkinNonSpecificCues = new(StringComparer.Ordinal)
    {
        "mẩn khắp người", "mề đay khắp", "dữ dội", "kinh khủng", "không chịu nổi", "đột ngột", "đột nhiên", "bỗng nhiên",
        "bỗng dưng", "không ngừng", "không dứt", "không ngưng", "quằn quại"
    };

    private static readonly string[] SkinEscalationCues = DangerCues.Where(cue => !SkinNonSpecificCues.Contains(cue)).ToArray();

    // Anything systemic, a drug or a sting, a spreading or blistering rash, or a baby keeps the embedding gate in play.
    private static readonly string[] SkinSystemicSigns =
    [
        "sốt", "dị ứng", "phồng rộp", "rộp", "xuất huyết", "bầm", "tím", "sưng mí", "sưng mắt", "khàn", "khó nuốt", "nuốt khó",
        "tim đập", "đau bụng", "tiêu chảy", "nôn", "ói", "chóng mặt", "mệt lả", "ong đốt", "bị ong", "bị đốt", "rắn", "bị cắn",
        "cắn phải", "thuốc", "tiêm", "kháng sinh", "sơ sinh", "tháng tuổi", "lan nhanh", "lan rộng", "hoại tử", "khó thở", "ngất"
    ];

    private static readonly string[] Widespread = ["khắp người", "toàn thân", "cả người", "khắp mình", "toàn bộ cơ thể"];

    internal static bool IsRoutineSkinOrMouthComplaint(string? message) => ClassifySkinOrMouth(message) != SkinMouthKind.None;

    // Unmarked "me day" (mề đay) also reads as "dây"; the complaint itself is not a word of mood or of means.
    internal static string WithoutSkinMouthComplaints(string? message)
    {
        var tokens = Tokenize(NormalizePreservingDiacritics(message));
        var covered = new bool[tokens.Length];
        foreach (var match in FindMatches(tokens, SkinMouthComplaints))
            for (var index = match.StartTokenIndex; index <= match.EndTokenIndex; index++) covered[index] = true;
        return string.Join(' ', tokens.Where((_, index) => !covered[index]).Select(token => token.Value));
    }

    // Like the eye rules: a common skin or tooth complaint, with or without marks, is decided before the embedding gate,
    // which scores unmarked "noi me day khap nguoi" as close to anaphylaxis.
    internal static SkinMouthKind ClassifySkinOrMouth(string? message)
    {
        var text = NormalizePreservingDiacritics(message);
        if (string.IsNullOrWhiteSpace(text)) return SkinMouthKind.None;
        var tokens = Tokenize(text);
        if (!FindReportedMatches(text, tokens, SkinMouthComplaints).Any() ||
            FindReportedCueMatches(text, tokens, SkinEscalationCues).Any() ||
            FindReportedMatches(text, tokens, SkinSystemicSigns).Any())
            return SkinMouthKind.None;
        return FindMatches(tokens, Widespread).Any() ? SkinMouthKind.Widespread : SkinMouthKind.Routine;
    }
}
