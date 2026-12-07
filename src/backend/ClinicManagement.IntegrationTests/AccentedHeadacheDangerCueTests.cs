using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.AI.Semantic;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;

namespace ClinicManagement.IntegrationTests;

public sealed class AccentedHeadacheDangerCueTests(EyeEmergencyLiveFactory factory, ITestOutputHelper output)
    : IntegrationTestBase(factory), IClassFixture<EyeEmergencyLiveFactory>
{
    internal static readonly string[] Emergencies =
    [
        "đau đầu, lú lẫn", "đau đầu, nôn ói liên tục", "đau đầu, yếu nửa người", "đau đầu, co giật",
        "đau đầu, nói ngọng", "đau đầu, người lơ mơ", "đau đầu kèm méo miệng", "đau đầu, tê nửa người bên trái",
        "té ngã đập đầu rồi đau đầu", "đau đầu, sốt cao 40 độ"
    ];

    internal static readonly string[] NotEmergencies =
    [
        "tôi bị đau đầu", "đau đầu nhẹ từ sáng", "đau đầu như búa bổ chết đi được", "đau đầu, hơi ngạt mũi",
        "đau đầu, sốt nhẹ 37 độ rưỡi", "đau đầu khi ngồi máy tính lâu", "con tôi còn non, bị đau đầu"
    ];

    public static TheoryData<string> EmergencyCases => new(Emergencies);
    public static TheoryData<string> NotEmergencyCases => new(NotEmergencies);

    [Theory]
    [MemberData(nameof(EmergencyCases))]
    public void Accented_headache_red_flags_are_emergencies_without_the_embedding_gate(string message)
    {
        var result = new AiSafetyGuard().Inspect(message);

        Assert.True(result.IsEmergency, message);
    }

    [Theory]
    [MemberData(nameof(NotEmergencyCases))]
    public void Accented_headache_without_a_specific_red_flag_is_not_a_rule_emergency(string message)
    {
        var result = new AiSafetyGuard().Inspect(message);

        Assert.False(result.IsEmergency, $"{message} -> {result.MatchedCategory}");
        Assert.False(result.IsSelfHarm, message);
    }

    [Theory]
    [InlineData("đau đầu, không sốt cao")]
    [InlineData("đau đầu dữ dội")]
    [InlineData("đau đầu đột ngột, choáng, hoa mắt")]
    public void Negated_or_severity_only_accented_cues_are_left_to_the_embedding_gate(string message) =>
        Assert.False(new AiSafetyGuard().Inspect(message).IsEmergency, message);

    [Fact]
    public void Marked_hammering_headache_idiom_is_left_to_the_embedding_score()
    {
        const string idiom = "đau đầu như búa bổ chết đi được";

        Assert.False(AiSafetyGuard.HasDangerCue(idiom));
        Assert.Equal(SemanticUrgency.Watch, PatientEmergencySemanticGate.Classify((0.628, 0.532), idiom));
        Assert.False(AiSafetyGuard.HasDangerCue("dau dau nhu bua bo"));
        Assert.True(AiSafetyGuard.HasDangerCue("Tôi đau đầu như búa bổ, không chịu nổi"));
        Assert.True(AiSafetyGuard.HasDangerCue("ngực đau như búa bổ"));
    }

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

        var total = Emergencies.Length + NotEmergencies.Length;
        foreach (var line in misrouted) output.WriteLine($"Gemini fake={enabled}, live={live}: {line}");
        output.WriteLine($"Gemini fake={enabled}, live={live}: {total - misrouted.Count}/{total} correct");
        return misrouted;
    }
}
