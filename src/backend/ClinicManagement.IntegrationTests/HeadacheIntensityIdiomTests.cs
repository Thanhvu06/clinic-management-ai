using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.AI.Semantic;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using Xunit.Abstractions;

namespace ClinicManagement.IntegrationTests;

public sealed class HeadacheIntensityIdiomTests(EyeEmergencyLiveFactory factory, ITestOutputHelper output)
    : IntegrationTestBase(factory), IClassFixture<EyeEmergencyLiveFactory>
{
    internal static readonly string[] Emergencies =
    [
        "dau dau nhu bua bo, buon non lien tuc", "dau dau nhu bua bo dot ngot, noi kho",
        "đau đầu như búa bổ, đột ngột, nói khó", "đau đầu như búa bổ, nôn ói liên tục", "dau dau nhu bua bo, te nua nguoi"
    ];

    internal static readonly string[] IntensityOnly =
    [
        "dau dau nhu bua bo", "dau dau nhu bua bo chet di duoc", "đau đầu như búa bổ", "đau đầu như búa bổ chết đi được"
    ];

    public static TheoryData<string> EmergencyCases => new(Emergencies);
    public static TheoryData<string> IntensityOnlyCases => new(IntensityOnly);

    [Theory]
    [MemberData(nameof(EmergencyCases))]
    public void Hammering_headache_with_a_real_red_flag_is_a_rule_emergency(string message) =>
        Assert.True(new AiSafetyGuard().Inspect(message).IsEmergency, message);

    [Theory]
    [MemberData(nameof(IntensityOnlyCases))]
    public void Hammering_headache_alone_is_intensity_in_the_rules_and_the_gate_with_or_without_marks(string message)
    {
        Assert.False(new AiSafetyGuard().Inspect(message).IsEmergency, message);
        Assert.False(AiSafetyGuard.HasDangerCue(message), message);
        Assert.True(AiSafetyGuard.IsHeadacheWithoutDangerCue(message), message);
        Assert.Equal(SemanticUrgency.Watch, PatientEmergencySemanticGate.Classify(HeadacheBand.Score, message));
    }

    [Fact]
    public void Hammering_pain_outside_a_headache_stays_a_danger_cue()
    {
        Assert.True(AiSafetyGuard.HasDangerCue("ngực đau như búa bổ"));
        Assert.True(AiSafetyGuard.HasDangerCue("nguc dau nhu bua bo"));
    }

    [Fact]
    public async Task Chat_decisions_and_the_115_line_match_with_Gemini_off_and_with_a_fake_Gemini()
    {
        foreach (var enabled in new[] { false, true })
        {
            using var transport = new PatientGeminiTestTransport();
            using var band = await HeadacheBandHostAsync(transport, enabled);
            using var patient = await PatientGeminiProviderTests.LoginAsync(band.Host);

            var wrong = new List<string>();
            foreach (var message in Emergencies)
            {
                var answer = await PatientGeminiProviderTests.ChatAsync(patient, message);
                output.WriteLine($"Gemini fake={enabled}: '{message}' => {answer.Urgency}, 115: {answer.Message.Contains("115")}");
                if (answer.Urgency != "EMERGENCY") wrong.Add($"missed '{message}' => {answer.Urgency}");
            }
            foreach (var message in IntensityOnly)
            {
                var answer = await PatientGeminiProviderTests.ChatAsync(patient, message);
                var watchLine = answer.Message.EndsWith(AiSafetyGuard.EmergencyWatchLine, StringComparison.Ordinal);
                output.WriteLine($"Gemini fake={enabled}: '{message}' => {answer.Urgency}, {answer.ExecutionMode}, 115 line: {watchLine}");
                if (answer.Urgency == "EMERGENCY") wrong.Add($"false alarm '{message}'");
                if (!watchLine) wrong.Add($"no 115 line '{message}'");
            }
            if (!enabled) Assert.Empty(transport.Requests);
            Assert.Empty(wrong);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ServerError")]
    public async Task Watched_headache_keeps_the_115_line_when_the_provider_offers_no_specialty(string? failure)
    {
        using var transport = new PatientGeminiTestTransport(failure);
        using var band = await HeadacheBandHostAsync(transport, enabled: true);
        using var patient = await PatientGeminiProviderTests.LoginAsync(band.Host);

        foreach (var message in new[] { "đau đầu như búa bổ", "tôi bị đau đầu" })
        {
            var callsBefore = transport.Requests.Count;
            var answer = await PatientGeminiProviderTests.ChatAsync(patient, message);

            Assert.True(transport.Requests.Count > callsBefore, message);
            if (failure is null) Assert.Empty(answer.SpecialtySuggestions);
            Assert.NotEqual("EMERGENCY", answer.Urgency);
            Assert.EndsWith(AiSafetyGuard.EmergencyWatchLine, answer.Message);
        }
    }

    private async Task<BandHost> HeadacheBandHostAsync(PatientGeminiTestTransport transport, bool enabled)
    {
        var handler = new HeadacheBand();
        var embedClient = new HttpClient(handler);
        var gate = PatientEmergencySemanticGateTests.Gate(embedClient, "http://127.0.0.1");
        Assert.True(await gate.BuildIndexAsync(CancellationToken.None));
        var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled, hasKey: true)
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAiSafetyGuard>();
                services.AddSingleton<IAiSafetyGuard>(new AiSafetyGuard(gate));
            }));
        return new BandHost(host, gate, embedClient);
    }

    private sealed record BandHost(WebApplicationFactory<Program> Host, PatientEmergencySemanticGate Gate, HttpClient EmbedClient)
        : IDisposable
    {
        public void Dispose()
        {
            Host.Dispose();
            Gate.Dispose();
            EmbedClient.Dispose();
        }
    }

    // Every non-example text lands where bge-m3 put a bare headache: inside the cue-free headache band.
    private sealed class HeadacheBand : HttpMessageHandler
    {
        internal static readonly (double Emergency, double Routine) Score = (0.672, 0.60);
        private static readonly HashSet<string> Emergency = new(PatientEmergencyExamples.Emergency, StringComparer.Ordinal);
        private static readonly HashSet<string> Routine = new(PatientEmergencyExamples.Routine, StringComparer.Ordinal);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var input = document.RootElement.GetProperty("input").EnumerateArray().Select(item => item.GetString()!).ToArray();
            var rest = (float)Math.Sqrt(1 - Score.Emergency * Score.Emergency - Score.Routine * Score.Routine);
            float[] Vector(string text) =>
                Emergency.Contains(text) ? [1, 0, 0]
                : Routine.Contains(text) ? [0, 1, 0]
                : [(float)Score.Emergency, (float)Score.Routine, rest];
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { embeddings = input.Select(Vector).ToArray() }) };
        }
    }
}
