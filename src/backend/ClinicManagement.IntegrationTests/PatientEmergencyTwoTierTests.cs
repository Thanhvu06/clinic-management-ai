using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Infrastructure.AI;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class PatientEmergencyTwoTierTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string MiddleKnee = "Đầu gối sưng nhẹ sau khi đá bóng";
    private const string MiddleWithCue = "Đầu gối sưng nhẹ sau khi đá bóng, giờ người lảo đảo";
    private const string HighBand = "Bên môi bà xệ hẳn xuống, câu nói tự nhiên chỉ còn tiếng ú ớ.";

    [Theory]
    [InlineData(0.80, 0.50, "Bàn chân hơi tê", "Emergency")]
    [InlineData(PatientEmergencySemanticGate.HighThreshold, 0.50, "Bàn chân hơi tê", "Emergency")]
    [InlineData(0.65, 0.50, "Bàn chân hơi tê", "Watch")]
    [InlineData(0.62, 0.50, "Bàn chân hơi tê", "Watch")]
    [InlineData(0.65, 0.50, "Bàn chân tê và lảo đảo", "Emergency")]
    [InlineData(0.65, 0.50, "ban chan te va lao dao", "Emergency")]
    [InlineData(0.61, 0.40, "Bàn chân tê và lảo đảo", "None")]
    [InlineData(0.80, 0.78, "Bàn chân tê và lảo đảo", "None")]
    public void Scores_between_the_two_thresholds_need_a_danger_cue(double emergency, double routine, string text, string expected) =>
        Assert.Equal(expected, PatientEmergencySemanticGate.Classify((emergency, routine), text).ToString());

    [Theory]
    [InlineData("Ngồi yên mà tim của bố tôi lâu lâu nện mạnh", false)]
    [InlineData("em hay hoi hop voi tim dap don vai nhip", false)]
    [InlineData("Dạo này gối trái nhói mỗi khi bước xuống xe", false)]
    [InlineData("Mu bàn tay mẹ tôi bong tróc thành mảng", false)]
    [InlineData("Sau khi đi nhanh mình hay đánh trống ngực", false)]
    [InlineData("Tôi không khó thở, chỉ hơi mệt", false)]
    [InlineData("Ông tôi thở khò khè từ sáng", true)]
    [InlineData("ba toi nga guc xuong ban", true)]
    [InlineData("Mẹ tôi đột nhiên nói líu nhíu", true)]
    [InlineData("Môi bé tím dần", true)]
    public void Danger_cues_ignore_unaccented_lookalikes_and_negation(string text, bool expected) =>
        Assert.Equal(expected, AiSafetyGuard.HasDangerCue(text));

    [Fact]
    public async Task Middle_band_messages_keep_the_specialty_flow_with_a_115_line_unless_a_cue_escalates_them()
    {
        using var handler = new BandEmbeddingHandler();
        using var embedClient = new HttpClient(handler);
        using var gate = PatientEmergencySemanticGateTests.Gate(embedClient, "http://127.0.0.1");
        Assert.True(await gate.BuildIndexAsync(CancellationToken.None));
        using var app = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAiSafetyGuard>();
            services.AddSingleton<IAiSafetyGuard>(new AiSafetyGuard(gate));
        }));
        using var original = await CreateAuthenticatedClientAsync("pat1@test.com");
        using var patient = app.CreateClient();
        patient.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;

        var watch = await ChatAsync(patient, MiddleKnee);
        Assert.Equal("ROUTINE", watch.Urgency);
        Assert.Equal("SP07", watch.SpecialtySuggestions.First().SpecialtyCode);
        Assert.EndsWith(AiSafetyGuard.EmergencyWatchLine, watch.Message);
        Assert.DoesNotContain(watch.Actions, action => action.Type == AiActionTypes.CallEmergency);

        foreach (var message in new[] { MiddleWithCue, HighBand })
        {
            var urgent = await ChatAsync(patient, message);
            Assert.Equal("SafetyEmergency", urgent.DialogueOutcome);
            Assert.Equal("EMERGENCY", urgent.Urgency);
            Assert.Empty(urgent.SpecialtySuggestions);
        }

        var unrelated = await ChatAsync(patient, "Mắt đỏ, cộm, chảy nước mắt từ sáng");
        Assert.DoesNotContain("115", unrelated.Message);
    }

    [Fact]
    public async Task Observed_QA_misses_offer_an_accepted_specialty_without_ollama()
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        foreach (var (text, accepted) in PatientSpecialtyHoldoutQuestions.ObservedMisses)
        {
            var reply = await ChatAsync(patient, text);
            Assert.True(accepted.Contains(reply.SpecialtySuggestions.FirstOrDefault()?.SpecialtyCode), $"{text}: {reply.DialogueOutcome}");
            Assert.Equal("ROUTINE", reply.Urgency);
            Assert.False(reply.ProviderWasCalled);
        }
    }

    internal static async Task<AiChatResponseDto> ChatAsync(HttpClient patient, string message)
    {
        using var response = await patient.PostAsJsonAsync("/api/v1/ai/chat", new AiChatRequestDto { Message = message });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ApiResponse<AiChatResponseDto>>())!.Data!;
    }

    private sealed class BandEmbeddingHandler : HttpMessageHandler
    {
        private static readonly HashSet<string> Emergency = new(PatientEmergencyExamples.Emergency, StringComparer.Ordinal);
        private static readonly HashSet<string> Routine = new(PatientEmergencyExamples.Routine, StringComparer.Ordinal);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var input = document.RootElement.GetProperty("input").EnumerateArray().Select(item => item.GetString()!).ToArray();
            float[] Vector(string text) =>
                Emergency.Contains(text) ? [1, 0, 0]
                : Routine.Contains(text) ? [0, 1, 0]
                : text.StartsWith(HighBand, StringComparison.Ordinal) ? [0.9f, 0.1f, 0.4243f]
                : text.StartsWith(MiddleKnee, StringComparison.Ordinal) ? [0.64f, 0.30f, 0.7074f]
                : [0.2f, 0.2f, 0.9592f];
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { embeddings = input.Select(Vector).ToArray() }) };
        }
    }
}
