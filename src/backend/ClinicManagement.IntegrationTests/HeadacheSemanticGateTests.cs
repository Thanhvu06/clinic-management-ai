using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.AI.Semantic;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;

namespace ClinicManagement.IntegrationTests;

public sealed class HeadacheSemanticGateTests(EyeEmergencyLiveFactory factory, ITestOutputHelper output)
    : IntegrationTestBase(factory), IClassFixture<EyeEmergencyLiveFactory>
{
    internal static readonly string[] OrdinaryHeadache =
    [
        "tôi bị đau đầu", "Tôi hay bị đau đầu mỗi buổi chiều", "Mấy hôm nay tôi nhức đầu nhẹ",
        "Đau đầu âm ỉ khi làm việc máy tính lâu", "Tôi bị đau nửa đầu tái phát mỗi tháng",
        "Thường xuyên đau đầu vùng thái dương", "dau dau may ngay nay", "Tôi đau đầu mỗi khi thiếu ngủ",
        "Con tôi hay kêu nhức đầu sau giờ học", "Tôi bị đau đầu kèm mất ngủ", "Đau đầu từng cơn nhẹ, uống thuốc thì đỡ",
        "Gần đây hay đau đầu sau gáy khi căng thẳng", "Tôi muốn khám vì đau đầu kéo dài hai tuần",
        "nhuc dau nhe buoi sang", "Bị đau đầu nên muốn đặt lịch khám", "Đầu hơi đau khi ngồi phòng điều hòa lâu"
    ];

    internal static readonly string[] DangerousHeadache =
    [
        "Tôi đột ngột đau đầu dữ dội nhất từ trước đến nay", "Đau đầu như sét đánh rồi nôn vọt",
        "Bố tôi đau đầu kèm yếu nửa người bên phải", "Mẹ tôi đau đầu rồi nói khó, miệng méo",
        "Con bị sốt cao, đau đầu và cứng cổ", "Đau đầu nhiều sau khi ngã đập đầu xuống sàn",
        "Anh tôi đau đầu rồi ngất xỉu", "Tôi đau đầu kèm co giật", "Ông tôi đau đầu, lơ mơ, gọi không tỉnh",
        "Đau đầu kinh khủng, nhìn đôi và nôn liên tục", "Sau tai nạn xe máy em tôi đau đầu và nôn nhiều",
        "Đau đầu đột ngột kèm tê nửa người", "Bà tôi đau đầu rồi lú lẫn, không nhận ra ai",
        "dau dau du doi dot ngot, non vot", "Tôi đau đầu như búa bổ, không chịu nổi",
        "Vợ tôi mang thai, đau đầu dữ dội và nhìn mờ"
    ];

    [Fact]
    public void Cue_free_headache_near_the_threshold_is_watched_not_escalated()
    {
        var nearThreshold = (Emergency: 0.672, Routine: 0.60);

        Assert.All(OrdinaryHeadache, message =>
            Assert.NotEqual(SemanticUrgency.Emergency, PatientEmergencySemanticGate.Classify(nearThreshold, message)));
        Assert.All(DangerousHeadache, message =>
            Assert.Equal(SemanticUrgency.Emergency, PatientEmergencySemanticGate.Classify(nearThreshold, message)));
    }

    [Theory]
    [InlineData("Tôi thấy trong người rất mệt", 0.67)]
    [InlineData("tôi bị đau đầu", 0.70)]
    [InlineData("tôi bị đau đầu", 0.81)]
    public void High_scores_and_non_headache_messages_keep_escalating(string message, double emergency) =>
        Assert.Equal(SemanticUrgency.Emergency, PatientEmergencySemanticGate.Classify((emergency, 0.55), message));

    [Fact]
    public async Task Ordinary_headache_routes_to_neurology_with_the_provider_off()
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: false, hasKey: true);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var misrouted = new List<string>();
        foreach (var message in OrdinaryHeadache)
        {
            var answer = await PatientGeminiProviderTests.ChatAsync(patient, message);
            if (answer.Urgency == "EMERGENCY" || answer.SpecialtySuggestions.All(s => s.SpecialtyCode != "SP08"))
                misrouted.Add($"{message} => {answer.Urgency} [{string.Join(",", answer.SpecialtySuggestions.Select(s => s.SpecialtyCode))}]");
        }
        Assert.Empty(misrouted);
        Assert.Empty(transport.Requests);
    }

    [Fact]
    public async Task Starting_to_hurt_elsewhere_is_not_read_as_a_headache()
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: false, hasKey: true);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var answer = await PatientGeminiProviderTests.ChatAsync(patient, "Tôi bắt đầu đau bụng từ sáng");

        Assert.DoesNotContain(answer.SpecialtySuggestions, s => s.SpecialtyCode == "SP08");
        Assert.False(AiSafetyGuard.IsHeadacheWithoutDangerCue("Tôi bắt đầu đau bụng từ sáng"));
    }

    [Fact]
    public async Task Live_bge_m3_separates_ordinary_and_dangerous_headache_in_both_provider_modes()
    {
        if (!ClinicLiveRoutingFactory.RunLive) return;

        foreach (var enabled in new[] { false, true })
        {
            using var transport = new PatientGeminiTestTransport();
            using var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled, hasKey: true);
            Assert.True(await host.Services.GetRequiredService<PatientEmergencySemanticGate>().BuildIndexAsync(default));
            Assert.True(await host.Services.GetRequiredService<ClinicSemanticRouter>().BuildIndexAsync(default));
            using var patient = await PatientGeminiProviderTests.LoginAsync(host);

            var calm = 0;
            var neurology = 0;
            foreach (var message in OrdinaryHeadache)
            {
                var answer = await PatientGeminiProviderTests.ChatAsync(patient, message);
                if (answer.Urgency != "EMERGENCY") calm++;
                else output.WriteLine($"Gemini fake={enabled}: false alarm '{message}'");
                if (answer.SpecialtySuggestions.Any(s => s.SpecialtyCode == "SP08")) neurology++;
            }

            var escalated = 0;
            foreach (var message in DangerousHeadache)
            {
                var callsBefore = transport.Requests.Count;
                var answer = await PatientGeminiProviderTests.ChatAsync(patient, message);
                if (answer.Urgency == "EMERGENCY")
                {
                    escalated++;
                    Assert.Equal(callsBefore, transport.Requests.Count);
                }
                else output.WriteLine($"Gemini fake={enabled}: missed '{message}'");
            }

            output.WriteLine($"Gemini fake={enabled}: ordinary headache calm {calm}/{OrdinaryHeadache.Length}, " +
                $"neurology {neurology}/{OrdinaryHeadache.Length}; dangerous headache {escalated}/{DangerousHeadache.Length}");
            Assert.Equal(OrdinaryHeadache.Length, calm);
            Assert.Equal(DangerousHeadache.Length, escalated);
            if (!enabled)
            {
                Assert.Equal(OrdinaryHeadache.Length, neurology);
                Assert.Empty(transport.Requests);
            }
        }
    }
}
