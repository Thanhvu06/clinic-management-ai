using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.AI.Unanswered;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ClinicManagement.IntegrationTests;

public sealed class AiQuestionMaskerPersonalDataTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private static readonly HashSet<string> NoGivenNames = new(StringComparer.Ordinal);

    [Theory]
    [InlineData("Anh Tuấn bị sốt 3 ngày", "Anh [TÊN] bị sốt 3 ngày")]
    [InlineData("cho chị Nguyễn Thị Mai khám được không", "cho chị [TÊN] khám được không")]
    [InlineData("Bác sĩ Lê Hoàng có lịch chiều nay không?", "Bác sĩ [TÊN] có lịch chiều nay không?")]
    [InlineData("BS Phạm Văn Đức, BN Trần Bình khám xong chưa", "BS [TÊN], BN [TÊN] khám xong chưa")]
    [InlineData("bệnh nhân: Hoàng Văn Thái Sơn Hà vào viện", "bệnh nhân: [TÊN] Hà vào viện")]
    [InlineData("bé Na, cháu Bảo và con Khôi đều ho", "bé [TÊN], cháu [TÊN] và con [TÊN] đều ho")]
    [InlineData("ông Tư và bà Sáu, cô Hằng, chú Dũng, bác Ba, em Vy", "ông [TÊN] và bà [TÊN], cô [TÊN], chú [TÊN], bác [TÊN], em [TÊN]")]
    public void Masks_capitalized_names_after_titles_and_roles(string question, string expected) =>
        Assert.Equal(expected, AiQuestionMasker.MaskTitledNames(question, NoGivenNames));

    [Theory]
    [InlineData("Bác sĩ Nội tổng quát làm việc mấy giờ?")]
    [InlineData("bé Paracetamol uống mấy viên")]
    [InlineData("cho con uống Amoxicillin được không")]
    [InlineData("bà Nội bị đau khớp gối")]
    [InlineData("em bị Sốt xuất huyết thì khám khoa nào")]
    [InlineData("Chào bác sĩ, Tim đập nhanh có sao không")]
    [InlineData("con nam 5 tuổi bị ho, em mai khám được không")]
    [InlineData("chị hoa mắt chóng mặt")]
    public void Keeps_common_words_departments_drugs_and_symptoms(string question) =>
        Assert.Equal(question, AiQuestionMasker.MaskTitledNames(question, new HashSet<string>(["nam", "mai", "hoa", "lan"], StringComparer.Ordinal)));

    [Fact]
    public void Masks_single_word_names_known_in_the_database_after_titles_even_in_lowercase()
    {
        var index = AiQuestionNameIndex.Build(["Trần Thị Lan", "Khuê"]);
        Assert.Equal("bác sĩ [TÊN] có trực không, hỏi chị [TÊN] nhé",
            AiQuestionMasker.MaskTitledNames("bác sĩ lan có trực không, hỏi chị khue nhé", index.GivenNames));
        Assert.Equal("lan can bệnh viện ở đâu", AiQuestionMasker.MaskTitledNames("lan can bệnh viện ở đâu", index.GivenNames));
    }

    [Theory]
    [InlineData("thẻ BHYT GD4797932145678 còn hạn không", "thẻ BHYT [BHYT] còn hạn không")]
    [InlineData("số bhyt dn 4 79 793 214 5678 nhé", "số bhyt [BHYT] nhé")]
    [InlineData("mã thẻ HS-4-79-7932145678", "mã thẻ [BHYT]")]
    public void Masks_health_insurance_numbers(string question, string expected) =>
        Assert.Equal(expected, AiQuestionMasker.MaskPatterns(question));

    [Theory]
    [InlineData("bệnh nhân sinh ngày 12/03/1990 khám gì", "bệnh nhân sinh ngày [NGÀY] khám gì")]
    [InlineData("ngày sinh: 05-11-2018 của bé", "ngày sinh: [NGÀY] của bé")]
    [InlineData("ông ấy sinh năm 1956 có cần khám tim không", "ông ấy sinh năm [NGÀY] có cần khám tim không")]
    [InlineData("năm sinh 2001, NS 01/02/2001", "năm sinh [NGÀY], NS [NGÀY]")]
    public void Masks_birth_dates_and_birth_years(string question, string expected) =>
        Assert.Equal(expected, AiQuestionMasker.MaskPatterns(question));

    [Theory]
    [InlineData("Lịch hẹn ngày 26/11/2026 lúc 08:30")]
    [InlineData("kháng sinh 2000 mg uống mấy lần")]
    [InlineData("từ 01/12/2026 đến 05-12-2026 có bao nhiêu ca")]
    [InlineData("doanh thu năm 2026 so với năm 2025")]
    public void Keeps_dates_without_a_birth_context(string question) =>
        Assert.Equal(question, AiQuestionMasker.MaskPatterns(question));

    [Fact]
    public async Task Stored_question_masks_titles_known_single_names_insurance_and_birth_date_and_reloads_new_names()
    {
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cache = scope.ServiceProvider.GetRequiredService<IMemoryCache>();
            Assert.Equal("bác sĩ khuyen trực không", await AiQuestionMasker.MaskAsync(db, cache, "bác sĩ khuyen trực không", default));
            db.Patients.Add(new Patient { FullName = "Đào Thị Khuyên", MedicalRecordNumber = "BN-MASK-" + Guid.NewGuid().ToString("N")[..8] });
            await db.SaveChangesAsync();
            Assert.Equal("bác sĩ [TÊN] trực không", await AiQuestionMasker.MaskAsync(db, cache, "bác sĩ khuyen trực không", default));
        }

        var masked = await MaskViaServiceAsync(
            "Chị Đào Thị Khuyên, BHYT GD4797932145678, sinh ngày 12/03/1990, hỏi bác sĩ Long khoa Nội lịch thứ 2");
        Assert.Equal("Chị [TÊN], BHYT [BHYT], sinh ngày [NGÀY], hỏi bác sĩ [TÊN] khoa Nội lịch thứ 2", masked);
    }

    [Fact]
    public async Task Patient_chat_error_is_not_recorded_for_emergency_or_self_harm_questions()
    {
        var broken = new Mock<IAiSpecialtyService>();
        broken.Setup(s => s.ChatAsync(It.IsAny<AiChatRequestDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Lỗi giả lập"));
        using var failing = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped(_ => broken.Object)));
        var client = failing.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = "pat1@test.com", password = "Pass@123" });
        var token = JsonDocument.Parse(await login.Content.ReadAsStringAsync()).RootElement.GetProperty("data").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        foreach (var message in new[]
                 {
                     "Mẹ tôi đau ngực dữ dội, khó thở quỵt lỗi giả lập",
                     "tôi muốn tự tử quỵt lỗi giả lập",
                     "Giờ mở cửa phòng khám quỵt lỗi giả lập"
                 })
        {
            var response = await client.PostAsJsonAsync("/api/v1/ai/chat", new { message });
            Assert.False(response.IsSuccessStatusCode);
        }

        using var check = Factory.Services.CreateScope();
        var rows = await check.ServiceProvider.GetRequiredService<AppDbContext>().AiUnansweredQuestions.AsNoTracking()
            .Where(r => r.MaskedQuestion.Contains("quỵt")).ToListAsync();
        var recorded = Assert.Single(rows);
        Assert.Equal("Giờ mở cửa phòng khám quỵt lỗi giả lập", recorded.MaskedQuestion);
        Assert.Equal(AiUnansweredOutcomes.Error, recorded.Outcome);
        Assert.Equal(AiUnansweredChannels.PatientChat, recorded.Channel);
    }

    private async Task<string> MaskViaServiceAsync(string question)
    {
        using var scope = Factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAiUnansweredQuestionService>();
        await service.RecordErrorAsync(AiUnansweredChannels.StaffCopilot, "Admin", question);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.AiUnansweredQuestions.AsNoTracking().OrderByDescending(r => r.Id)
            .Select(r => r.MaskedQuestion).FirstAsync();
    }
}
