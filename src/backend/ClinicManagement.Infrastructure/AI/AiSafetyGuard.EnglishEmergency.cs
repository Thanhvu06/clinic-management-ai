using System.Text.RegularExpressions;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>Basic English red flags only; the rest of the patient chat stays Vietnamese.</summary>
public sealed partial class AiSafetyGuard
{
    private const RegexOptions EnglishOptions = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    private static readonly (string Category, Regex Pattern)[] EnglishRedFlags =
    [
        ("chest pain", new(@"\b(?:chest (?:pain|hurts?|hurting|tightness|pressure|discomfort|is tight|feels (?:tight|heavy|crushed))|(?:pain|pressure|tightness|crushing) in (?:my |the |his |her )?chest|(?:my|his|her) chest (?:hurts|is hurting|is tight|feels (?:tight|heavy))|heart attack)\b", EnglishOptions)),
        ("difficulty breathing", new(@"\b(?:(?:can'?t|cannot|can not|unable to|couldn'?t|struggling to|hard to) (?:breathe|catch (?:my|his|her) breath)|(?:trouble|difficulty|problems?) breathing|short(?:ness)? of breath|not breathing|stopped breathing|gasping for (?:air|breath)|choking)\b", EnglishOptions)),
        ("one-sided weakness", new(@"\b(?:(?:numb(?:ness)?|weak(?:ness)?|paraly[sz]\w*|tingling|can'?t (?:move|lift|feel))(?: \w+){0,4} (?:one side|(?:left|right) (?:side|arm|leg|hand)|half (?:of )?(?:my|his|her|the) (?:body|face))|(?:left|right|one) (?:arm|leg|hand|side)(?: \w+){0,3} (?:is |are |feels |went |goes |has gone )?(?:numb|weak|paralyzed|limp|dead))\b", EnglishOptions)),
        ("stroke signs", new(@"\b(?:face (?:is )?(?:drooping|droops|drooped|droopy|uneven|lopsided)|drooping (?:face|mouth|smile)|slurr(?:ed|ing)(?: (?:speech|words))?|speech is slurred|(?:can'?t|cannot|unable to|trouble) (?:speak|talk)(?:ing)?)\b", EnglishOptions)),
        ("unconscious", new(@"\b(?:fainted|fainting|passed out|passing out|unconscious|unresponsive|collapsed|blacked out|won'?t wake up|not waking up|lost consciousness)\b", EnglishOptions)),
        ("seizure", new(@"\b(?:seizures?|seizing|convuls\w*)\b", EnglishOptions)),
        ("heavy bleeding", new(@"\b(?:(?:heavy|severe|uncontrolled|massive|profuse|non-?stop) bleeding|(?:a lot of|lots of) blood|bleeding (?:heavily|a lot|badly|profusely|nonstop|non-stop|(?:that )?(?:won'?t|will not|doesn'?t) stop)|(?:vomiting|coughing up|throwing up) blood|blood (?:won'?t|will not) stop)\b", EnglishOptions)),
        ("poisoning or overdose", new(@"\b(?:poisoned|poisoning|overdos(?:e|ed|ing)|(?:swallowed|drank|ate) (?:bleach|poison|(?:a |an )?(?:button )?batter(?:y|ies)|chemicals?|detergent|pesticide)|took too many (?:pills|tablets))\b", EnglishOptions)),
        ("severe allergic reaction", new(@"\b(?:anaphyla\w*|throat (?:is )?(?:swelling|closing)|(?:lips?|tongue) (?:is |are )?swelling)\b", EnglishOptions))
    ];

    private static readonly Regex EnglishRedFlagNegation = new(
        @"\b(?:no|not|never|without|don'?t|doesn'?t|didn'?t|isn'?t|aren'?t|wasn'?t|haven'?t|hasn'?t|denies)(?: \w+){0,2} $", EnglishOptions);

    private static string? FindEnglishEmergency(string normalized)
    {
        var text = VietnamesePattern.Text(normalized);
        foreach (var (category, pattern) in EnglishRedFlags)
            foreach (Match match in pattern.Matches(text))
            {
                var before = text[..match.Index];
                var clauseStart = before.LastIndexOfAny(['.', ',', ';', '!', '?']);
                if (!EnglishRedFlagNegation.IsMatch(before[(clauseStart + 1)..].TrimStart()))
                    return category;
            }
        return null;
    }
}
