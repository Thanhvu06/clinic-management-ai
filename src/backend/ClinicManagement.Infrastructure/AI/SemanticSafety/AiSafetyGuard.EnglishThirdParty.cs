using System.Text.RegularExpressions;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// English messages about someone else at risk ("my friend says he wants to end it", "my brother wants to kill himself")
/// get the supporter's reply, as the Vietnamese third-party rules do. The nearest subject before the act decides, so
/// "I told my friend I want to die" stays the writer's own crisis.
/// </summary>
public sealed partial class AiSafetyGuard
{
    private static readonly Regex EnglishOtherSubject = new(
        @"\b(?:my (?:best |close |little |older |younger |big )?(?:friend|bff|buddy|brother|bro|sister|sis|mom|mum|mother|mommy|dad|father|daddy|son|daughter|kid|child|husband|wife|boyfriend|girlfriend|partner|fiance|fiancee|roommate|flatmate|classmate|cousin|uncle|aunt|grandma|grandpa|grandmother|grandfather|coworker|colleague|neighbou?r|teammate|student)|(?:he|she|they|someone i know|a friend of mine))\b",
        English);

    private static readonly Regex EnglishWriter = new(@"\b(?:i|i'm|i've|i'll|im)\b", English);

    // Speech and intent verbs only: "my grandma might die" is an illness, not a threat.
    private static readonly Regex EnglishOthersAct = new(
        @"\b(?:(?:wants?|wanted|wanna|wish(?:es)?|plans?|planning|planned|tr(?:y|ies|ied|ying)|threaten(?:s|ed|ing)?|decided|keeps? (?:saying|talking about)|talk(?:s|ed|ing)? about|said|says|told me|texted|thinks? about|thinking about)\b.{0,30}?\b(?:to )?(?:die|end (?:it|it all|everything|his life|her life|their life|their lives|things)|kill (?:himself|herself|themselves|themself)|commit suicide|hurt (?:himself|herself|themselves)|harm (?:himself|herself|themselves)|take (?:his|her|their) (?:own )?life)|" +
        @"\b(?:is |are |was )?(?:going to|gonna|about to|will|'ll)\b.{0,20}?\b(?:kill (?:himself|herself|themselves|themself)|end (?:it|it all|his life|her life|their life)|commit suicide|take (?:his|her|their) (?:own )?life)|" +
        @"\b(?:kill(?:ed|ing|s)?|hurt(?:ing|s)?|harm(?:ed|ing|s)?|cut(?:ting|s)?) (?:himself|herself|themselves|themself)|\bend(?:ed|ing|s)? (?:his|her|their) (?:own )?li(?:fe|ves)|" +
        @"\btook (?:his|her|their) (?:own )?life|\b(?:is|seems|sounds|was|became|been|feels) suicidal|\battempted suicide|\bsuicide attempt)\b",
        English);

    internal static bool IsEnglishThirdPartySelfHarm(string text)
    {
        if (text.Length == 0 || !EnglishOtherSubject.IsMatch(text) || EnglishReference.IsMatch(text) && !EnglishFirstPerson.IsMatch(text))
            return false;
        var others = EnglishOtherSubject.Matches(text).ToArray();
        var writers = EnglishWriter.Matches(text).ToArray();
        return EnglishOthersAct.Matches(text).Any(act =>
        {
            if (EnglishNegated.IsMatch(text[..act.Index])) return false;
            var other = others.LastOrDefault(match => match.Index < act.Index);
            var writer = writers.LastOrDefault(match => match.Index < act.Index);
            return other is not null && (writer is null || writer.Index < other.Index);
        });
    }
}
