namespace ClinicManagement.Infrastructure.AI;

internal enum EyeSymptomKind { None, Routine, Danger }

public sealed partial class AiSafetyGuard
{
    private const string EyeDanger = "dấu hiệu nguy hiểm về mắt";

    // "tròng" is left out: unaccented it reads as the everyday "trong".
    private static readonly string[] EyeContext = ["mắt", "mí"];

    private static readonly string[] RoutineEyeSigns =
    [
        "đỏ", "cộm", "ngứa", "chảy nước", "ra nước", "ứa nước", "ghèn", "dử", "sưng", "khô", "mỏi", "cay", "xốn", "rát",
        "vướng", "chói"
    ];

    private static readonly string[] VisionDangerSigns = ["mất thị lực", "mất thị giác", "song thị", "chấn thương mắt"];

    private static readonly string[] EyeDangerSigns =
    [
        "không nhìn thấy", "không nhìn được", "không thấy gì", "không thấy đường",
        "tối sầm", "mù", "nhìn một thành hai", "đâm vào mắt", "đâm trúng mắt",
        "chọc vào mắt", "chọc trúng mắt", "đập vào mắt", "đập trúng mắt", "va vào mắt", "găm vào mắt", "cắm vào mắt",
        "bị đánh vào mắt", "mảnh kim loại", "mảnh kính", "mảnh thủy tinh", "hóa chất", "axit", "acid", "vôi", "xút",
        "kiềm", "thuốc tẩy", "nước tẩy", "chất tẩy", "javel", "javen", "xăng", "đau mắt dữ dội", "đau nhức mắt dữ dội",
        "nhức mắt dữ dội", "đau mắt kinh khủng", "chớp sáng", "tia chớp", "lóe sáng", "màn che", "bức màn", "rèm che",
        "màn đen"
    ];

    private static readonly string[] SuddenOnset = ["đột ngột", "đột nhiên", "bỗng nhiên", "bỗng dưng", "tự nhiên", "bất ngờ"];
    private static readonly string[] SuddenVisionChange = ["nhìn mờ", "mờ mắt", "mờ hẳn", "giảm thị lực", "nhìn đôi", "thấy hai hình"];
    private static readonly string[] Headache = ["nhức đầu", "đau đầu"];
    private static readonly string[] Nausea = ["buồn nôn", "nôn"];

    // Signs outside the eye that must keep the semantic emergency gate in play.
    private static readonly string[] NonEyeDangerSigns =
    [
        "ngực", "khó thở", "thở", "co giật", "ngất", "xỉu", "bất tỉnh", "lơ mơ", "li bì", "liệt", "tê", "méo",
        "nói khó", "nói ngọng", "nói đớ", "sốt cao", "nôn", "ói", "chảy máu", "ra máu", "sưng môi", "môi sưng",
        "sưng họng", "sưng lưỡi", "mề đay", "phù", "dị ứng", "đau đầu dữ dội", "nhức đầu dữ dội", "cứng cổ", "sốc",
        "tím", "đột quỵ", "chóng mặt", "hoa mắt"
    ];

    // Without marks "da mat" / "mat noi mun" is the face (da mặt, mặt nổi mụn) and "mun mu" is pus (mụn mủ), not blindness.
    private static bool IsUnmarkedFace(TextToken[] tokens, PhraseMatch eye) =>
        tokens[eye.StartTokenIndex].Value == "mat" &&
        (eye.StartTokenIndex > 0 && tokens[eye.StartTokenIndex - 1].Comparison == "da" ||
            tokens.Skip(eye.EndTokenIndex + 1).Take(3).Any(token => token.Comparison is "mun" or "nam" or "tan"));

    private static readonly HashSet<string> BeforePus = new(StringComparer.Ordinal) { "mun", "nhot", "ra", "chay", "co", "sung", "rinh", "dong" };

    private static bool IsUnmarkedPus(TextToken[] tokens, PhraseMatch sign) =>
        sign.StartTokenIndex == sign.EndTokenIndex && tokens[sign.StartTokenIndex].Value == "mu" &&
        sign.StartTokenIndex > 0 && BeforePus.Contains(tokens[sign.StartTokenIndex - 1].Comparison);

    internal static EyeSymptomKind ClassifyEyeSymptoms(string? message)
    {
        var text = NormalizePreservingDiacritics(message);
        if (string.IsNullOrWhiteSpace(text)) return EyeSymptomKind.None;
        var tokens = Tokenize(text);
        bool Reported(string[] phrases) => FindReportedMatches(text, tokens, phrases).Any();
        var sudden = FindReportedMatches(text, tokens, SuddenOnset).ToArray();
        if (Reported(VisionDangerSigns) ||
            FindReportedMatches(text, tokens, SuddenVisionChange).Any(change => sudden.Any(onset => AreNearby(text, tokens, onset, change))))
            return EyeSymptomKind.Danger;

        // Chemicals, curtains or "không nhìn thấy" only mean an eye emergency when the eye is named.
        var eyes = FindMatches(tokens, EyeContext).Where(eye => !IsUnmarkedFace(tokens, eye)).ToArray();
        if (eyes.Length == 0) return EyeSymptomKind.None;
        if (FindReportedMatches(text, tokens, EyeDangerSigns).Any(sign => !IsUnmarkedPus(tokens, sign)) || Reported(Headache) && Reported(Nausea))
            return EyeSymptomKind.Danger;

        var routine = FindReportedMatches(text, tokens, RoutineEyeSigns).Any(sign => eyes.Any(eye => AreNearby(text, tokens, eye, sign)));
        return routine && !Reported(NonEyeDangerSigns) ? EyeSymptomKind.Routine : EyeSymptomKind.None;
    }
}
