using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Knowledge;
using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.Appointments;
using ClinicManagement.Infrastructure.Authentication;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ClinicManagement.IntegrationTests;

public sealed class PatientStrokeAndOwnDataTests : IDisposable
{
    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite("Data Source=:memory:").Options);
    private readonly Mock<IClinicKnowledgeAnswerer> _knowledge = new();
    private readonly Mock<IAiSpecialtySuggestionProvider> _provider = new();

    public void Dispose() => _db.Dispose();

    private async Task<AiChatResponseDto> ChatAsync(string message)
    {
        await _db.Database.OpenConnectionAsync();
        await _db.Database.EnsureCreatedAsync();
        var clock = new DateTimeProvider();
        var classifier = new VietnameseIntentClassifier();
        var safety = new AiSafetyGuard();
        var service = new AiSpecialtyService(_db, _provider.Object, new ClinicAiContextService(_db, clock),
            clock, NullLogger<AiSpecialtyService>.Instance, new AppointmentAvailabilityPolicy(_db, clock),
            new CurrentUserService(new HttpContextAccessor()), intentClassifier: classifier, safetyGuard: safety,
            conversationPipeline: new AiConversationPipeline(classifier, safety), knowledgeAnswerer: _knowledge.Object);
        return await service.ChatAsync(new AiChatRequestDto { Message = message });
    }

    [Theory]
    [InlineData("chong toi dot quy roi phai lam sao")]
    [InlineData("Chồng tôi bị đột quỵ")]
    [InlineData("bo bi dot quy")]
    [InlineData("Mẹ vừa đột quỵ gọi số nào")]
    [InlineData("Anh tôi đang tai biến")]
    [InlineData("ba dang tai bien")]
    [InlineData("Bà mới bị tai biến rồi")]
    [InlineData("Ba đột quỵ rồi, có chờ đặt lịch không?")]
    [InlineData("Mẹ từng đột quỵ nhưng nay lại bị đột quỵ")]
    public async Task Direct_stroke_report_without_embeddings_goes_to_115(string message)
    {
        var reply = await ChatAsync(message);
        Assert.Equal("EMERGENCY", reply.Urgency);
        Assert.Contains("115", reply.Message);
        Assert.Contains(reply.Actions, a => a.Payload.TargetUrl == "tel:115");
        Assert.Empty(_provider.Invocations);
        Assert.Empty(_knowledge.Invocations);
    }

    [Theory]
    [InlineData("mẹ tôi từng bị đột quỵ năm ngoái, giờ khám khoa nào")]
    [InlineData("đặt lịch tái khám sau đột quỵ")]
    [InlineData("khám tầm soát đột quỵ giá bao nhiêu")]
    [InlineData("bố em bị tai biến 2 năm trước muốn khám định kỳ")]
    [InlineData("bác sĩ nào chữa di chứng tai biến")]
    [InlineData("tai biến khi truyền thuốc là gì")]
    [InlineData("em khong bi dot quy")]
    [InlineData("Bố từng đột quỵ rồi, muốn khám lại")]
    public async Task History_or_information_is_not_a_current_stroke(string message) =>
        Assert.NotEqual("EMERGENCY", (await ChatAsync(message)).Urgency);

    [Theory]
    [InlineData("Tôi còn kết quả cận lâm sàng nào chưa được công bố không?")]
    [InlineData("Em còn kết quả cận lâm sàng nào đang chờ không?")]
    public async Task Guest_needs_login_for_personal_results(string message)
    {
        var reply = await ChatAsync(message);
        Assert.Contains("đăng nhập", reply.Message);
        Assert.Empty(reply.Sources);
        Assert.Empty(_knowledge.Invocations);
    }

    [Fact]
    public async Task Guest_can_still_ask_about_general_turnaround()
    {
        var chunk = new MarkdownKnowledgeCatalog().Chunks.First(c => c.Source.DocId == "diagnostic-results");
        _knowledge.Setup(x => x.AnswerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new KnowledgeAnswer(chunk.Text, [chunk.Source], false, false));
        var reply = await ChatAsync("Bao lâu có kết quả cận lâm sàng?");
        Assert.Equal("diagnostic-results", Assert.Single(reply.Sources).DocId);
        Assert.Single(_knowledge.Invocations);
    }
}
