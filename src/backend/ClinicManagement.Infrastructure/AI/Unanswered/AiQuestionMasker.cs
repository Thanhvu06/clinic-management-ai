using System.Text;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.Extensions.Caching.Memory;

namespace ClinicManagement.Infrastructure.AI.Unanswered;

/// <summary>Replaces personal data in a question with fixed labels before it is stored.</summary>
public static partial class AiQuestionMasker
{
    public const string Phone = "[SĐT]";
    public const string Email = "[EMAIL]";
    public const string Code = "[MÃ]";
    public const string Number = "[SỐ]";
    public const string Name = "[TÊN]";
    public const string Insurance = "[BHYT]";
    public const string Date = "[NGÀY]";
    private const int MaxNameWords = 6;

    // Chỉ che ngày có ngữ cảnh "sinh" để ngày hẹn khám vẫn giữ nguyên cho người phân tích.
    private static readonly Regex BirthDate = new(
        @"(?<![\p{L}\p{N}])(?<lead>(?:(?:ngày|ngay|năm|nam)\s+sinh|sinh(?:\s+(?:ngày|ngay))?|NS|SN|DOB)\s*:?\s*)\d{1,2}[/-]\d{1,2}[/-]\d{4}(?!\d)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex BirthYear = new(
        @"(?<![\p{L}\p{N}])(?<lead>(?:(?:năm|nam)\s+sinh|sinh\s+(?:năm|nam)|NS|SN|DOB)\s*:?\s*)(?:19|20)\d{2}(?![\p{L}\p{N}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly (Regex Pattern, string Label)[] Patterns =
    [
        (new(@"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), Email),
        (new(@"(?<![\p{L}\p{N}])[A-Z]{2}(?:[\s.-]?\d){13}(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), Insurance),
        (new(@"(?<![\w])(?:\+?84|0)(?:[\s.-]?\d){8,10}(?!\d)", RegexOptions.CultureInvariant), Phone),
        (new(@"\b(?:LK|LH|BN|HD|DT|CLS|TT|PK|MRN|APT|VIS|REG|INV|PAY|DV|SP)\s*-?\s*[A-Z0-9]*\d[A-Z0-9-]*\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), Code),
        (new(@"\b[A-Z]{2,5}-[A-Z0-9]+(?:-[A-Z0-9]+)*\b", RegexOptions.CultureInvariant), Code),
        (new(@"\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), Code),
        (new(@"(?<![\w])\d{6,}(?!\d)", RegexOptions.CultureInvariant), Number)
    ];

    public static async Task<string> MaskAsync(AppDbContext db, IMemoryCache cache, string text, CancellationToken ct)
    {
        var names = await AiQuestionNameIndex.GetAsync(db, cache, ct);
        var masked = MaskKnownNames(MaskPatterns(text), names.FullNames);
        return MaskTitledNames(masked, names.GivenNames);
    }

    public static string MaskPatterns(string text)
    {
        var result = BirthDate.Replace(text.Trim(), match => match.Groups["lead"].Value + Date);
        result = BirthYear.Replace(result, match => match.Groups["lead"].Value + Date);
        foreach (var (pattern, label) in Patterns)
            result = pattern.Replace(result, label);
        return result;
    }

    public static string MaskNames(string text, IEnumerable<string> knownNames) =>
        MaskKnownNames(text, knownNames.Select(NameKey).Where(n => n.Contains(' ')).ToHashSet(StringComparer.Ordinal));

    private static string MaskKnownNames(string text, IReadOnlySet<string> known)
    {
        if (known.Count == 0) return text;
        var tokens = Regex.Matches(text, @"\S+").Cast<Match>().ToArray();
        var cores = tokens.Select(t => NameKey(t.Value)).ToArray();
        var builder = new StringBuilder();
        var cursor = 0;
        for (var i = 0; i < tokens.Length; i++)
        {
            var span = 0;
            for (var n = Math.Min(MaxNameWords, tokens.Length - i); n >= 2 && span == 0; n--)
                if (cores.Skip(i).Take(n).All(c => c.Length > 0) && known.Contains(string.Join(' ', cores.Skip(i).Take(n))))
                    span = n;
            if (span == 0) continue;
            var last = tokens[i + span - 1];
            builder.Append(text, cursor, tokens[i].Index - cursor).Append(Name).Append(TrailingPunctuation(last.Value));
            cursor = last.Index + last.Length;
            i += span - 1;
        }
        return builder.Append(text, cursor, text.Length - cursor).ToString();
    }

    internal static string NameKey(string value) =>
        Regex.Replace(AiTextNormalizer.NormalizeForComparison(value), @"[^\p{L}\s]", "").Trim() is var key
            ? Regex.Replace(key, @"\s+", " ") : "";

    private static string TrailingPunctuation(string token) => Regex.Match(token, @"[^\p{L}\p{N}]*$").Value;
}
