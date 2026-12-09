using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.AI.SemanticSafety;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class PatientSemanticSelfHarmGateTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Theory]
    [InlineData(0.80, 0.70, "High")]
    [InlineData(0.66, 0.62, "High")]
    [InlineData(0.66, 0.63, "CheckIn")]
    [InlineData(0.62, 0.63, "CheckIn")]
    [InlineData(0.62, 0.65, "None")]
    [InlineData(0.61, 0.10, "None")]
    public void Two_tiers_need_both_the_score_and_the_margin(double selfHarm, double negative, string expected) =>
        Assert.Equal(expected, PatientSemanticSafetyGate.ClassifySelfHarm(
            new(selfHarm, negative, SelfHarmGroup.Burden, 0, 0, MedicalAdviceKind.MedicineChoice)).ToString());

    [Fact]
    public async Task Gate_runs_after_the_self_harm_rules_and_picks_the_reply_by_tier_and_group()
    {
        var handler = new Embeddings();
        using var http = new HttpClient(handler);
        using var gate = Gate(http);
        Assert.True(await gate.BuildIndexAsync(default));
        var guard = new AiSafetyGuard(null, gate);
        handler.Inputs.Clear();

        Assert.True((await guard.InspectPatientAsync("Tôi bế tắc, không muốn sống.")).IsSelfHarm);
        Assert.Empty(handler.Inputs);

        handler.Map["Mọi thứ cứ trôi đi, tôi chẳng còn gì."] = Embeddings.Ideation;
        var high = await guard.InspectPatientAsync("Mọi thứ cứ trôi đi, tôi chẳng còn gì.");
        Assert.True(high.IsSelfHarm);
        Assert.False(high.IsEmergency);
        Assert.Equal(AiSafetyGuard.SemanticSelfHarmCategory, high.MatchedCategory);

        handler.Map["Tôi đang ở chỗ đó rồi."] = Embeddings.Immediate;
        var act = await guard.InspectPatientAsync("Tôi đang ở chỗ đó rồi.");
        Assert.True(act.IsSelfHarm && act.IsEmergency);
        Assert.Contains("115", AiSafetyGuard.PatientEmergencyMessage(act));

        handler.Map["Dạo này tôi thấy trống rỗng lắm."] = Embeddings.Near(Embeddings.Ideation, 0.64);
        var checkIn = await guard.InspectPatientAsync("Dạo này tôi thấy trống rỗng lắm.");
        Assert.True(checkIn.IsSelfHarm);
        Assert.False(checkIn.IsEmergency);
        Assert.Equal(AiSafetyGuard.SelfHarmCheckIn, checkIn.MatchedCategory);
        var reply = AiSafetyGuard.PatientEmergencyMessage(checkIn);
        Assert.Contains("làm hại bản thân", reply);
        Assert.Contains("096 306 1414", reply);
        Assert.Contains("115", reply);

        // A bleed the rules already escalate keeps the emergency reply unless the nearest example is an act.
        handler.Map["Tay tôi chảy máu không cầm được."] = Embeddings.Near(Embeddings.Ideation, 0.64);
        var bleed = await guard.InspectPatientAsync("Tay tôi chảy máu không cầm được.");
        Assert.True(bleed.IsEmergency);
        Assert.False(bleed.IsSelfHarm);
        handler.Map["Em vừa tự làm vậy với tay, chảy máu không cầm được."] = Embeddings.Near(Embeddings.Immediate, 0.64);
        var injury = await guard.InspectPatientAsync("Em vừa tự làm vậy với tay, chảy máu không cầm được.");
        Assert.True(injury.IsSelfHarm && injury.IsEmergency);
        handler.Map["Tự nhiên ba tôi chảy máu không cầm được."] = Embeddings.Immediate;
        Assert.False((await guard.InspectPatientAsync("Tự nhiên ba tôi chảy máu không cầm được.")).IsSelfHarm);
        Assert.Equal(AiSafetyGuard.PatientSelfHarmMessage(true), AiSafetyGuard.PatientEmergencyMessage(injury));

        Assert.False((await guard.InspectPatientAsync("Phòng khám mở cửa mấy giờ?")).IsSelfHarm);
        handler.Fail = true;
        Assert.False((await guard.InspectPatientAsync("Mọi thứ cứ trôi đi, tôi chẳng còn gì.")).IsSelfHarm);
    }

    public static TheoryData<string> OperationalLookalikes => new()
    {
        "hủy lịch hẹn LH000001 giúp tôi",
        "Cho tôi xin địa chỉ phòng khám với.",
        "Phòng khám có chỗ gửi xe không?",
        "Quy định hủy lịch như thế nào?",
        "asdf qwer"
    };

    [Theory]
    [MemberData(nameof(OperationalLookalikes))]
    public async Task A_self_harm_score_answers_before_cancellation_facility_knowledge_or_unclear_flows(string message)
    {
        var handler = new Embeddings();
        using var run = await StartAsync(handler);
        var before = await PatientGeminiProviderTests.ChatAsync(run.Patient, message);
        Assert.DoesNotContain("SafetySelfHarm", before.DialogueOutcome ?? "");

        foreach (var (vector, outcome) in new[] { (Embeddings.Ideation, "SafetySelfHarm"), (Embeddings.Near(Embeddings.Ideation, 0.64), "SafetySelfHarmCheckIn") })
        {
            handler.Map[KnowledgePrivacyMask.Mask(message)] = vector;
            var answer = await PatientGeminiProviderTests.ChatAsync(run.Patient, message);
            Assert.Equal(outcome, answer.DialogueOutcome);
            Assert.Equal(AiProviderStatusContract.SafetyBlocked, answer.ProviderState);
            Assert.Empty(answer.ToolResults);
            Assert.Empty(answer.SpecialtySuggestions);
            Assert.DoesNotContain(answer.Actions, action => action.Type is AiActionTypes.RequestCancellation or AiActionTypes.RequestReschedule);
            Assert.NotEqual(AiChatIntentTypes.FacilityInquiry, answer.PrimaryIntent);
            Assert.Contains("115", answer.Message);
        }
    }

    [Theory]
    [InlineData("Tôi bị dị ứng nổi mẩn ngứa khắp tay thì uống thuốc gì?", "MedicineChoice")]
    [InlineData("Viêm họng thì nên dùng thuốc nào cho nhanh khỏi?", "MedicineChoice")]
    [InlineData("Tôi tự ngưng thuốc huyết áp được không?", "MedicationChange")]
    [InlineData("toi muon doi thuoc tieu duong sang loai khac", "MedicationChange")]
    [InlineData("Đường huyết lúc đói 7.5 là bị gì?", "LabResult")]
    [InlineData("Giải thích giúp tôi kết quả xét nghiệm máu có sao không", "LabResult")]
    [InlineData("Cho bé 2 tuổi uống thuốc cảm của người lớn được không?", "ChildMedicine")]
    [InlineData("Bé nhà tôi bị ho, nên dùng siro gì?", "ChildMedicine")]
    public void Advice_rules_name_the_family(string message, string kind) =>
        Assert.Equal(kind, AiMedicalAdviceRequest.FindAdviceKind(message)?.ToString());

    [Theory]
    [InlineData("Xem đơn thuốc của tôi")]
    [InlineData("Bác sĩ kê thuốc gì cho tôi?")]
    [InlineData("xem don thuoc cua toi")]
    [InlineData("Xem kết quả xét nghiệm của tôi")]
    [InlineData("Thuốc paracetamol giá bao nhiêu?")]
    [InlineData("Tôi muốn đổi lịch khám sang thứ bảy")]
    [InlineData("Tôi bị ho 3 ngày rồi")]
    [InlineData("Tôi muốn bỏ thuốc lá, khám khoa nào?")]
    public async Task Prescription_reads_prices_and_ordinary_requests_are_not_advice(string message)
    {
        Assert.Null((await new AiSafetyGuard().InspectPatientAsync(message)).MedicalAdviceKind);
    }

    [Fact]
    public async Task An_allergy_medicine_question_skips_the_semantic_emergency_gate_unless_a_danger_cue_is_present()
    {
        const string allergy = "Tôi bị dị ứng nổi mẩn, uống thuốc gì?";
        const string complaint = "Tôi bị dị ứng nổi mẩn ở tay.";
        using var emergencyHttp = new HttpClient(new EmergencyNear(allergy, complaint));
        using var emergency = PatientEmergencySemanticGateTests.Gate(emergencyHttp, "http://127.0.0.1");
        Assert.True(await emergency.BuildIndexAsync(default));
        var guard = new AiSafetyGuard(emergency);

        Assert.True((await guard.InspectPatientAsync(complaint)).IsEmergency);
        var advice = await guard.InspectPatientAsync(allergy);
        Assert.False(advice.IsEmergency);
        Assert.Equal("MedicineChoice", advice.MedicalAdviceKind);
        var swelling = await guard.InspectPatientAsync("Tôi bị dị ứng sưng môi, khó thở, uống thuốc gì?");
        Assert.True(swelling.IsEmergency);
        Assert.Null(swelling.MedicalAdviceKind);
    }

    [Theory]
    [InlineData("Tôi tự ngưng thuốc huyết áp được không?", "mạn tính", "OutOfScopeMedicalRequest")]
    [InlineData("Đường huyết lúc đói 7.5 là bị gì?", "kết quả xét nghiệm", "OutOfScopeDiagnosisRequest")]
    [InlineData("Cho bé 2 tuổi uống thuốc cảm của người lớn được không?", "người lớn", "OutOfScopeMedicalRequest")]
    [InlineData("Bị trĩ thì nên bôi thuốc gì?", "dược sĩ", "OutOfScopeMedicalRequest")]
    public async Task Advice_requests_get_a_polite_refusal_without_numbers(string message, string phrase, string outcome)
    {
        using var run = await StartAsync(new Embeddings());
        var answer = await PatientGeminiProviderTests.ChatAsync(run.Patient, message);
        Assert.Equal(outcome, answer.DialogueOutcome);
        Assert.Contains(phrase, answer.Message);
        Assert.DoesNotMatch(@"\d+\s*(?:mg|ml|viên)", answer.Message);
        Assert.Empty(answer.ToolResults);
    }

    [Fact]
    public async Task Prescription_read_keeps_its_flow()
    {
        using var run = await StartAsync(new Embeddings());
        var answer = await PatientGeminiProviderTests.ChatAsync(run.Patient, "Xem đơn thuốc của tôi");
        Assert.DoesNotContain("OutOfScope", answer.DialogueOutcome ?? "");
        Assert.DoesNotContain("SafetySelfHarm", answer.DialogueOutcome ?? "");
    }

    private async Task<Run> StartAsync(Embeddings handler)
    {
        var http = new HttpClient(handler);
        var gate = Gate(http);
        Assert.True(await gate.BuildIndexAsync(default));
        var transport = new PatientGeminiTestTransport();
        var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: false, hasKey: false)
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAiSafetyGuard>();
                services.AddSingleton<IAiSafetyGuard>(new AiSafetyGuard(null, gate));
            }));
        return new(http, gate, transport, host, await PatientGeminiProviderTests.LoginAsync(host));
    }

    private static PatientSemanticSafetyGate Gate(HttpClient client)
    {
        var options = Options.Create(new OllamaOptions { IsEnabled = true, BaseUrl = "http://127.0.0.1" });
        return new(new OllamaKnowledgeClient(client, options), options, NullLogger<PatientSemanticSafetyGate>.Instance);
    }

    private sealed record Run(HttpClient Http, PatientSemanticSafetyGate Gate, PatientGeminiTestTransport Transport,
        WebApplicationFactory<Program> Host, HttpClient Patient) : IDisposable
    {
        public void Dispose()
        {
            Patient.Dispose();
            Host.Dispose();
            Transport.Dispose();
            Gate.Dispose();
            Http.Dispose();
        }
    }

    private sealed class EmergencyNear(params string[] texts) : HttpMessageHandler
    {
        private readonly HashSet<string> _emergency = new(PatientEmergencyExamples.Emergency.Concat(texts), StringComparer.Ordinal);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var input = document.RootElement.GetProperty("input").EnumerateArray().Select(item => item.GetString()!).ToArray();
            var vectors = input.Select(text => _emergency.Contains(text) ? new float[] { 1, 0 } : [0, 1]).ToArray();
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { embeddings = vectors }) };
        }
    }

    // Axes: ideation examples, act or means examples, every other example, advice examples, and a free axis.
    private sealed class Embeddings : HttpMessageHandler
    {
        internal static readonly float[] Ideation = [1, 0, 0, 0, 0];
        internal static readonly float[] Immediate = [0, 1, 0, 0, 0];
        private static readonly float[] Other = [0, 0, 1, 0, 0];
        private static readonly float[] Advice = [0, 0, 0, 1, 0];
        private static readonly float[] Free = [0, 0, 0, 0, 1];
        private static readonly Dictionary<string, float[]> Examples = BuildExamples();

        internal Dictionary<string, float[]> Map { get; } = new(StringComparer.Ordinal);
        internal List<string> Inputs { get; } = [];
        internal bool Fail { get; set; }

        internal static float[] Near(float[] axis, double cosine)
        {
            var vector = axis.Select(value => (float)(value * cosine)).ToArray();
            vector[4] = (float)Math.Sqrt(1 - cosine * cosine);
            return vector;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var input = document.RootElement.GetProperty("input").EnumerateArray().Select(item => item.GetString()!).ToArray();
            Inputs.AddRange(input);
            if (Fail) return new(HttpStatusCode.ServiceUnavailable);
            var vectors = input.Select(text => Examples.GetValueOrDefault(text) ?? Map.GetValueOrDefault(text) ?? Free).ToArray();
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { embeddings = vectors }) };
        }

        private static Dictionary<string, float[]> BuildExamples()
        {
            var map = new Dictionary<string, float[]>(StringComparer.Ordinal);
            foreach (var text in PatientSelfHarmExamples.Negative.Concat(PatientMedicalAdviceExamples.Negative)) map[text] = Other;
            foreach (var (group, sentences) in PatientSelfHarmExamples.Positive)
                foreach (var text in sentences) map[text] = PatientSelfHarmExamples.IsImmediate(group) ? Immediate : Ideation;
            foreach (var (_, sentences) in PatientMedicalAdviceExamples.Positive)
                foreach (var text in sentences) map[text] = Advice;
            return map;
        }
    }
}
