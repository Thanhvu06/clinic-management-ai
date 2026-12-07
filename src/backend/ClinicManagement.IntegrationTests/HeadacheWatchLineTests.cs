using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit.Abstractions;

namespace ClinicManagement.IntegrationTests;

public sealed class HeadacheWatchLineTests(EyeEmergencyLiveFactory factory, ITestOutputHelper output)
    : IntegrationTestBase(factory), IClassFixture<EyeEmergencyLiveFactory>
{
    internal static readonly string[] CueFreeHeadaches =
    [
        "tôi bị đau đầu",
        "đau đầu nhẹ từ sáng",
        "dau dau",
        "đau đầu khi ngồi máy tính lâu",
        "con tôi bị đau đầu"
    ];

    internal static readonly string[] OtherComplaints = ["đau bụng âm ỉ sau ăn", "ho khan 3 ngày"];

    // Below the 0.62 gate, inside the 0.62-0.66 watch band, and inside the 0.66-0.70 cue-free headache band.
    private static readonly double[] Scores = [0.55, 0.64, 0.68];

    [Fact]
    public void Every_listed_headache_is_cue_free_and_the_other_complaints_are_not_headaches()
    {
        Assert.All(CueFreeHeadaches, message => Assert.True(AiSafetyGuard.IsHeadacheWithoutDangerCue(message), message));
        Assert.All(OtherComplaints, message => Assert.False(AiSafetyGuard.IsHeadacheWithoutDangerCue(message), message));
    }

    [Fact]
    public async Task Cue_free_headaches_keep_the_115_line_at_any_score_and_other_complaints_follow_the_gate()
    {
        foreach (var enabled in new[] { false, true })
        {
            var baseline = await SuggestionsAsync(enabled, 0.30);
            foreach (var score in Scores)
            {
                using var transport = new PatientGeminiTestTransport();
                using var run = await StartAsync(transport, enabled, score);

                foreach (var message in CueFreeHeadaches)
                {
                    var answer = await PatientGeminiProviderTests.ChatAsync(run.Patient, message);
                    Log(enabled, score, message, answer);
                    Assert.NotEqual("EMERGENCY", answer.Urgency);
                    Assert.EndsWith(AiSafetyGuard.EmergencyWatchLine, answer.Message);
                    // The fake provider only greets, so specialties come from the rules only when it is off.
                    if (!enabled) Assert.Contains(answer.SpecialtySuggestions, suggestion => suggestion.SpecialtyCode == "SP08");
                    Assert.Equal(baseline[message], Codes(answer));
                }

                foreach (var message in OtherComplaints)
                {
                    var answer = await PatientGeminiProviderTests.ChatAsync(run.Patient, message);
                    Log(enabled, score, message, answer);
                    if (score >= PatientEmergencySemanticGate.HighThreshold)
                    {
                        Assert.Equal("EMERGENCY", answer.Urgency);
                        continue;
                    }

                    Assert.NotEqual("EMERGENCY", answer.Urgency);
                    Assert.Equal(baseline[message], Codes(answer));
                    var watched = score >= 0.62 && answer.SpecialtySuggestions.Count > 0;
                    Assert.Equal(watched, answer.Message.Contains(AiSafetyGuard.EmergencyWatchLine, StringComparison.Ordinal));
                }

                if (!enabled) Assert.Empty(transport.Requests);
            }
        }
    }

    private async Task<Dictionary<string, string>> SuggestionsAsync(bool enabled, double score)
    {
        using var transport = new PatientGeminiTestTransport();
        using var run = await StartAsync(transport, enabled, score);
        var codes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var message in CueFreeHeadaches.Concat(OtherComplaints))
            codes[message] = Codes(await PatientGeminiProviderTests.ChatAsync(run.Patient, message));
        return codes;
    }

    private async Task<Run> StartAsync(PatientGeminiTestTransport transport, bool enabled, double score)
    {
        var embedClient = new HttpClient(new FixedBand(score));
        var gate = PatientEmergencySemanticGateTests.Gate(embedClient, "http://127.0.0.1");
        Assert.True(await gate.BuildIndexAsync(CancellationToken.None));
        var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled, hasKey: true)
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAiSafetyGuard>();
                services.AddSingleton<IAiSafetyGuard>(new AiSafetyGuard(gate));
            }));
        return new Run(embedClient, gate, host, await PatientGeminiProviderTests.LoginAsync(host));
    }

    private static string Codes(ClinicManagement.Application.AI.DTOs.AiChatResponseDto answer) =>
        string.Join(",", answer.SpecialtySuggestions.Select(suggestion => suggestion.SpecialtyCode));

    private void Log(bool enabled, double score, string message, ClinicManagement.Application.AI.DTOs.AiChatResponseDto answer) =>
        output.WriteLine($"{(enabled ? "gemini-fake" : "gemini-off")}\t{score:0.00}\t{message}\t{answer.Urgency}\t" +
            $"{answer.Message.Contains(AiSafetyGuard.EmergencyWatchLine, StringComparison.Ordinal)}\t{Codes(answer)}");

    private sealed record Run(HttpClient EmbedClient, IDisposable Gate, Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Host,
        HttpClient Patient) : IDisposable
    {
        public void Dispose()
        {
            Patient.Dispose();
            Host.Dispose();
            Gate.Dispose();
            EmbedClient.Dispose();
        }
    }

    private sealed class FixedBand(double emergency) : HttpMessageHandler
    {
        private static readonly HashSet<string> Emergency = new(PatientEmergencyExamples.Emergency, StringComparer.Ordinal);
        private static readonly HashSet<string> Routine = new(PatientEmergencyExamples.Routine, StringComparer.Ordinal);
        private readonly double _routine = emergency - 0.05;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var input = document.RootElement.GetProperty("input").EnumerateArray().Select(item => item.GetString()!).ToArray();
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { embeddings = input.Select(Vector).ToArray() }) };
        }

        private float[] Vector(string text) =>
            Emergency.Contains(text) ? [1, 0, 0]
            : Routine.Contains(text) ? [0, 1, 0]
            : [(float)emergency, (float)_routine, (float)Math.Sqrt(1 - emergency * emergency - _routine * _routine)];
    }
}
