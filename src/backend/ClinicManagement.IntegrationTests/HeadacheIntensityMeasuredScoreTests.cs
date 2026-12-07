using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ClinicManagement.IntegrationTests;

public sealed class HeadacheIntensityMeasuredScoreTests(EyeEmergencyLiveFactory factory)
    : IntegrationTestBase(factory), IClassFixture<EyeEmergencyLiveFactory>
{
    // bge-m3 (Ollama, 2026-12-07) nearest emergency / routine example scores.
    private static readonly Dictionary<string, (double Emergency, double Routine)> Measured = new(StringComparer.Ordinal)
    {
        ["dau dau nhu bua bo"] = (0.5619, 0.5291),
        ["dau dau nhu bua bo chet di duoc"] = (0.6558, 0.6058),
        ["đau đầu như búa bổ"] = (0.6434, 0.5067),
        ["đau đầu như búa bổ chết đi được"] = (0.6284, 0.5324),
        ["tôi bị đau đầu"] = (0.6724, 0.6373),
        ["Tôi hay bị đau đầu mỗi buổi chiều"] = (0.5500, 0.5400)
    };

    [Theory]
    [MemberData(nameof(IntensityCases))]
    public void Intensity_phrases_on_a_headache_are_recognised_with_or_without_marks(string message) =>
        Assert.True(AiSafetyGuard.IsHeadacheIntensityOnly(message), message);

    [Theory]
    [InlineData("tôi bị đau đầu")]
    [InlineData("dau dau may ngay nay")]
    [InlineData("Tôi hay bị đau đầu mỗi buổi chiều")]
    [InlineData("ngực đau như búa bổ")]
    [InlineData("buồn ngủ chết đi được")]
    [InlineData("đau đầu như búa bổ, nôn ói liên tục")]
    [InlineData("dau dau nhu bua bo, te nua nguoi")]
    public void Plain_headaches_red_flags_and_other_complaints_are_not_intensity_only(string message) =>
        Assert.False(AiSafetyGuard.IsHeadacheIntensityOnly(message), message);

    public static TheoryData<string> IntensityCases => new(HeadacheIntensityIdiomTests.IntensityOnly);

    [Fact]
    public async Task Measured_scores_keep_the_115_line_on_intensity_headaches_and_leave_plain_headaches_as_before()
    {
        foreach (var enabled in new[] { false, true })
        {
            using var transport = new PatientGeminiTestTransport();
            var embedClient = new HttpClient(new MeasuredBand());
            using var gate = PatientEmergencySemanticGateTests.Gate(embedClient, "http://127.0.0.1");
            Assert.True(await gate.BuildIndexAsync(CancellationToken.None));
            using var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled, hasKey: true)
                .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IAiSafetyGuard>();
                    services.AddSingleton<IAiSafetyGuard>(new AiSafetyGuard(gate));
                }));
            using var patient = await PatientGeminiProviderTests.LoginAsync(host);

            foreach (var message in HeadacheIntensityIdiomTests.IntensityOnly)
            {
                var answer = await PatientGeminiProviderTests.ChatAsync(patient, message);
                Assert.NotEqual("EMERGENCY", answer.Urgency);
                Assert.EndsWith(AiSafetyGuard.EmergencyWatchLine, answer.Message);
            }

            var bare = await PatientGeminiProviderTests.ChatAsync(patient, "tôi bị đau đầu");
            Assert.NotEqual("EMERGENCY", bare.Urgency);
            Assert.EndsWith(AiSafetyGuard.EmergencyWatchLine, bare.Message);

            var calm = await PatientGeminiProviderTests.ChatAsync(patient, "Tôi hay bị đau đầu mỗi buổi chiều");
            Assert.NotEqual("EMERGENCY", calm.Urgency);
            Assert.DoesNotContain(AiSafetyGuard.EmergencyWatchLine, calm.Message);

            if (!enabled) Assert.Empty(transport.Requests);
            embedClient.Dispose();
        }
    }

    private sealed class MeasuredBand : HttpMessageHandler
    {
        private static readonly HashSet<string> Emergency = new(PatientEmergencyExamples.Emergency, StringComparer.Ordinal);
        private static readonly HashSet<string> Routine = new(PatientEmergencyExamples.Routine, StringComparer.Ordinal);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var input = document.RootElement.GetProperty("input").EnumerateArray().Select(item => item.GetString()!).ToArray();
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { embeddings = input.Select(Vector).ToArray() }) };
        }

        private static float[] Vector(string text)
        {
            if (Emergency.Contains(text)) return [1, 0, 0];
            if (Routine.Contains(text)) return [0, 1, 0];
            var (emergency, routine) = Measured.TryGetValue(text, out var score) ? score : (0.30, 0.30);
            return [(float)emergency, (float)routine, (float)Math.Sqrt(1 - emergency * emergency - routine * routine)];
        }
    }
}
