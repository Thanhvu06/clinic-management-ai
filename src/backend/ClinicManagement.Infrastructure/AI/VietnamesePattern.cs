using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// Regexes written with Vietnamese marks that also accept the fully unmarked spelling of each syllable,
/// so "từ" typed with marks never matches a "tự" pattern while "tu" (no marks) still does.
/// </summary>
internal static class VietnamesePattern
{
    // A gap word: tokens stay inside one clause because punctuation never matches it.
    internal const string Token = @"(?:[\p{L}\p{N}']+ )";
    internal const string Start = @"(?<![\p{L}\p{N}])";
    internal const string End = @"(?![\p{L}\p{N}])";

    private static readonly Regex Unit = new(@"\\.|\p{L}+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Stretched = new(@"(\p{L})\1{2,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ClauseBreak = new(@"[.,!?;:\n]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal static Regex Compile(string pattern) =>
        new(Unit.Replace(pattern, match => match.Value[0] == '\\' || match.Value.All(char.IsAscii)
                ? match.Value
                : $"(?:{match.Value}|{Fold(match.Value)})"),
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Lower case, composed, single spaces; "chếttttt" becomes "chết" because no Vietnamese word repeats a letter three times.</summary>
    internal static string Text(string? message) =>
        string.IsNullOrWhiteSpace(message)
            ? string.Empty
            : Stretched.Replace(Spaces.Replace(message.Normalize(NormalizationForm.FormC).ToLowerInvariant(), " "), "$1").Trim();

    internal static IEnumerable<string> Clauses(string text) =>
        ClauseBreak.Split(text).Select(clause => clause.Trim()).Where(clause => clause.Length > 0);

    internal static string Fold(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var ch in value.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                builder.Append(ch);
        return builder.ToString().Normalize(NormalizationForm.FormC).Replace('đ', 'd').Replace('Đ', 'D');
    }
}
