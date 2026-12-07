namespace ClinicManagement.Infrastructure.AI;

public sealed partial class AiSafetyGuard
{
    // Without marks "tim" is both "tím" (cyanotic) and "tìm" (search), and "tai" is both "tái" and "tài".
    private static readonly HashSet<string> SearchObjects = new(StringComparer.Ordinal)
    {
        "kiem", "hieu", "thay", "duoc", "viec", "cach", "nha", "mua", "giup", "dum", "ho", "bac", "phong",
        "lich", "thuoc", "thong", "dia", "so", "duong", "cho"
    };

    private static readonly HashSet<string> TaiCompounds = new(StringComparer.Ordinal)
    {
        "lieu", "khoan", "xe", "san", "chinh", "tro", "nang", "loc", "nguyen", "ban", "che", "kham", "phat",
        "tao", "hien", "lap", "nghe", "mui", "xuat", "khoi", "sinh", "cau", "tu", "dinh", "nhap", "ky"
    };

    private static readonly string[] CyanosisCues =
    [
        "môi", "mặt", "da", "đầu ngón", "ngón tay", "ngón chân", "tay chân", "móng tay", "trẻ", "bé", "cháu",
        "khó thở", "thở", "ngất", "xỉu", "lơ mơ", "co giật", "bất tỉnh", "lạnh toát", "vã mồ hôi", "đau ngực",
        "tức ngực", "cấp cứu"
    ];

    private static bool IsAmbiguousUnaccentedCyanosis(IReadOnlyList<TextToken> tokens, PhraseMatch match)
    {
        for (var index = match.StartTokenIndex; index <= match.EndTokenIndex; index++)
        {
            if (tokens[index].Value != "tim") continue;
            if (ReadsAsSearch(tokens, index)) return true;
            if (index + 1 < tokens.Count && tokens[index + 1].Value == "tai" && !HasCyanosisCue(tokens, index)) return true;
        }
        return false;
    }

    private static bool ReadsAsSearch(IReadOnlyList<TextToken> tokens, int tim)
    {
        if (tim + 1 >= tokens.Count) return false;
        var next = tokens[tim + 1].Value;
        if (SearchObjects.Contains(next)) return true;
        return next == "tai" && tim + 2 < tokens.Count && TaiCompounds.Contains(tokens[tim + 2].Value);
    }

    private static bool HasCyanosisCue(IReadOnlyList<TextToken> tokens, int tim) =>
        CyanosisCues.Any(cue => FindPhraseMatches(tokens, cue)
            .Any(found => found.EndTokenIndex < tim || found.StartTokenIndex > tim + 1));
}
