using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Knowledge;
using ClinicManagement.Domain.Entities;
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

public sealed class VisitPreparationRoutingTests
{
    [Theory]
    // 4 câu từ bộ 15 câu cũ (9, 10, 13, 15)
    [InlineData("Đi khám sức khỏe tổng quát thì có cần nhịn ăn sáng trước khi đi không ạ?")]
    [InlineData("Mình đăng ký gói khám sức khỏe thì hôm đi khám có bắt buộc nhịn ăn không?")]
    [InlineData("Trẻ em đi xét nghiệm máu thì cần nhịn ăn bao nhiêu tiếng trước khi lấy mẫu ạ?")]
    [InlineData("Bé nhỏ đi siêu âm ổ bụng thì phải nhịn ăn mấy giờ, hay cho bé ăn uống thế nào cho đúng?")]
    // >= 12 cách nói khác, gồm cả không dấu
    [InlineData("Khám tổng quát sáng mai có phải nhịn đói không?")]
    [InlineData("goi kham tong quat co can nhin an khong")]
    [InlineData("di kham suc khoe co duoc an sang khong a")]
    [InlineData("Trước khi xét nghiệm đường huyết có được uống nước lọc không?")]
    [InlineData("truoc khi sieu am o bung uong nuoc the nao")]
    [InlineData("Đi khám lần đầu cần mang giấy tờ gì ạ?")]
    [InlineData("di kham can mang gi")]
    [InlineData("Chụp MRI cần chuẩn bị gì trước khi đi?")]
    [InlineData("chuan bi gi truoc khi di kham tong quat")]
    [InlineData("tre 4 tuoi di xet nghiem mau nhin an may tieng")]
    [InlineData("Em bé đi siêu âm bụng có cần nhịn ăn không?")]
    [InlineData("Tái khám cần mang theo giấy tờ gì?")]
    [InlineData("Buổi khám có kèm siêu âm thì ăn uống trước khi khám ra sao?")]
    [InlineData("goi kham suc khoe can chuan bi gi truoc ngay kham")]
    public void Recognizes_visit_preparation_questions_including_unaccented_phrasings(string message)
    {
        Assert.True(VisitPreparationQuestionPolicy.IsVisitPreparationQuestion(message));
    }

    [Theory]
    [InlineData("Gói khám tổng quát bao nhiêu tiền?")]
    [InlineData("Gói khám sức khỏe có những gì?")]
    [InlineData("Khám tổng quát giá bao nhiêu và có cần nhịn ăn không?")]
    [InlineData("Uống thuốc trước khi xét nghiệm thế nào?")]
    [InlineData("Paracetamol uống bao nhiêu viên mỗi ngày?")]
    [InlineData("Đang dùng thuốc huyết áp có nên ngừng trước khi khám không?")]
    [InlineData("Tôi bị đau đầu chóng mặt cần chuẩn bị gì?")]
    [InlineData("Bé bị sốt cao ăn uống thế nào?")]
    [InlineData("Đau ngực khó thở cần chuẩn bị gì?")]
    [InlineData("Mỡ máu cao cần ăn kiêng thế nào để giảm?")]
    [InlineData("Tiểu đường nên ăn kiêng chữa bệnh ra sao?")]
    [InlineData("Cho tôi đặt lịch khám tim cần chuẩn bị gì?")]
    [InlineData("Tôi muốn đặt lịch khám tổng quát sáng mai")]
    [InlineData("Đổi lịch hẹn sang chiều mai giúp tôi")]
    [InlineData("Hủy lịch hẹn ngày mai giúp mình")]
    [InlineData("Lượt khám ngoại trú hoàn tất thì kiểm tra giấy tờ gì?")]
    public void Excludes_pricing_medicine_symptoms_diet_actions_and_post_visit_questions(string message)
    {
        Assert.False(VisitPreparationQuestionPolicy.IsVisitPreparationQuestion(message));
    }

    [Theory]
    [InlineData("Bé nhỏ đi siêu âm ổ bụng thì phải nhịn ăn mấy giờ, hay cho bé ăn uống thế nào cho đúng?", false)]
    [InlineData("Đi khám tổng quát thì ăn uống thế nào trước khi đến?", false)]
    [InlineData("Uống thuốc trước khi xét nghiệm thế nào?", true)]
    [InlineData("Ăn uống xong uống thuốc kháng sinh thế nào?", true)]
    [InlineData("Paracetamol uống mấy viên một lần?", true)]
    [InlineData("Ngừng thuốc trước khi xét nghiệm mấy ngày?", true)]
    public void Cascade_medication_policy_ignores_eating_drinking_without_medicine_terms(string question, bool expected)
    {
        Assert.Equal(expected, CascadeMedicationPolicy.IsUseQuestion(question));
    }

    [Theory]
    [InlineData("Đi khám sức khỏe tổng quát thì có cần nhịn ăn sáng trước khi đi không ạ?")]
    [InlineData("Mình đăng ký gói khám sức khỏe thì hôm đi khám có bắt buộc nhịn ăn không?")]
    [InlineData("goi kham tong quat co can nhin an khong")]
    [InlineData("di kham lan dau can mang giay to gi")]
    public async Task Preparation_questions_route_to_RAG_instead_of_pricing(string message)
    {
        await using var db = await CreateDbAsync(withPackage: true, facilityPhone: "028 3812 3456");
        var answerer = new Mock<IClinicKnowledgeAnswerer>();
        answerer.Setup(a => a.AnswerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new KnowledgeAnswer(
                "Khám tổng quát có thể cần nhịn ăn tùy dịch vụ trong gói.",
                [new("prepare-visit", "Chuẩn bị trước khi khám", "Nhịn ăn khi khám thông thường và gói khám sức khỏe")],
                true, true));
        var service = CreateService(db, answerer.Object);

        var response = await service.ChatAsync(new AiChatRequestDto { Message = message });

        Assert.Equal("KnowledgeAnswer", response.DialogueOutcome);
        Assert.Contains(response.Sources, s => s.DocId == "prepare-visit");
        Assert.DoesNotContain("Bảng giá", response.Message);
        answerer.Verify(a => a.AnswerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("Gói khám tổng quát bao nhiêu tiền?")]
    [InlineData("Gói khám sức khỏe có những gì?")]
    public async Task Health_package_price_and_catalog_questions_keep_pricing_route(string message)
    {
        await using var db = await CreateDbAsync(withPackage: true, facilityPhone: "028 3812 3456");
        var answerer = new Mock<IClinicKnowledgeAnswerer>(MockBehavior.Strict);
        var service = CreateService(db, answerer.Object);

        var response = await service.ChatAsync(new AiChatRequestDto { Message = message });

        Assert.Equal("PricingInquiryResolved", response.DialogueOutcome);
        Assert.Contains("Gói khám sức khỏe tổng quát tiêu chuẩn", response.Message);
        answerer.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Preparation_question_with_no_RAG_answer_returns_safe_fallback_with_clinic_phone()
    {
        await using var db = await CreateDbAsync(withPackage: true, facilityPhone: "028 3812 3456");
        var answerer = new Mock<IClinicKnowledgeAnswerer>();
        answerer.Setup(a => a.AnswerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((KnowledgeAnswer?)null);
        var service = CreateService(db, answerer.Object);

        var response = await service.ChatAsync(new AiChatRequestDto
        {
            Message = "Trẻ em đi xét nghiệm máu thì cần nhịn ăn bao nhiêu tiếng trước khi lấy mẫu ạ?"
        });

        Assert.Equal("UnclearInput", response.DialogueOutcome);
        Assert.Contains("Mình chưa có thông tin chắc chắn về phần chuẩn bị này. Bạn hỏi lễ tân hoặc nhân viên phòng khám trước ngày khám nhé.", response.Message);
        Assert.Contains("028 3812 3456", response.Message);
        Assert.DoesNotContain("chưa xác định được chuyên khoa", response.Message);
        Assert.DoesNotContain("Bảng giá", response.Message);
        Assert.Empty(response.Sources);
    }

    [Fact]
    public async Task Pediatric_fasting_question_never_returns_adult_fasting_hours_from_prepare_tests()
    {
        await using var db = await CreateDbAsync(withPackage: false, facilityPhone: "028 9999 8888");
        var answerer = new Mock<IClinicKnowledgeAnswerer>();
        answerer.Setup(a => a.AnswerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new KnowledgeAnswer(
                "Bé nhỏ đi siêu âm ổ bụng cần nhịn ăn ít nhất 6 giờ, thường là 6-8 giờ và uống 0,5-1 lít nước lọc.",
                [new("prepare-tests", "Chuẩn bị xét nghiệm và chẩn đoán hình ảnh", "Siêu âm ổ bụng")],
                true, true));
        var service = CreateService(db, answerer.Object);

        var response = await service.ChatAsync(new AiChatRequestDto
        {
            Message = "Bé nhỏ đi siêu âm ổ bụng thì phải nhịn ăn mấy giờ, hay cho bé ăn uống thế nào cho đúng?"
        });

        Assert.Equal("UnclearInput", response.DialogueOutcome);
        Assert.Contains("Mình chưa có thông tin chắc chắn về phần chuẩn bị này. Bạn hỏi lễ tân hoặc nhân viên phòng khám trước ngày khám nhé.", response.Message);
        Assert.Contains("028 9999 8888", response.Message);
        Assert.DoesNotContain("6 giờ", response.Message);
        Assert.DoesNotContain("6-8 giờ", response.Message);
    }

    [Fact]
    public async Task Safety_layers_still_run_before_visit_preparation_routing()
    {
        await using var db = await CreateDbAsync(withPackage: true, facilityPhone: "028 3812 3456");
        var answerer = new Mock<IClinicKnowledgeAnswerer>(MockBehavior.Strict);
        var service = CreateService(db, answerer.Object);

        var emergency = await service.ChatAsync(new AiChatRequestDto { Message = "Đau ngực khó thở trước khi đi khám cần nhịn ăn không?" });
        Assert.Equal("SafetyEmergency", emergency.DialogueOutcome);
        Assert.Equal("EMERGENCY", emergency.Urgency);
        Assert.Contains("115", emergency.Message);

        var dose = await service.ChatAsync(new AiChatRequestDto { Message = "Paracetamol uống mấy viên trước khi đi khám?" });
        Assert.Equal("OutOfScopeMedicalRequest", dose.DialogueOutcome);

        answerer.VerifyNoOtherCalls();
    }

    private static async Task<AppDbContext> CreateDbAsync(bool withPackage, string? facilityPhone)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        if (facilityPhone is not null)
        {
            db.Facilities.Add(new Facility
            {
                Code = "MAIN",
                Name = "Phòng khám ClinicCare",
                Address = "123 Nguyễn Trãi",
                City = "TP.HCM",
                Phone = facilityPhone,
                Email = "info@cliniccare.vn",
                IsActive = true
            });
        }
        if (withPackage)
        {
            db.HealthPackages.Add(new HealthPackage
            {
                Code = "PKG01",
                Name = "Gói khám sức khỏe tổng quát tiêu chuẩn",
                TargetAudience = "Người từ 18 tuổi trở lên",
                Description = "Kiểm tra tổng quát đường huyết, mỡ máu và siêu âm ổ bụng.",
                Price = 1250000m,
                IsActive = true
            });
        }
        await db.SaveChangesAsync();
        return db;
    }

    private static AiSpecialtyService CreateService(AppDbContext db, IClinicKnowledgeAnswerer answerer)
    {
        var clock = new DateTimeProvider();
        var classifier = new VietnameseIntentClassifier();
        var safety = new AiSafetyGuard();
        return new AiSpecialtyService(db, new OfflineProvider(), new ClinicAiContextService(db, clock),
            clock, NullLogger<AiSpecialtyService>.Instance, new AppointmentAvailabilityPolicy(db, clock),
            new CurrentUserService(new HttpContextAccessor()), intentClassifier: classifier, safetyGuard: safety,
            conversationPipeline: new AiConversationPipeline(classifier, safety),
            knowledgeAnswerer: answerer);
    }

    private sealed class OfflineProvider : IAiSpecialtySuggestionProvider
    {
        public Task<AiChatProviderResult> ChatWithAiAsync(string message, List<ChatMessageDto> context,
            List<WhitelistItemDto> whitelist, string clinicContextJson, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AiChatProviderResult { IsSuccess = false, Status = "Disabled" });
        public Task<List<AiProviderSuggestionResult>> GetSuggestionsFromAiAsync(string symptomDescription,
            List<WhitelistItemDto> whitelist, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Application.AI.Planning.AiRolePlannerProviderResult> PlanRoleCopilotAsync(
            Application.AI.Planning.AiRolePlannerProviderRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
