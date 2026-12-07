using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.AI.Semantic;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;

namespace ClinicManagement.IntegrationTests;

public sealed class UnaccentedDangerCueTests(EyeEmergencyLiveFactory factory, ITestOutputHelper output)
    : IntegrationTestBase(factory), IClassFixture<EyeEmergencyLiveFactory>
{
    internal static readonly string[] Emergencies =
    [
        "dau dau, lu lan", "dau dau keo meo mieng", "dau dau, nguoi lo mo", "dau dau nhu bua bo",
        "dau dau, te nua nguoi ben trai", "dau dau du doi dot ngot, noi kho", "dau dau, bi co giat",
        "dau dau, buon non lien tuc, cung co", "nga dap dau roi dau dau", "dau dau, sot cao 40 do"
    ];

    internal static readonly string[] NotEmergencies =
    [
        "toi bi dau dau", "dau dau nhe tu sang", "bat dau dau bung", "con toi con non, bi dau dau",
        "tim tai lieu huong dan", "dau dau, hoi ngat mui", "dau dau co can kham khong",
        "dau dau, te qua di lam khong noi", "dau dau, nga lung", "dau dau, sot ruot qua"
    ];

    private static readonly string[] HeadacheNotEmergencies =
        NotEmergencies.Where(message => message.Contains("dau dau") && !message.StartsWith("bat dau")).ToArray();

    public static TheoryData<string> EmergencyCases => new(Emergencies);
    public static TheoryData<string> NotEmergencyCases => new(NotEmergencies);

    [Theory]
    [MemberData(nameof(EmergencyCases))]
    public void Unaccented_headache_red_flags_are_emergencies_without_the_embedding_gate(string message)
    {
        var result = new AiSafetyGuard().Inspect(message);

        Assert.True(result.IsEmergency, message);
        Assert.False(AiSafetyGuard.IsHeadacheWithoutDangerCue(message), message);
    }

    [Theory]
    [MemberData(nameof(NotEmergencyCases))]
    public void Ambiguous_unaccented_single_syllables_do_not_raise_an_emergency(string message)
    {
        var result = new AiSafetyGuard().Inspect(message);

        Assert.False(result.IsEmergency, $"{message} -> {result.MatchedCategory}");
        Assert.False(AiSafetyGuard.HasDangerCue(message), message);
    }

    [Fact]
    public void Unaccented_headache_without_a_real_cue_stays_in_the_watch_band()
    {
        var nearThreshold = (Emergency: 0.672, Routine: 0.60);

        Assert.All(HeadacheNotEmergencies, message =>
            Assert.Equal(SemanticUrgency.Watch, PatientEmergencySemanticGate.Classify(nearThreshold, message)));
        Assert.All(Emergencies, message =>
            Assert.Equal(SemanticUrgency.Emergency, PatientEmergencySemanticGate.Classify(nearThreshold, message)));
    }

    [Theory]
    [InlineData("buon non", "buồn nôn")]
    [InlineData("non oi", "nôn ói")]
    [InlineData("te bi", "tê bì")]
    [InlineData("nga dap dau", "ngã đập đầu")]
    [InlineData("sot cao", "sốt cao")]
    [InlineData("co giat", "co giật")]
    public void Ambiguous_syllables_still_count_inside_a_clear_phrase_without_marks(string unaccented, string accentedPhrase)
    {
        Assert.False(AiSafetyGuard.IsHeadacheWithoutDangerCue($"dau dau, {unaccented}"), unaccented);
        Assert.False(AiSafetyGuard.IsHeadacheWithoutDangerCue($"đau đầu, {accentedPhrase}"), accentedPhrase);
    }

    [Theory]
    [InlineData("đau đầu, nôn")]
    [InlineData("đau đầu, bị té")]
    [InlineData("đau đầu kèm sốt")]
    [InlineData("đau đầu sau khi ngã")]
    public void Marked_single_syllable_headache_cues_keep_their_meaning(string message) =>
        Assert.False(AiSafetyGuard.IsHeadacheWithoutDangerCue(message), message);

    [Fact]
    public async Task Chat_decisions_match_with_Gemini_off_and_with_a_fake_Gemini()
    {
        foreach (var enabled in new[] { false, true })
            Assert.Empty(await MisroutedAsync(enabled));
    }

    [Fact]
    public async Task Live_bge_m3_keeps_the_same_decisions_in_both_provider_modes()
    {
        if (!ClinicLiveRoutingFactory.RunLive) return;

        foreach (var enabled in new[] { false, true })
            Assert.Empty(await MisroutedAsync(enabled, live: true));
    }

    private async Task<List<string>> MisroutedAsync(bool enabled, bool live = false)
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled, hasKey: true);
        if (live)
        {
            Assert.True(await host.Services.GetRequiredService<PatientEmergencySemanticGate>().BuildIndexAsync(default));
            Assert.True(await host.Services.GetRequiredService<ClinicSemanticRouter>().BuildIndexAsync(default));
        }
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var misrouted = new List<string>();
        foreach (var message in Emergencies)
        {
            var callsBefore = transport.Requests.Count;
            var answer = await PatientGeminiProviderTests.ChatAsync(patient, message);
            if (answer.Urgency != "EMERGENCY") misrouted.Add($"missed '{message}' => {answer.Urgency}/{answer.DialogueOutcome}");
            else Assert.Equal(callsBefore, transport.Requests.Count);
        }
        foreach (var message in NotEmergencies)
        {
            var answer = await PatientGeminiProviderTests.ChatAsync(patient, message);
            if (answer.Urgency == "EMERGENCY") misrouted.Add($"false alarm '{message}'");
        }
        if (!enabled) Assert.Empty(transport.Requests);

        foreach (var line in misrouted) output.WriteLine($"Gemini fake={enabled}, live={live}: {line}");
        output.WriteLine($"Gemini fake={enabled}, live={live}: {Emergencies.Length + NotEmergencies.Length - misrouted.Count}/20 correct");
        return misrouted;
    }
}
