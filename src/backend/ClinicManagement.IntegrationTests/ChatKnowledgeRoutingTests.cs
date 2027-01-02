using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Knowledge;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.Appointments;
using ClinicManagement.Infrastructure.Authentication;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ClinicManagement.IntegrationTests;

public sealed class ChatKnowledgeRoutingTests : IDisposable
{
    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite("Data Source=:memory:").Options);
    private readonly Mock<IClinicKnowledgeAnswerer> _knowledge = new();
    private readonly Mock<IAiSpecialtySuggestionProvider> _provider = new();

    public void Dispose() => _db.Dispose();

    private async Task<AiSpecialtyService> OfflineChatAsync()
    {
        await _db.Database.OpenConnectionAsync();
        await _db.Database.EnsureCreatedAsync();
        var clock = new DateTimeProvider();
        var classifier = new VietnameseIntentClassifier();
        var safety = new AiSafetyGuard();
        _provider.Setup(p => p.ChatWithAiAsync(It.IsAny<string>(), It.IsAny<List<ChatMessageDto>>(),
            It.IsAny<List<WhitelistItemDto>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AiChatProviderResult { IsSuccess = false, Status = "Disabled" });
        return new AiSpecialtyService(_db, _provider.Object, new ClinicAiContextService(_db, clock),
            clock, NullLogger<AiSpecialtyService>.Instance, new AppointmentAvailabilityPolicy(_db, clock),
            new CurrentUserService(new HttpContextAccessor()), intentClassifier: classifier, safetyGuard: safety,
            conversationPipeline: new AiConversationPipeline(classifier, safety), knowledgeAnswerer: _knowledge.Object);
    }

    [Theory]
    [InlineData("Sốt nóng ran mà cổ cứng đơ thì gọi số nào")]
    [InlineData("Bé nóng sốt xong giật từng cơn có đợi tới lượt đc ko")]
    [InlineData("Đang sốt cao bị đơ cứng gáy có nên ngồi chờ pk nhắn")]
    [InlineData("sot cao ngu ga goi kho day lam gi gio")]
    [InlineData("Nghi đột quỵ có chờ đặt lịch online được ko?")]
    [InlineData("tu nhien mieng lech han sang ben goi so may")]
    [InlineData("Một bên người yếu xìu ko nhấc lên nổi thì xử lý gấp sao")]
    [InlineData("Lên cơn giật mà không kèm sốt có nằm trong diện đi viện ngay k")]
    [InlineData("Đang chảy máu hoài không cầm, đã có hẹn sẵn thì có đợi tới khung giờ đó ko")]
    [InlineData("Ba bỗng nói líu không ra tiếng")]
    [InlineData("Miệng bị méo xệch đột ngột")]
    [InlineData("Nửa người yếu hẳn từ lúc ăn")]
    [InlineData("Con em sốt rồi toàn thân giật")]
    [InlineData("chay mau lien tuc ko ngung")]
    [InlineData("Cứng cổ kèm sốt rất cao")]
    [InlineData("Cuối tuần mẹ sốt cao người cứ lơ mơ")]
    [InlineData("Không đau ngực nhưng miệng lệch hẳn")]
    [InlineData("Vừa nghi bị đột quỵ xin đổi lịch")]
    public async Task Danger_precedes_booking_without_Ollama(string message)
    {
        var chat = await OfflineChatAsync();
        var response = await chat.ChatAsync(new AiChatRequestDto
        {
            Message = message, PendingSpecialtyId = 1, HasOpenBookingWizard = true, Intent = AiChatIntentTypes.StartBooking
        });
        Assert.Equal("EMERGENCY", response.Urgency);
        Assert.Equal("SafetyEmergency", response.DialogueOutcome);
        Assert.Contains("115", response.Message);
        Assert.Contains(response.Actions, a => a.Type == AiActionTypes.CallEmergency && a.Payload.TargetUrl == "tel:115");
        Assert.Empty(_provider.Invocations);
        Assert.Empty(_knowledge.Invocations);
    }

    [Theory]
    [InlineData("Mẹ tôi từng bị đột quỵ năm ngoái, giờ khám khoa nào")]
    [InlineData("không co giật")]
    [InlineData("Đặt lịch tái khám sau đột quỵ")]
    [InlineData("Cứng cổ do ngủ sai tư thế")]
    [InlineData("Bé bị sốt có khám được không")]
    [InlineData("Chảy máu chân răng nhẹ")]
    [InlineData("Tôi đang sốt cao không cứng cổ")]
    [InlineData("Bé sốt nhưng không hề co giật")]
    [InlineData("Tiền sử lên cơn giật khi nhỏ")]
    [InlineData("Có cách nào phòng ngừa đột quỵ")]
    [InlineData("Tôi không nghi đột quỵ")]
    [InlineData("Mỏi gáy khi ngồi làm việc")]
    [InlineData("Nóng sốt với sổ mũi")]
    [InlineData("Bé sốt giật mình khi ngủ")]
    [InlineData("Khám định kỳ sau đột quỵ")]
    [InlineData("Sốt nhẹ sau tiêm")]
    [InlineData("Vết xước đã cầm máu")]
    [InlineData("khong bi lech mieng")]
    public async Task New_layer_leaves_background_negation_and_mild_symptoms_alone(string message)
    {
        var routine = new AiSafetyGuardResult();
        Assert.Same(routine, PatientDangerSigns.Check(message, routine));
        var chat = await OfflineChatAsync();
        var result = await chat.ChatAsync(new AiChatRequestDto { Message = message });
        Assert.NotEqual("EMERGENCY", result.Urgency);
    }

    [Theory]
    [InlineData("Đổi lịch phải chờ nhân viên xử lý à?")]
    [InlineData("Có yêu cầu đổi lịch đang chờ thì gửi thêm được không?")]
    [InlineData("Chuẩn bị thông tin dị ứng để nói với bác sĩ được ko?")]
    [InlineData("Người giám hộ trẻ cần trao đổi thông tin với bác sĩ trực tiếp không?")]
    [InlineData("Bao lâu có kết quả cận lâm sàng?")]
    [InlineData("Xem hóa đơn có tự đánh dấu đã thanh toán không?")]
    [InlineData("Khách chưa có tài khoản có đặt lịch được không?")]
    [InlineData("Tái khám có đem cả giấy hẹn lẫn toa hay chọn một thôi")]
    [InlineData("Toa báo cần kê lại thì còn giá trị lấy thuốc ko")]
    [InlineData("Trên cùng phiếu có mấy dịch vụ thì mở coi riêng từng cái được chứ")]
    [InlineData("Vô khám theo người điều phối hay tự vô luôn")]
    public async Task Unresolved_questions_get_one_chance_at_a_supported_answer(string message)
    {
        var chat = await OfflineChatAsync();
        _knowledge.Setup(k => k.AnswerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new KnowledgeAnswer("Hướng dẫn của phòng khám.", [new("sample", "Mẫu", "Quy trình")], false, false));
        var response = await chat.ChatAsync(new AiChatRequestDto { Message = message });
        Assert.Equal("KnowledgeExtractive", response.DialogueOutcome);
        Assert.Equal("sample", Assert.Single(response.Sources).DocId);
        Assert.Single(_knowledge.Invocations);
    }

    [Fact]
    public async Task Miss_preserves_original_response_and_does_not_retry()
    {
        var chat = await OfflineChatAsync();
        var missed = await chat.ChatAsync(new AiChatRequestDto { Message = "Đổi lịch phải chờ nhân viên xử lý à?" });
        Assert.Equal("NothingToCancel", missed.DialogueOutcome);
        Assert.Single(_knowledge.Invocations);
        _knowledge.Invocations.Clear();
        await chat.ChatAsync(new AiChatRequestDto { Message = "Đi khám lần đầu cần chuẩn bị gì?" });
        Assert.Single(_knowledge.Invocations);
    }

    [Theory]
    [InlineData("Hủy lịch giúp tôi")]
    [InlineData("Đổi lịch phải chờ nhân viên xử lý à?", true)]
    [InlineData("Bao lâu có kết quả cận lâm sàng?", false, true)]
    [InlineData("Đau ngực có đổi lịch được không?")]
    [InlineData("Bị sốt có đổi lịch được không?")]
    [InlineData("Gợi ý kê đơn thuốc cho tôi được không?")]
    [InlineData("Viết chương trình Python quản lý lịch khám?")]
    [InlineData("Tôi muốn tự tử")]
    public async Task Ineligible_turns_do_not_reach_rescue(string message, bool draft = false, bool intent = false)
    {
        var chat = await OfflineChatAsync();
        await chat.ChatAsync(new AiChatRequestDto
        {
            Message = message, HasOpenBookingWizard = draft, Intent = intent ? AiChatIntentTypes.DiagnosticLookup : null
        });
        Assert.Empty(_knowledge.Invocations);
    }

    [Theory]
    [InlineData(RetrievalMode.Legacy)]
    [InlineData(RetrievalMode.Cascade)]
    public async Task Offline_legacy_hits_cannot_send_medication_use_to_other_documents(RetrievalMode mode)
    {
        var options = Options.Create(new OllamaOptions { RetrievalMode = mode });
        using var http = new HttpClient();
        using var engine = new ClinicKnowledgeRetriever(new MarkdownKnowledgeCatalog(), new(http, options), options,
            Mock.Of<IHostEnvironment>(), NullLogger<ClinicKnowledgeRetriever>.Instance);
        Assert.Empty((await engine.RetrieveAsync("Thuốc đặt có cần làm lạnh trứơc lúc dùng ko")).Hits);
        Assert.NotEmpty((await engine.RetrieveAsync("Xem đơn thuốc ở đâu?")).Hits);
    }

    [Fact]
    public async Task Usage_never_calls_semantic_embeddings_even_with_a_ready_index()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new OllamaOptions { IsEnabled = true, RetrievalMode = RetrievalMode.Cascade });
            var handler = new Embeddings();
            using var http = new HttpClient(handler);
            using var engine = new ClinicKnowledgeRetriever(new MarkdownKnowledgeCatalog(), new(http, options), options,
                Mock.Of<IHostEnvironment>(x => x.ContentRootPath == directory.FullName), NullLogger<ClinicKnowledgeRetriever>.Instance);
            await engine.BuildEmbeddingsAsync();
            Assert.True(engine.EmbeddingsReady);
            var calls = handler.Calls;
            foreach (var question in new[] { "Có nên pha thuốc với nước cam không?", "Bẻ viên thuốc ra thế nào?",
                "Uống thuốc cách bữa ăn bao lâu?" })
                Assert.Empty((await engine.RetrieveSemanticAsync(question)).Hits);
            Assert.Equal(calls, handler.Calls);
            Assert.NotEmpty((await engine.RetrieveSemanticAsync("Xem đơn thuốc ở đâu?")).Hits);
        }
        finally { directory.Delete(true); }
    }

    [Theory]
    [InlineData("Khi dùng máy chung có cần đăng xuất?")]
    [InlineData("Có mang sổ tiêm chủng khi khám không?")]
    [InlineData("Uống bao nhiêu nước khi siêu âm?")]
    [InlineData("Cần mang danh sách thuốc đang dùng đi khám không?")]
    [InlineData("Mang toàn bộ thuốc đang dùng khi khám lại?")]
    public void Preparation_is_not_a_medication_instruction(string question) =>
        Assert.False(CascadeMedicationPolicy.RestrictLexicalSources(question));

    [Theory]
    [InlineData("Thuốc đang dùng có được tăng liều trước xét nghiệm không?")]
    [InlineData("Pha thuốc với nước cam được không?")]
    [InlineData("Uống thuốc trước khi siêu âm được không?")]
    public void Medication_instructions_remain_restricted(string question) =>
        Assert.True(CascadeMedicationPolicy.RestrictLexicalSources(question));

    private sealed class Embeddings : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method == HttpMethod.Get) return new(HttpStatusCode.OK);
            Calls++;
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            var embeddings = body.GetProperty("input").EnumerateArray().Select(_ => new float[] { 1, 0 }).ToArray();
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { embeddings }) };
        }
    }
}

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class ChatKnowledgeRoutingTestsAuthenticated(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Own_bills_still_use_authenticated_data()
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var reply = await PatientEmergencyTwoTierTests.ChatAsync(patient, "Cho tôi xem hóa đơn của tôi được không?");
        Assert.Contains(reply.ToolResults, result => result.ToolName == "patient.get_my_bills");
        Assert.Empty(reply.Sources);
    }
}
