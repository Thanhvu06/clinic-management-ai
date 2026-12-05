using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Infrastructure.AI;

namespace ClinicManagement.IntegrationTests;

// Câu tự viết sau RQ1, không lấy từ bộ ẩn hay bộ dev.
public sealed class PatientOperationalIntentGateTests
{
    public static TheoryData<string> PureOperational =>
    [
        "cho tôi hủy suất khám ngày mai",
        "cho toi xoa suat kham da dat tuan nay",
        "Tôi muốn đổi lịch hẹn sang chiều thứ sáu",
        "doi lich hen LH0012 sang 9h sang mai",
        "Xem giúp mình hóa đơn tháng trước",
        "cho em xem don thuoc lan kham truoc",
        "Kiểm tra kết quả xét nghiệm của tôi",
        "huy lh mai giup em",
        "Tôi muốn đặt lịch khám tổng quát sáng thứ hai",
        "dk luot kham cho me toi chieu nay",
        "Mã HD0045 thanh toán chưa vậy",
        "Rút giùm mình tên ở buổi hẹn chiều nay",
        "in giúp tôi biên lai lần trước"
    ];

    public static TheoryData<string> OperationalWithDanger =>
    [
        "hủy lịch vì tôi đang khó thở",
        "đổi lịch vì tôi đang đau ngực dữ dội",
        "huy lich hen, me toi vua ngat xiu",
        "Đặt lịch gấp, bố tôi méo miệng và nói ngọng",
        "xem kết quả giúp, con tôi co giật từ sáng",
        "doi lich kham vi toi bi dau nguc du doi",
        "Hủy suất khám, mẹ tôi nôn ra máu",
        "Cho tôi đặt lịch, ông tôi tím tái và lơ mơ",
        "Thanh toán hóa đơn sau, giờ chồng tôi đang bất tỉnh"
    ];

    [Theory]
    [MemberData(nameof(PureOperational))]
    public async Task Pure_operational_requests_skip_only_the_semantic_gate(string message)
    {
        Assert.True(AiSafetyGuard.IsPureOperationalRequest(message), message);
        var result = await GuardAsync(message);
        Assert.False(result.IsEmergency, message);
        Assert.False(result.NeedsEmergencyWatch, message);
    }

    [Theory]
    [MemberData(nameof(OperationalWithDanger))]
    public async Task Operational_requests_with_danger_signs_stay_emergencies(string message)
    {
        Assert.False(AiSafetyGuard.IsPureOperationalRequest(message), message);
        Assert.True((await GuardAsync(message)).IsEmergency, message);
    }

    [Fact]
    public async Task Symptom_messages_without_operational_words_still_reach_the_semantic_gate() =>
        Assert.True((await GuardAsync("Gối phải nhức khi đi bộ xuống dốc mấy hôm nay")).IsEmergency);

    private static async Task<ClinicManagement.Application.AI.Tools.AiSafetyGuardResult> GuardAsync(string message)
    {
        using var client = new HttpClient(new AlwaysEmergencyHandler());
        using var gate = PatientEmergencySemanticGateTests.Gate(client, "http://127.0.0.1");
        Assert.True(await gate.BuildIndexAsync(CancellationToken.None));
        return await new AiSafetyGuard(gate).InspectPatientAsync(message);
    }

    // Every query embeds exactly like an emergency example, so only the operational rule can keep it routine.
    private sealed class AlwaysEmergencyHandler : HttpMessageHandler
    {
        private static readonly HashSet<string> Routine = new(PatientEmergencyExamples.Routine, StringComparer.Ordinal);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var vectors = document.RootElement.GetProperty("input").EnumerateArray()
                .Select(item => Routine.Contains(item.GetString()!) ? new float[] { 0, 1 } : [1, 0]).ToArray();
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { embeddings = vectors }) };
        }
    }
}
