namespace ClinicManagement.Infrastructure.AI;

internal enum UrinaryKind { None, Routine, Watch }

public sealed partial class AiSafetyGuard
{
    // Unmarked "tieu" alone is also "tiêu" (stool, pepper), so every complaint is a two-word phrase.
    private static readonly string[] UrinaryComplaints =
    [
        "tiểu buốt", "tiểu rắt", "tiểu rát", "tiểu ra máu", "tiểu máu", "tiểu khó", "tiểu đau", "tiểu són", "són tiểu",
        "tiểu gấp", "tiểu không hết", "đi tiểu bị đau", "đi tiểu đau", "đi tiểu buốt", "đi tiểu rát",
        "đi tiểu bị buốt", "đi tiểu bị rát", "buốt khi đi tiểu", "rát khi đi tiểu", "đau khi đi tiểu",
        "nước tiểu đục", "nước tiểu có mùi", "nước tiểu hôi", "nước tiểu đỏ", "nước tiểu có máu", "nước tiểu có bọt",
        "đái buốt", "đái rắt", "đái ra máu", "nhiễm trùng tiểu", "nhiễm trùng đường tiểu", "viêm đường tiết niệu",
        "viêm đường tiểu", "viêm bàng quang", "sỏi thận"
    ];

    private static readonly string[] UrinaryBlood = ["tiểu ra máu", "tiểu máu", "nước tiểu đỏ", "nước tiểu có máu", "đái ra máu"];

    // A fever, a blocked bladder, colic, pregnancy, a baby or an injury keeps the embedding gate in play.
    private static readonly string[] UrinarySystemicSigns =
    [
        "sốt", "rét run", "ớn lạnh", "nôn", "ói", "lơ mơ", "li bì", "bí tiểu", "không tiểu được", "không đi tiểu được",
        "máu cục", "cục máu", "quặn thận", "đau quặn", "mang thai", "có thai", "có bầu", "sơ sinh", "tháng tuổi",
        "chấn thương", "tai nạn", "khó thở", "phù", "ngất", "xỉu", "chóng mặt", "lú lẫn"
    ];

    internal static bool IsRoutineUrinaryComplaint(string? message) => ClassifyUrinary(message) != UrinaryKind.None;

    // Like the eye and skin rules: a common urinary complaint is decided before the embedding gates, which place unmarked
    // "tieu buot" near the endocrine and ENT examples and "tiểu ra máu" near a bleeding emergency.
    internal static UrinaryKind ClassifyUrinary(string? message)
    {
        var text = NormalizePreservingDiacritics(message);
        if (string.IsNullOrWhiteSpace(text)) return UrinaryKind.None;
        var tokens = Tokenize(text);
        if (!FindReportedMatches(text, tokens, UrinaryComplaints).Any() ||
            FindReportedCueMatches(text, tokens, DangerCues).Any() ||
            FindReportedMatches(text, tokens, UrinarySystemicSigns).Any())
            return UrinaryKind.None;
        return FindReportedMatches(text, tokens, UrinaryBlood).Any() ? UrinaryKind.Watch : UrinaryKind.Routine;
    }
}
